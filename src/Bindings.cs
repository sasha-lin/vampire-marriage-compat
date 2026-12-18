using System.Reflection;
using HarmonyLib;

namespace VampireMarriageCompat;

public sealed partial class ModEntry
{
    internal static MethodInfo Signature(Type type, string name, bool isStatic, Type result, params Type[] args)
    {
        var m = type.GetMethods(AccessTools.allDeclared).SingleOrDefault(x => x.Name == name &&
            !x.IsGenericMethod && x.IsStatic == isStatic && x.ReturnType == result &&
            x.GetParameters().Select(p => p.ParameterType).SequenceEqual(args));
        return m ?? throw new MissingMethodException(type.FullName, name);
    }

    private static MemberInfo Member(Type type, string name, Type? expected = null, bool isStatic = false, bool writable = false)
    {
        var m = Required(type, name);
        var valid = m switch
        {
            FieldInfo f => f.IsStatic == isStatic && (!writable || !f.IsInitOnly) && (expected == null || f.FieldType == expected),
            PropertyInfo p => p.GetMethod?.IsStatic == isStatic && (!writable || p.CanWrite) && (expected == null || p.PropertyType == expected),
            _ => false
        };
        return valid ? m : throw new MissingMemberException(type.FullName, name);
    }

    private static Type ValueTypeOf(MemberInfo member) => member is FieldInfo f
        ? f.FieldType : ((PropertyInfo)member).PropertyType;

    internal static MemberInfo Readable<T>(Type type, string name)
    {
        var member = Member(type, name);
        if (!typeof(T).IsAssignableFrom(ValueTypeOf(member)))
            throw new MissingMemberException(type.FullName, name);
        return member;
    }

    // In optimized .NET builds a caller may inline MO's tiny friendship helper.
    // Redirect those call sites to a checked invocation, leaving the game's own API alone.
    private static MethodInfo change = null!;
    private static IEnumerable<CodeInstruction> RouteChanges(IEnumerable<CodeInstruction> instructions) =>
        Transpilers.MethodReplacer(instructions, change, AccessTools.DeclaredMethod(typeof(ModEntry), nameof(CheckedChange)));

    private static void CheckedChange(object instance, int amount)
    {
        if (LimitPenalty(instance, ref amount))
            change.Invoke(instance, new object[] { amount });
    }

