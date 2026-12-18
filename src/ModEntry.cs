using System.Reflection;
using HarmonyLib;
using StardewModdingAPI;
using StardewModdingAPI.Events;

namespace VampireMarriageCompat;

public sealed class Config
{
    public bool KeepVampireGiftTastes { get; set; } = true;
    public bool DisableOverhaulFeeding { get; set; } = true;
    public bool UseAdaptedLines { get; set; } = true;
}

public interface IConfigMenu
{
    void Register(IManifest mod, Action reset, Action save, bool titleScreenOnly = false);
    void AddBoolOption(IManifest mod, Func<bool> getValue, Action<bool> setValue, Func<string> name,
        Func<string>? tooltip = null, string? fieldId = null);
}

public sealed partial class ModEntry : Mod
{
    private const string MO = "TitanmasterRy.MarriageOverhaul";
    private static ModEntry self = null!;
    private static MemberInfo menuMember = null!, playerMember = null!, eventMember = null!, timeMember = null!,
        saveEventsMember = null!, mailMember = null!, topicKeys = null!, dialogueMember = null!,
        topicsMember = null!, spouseMember = null!, instanceMember = null!, scheduleMember = null!;
    private static MethodInfo temporary = null!, getSpouse = null!, makeupActive = null!, giftTaste = null!, points = null!, speech = null!;
    private Config config = new();
    private bool installed;
    private static bool Verified => self.installed && Context.IsWorldReady;
    private static object? Player => ReadMember(playerMember, null);
    private static object? Overhaul => ReadMember(instanceMember, null);
    private static bool TargetSpouse => Verified && Player is object p && ReadMember(spouseMember, p) as string == Policy.Sebastian;
    private static bool Target(object? npc) => TargetSpouse && Read(npc, "Name") as string == Policy.Sebastian;
    private string L(string key) => Helper.Translation.Get(key).ToString();

    public override void Entry(IModHelper helper)
    {
        config = helper.ReadConfig<Config>();
        self = this;
        helper.Events.GameLoop.GameLaunched += Launch;
        helper.Events.GameLoop.UpdateTicked += Flush;
        helper.Events.GameLoop.ReturnedToTitle += (_, _) => ResetSession();
        helper.Events.GameLoop.DayEnding += (_, _) => EndDisplays();
        helper.Events.GameLoop.Saved += (_, _) => RememberDisplays();
        helper.Events.GameLoop.SaveLoaded += (_, _) => RestoreDisplays();
        helper.ConsoleCommands.Add("vsmc_status", "Show compatibility status without story details.", (_, _) =>
        {
            var status = !installed ? "inactive; see startup log." :
                !Context.IsWorldReady ? "active; no save loaded." :
                !TargetSpouse || getSpouse.Invoke(Overhaul, null) is not object npc ? "active; no applicable spouse." :
                $"active; daily systems on. Dialogue priority now: {YieldToStory(npc)}. Waiting: {displays.Count}.";
            Monitor.Log("VSMC: " + status, LogLevel.Info);
        });
    }

    private void ResetSession()
    {
        displays.Clear();
        savedLines = 0;
        childQuestion = null;
        lastLines.Clear();
        remainingLines.Clear();
    }

    private void Launch(object? sender, GameLaunchedEventArgs e)
    {
        var harmony = new Harmony(ModManifest.UniqueID);
        try
        {
            bool Match(string id, string expected) => Helper.ModRegistry.Get(id)?.Manifest.Version.ToString() == expected;
            if (!Match("Juppa.VampireSebby", "1.0.4") || !Match("Juppa.VampireSebbyCode", "1.0.4") || !Match(MO, "1.7.4"))
                throw new InvalidOperationException("Requires both Vampire Sebastian modules 1.0.4 and Marriage Overhaul 1.7.4.");
            Install(harmony);
            installed = true;
            Monitor.Log("VSMC: compatibility active. 0.1.0-beta.4", LogLevel.Info);
        }
        catch (Exception ex)
        {
            installed = false;
            harmony.UnpatchAll(ModManifest.UniqueID);
            Monitor.Log($"VSMC inactive: {ex.GetBaseException().Message}", LogLevel.Error);
            return;
        }
        try
        {
            var menu = Helper.ModRegistry.GetApi<IConfigMenu>("spacechase0.GenericModConfigMenu");
            if (menu is null) return;
            menu.Register(ModManifest, () => config = new(), () => Helper.WriteConfig(config));
            void Add(string key, Func<bool> get, Action<bool> set) =>
                menu.AddBoolOption(ModManifest, get, set, () => L("option." + key), () => L("help." + key), key);
            Add("taste", () => config.KeepVampireGiftTastes, x => config.KeepVampireGiftTastes = x);
            Add("feeding", () => config.DisableOverhaulFeeding, x => config.DisableOverhaulFeeding = x);
            Add("lines", () => config.UseAdaptedLines, x => config.UseAdaptedLines = x);
        }
        catch { Monitor.Log("VSMC: optional settings menu unavailable.", LogLevel.Warn); }
    }

