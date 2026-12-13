using System.Collections;
using System.Reflection;
using HarmonyLib;
using StardewModdingAPI;
using StardewModdingAPI.Events;

namespace VampireMarriageCompat;

public sealed class Config
{
    public bool KeepVampireGiftTastes { get; set; } = true;
    public bool DisableOverhaulFeeding { get; set; } = true;
    public bool KeepQueuedDialogueFirst { get; set; } = true;
    public bool UseAdaptedLines { get; set; } = true;
    public bool DisableOverhaulForcedBreakups { get; set; } = true;
}

public interface IConfigMenu
{
    void Register(IManifest mod, Action reset, Action save, bool titleScreenOnly = false);
    void AddBoolOption(IManifest mod, Func<bool> getValue, Action<bool> setValue, Func<string> name,
        Func<string>? tooltip = null, string? fieldId = null);
}

public sealed class ModEntry : Mod
{
    private const string MO = "TitanmasterRy.MarriageOverhaul";
    private const string CP = "Juppa.VampireSebby";
    private const string Code = "Juppa.VampireSebbyCode";
    private static ModEntry? self;
    private static Type? game;
    private static MemberInfo? playerMember, eventMember, saveEventsMember, topicsMember, spouseMember;
    private Config config = new();
    private bool installed;
    private static Config C => self!.config;
    private static bool Verified =>
        Context.IsWorldReady && self?.installed == true;
    private string L(string key) => Helper.Translation.Get(key).ToString();

    public override void Entry(IModHelper helper)
    {
        config = helper.ReadConfig<Config>();
        self = this;
        helper.Events.GameLoop.GameLaunched += Launch;
        helper.ConsoleCommands.Add("vsmc_status", "Show compatibility status without plot details.", (_, _) =>
        {
            Monitor.Log(!installed ? "VSMC: inactive; see startup log." :
                $"VSMC: active. Protecting Sebastian now: {IsTargetSpouse() && Protection()}.", LogLevel.Info);
        });
    }

