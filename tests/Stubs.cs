using System.Runtime.CompilerServices;
// Minimal integration doubles. Not shipped in the Mods archive.
namespace StardewModdingAPI.Events { public class UpdateTickedEventArgs : EventArgs { public bool IsMultipleOf(uint i) => true; } public class GameLaunchedEventArgs : EventArgs {} }
namespace StardewModdingAPI
{
    using Events;
    public abstract class Mod
    {
        public IModHelper Helper { get; set; } = new MockHelper();
        public IManifest ModManifest { get; } = new Manifest("0.1.0-beta.4", "Evance.VampireMarriageCompat");
        public IMonitor Monitor { get; } = new CaptureMonitor();
        public abstract void Entry(IModHelper helper);
    }
    public static class Constants { public static string SaveFolderName { get; set; } = "Farm-A"; }
    public class IDataHelper
    {
        public readonly Dictionary<string, string> Files = new();
        public bool ReadOnly;
        public T? ReadJsonFile<T>(string path) where T : class =>
            Files.TryGetValue(path, out var json) ? System.Text.Json.JsonSerializer.Deserialize<T>(json) : null;
        public void WriteJsonFile<T>(string path, T? value) where T : class
        {
            if (ReadOnly) throw new IOException();
            if (value is null) Files.Remove(path);
            else Files[path] = System.Text.Json.JsonSerializer.Serialize(value);
        }
    }
    public static class Context { public static bool IsMultiplayer { get; set; } public static bool IsPlayerFree = true; public static bool IsWorldReady = true; }
    public enum LogLevel { Trace, Warn, Info, Error }
    public interface IMonitor { void Log(string message, LogLevel level); }
    public class CaptureMonitor : IMonitor
    {
        public string Last = ""; public List<string> Errors = new();
        public void Log(string message, LogLevel level) { Last = message; if(level == LogLevel.Error) Errors.Add(message); }
    }
    public interface IManifest { string Version {get;} string UniqueID {get;} }
    public record Manifest(string Version, string UniqueID) : IManifest;
    public record Info(IManifest Manifest);
    public class Registry
    {
        public string MoVersion = "1.7.4";
        public T? GetApi<T>(string id) where T:class => null;
        public Info Get(string id) => new(new Manifest(id.StartsWith("Juppa") ? "1.0.4" : MoVersion,id));
    }
    public class EventsManager
    {
        public event EventHandler<EventArgs>? Saved, SaveLoaded;
        public void Save() => Saved?.Invoke(this, new());
        public void Load() => SaveLoaded?.Invoke(this, new());
        public EventsManager GameLoop => this;
        public event EventHandler<GameLaunchedEventArgs>? GameLaunched;
        public event EventHandler<UpdateTickedEventArgs>? UpdateTicked;
        public event EventHandler<EventArgs>? ReturnedToTitle, DayEnding;
        public void Tick() => UpdateTicked?.Invoke(this, new());
        public void Title() => ReturnedToTitle?.Invoke(this, new());
        public void End() => DayEnding?.Invoke(this, new());
        public void Launch() => GameLaunched?.Invoke(this, new());
    }
    public record Translation(string Text) { public bool HasValue() => Text.Length != 0; public override string ToString() => Text; }
    public class Localizer { public Dictionary<string, string> Lines = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string,string>>(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "i18n", (Environment.GetEnvironmentVariable("LANG_TEST") ?? "zh") + ".json")))!;
        public Translation Get(string key) => new(Lines.GetValueOrDefault(key, "")); }
    public class Commands
    {
        public Action<string,string[]>? Status;
        public void Add(string k,string d, Action<string,string[]> a) => Status = a;
    }
    public interface IModHelper
    {
        IDataHelper Data { get; }
        T ReadConfig<T>() where T:new();
        void WriteConfig<T>(T c);
        Registry ModRegistry { get; }
        EventsManager Events { get; }
        Localizer Translation { get; }
        Commands ConsoleCommands { get; }
    }
    public class MockHelper : IModHelper
    {
        public IDataHelper Data { get; } = new();
        public T ReadConfig<T>() where T:new() => new T();
        public void WriteConfig<T>(T c) {}
        public Registry ModRegistry { get; } = new();
        public EventsManager Events { get; } = new();
        public Localizer Translation { get; } = new();
        public Commands ConsoleCommands { get; } = new();
    }
}
namespace StardewValley
{
    public static class Game1
    {
        public static Farmer player = new();
        public class FakePlayer { public HashSet<int> eventsSeen = new(); }
        public static bool eventUp;
        public static int timeOfDay = 800;
        public static object? activeClickableMenu;
    }
    public class Farmer
    {
        public string spouse = "Sebastian";
        public HashSet<string>? eventsSeen = new();
        public HashSet<string>? mailReceived = new();
        public Dictionary<string,int>? activeDialogueEvents = new();
    }
    public class NPC
    {
        public string Name { get; set; } = "Sebastian";
        public Dictionary<string,string>? Dialogue = new();
        public Stack<string> CurrentDialogue { get; } = new();
        public List<string> currentMarriageDialogue = new();
        public int VanillaCalls, VanillaGifts;
        public bool Temporary, ignoreScheduleToday;
        public bool hasTemporaryMessageAvailable() => Temporary;
        public float ReceivedMultiplier;
        public void receiveGift(Object o, Farmer giver, float friendshipChangeMultiplier)
        {
            VanillaGifts++;
            ReceivedMultiplier = friendshipChangeMultiplier;
        }
        public int getGiftTasteForThisItem(Item item) => item.Taste;
        public bool checkAction(Farmer who) { VanillaCalls++; return true; }
    }
    public class Object : Item {}
    public class Item { public int Taste = 4; public string QualifiedItemId = "(O)64"; }
}
namespace MarriageOverhaul
{
    using StardewValley;
    public class ModConfig { public bool EnableDialogueCompat = true; }
    public class ModData
    {
        public bool FedYesterday, WentHungry, PendingCheatReveal, WarningActive;
        public int ConsecutiveLowDays;
    }
    public class ModEntry
    {
        public static ModEntry Instance {get;} = new();
        public ModConfig Config {get;} = new();
        public ModData Data = new();
        public NPC Spouse = new();
        public int AbsoluteDay = 100;
        public int Points = 3500, Meals, Divorces, Displays, Arguments, Children, Warnings, Gifts, Greetings;
        public float GiftBonus = 1f;
        public bool Makeup;
        public bool IsMakeupActive() => Makeup;
        public bool Talked;
        public int GetSpousePoints() => Points;
        public bool TalkedToSpouseToday() => Talked;
        public NPC GetSpouse() => Spouse;
        public void Feeding_OnDayStarted(NPC spouse) => Meals++;
        public void Feeding_OnDayEnding(NPC spouse) => Meals++;
        public void Divorce_OnDayStarted(NPC spouse) => Divorces++;
        public void Divorce_OnDayEnding(NPC spouse) { Warnings++; Data.WarningActive = true; }
        public void TriggerDivorce() => Divorces++;
        public void Cheating_OnDayStarted(NPC spouse) => Divorces++;
        public void Cheating_OnDayEnding(NPC spouse) => Data.PendingCheatReveal = true;
        public void RequestExpired() => ChangeSpouseFriendship(-40);
        public void ChangeSpouseFriendship(int amount) => Points += amount;
        public void PushDialogue(NPC npc, string line) => Greetings++;
        public readonly List<string> Shown = new();
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void ShowNarration(string text) => QueueOrShow(() => Shown.Add(text));
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void ShowSpouseSpeech(NPC npc, string text, string emotion) =>
            QueueOrShow(() => { Displays++; Shown.Add(text); });
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void QueueOrShow(Action show) => show();
        public void Children_OnDayStarted(NPC spouse) => Children++;
        public void Sickness_OnDayStarted(NPC spouse) => spouse.ignoreScheduleToday = true;
        public void Argument_OnTimeChanged(NPC spouse, int time) => Arguments++;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public int Preferences_EvolvedTaste(string name, Item item) => 0;
    }
    public static class HarmonyPatches
    {
        public static int TalkCalls;
        public class KissState {}
        // Tiny doubles can be inlined into a Harmony wrapper, unlike the full MO handlers with try/catch.
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static bool CheckAction_Prefix(NPC __instance, Farmer who, ref KissState __state, ref bool __result)
        { TalkCalls++; __result = true; return false; }
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void ReceiveGift_Prefix(NPC __instance, StardewValley.Object o, Farmer giver, ref float friendshipChangeMultiplier)
        {
            if (__instance.Name != giver.spouse) return;
            if (ModEntry.Instance.IsMakeupActive()) friendshipChangeMultiplier *= 0.5f;
            friendshipChangeMultiplier *= ModEntry.Instance.GiftBonus;
        }
        public static void ReceiveGift_Postfix(NPC __instance) => ModEntry.Instance.Gifts++;
        public static void GiftTaste_Postfix(NPC __instance, Item item, ref int __result)
        {
            int value = ModEntry.Instance.Preferences_EvolvedTaste(__instance.Name, item);
            if (value >= 0) __result = value;
        }
    }
    public class ArgumentScenario { public string Intro = "original", GoodChoice = "original"; }
    public class AnniversaryInfo { public string Reminder = "original"; }
    public class MakeupInfo { public string Category = "nature", Hint = "original", Reconcile = "original"; }
    public class SpouseRequest { public string Id = "seb_part", Note = "original", RewardItem = "item"; }
    public static class SpouseContent
    {
        public enum MorningTier { VeryLow, Low, High, VeryHigh }
        public static string GetJealousy(string name, Random rng) => "original";
        public static string GetRandomGeneralLine(string name, Random rng) => "original";
        public static string GetHappyMood(string name, Random rng) => "original";
        public static string GetGrumpyMood(string name, Random rng) => "original";
        public static string GetMorningLine(string name, MorningTier tier, Random rng, string avoid) => "original";
        public static List<ArgumentScenario> GetArguments(string name) => new(){new(), new(), new()};
        public static AnniversaryInfo GetAnniversary(string name) => new();
        public static MakeupInfo GetMakeup(string name) => new();
    }
    public static class LetterContent { public static List<string> GetLetters(string name) => new(){"a","b"}; }
    public static class DreamContent { public static List<string> GetDreams(string name) => new(){"a","b"}; }
    public static class ExtendedContent
    {
        public class SickInfo { public string Sick = "original"; }
        public class BadDayInfo { public List<string> Openers = new(){"a","b"}; }
        public class BirthdayInfo { public string GiftItem = "cake", Line = "original"; }
        public static SickInfo GetSick(string name) => new();
        public static BadDayInfo GetBadDay(string name) => new();
        public static BirthdayInfo GetBirthday(string name) => new();
        public static List<SpouseRequest> GetRequests(string name) => new(){new()};
        public static List<string> GetJokes(string name) => new(){"a","b"};
        public static string GetMilestone(string name, int year) => "original";
        public static string GetHelpfulBirthdayLine(string name, string item) => "original";
        public static string VisitorComment(string name, string visitor) => "original";
        public static string GetAchievementLine(string name, string achievement) => "original";
        public static string GetSkillMilestone(string name, string skill, int level) => "original";
        public static string HoneymoonLine(Random rng) => "original";
        public static string FavoriteSeasonLine(Random rng) => "original";
        public static string LeastSeasonLine(Random rng) => "original";
        public static string ChildEngageLine(Random rng) => "original";
        public static string ChildWarmLine(string child, Random rng) => "original";
        public static string ChildConcernLine(string child, Random rng) => "original";
        public static string ChildAskLine(string child, Random rng) => "original";
        public static string ChoreLine(string key, bool high, Random rng) => "original";
    }
}