    private static MemberInfo Required(Type type, string name) =>
        (MemberInfo?)AccessTools.Property(type, name) ?? AccessTools.Field(type, name) ??
            throw new MissingMemberException(type.FullName, name);
    private static object? ReadMember(MemberInfo member, object? from) =>
        member is PropertyInfo p ? p.GetValue(from) : ((FieldInfo)member).GetValue(from);
    private static object? Read(object? from, string name) =>
        from is null ? null : ReadMember(Required(from.GetType(), name), from);
    private static void Write(MemberInfo member, object target, object value)
    {
        if (member is PropertyInfo p) p.SetValue(target, value);
        else ((FieldInfo)member).SetValue(target, value);
    }
    private static void SetState(object mo, string key, object value)
    {
        if (Read(mo, "Data") is object data)
            Write(Required(data.GetType(), key), data, value);
    }

    private static bool StoryBusy(object? npc, bool display = true)
    {
        try
        {
            if (Player is not object player || ReadMember(eventMember, null) is not false ||
                ReadMember(timeMember, null) is not int time || (display && time <= 610) ||
                ReadMember(saveEventsMember, player) is not IEnumerable<string>) return true;
            var table = ReadMember(topicsMember, player);
            if (table is null || ReadMember(topicKeys, table) is not IEnumerable<string> keys ||
                ReadMember(mailMember, player) is not ICollection<string> read) return true;
            // The game records each consumed topic separately. Talking, gifting or
            // hearing a marriage line does not prove a specific topic was delivered.
            IDictionary<string, string>? dialogue = null;
            foreach (string topic in keys)
            {
                if (!Policy.ReservedTopic(topic) || read.Contains(Policy.Sebastian + "_" + topic)) continue;
                npc ??= getSpouse.Invoke(Overhaul, null);
                if (npc is null) return true;
                dialogue ??= ReadMember(dialogueMember, npc) as IDictionary<string,string>;
                if (dialogue is null || dialogue.ContainsKey(topic)) return true;
            }
            return false;
        }
        catch { return true; }
    }

    private static bool YieldToStory(object npc)
    {
        try
        {
            return StoryBusy(npc) || temporary.Invoke(npc, null) is not false
                || Read(Read(npc, "CurrentDialogue"), "Count") is not 0
                || Read(Read(npc, "currentMarriageDialogue"), "Count") is not 0;
        }
        catch { return true; }
    }

    private Action? childQuestion;
    private bool replayingChildren;
    private static bool DeferChildren(object __instance, object __0, MethodBase __originalMethod)
    {
        if (!Target(__0) || self.replayingChildren) return true;
        self.childQuestion = () => __originalMethod.Invoke(__instance, new[] { __0 });
        return false;
    }
    private void Flush(object? sender, UpdateTickedEventArgs e)
    {
        if (!installed || (displays.Count == 0 && childQuestion is null) || !e.IsMultipleOf(15)) return;
        if (!Context.IsWorldReady) return;
        if (!TargetSpouse) { ResetSession(); return; }
        try
        {
            if (!Context.IsPlayerFree || ReadMember(menuMember, null) != null ||
                getSpouse.Invoke(Overhaul, null) is not object npc || YieldToStory(npc)) return;
            if (displays.Count > 0) ShowNext(npc);
            else if (childQuestion is Action ask)
            {
                childQuestion = null;
                replayingChildren = true;
                ask();
            }
        }
        catch { Monitor.Log("VSMC: deferred MO display failed.", LogLevel.Warn); }
        finally { replayingChildren = false; }
    }