    private void Launch(object? sender, GameLaunchedEventArgs e)
    {
        var menu = Helper.ModRegistry.GetApi<IConfigMenu>("spacechase0.GenericModConfigMenu");
        if (menu is not null)
        {
            menu.Register(ModManifest, () => config = new(), () => Helper.WriteConfig(config));
            void Add(string key, Func<bool> get, Action<bool> set) =>
                menu.AddBoolOption(ModManifest, get, set, () => L("option." + key), () => L("help." + key), key);
            Add("taste", () => config.KeepVampireGiftTastes, x => config.KeepVampireGiftTastes = x);
            Add("feeding", () => config.DisableOverhaulFeeding, x => config.DisableOverhaulFeeding = x);
            Add("dialogue", () => config.KeepQueuedDialogueFirst, x => config.KeepQueuedDialogueFirst = x);
            Add("lines", () => config.UseAdaptedLines, x => config.UseAdaptedLines = x);
            Add("breakups", () => config.DisableOverhaulForcedBreakups, x => config.DisableOverhaulForcedBreakups = x);
        }

        var harmony = new Harmony(ModManifest.UniqueID);
        try
        {
            if (!VersionIs(CP, "1.0.4") || !VersionIs(Code, "1.0.4") || !VersionIs(MO, "1.7.4"))
                throw new InvalidOperationException("Requires Vampire Sebastian (both modules) 1.0.4 and Marriage Overhaul 1.7.4.");
            game = AccessTools.TypeByName("StardewValley.Game1") ?? throw new MissingMemberException("Game1");
            var farmer = AccessTools.TypeByName("StardewValley.Farmer") ?? throw new MissingMemberException("Farmer");
            playerMember = Required(game, "player");
            eventMember = Required(game, "eventUp");
            saveEventsMember = Required(farmer, "eventsSeen");
            topicsMember = Required(farmer, "activeDialogueEvents");
            spouseMember = Required(farmer, "spouse");

            var mods = AppDomain.CurrentDomain.GetAssemblies().Where(a => a.GetName().Name == "MarriageOverhaul").ToArray();
            if (mods.Length != 1) throw new InvalidOperationException("Marriage Overhaul assembly not uniquely loaded.");
            Type Type(string suffix) => mods[0].GetType("MarriageOverhaul." + suffix, throwOnError: true)!;
            var entry = Type("ModEntry");
            var patches = Type("HarmonyPatches");
            var content = Type("SpouseContent");
            moConfigMember = Required(entry, "Config");
            moInstanceMember = Required(entry, "Instance");
            var pending = new List<(MethodInfo Target, MethodInfo Patch, bool Postfix)>();
            void Add(Type type, string target, string patch, bool postfix = false, bool typed = false)
            {
                var matches = type.GetMethods(AccessTools.allDeclared).Where(m => m.Name == target && (target != "PushDialogue" || m.GetParameters().Length == 2)).ToArray();
                if (matches.Length != 1) throw new MissingMethodException(type.FullName, target);
                var hook = AccessTools.DeclaredMethod(typeof(ModEntry), patch) ?? throw new MissingMethodException(patch);
                if (typed) hook = hook.MakeGenericMethod(matches[0].ReturnType);
                pending.Add((matches[0], hook, postfix));
            }
            Add(entry, "GetSpouse", nameof(GuardSpouse));
            Add(entry, "OnUpdateTicked", nameof(GuardSpouse));
            Add(entry, "Feeding_OnDayStarted", nameof(GuardFeeding));
            Add(entry, "Feeding_OnDayEnding", nameof(GuardFeeding));
            Add(entry, "Divorce_OnDayStarted", nameof(GuardBreakup));
            Add(entry, "Divorce_OnDayEnding", nameof(GuardBreakup));
            Add(entry, "Cheating_OnDayStarted", nameof(GuardBreakup));
            Add(entry, "Cheating_OnDayEnding", nameof(GuardBreakup));
            Add(entry, "PushDialogue", nameof(GuardUnqueuedPush));
            Add(entry, "ShowSpouseSpeech", nameof(GuardSpeech));
            Add(patches, "CheckAction_Prefix", nameof(BypassMoInteraction));
            Add(patches, "ReceiveGift_Prefix", nameof(GuardGift));
            Add(patches, "ReceiveGift_Postfix", nameof(GuardGift));
            Add(patches, "GiftTaste_Postfix", nameof(GuardTaste));
            foreach (string name in new[] { "GetJealousy", "GetRandomGeneralLine", "GetHappyMood", "GetGrumpyMood", "GetMorningLine" })
                Add(content, name, nameof(ReplaceLine), postfix: true);
            foreach (string name in new[] { "GetArguments", "GetAnniversary", "GetMakeup" })
                Add(content, name, nameof(ReplaceStructured), postfix: true, typed: true);
            // MO's existing game wrappers may already have inlined its patch methods.
            // Force Harmony to rebuild only affected game targets, preserving all original owners.
            var moPatchMethods = pending.Where(x => x.Target.DeclaringType == patches)
                .Select(x => (MethodBase)x.Target).ToHashSet();
            var wrappers = Harmony.GetAllPatchedMethods().Where(original =>
            {
                var info = Harmony.GetPatchInfo(original);
                return info is not null && info.Prefixes.Concat(info.Postfixes)
                    .Any(p => moPatchMethods.Contains(p.PatchMethod));
            }).ToArray();
            var wrapperNames = wrappers.Select(m => m.Name).ToHashSet(StringComparer.Ordinal);
            if (!new[] { "checkAction", "receiveGift", "getGiftTasteForThisItem" }.All(wrapperNames.Contains))
                throw new MissingMethodException("Marriage Overhaul dialogue or gift wrappers were not registered.");
            foreach (var job in pending)
            {
                var hm = new HarmonyMethod(job.Patch) { priority = Priority.First };
                if (job.Postfix) harmony.Patch(job.Target, postfix: hm);
                else harmony.Patch(job.Target, prefix: hm);
            }
            foreach (var wrapper in wrappers)
                harmony.Patch(wrapper, prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(ModEntry), nameof(RebuildWrapper))));
            installed = true;
            Monitor.Log("VSMC: compatibility active. No original files or story flags changed.", LogLevel.Info);
        }
        catch (Exception ex)
        {
            harmony.UnpatchAll(ModManifest.UniqueID);
            Monitor.Log($"VSMC inactive: {ex.GetBaseException().Message}", LogLevel.Error);
        }
    }

    private bool VersionIs(string id, string version) =>
        string.Equals(Helper.ModRegistry.Get(id)?.Manifest.Version.ToString(), version, StringComparison.Ordinal);
    private static MemberInfo Required(Type type, string name) =>
        (MemberInfo?)AccessTools.Property(type, name) ?? AccessTools.Field(type, name) ??
            throw new MissingMemberException(type.FullName, name);
    private static object? ReadMember(MemberInfo? member, object? from) => member switch
    {
        PropertyInfo p => p.GetValue(from),
        FieldInfo f => f.GetValue(from),
        _ => null
    };
    private static object? Read(object? from, string name)
    {
        if (from is null) return null;
        var t = from.GetType();
        return ReadMember((MemberInfo?)AccessTools.Property(t, name) ?? AccessTools.Field(t, name), from);
    }
    private static object? Player => ReadMember(playerMember, null);
    private static bool IsTarget(object? npc) => Read(npc, "Name") as string == Policy.Sebastian;
    private static bool IsTargetSpouse() => Verified && ReadMember(spouseMember, Player) as string == Policy.Sebastian;
    private static bool Protection()
    {
        try
        {
            var player = Player;
            var ids = ReadMember(saveEventsMember, player) as IEnumerable<string>;
            var table = ReadMember(topicsMember, player);
            var keys = table is IDictionary d ? d.Keys : Read(table, "Keys") as IEnumerable;
            bool? reserved = keys?.Cast<object>().OfType<string>().Any(Policy.ReservedTopic);
            return Policy.Protect(Policy.Stage(ids), ReadMember(eventMember, null) is not false, reserved);
        }
        catch { return true; } // unknown progress must not open the gate
    }
    private static bool HasQueuedDialogue(object npc)
    {
        try
        {
            if (AccessTools.Method(npc.GetType(), "hasTemporaryMessageAvailable", Type.EmptyTypes)?.Invoke(npc, null) is true)
                return true;
            return Read(Read(npc, "CurrentDialogue"), "Count") is not int a || a > 0
                || Read(Read(npc, "currentMarriageDialogue"), "Count") is not int b || b > 0;
        }
        catch { return true; }
    }
    private static void RebuildWrapper() { }
    private static bool GuardSpouse() => !IsTargetSpouse() || !Protection();
    private static bool GuardFeeding(object __0) => !Verified || !IsTarget(__0) || !C.DisableOverhaulFeeding;
    private static bool GuardBreakup(object __0) => !Verified || !IsTarget(__0) || !C.DisableOverhaulForcedBreakups;
    private static bool GuardUnqueuedPush(object __0)
    {
        if (!Verified || !IsTarget(__0)) return true;
        if (Protection()) return false;
        // Leave the overhaul's deferred path enabled. In its immediate-write mode, don't push above game dialogue.
        var t = ReadMember(self!.moConfigMember, ReadMember(self.moInstanceMember, null));
        return !C.KeepQueuedDialogueFirst || Read(t, "EnableDialogueCompat") is true || !HasQueuedDialogue(__0);
    }
    private MemberInfo? moConfigMember, moInstanceMember;
    private static bool GuardSpeech(object __0) =>
        !Verified || !IsTarget(__0) || (!Protection() && (!C.KeepQueuedDialogueFirst || !HasQueuedDialogue(__0)));
    private static bool BypassMoInteraction(object __0, ref bool __result)
    {
        if (!Verified || !IsTarget(__0) || !IsTargetSpouse()) return true;
        if (!Protection() && (!C.KeepQueuedDialogueFirst || !HasQueuedDialogue(__0))) return true;
        // This target is MO's prefix, not NPC.checkAction. true tells Harmony to run the actual game action.
        __result = true;
        return false;
    }
    private static bool GuardGift() => !IsTargetSpouse() || !Protection();
    private static bool GuardTaste(object __0, object __1) =>
        !Verified || !IsTarget(__0) || (!Protection() &&
            !Policy.PreserveTaste(Read(__1, "QualifiedItemId") as string ?? Read(__1, "ItemId") as string, C.KeepVampireGiftTastes));

    private static bool Adapt(string name) => Verified && name == Policy.Sebastian && IsTargetSpouse() && C.UseAdaptedLines && !Protection();
    private static void ReplaceLine(string __0, MethodBase __originalMethod, ref string __result)
    {
        if (Adapt(__0)) __result = self!.L("line." + __originalMethod.Name);
    }
    private static void ReplaceStructured<T>(string __0, MethodBase __originalMethod, ref T __result) where T : class
    {
        if (!Adapt(__0) || __result is null) return;
        try
        {
            string key = "line." + __originalMethod.Name + ".";
            object Copy(object item, bool keepCategory)
            {
                var type = item.GetType();
                var clone = Activator.CreateInstance(type)!;
                foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public))
                {
                    var i18n = self!.Helper.Translation.Get(key + field.Name);
                    field.SetValue(clone, field.FieldType == typeof(string) && !(keepCategory && field.Name == "Category") && i18n.HasValue()
                        ? i18n.ToString() : field.GetValue(item));
                }
                return clone;
            }
            if (__result is IList list)
            {
                if (list.Count == 0 || list[0] is not object item) return;
                var replacement = (IList)Activator.CreateInstance(list.GetType())!;
                replacement.Add(Copy(item, false));
                __result = (T)replacement;
            }
            else __result = (T)Copy(__result, true);
        }
        catch (Exception ex) { self!.Monitor.Log($"VSMC: kept original MO line: {ex.GetBaseException().Message}", LogLevel.Trace); }
    }
}