    private static void Install(Harmony harmony)
    {
        Type Game(string name) => AccessTools.TypeByName("StardewValley." + name) ?? throw new TypeLoadException(name);
        var game = Game("Game1");
        var farmer = Game("Farmer");
        var npc = Game("NPC");
        var item = Game("Item");
        var assembly = AppDomain.CurrentDomain.GetAssemblies().Single(a => a.GetName().Name == "MarriageOverhaul");
        Type Mo(string name) => assembly.GetType("MarriageOverhaul." + name, throwOnError: true)!;
        var entry = Mo("ModEntry");
        var data = Mo("ModData");
        var configType = Mo("ModConfig");
        var patches = Mo("HarmonyPatches");
        var content = Mo("SpouseContent");
        var ext = Mo("ExtendedContent");
        var str = typeof(string);
        var rng = typeof(Random);
        var flag = typeof(bool);
        var integer = typeof(int);
        var none = typeof(void);
        playerMember = Member(game, "player", farmer, true);
        eventMember = Member(game, "eventUp", flag, true);
        timeMember = Member(game, "timeOfDay", integer, true);
        menuMember = Member(game, "activeClickableMenu", isStatic: true);
        saveEventsMember = Readable<IEnumerable<string>>(farmer, "eventsSeen");
        mailMember = Readable<ICollection<string>>(farmer, "mailReceived");
        topicsMember = Member(farmer, "activeDialogueEvents");
        topicKeys = Readable<IEnumerable<string>>(ValueTypeOf(topicsMember), "Keys");
        dialogueMember = Readable<IDictionary<string, string>>(npc, "Dialogue");
        spouseMember = Member(farmer, "spouse", str);
        foreach (string queue in new[] { "CurrentDialogue", "currentMarriageDialogue" })
            Member(ValueTypeOf(Member(npc, queue)), "Count", integer);
        Member(npc, "Name", str);
        Member(item, "QualifiedItemId", str);
        scheduleMember = Member(npc, "ignoreScheduleToday", flag, writable: true);
        temporary = Signature(npc, "hasTemporaryMessageAvailable", false, flag);
        instanceMember = Member(entry, "Instance", entry, true);
        Member(entry, "Config", configType);
        Member(configType, "EnableDialogueCompat", flag);
        Member(entry, "Data", data);
        absoluteDay = Member(entry, "AbsoluteDay", integer);
        foreach (var field in new[] { "FedYesterday", "WentHungry", "PendingCheatReveal", "WarningActive", "ConsecutiveLowDays" })
            Member(data, field, field == "ConsecutiveLowDays" ? integer : flag, writable: true);
        getSpouse = Signature(entry, "GetSpouse", false, npc);
        makeupActive = Signature(entry, "IsMakeupActive", false, flag);
        points = Signature(entry, "GetSpousePoints", false, integer);
        speech = Signature(entry, "ShowSpouseSpeech", false, none, npc, str, str);

        var jobs = new List<(MethodInfo target, MethodInfo hook, bool after)>();
        void Add(MethodInfo target, string hook, bool after = false)
        {
            var handler = AccessTools.DeclaredMethod(typeof(ModEntry), hook) ?? throw new MissingMethodException(hook);
            if (handler.IsGenericMethodDefinition) handler = handler.MakeGenericMethod(target.ReturnType);
            jobs.Add((target, handler, after));
        }
        MethodInfo Instance(string name, params Type[] args) => Signature(entry, name, false, none, args);
        Add(Instance("Feeding_OnDayStarted", npc), nameof(GuardFeeding));
        Add(Instance("Feeding_OnDayEnding", npc), nameof(GuardFeeding));
        Add(Instance("Cheating_OnDayStarted", npc), nameof(GuardCheating));
        Add(Instance("Cheating_OnDayEnding", npc), nameof(GuardCheating));
        Add(Instance("Divorce_OnDayStarted", npc), nameof(GuardDivorce));
        Add(Instance("Divorce_OnDayEnding", npc), nameof(ClearWarning), true);
        Add(Instance("TriggerDivorce"), nameof(GuardForcedDivorce));
        Add(Instance("Sickness_OnDayStarted", npc), nameof(BeforeSickness));
        Add(Instance("Sickness_OnDayStarted", npc), nameof(AfterSickness), true);
        change = Instance("ChangeSpouseFriendship", integer);
        var token = BitConverter.GetBytes(change.MetadataToken);
        var callers = entry.GetMethods(AccessTools.allDeclared)
            .Where(m => m.GetMethodBody()?.GetILAsByteArray() is byte[] il && il.AsSpan().IndexOf(token) >= 0)
            .Where(m => PatchProcessor.GetOriginalInstructions(m).Any(i => i.Calls(change))).ToArray();
        if (callers.Length == 0) throw new MissingMethodException("No MO friendship calls found.");
        Add(change, nameof(LimitPenalty));
        Add(Instance("PushDialogue", npc, str), nameof(GuardPush));
        narration = Instance("ShowNarration", str);
        Add(speech, nameof(DeferSpeech));
        Add(narration, nameof(DeferNarration));
        Add(Instance("QueueOrShow", typeof(Action)), nameof(DeferDisplay));
        Add(Instance("Children_OnDayStarted", npc), nameof(DeferChildren));
        Add(Instance("Argument_OnTimeChanged", npc, integer), nameof(GuardArgument));
        Add(Signature(entry, "Preferences_EvolvedTaste", false, integer, str, item), nameof(GuardTaste));

        var check = Signature(patches, "CheckAction_Prefix", true, flag, npc, farmer,
            Mo("HarmonyPatches+KissState").MakeByRefType(), flag.MakeByRefType());
        Add(check, nameof(BypassInteraction));
        var taste = Signature(patches, "GiftTaste_Postfix", true, none, npc, item, integer.MakeByRefType());
        MethodBase Bound(string name, MethodInfo method, bool prefix) =>
            Harmony.GetAllPatchedMethods().Single(original =>
            {
                if (original.DeclaringType != npc || original.Name != name) return false;
                var info = Harmony.GetPatchInfo(original);
                return info is not null && (prefix ? info.Prefixes : info.Postfixes)
                    .Any(p => p.owner == MO && p.PatchMethod == method);
            });
        var receive = Signature(patches, "ReceiveGift_Prefix", true, none,
            npc, Game("Object"), farmer, typeof(float).MakeByRefType());
        var giftWrapper = Bound("receiveGift", receive, true);
        giftTaste = Signature(npc, "getGiftTasteForThisItem", false, integer, item);
        Add(receive, nameof(CaptureGiftRate));
        Add(receive, nameof(GuardGiftRate), true);
        var interaction = Bound("checkAction", check, true);
        var tasteWrapper = Bound("getGiftTasteForThisItem", taste, false);

        void Line(Type type, string name, params Type[] args) =>
            Add(Signature(type, name, true, str, args), nameof(ReplaceLine), true);
        void Record(Type type, string name, Type result) =>
            Add(Signature(type, name, true, result, str), nameof(ReplaceRecord), true);
        foreach (string name in new[] { "GetJealousy", "GetRandomGeneralLine", "GetHappyMood", "GetGrumpyMood" })
            Line(content, name, str, rng);
        Line(content, "GetMorningLine", str, Mo("SpouseContent+MorningTier"), rng, str);
        Record(content, "GetArguments", typeof(List<>).MakeGenericType(Mo("ArgumentScenario")));
        Record(content, "GetAnniversary", Mo("AnniversaryInfo"));
        Record(content, "GetMakeup", Mo("MakeupInfo"));
        Record(ext, "GetSick", Mo("ExtendedContent+SickInfo"));
        Record(ext, "GetBadDay", Mo("ExtendedContent+BadDayInfo"));
        Record(ext, "GetBirthday", Mo("ExtendedContent+BirthdayInfo"));
        Record(ext, "GetRequests", typeof(List<>).MakeGenericType(Mo("SpouseRequest")));
        Record(ext, "GetJokes", typeof(List<string>));
        Record(Mo("LetterContent"), "GetLetters", typeof(List<string>));
        Record(Mo("DreamContent"), "GetDreams", typeof(List<string>));
        Line(ext, "GetMilestone", str, integer);
        Line(ext, "GetHelpfulBirthdayLine", str, str);
        Line(ext, "GetAchievementLine", str, str);
        Line(ext, "GetSkillMilestone", str, str, integer);
        Line(ext, "VisitorComment", str, str);
        foreach (var name in new[] { "HoneymoonLine", "FavoriteSeasonLine", "LeastSeasonLine", "ChildEngageLine" })
            Line(ext, name, rng);
        foreach (var name in new[] { "ChildWarmLine", "ChildConcernLine", "ChildAskLine" })
            Line(ext, name, str, rng);
        Line(ext, "ChoreLine", str, flag, rng);

        // Validate every binding before installing anything. Refresh the game wrappers
        // after MO's methods have been patched. Never unpatch another Harmony owner.
        foreach (var job in jobs)
        {
            var hook = new HarmonyMethod(job.hook) { priority = Priority.First };
            if (job.after) harmony.Patch(job.target, postfix: hook);
            else harmony.Patch(job.target, prefix: hook);
        }
        foreach (var caller in callers)
            harmony.Patch(caller, transpiler: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(ModEntry), nameof(RouteChanges))));
        foreach (var method in new[] { interaction, tasteWrapper, giftWrapper })
            harmony.Patch(method, prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(ModEntry), nameof(RebuildWrapper))));
    }
}