    private static bool GuardPush(object __instance, object __0, string __1)
    {
        if (!Target(__0) || Read(Read(__instance, "Config"), "EnableDialogueCompat") is true) return true;
        if (!string.IsNullOrWhiteSpace(__1))
            self.displays.Enqueue(new(new(__1, "neutral"), Daily: true));
        return false;
    }
    private static bool GuardArgument(object __0) =>
        !Target(__0) || (Context.IsPlayerFree && !YieldToStory(__0) && self.displays.Count == 0);
    private static bool BypassInteraction(object __0, ref bool __result)
    {
        if (!Target(__0) || !YieldToStory(__0)) return true;
        __result = true; // MO prefix returns true, so NPC.checkAction still runs.
        return false;
    }
    private static void RebuildWrapper() { }

    private static bool GuardTaste(string __0, object __1, ref int __result)
    {
        if (!TargetSpouse || __0 != Policy.Sebastian) return true;
        var id = Read(__1, "QualifiedItemId") as string ?? Read(__1, "ItemId") as string;
        if (id != null && !Policy.PreserveTaste(id, self.config.KeepVampireGiftTastes)) return true;
        __result = -1;
        return false;
    }
    // Wrap MO's own gift prefix, not the game's friendship calculation. Preserve
    // the incoming rate (including other mods) and MO's existing makeup discount.
    private static void CaptureGiftRate(float __3, out float __state) => __state = __3;

    private static void GuardGiftRate(object __0, object __1, object __2, ref float __3, float __state)
    {
        if (__state <= 0 || !Target(__0) || !ReferenceEquals(__2, Player) || __1 is null) return;
        float baseline = __state;
        try
        {
            if (makeupActive.Invoke(Overhaul, null) is true) baseline *= 0.5f;
            if (__3 <= baseline) return;
            // The game's dislike and hate codes are 4 and 6. A positive multiplier
            // would amplify their loss even if the player kept the original taste.
            if (giftTaste.Invoke(__0, new[] { __1 }) is 4 or 6) __3 = baseline;
        }
        catch
        {
            // Do not amplify a gift of unknown taste, or skip the game gift.
            __3 = Math.Min(__3, baseline);
            self.Monitor.Log("VSMC: could not verify gift rate. Bonus suppressed.", LogLevel.Warn);
        }
    }

    private static bool LimitPenalty(object __instance, ref int __0)
    {
        if (__0 >= 0 || !TargetSpouse) return true;
        if (StoryBusy(null, display: false) || points.Invoke(__instance, null) is not int current) return false;
        __0 = Policy.LimitLoss(current, __0);
        return __0 != 0;
    }
    private static bool GuardFeeding(object __instance, object __0)
    {
        if (!Target(__0) || !self.config.DisableOverhaulFeeding) return true;
        // Mirror MO's "fed" baseline for its downstream mood and chore calculations.
        SetState(__instance, "FedYesterday", true);
        SetState(__instance, "WentHungry", false);
        return false;
    }
    private static bool GuardCheating(object __instance, object __0)
    {
        if (!Target(__0)) return true;
        SetState(__instance, "PendingCheatReveal", false);
        return false;
    }
    private static bool GuardDivorce(object __instance, object __0)
    {
        if (!Target(__0)) return true;
        ClearWarning(__instance, __0);
        return false;
    }
    private static void ClearWarning(object __instance, object __0)
    {
        if (!Target(__0)) return;
        // Let MO send the warning with its own cooldown. Its counter isn't keyed by spouse.
        SetState(__instance, "WarningActive", false);
        SetState(__instance, "ConsecutiveLowDays", 0);
    }
    private static bool GuardForcedDivorce() => !TargetSpouse;
    private static bool BeforeSickness(object __0, out bool? __state)
    {
        __state = null;
        if (!Target(__0)) return true;
        if (ReadMember(eventMember, null) is not false) return false;
        __state = (bool?)ReadMember(scheduleMember, __0);
        return true;
    }
    private static void AfterSickness(object __0, bool? __state)
    {
        if (__state is bool original) Write(scheduleMember, __0, original);
    }
}
