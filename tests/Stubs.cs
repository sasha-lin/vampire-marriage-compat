// Minimal integration doubles. Not shipped in the Mods archive.
namespace StardewModdingAPI.Events { public class GameLaunchedEventArgs : EventArgs {} }
namespace StardewModdingAPI
{
    using Events;
    public abstract class Mod
    {
        public IModHelper Helper { get; set; } = new MockHelper();
        public IManifest ModManifest { get; } = new Manifest("0.1.0-beta.1", "Evance.VampireMarriageCompat");
        public IMonitor Monitor { get; } = new CaptureMonitor();
        public abstract void Entry(IModHelper helper);
    }
    public static class Context { public static bool IsWorldReady = true; }
    public enum LogLevel { Trace, Info, Error }
    public interface IMonitor { void Log(string message, LogLevel level); }
    public class CaptureMonitor : IMonitor
    {
        public List<string> Errors = new();
        public void Log(string message, LogLevel level) { Console.WriteLine(message); if(level == LogLevel.Error) Errors.Add(message); }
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
        public EventsManager GameLoop => this;
        public event EventHandler<GameLaunchedEventArgs>? GameLaunched;
        public void Launch() => GameLaunched?.Invoke(this, new());
    }
    public record Translation(string Text) { public bool HasValue() => true; public override string ToString() => Text; }
    public class Localizer { public Translation Get(string key) => new(key); }
    public class Commands { public void Add(string k,string d, Action<string,string[]> a) {} }
    public interface IModHelper
    {
        T ReadConfig<T>() where T:new();
        void WriteConfig<T>(T c);
        Registry ModRegistry { get; }
        EventsManager Events { get; }
        Localizer Translation { get; }
        Commands ConsoleCommands { get; }
    }
    public class MockHelper : IModHelper
    {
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
    public static class Game1 { public static Farmer player = new(); public static bool eventUp; }
    public class Farmer
    {
        public string spouse = "Sebastian";
        public HashSet<string>? eventsSeen = new();
        public Dictionary<string,int>? activeDialogueEvents = new();
    }
    public class NPC
    {
        public string Name { get; set; } = "Sebastian";
        public Stack<string> CurrentDialogue { get; } = new();
        public List<string> currentMarriageDialogue = new();
        public int VanillaCalls, VanillaGifts;
        public bool Temporary;
        public bool hasTemporaryMessageAvailable() => Temporary;
        public void receiveGift() { VanillaGifts++; }
        public int getGiftTasteForThisItem(Item item) => 4;
        public bool checkAction(Farmer who) { VanillaCalls++; return true; }
    }
    public class Item { public string QualifiedItemId = "(O)64"; }
}
namespace MarriageOverhaul
{
    using StardewValley;
    public class ModEntry
    {
        public static ModEntry Instance {get;} = new();
        public Options Config {get;} = new();
        public class Options { public bool EnableDialogueCompat {get;set;} = true; }
        public NPC Spouse = new();
        public int Count;
        public NPC GetSpouse() => Spouse;
        public void OnUpdateTicked(object? sender, object? e) => Count++;
        public void Feeding_OnDayStarted(NPC spouse) => Count++;
        public void Feeding_OnDayEnding(NPC spouse) => Count++;
        public void Divorce_OnDayStarted(NPC spouse) => Count++;
        public void Divorce_OnDayEnding(NPC spouse) => Count++;
        public void Cheating_OnDayStarted(NPC spouse) => Count++;
        public void Cheating_OnDayEnding(NPC spouse) => Count++;
        public void PushDialogue(NPC npc, string line) => Count++;
        public void PushDialogue(NPC npc, string line, string emotion) => PushDialogue(npc, line);
        public void ShowSpouseSpeech(NPC npc, string line, string emotion) => Count++;
    }
    public static class HarmonyPatches
    {
        public static int TalkCalls, GiftCalls, TasteCalls;
        public static bool CheckAction_Prefix(NPC __instance, Farmer who, ref bool __result)
        { TalkCalls++; __result = true; return false; }
        public static void ReceiveGift_Prefix(NPC __instance) => GiftCalls++;
        public static void ReceiveGift_Postfix(NPC __instance) => GiftCalls++;
        public static void GiftTaste_Postfix(NPC __instance, Item item) => TasteCalls++;
    }
    public static class SpouseContent
    {
        public static string GetJealousy(string name) => "MO";
        public static string GetRandomGeneralLine(string name) => "MO";
        public static string GetHappyMood(string name) => "MO";
        public static string GetGrumpyMood(string name) => "MO";
        public static string GetMorningLine(string name) => "MO";
        public static List<Scenario> GetArguments(string name) => new(){ new() };
        public static Anniversary GetAnniversary(string name) => new();
        public static Makeup GetMakeup(string name) => new();
        public class Scenario { public string Intro = "MO"; }
        public class Anniversary { public string Reminder = "MO"; }
        public class Makeup { public string Category = "nature"; public string Reconcile = "MO"; }
    }
}
