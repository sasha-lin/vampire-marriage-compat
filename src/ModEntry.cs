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
        saveEventsMember = null!, topicsMember = null!, spouseMember = null!, instanceMember = null!, scheduleMember = null!;
    private static MethodInfo temporary = null!, getSpouse = null!, talked = null!, points = null!, speech = null!;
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
        helper.Events.GameLoop.DayEnding += (_, _) => childQuestion = null;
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
            Monitor.Log("VSMC: compatibility active. 0.1.0-beta.3", LogLevel.Info);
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

    private static bool StoryBusy(bool display = true)
    {
        try
        {
            if (Player is not object player || ReadMember(eventMember, null) is not false ||
                ReadMember(timeMember, null) is not int time || (display && time <= 610) ||
                ReadMember(saveEventsMember, player) is not IEnumerable<string>) return true;
            var table = ReadMember(topicsMember, player);
            var keys = table is IDictionary d ? d.Keys : Read(table, "Keys") as IEnumerable;
            if (keys is null) return true;
            foreach (var key in keys)
            {
                if (key is not string topic) return true;
                if (Policy.ReservedTopic(topic)) return talked.Invoke(Overhaul, null) is not true;
            }
            return false;
        }
        catch { return true; }
    }

    private static bool YieldToStory(object npc)
    {
        try
        {
            return StoryBusy() || temporary.Invoke(npc, null) is not false
                || Read(Read(npc, "CurrentDialogue"), "Count") is not 0
                || Read(Read(npc, "currentMarriageDialogue"), "Count") is not 0;
        }
        catch { return true; }
    }

    // Only MO's displays are queued. Never consume an NPC's own dialogue or change event flags.
    private readonly Queue<Action> displays = new();
    private Action? childQuestion;
    private bool replayingChildren;
    private static bool DeferDisplay(Action __0)
    {
        if (!TargetSpouse) return true;
        self.displays.Enqueue(__0);
        return false;
    }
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
            if (displays.TryDequeue(out var show)) show();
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
            speech.Invoke(__instance, new object[] { __0, __1, "neutral" });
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
    private static bool LimitPenalty(object __instance, ref int __0)
    {
        if (__0 >= 0 || !TargetSpouse) return true;
        if (StoryBusy(display: false) || points.Invoke(__instance, null) is not int current) return false;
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
