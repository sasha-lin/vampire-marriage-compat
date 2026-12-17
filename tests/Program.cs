using System.Reflection;
using HarmonyLib;
using StardewModdingAPI;
using StardewValley;
using VampireMarriageCompat;
using M = MarriageOverhaul;

int passed = 0;
void Is(bool ok, string test)
{
    if (!ok) throw new Exception("FAIL: " + test);
    Console.WriteLine("PASS: " + test);
    passed++;
}
var upstream = new Harmony("TitanmasterRy.MarriageOverhaul");
HarmonyMethod Bind(string name) => new(AccessTools.Method(typeof(M.HarmonyPatches), name));
var action = AccessTools.Method(typeof(NPC), "checkAction");
var taste = AccessTools.Method(typeof(NPC), "getGiftTasteForThisItem");
upstream.Patch(action, prefix: Bind("CheckAction_Prefix"));
upstream.Patch(AccessTools.Method(typeof(NPC), "receiveGift"), postfix: Bind("ReceiveGift_Postfix"));
ModEntry Start(string version)
{
    var mod = new ModEntry();
    mod.Helper.ModRegistry.MoVersion = version;
    mod.Entry(mod.Helper);
    mod.Helper.Events.Launch();
    return mod;
}
Is(((CaptureMonitor)Start("1.7.5").Monitor).Errors.Count == 1, "wrong version rejected");
Is(((CaptureMonitor)Start("1.7.4").Monitor).Errors.Count == 1, "missing taste binding rejected");
try
{
    ModEntry.Signature(typeof(M.ModEntry), "Feeding_OnDayStarted", false, typeof(void), typeof(object), typeof(NPC));
    Is(false, "signature");
}
catch (MissingMethodException) { Is(true, "shifted NPC parameter rejected"); }
upstream.Patch(taste, postfix: Bind("GiftTaste_Postfix"));
var c = Start("1.7.4");
var monitor = (CaptureMonitor)c.Monitor;
Is(monitor.Errors.Count == 0, "all hooks active");
var events = c.Helper.Events;
var mo = M.ModEntry.Instance;
var seb = mo.Spouse;
var player = Game1.player;
var lines = c.Helper.Translation.Lines;
var cfg = (Config)AccessTools.Field(typeof(ModEntry), "config").GetValue(c)!;
object? Call(Type type, object? target, string name, params object?[] args) =>
    type.GetMethods(AccessTools.allDeclared).Single(m => m.Name == name && m.GetParameters().Length == args.Length).Invoke(target, args);
object? Mo(string name, params object?[] args) => Call(typeof(M.ModEntry), mo, name, args);
object? Text(Type type, string name, params object?[] args) => Call(type, null, name, args);
void Talk() => action.Invoke(seb, new object[]{player});
int Taste(string id) => (int)taste.Invoke(seb, new object[]{new Item{QualifiedItemId = id}})!;
void Status() => c.Helper.ConsoleCommands.Status!("vsmc_status", Array.Empty<string>());
Context.IsWorldReady = false;
Status();
Is(monitor.Last.Contains("no save"), "title screen status");
Context.IsWorldReady = true;
foreach (var stage in new[]{StoryStage.BeforeMain,StoryStage.MainInProgress,StoryStage.AfterMain})
{
    if (stage == StoryStage.MainInProgress) player.eventsSeen!.Add(Policy.Start);
    if (stage == StoryStage.AfterMain) player.eventsSeen!.UnionWith(new[]{Policy.Main,Policy.Ending});
    Is(Policy.Stage(player.eventsSeen) == stage && Mo("GetSpouse") == seb, "daily lifecycle " + stage);
    int before = M.HarmonyPatches.TalkCalls;
    Talk();
    Is(M.HarmonyPatches.TalkCalls == before + 1, "ordinary interaction " + stage);
}
void Vanilla(string label)
{
    int before = seb.VanillaCalls;
    Talk();
    Is(seb.VanillaCalls == before + 1, label);
}
seb.CurrentDialogue.Push("special");
Vanilla("dialogue stack first");
seb.CurrentDialogue.Clear();
seb.currentMarriageDialogue.Add("special");
Vanilla("marriage queue first");
seb.currentMarriageDialogue.Clear();
seb.Temporary = true;
Vanilla("temporary message first");
seb.Temporary = false;
int topicNumber = 0;
foreach (string topic in new[]{"nightmare","fall","finale","bite","sebastianFrog","sebastianFrog2","passOutHospital","eventSeen_Juppa.VS_sample","eventSeen_future","eventSeen_47","eventSeen_4081148"})
{
    player.activeDialogueEvents![topic] = 1;
    Vanilla("follow-up priority " + ++topicNumber);
    player.activeDialogueEvents.Clear();
}
player.activeDialogueEvents!["bite"] = 2;
mo.Talked = true;
int prior = M.HarmonyPatches.TalkCalls;
Talk();
Is(M.HarmonyPatches.TalkCalls == prior + 1, "later quiet talk allowed on topic day");
mo.Talked = false;
Call(typeof(NPC), seb, "receiveGift");
Is(mo.Gifts == 1 && seb.VanillaGifts == 1, "gift still reaches both accounting paths exactly once");
Is(Mo("GetSpouse") == seb, "active topic never blocks day ending");
player.activeDialogueEvents = null;
Vanilla("unknown topic data");
player.activeDialogueEvents = new();
player.eventsSeen = null;
Vanilla("unknown event data");
player.eventsSeen = new();
Game1.timeOfDay = 610;
Vanilla("narrow morning window");
Game1.timeOfDay = 620;
Game1.eventUp = true;
Vanilla("active event");
Mo("Argument_OnTimeChanged", seb, 1900);
Mo("Children_OnDayStarted", seb);
Mo("ShowSpouseSpeech", seb, "special", "love");
events.Tick();
Is(mo.Arguments == 0 && mo.Children == 0 && mo.Displays == 0, "no question or popup during event");
Game1.eventUp = false;
Context.IsPlayerFree = false;
events.Tick();
Context.IsPlayerFree = true;
Game1.activeClickableMenu = new object();
events.Tick();
Is(mo.Displays == 0 && mo.Children == 0, "active menu blocks automatic displays");
Game1.activeClickableMenu = null;
seb.Temporary = true;
events.Tick();
Is(mo.Displays == 0, "deferred through blocked player and temporary dialogue");
seb.Temporary = false;
events.Tick(); events.Tick(); events.Tick();
Is(mo.Displays == 1 && mo.Children == 1, "one-shot display and child prompt replay once");
Mo("Children_OnDayStarted", seb);
events.End(); events.Tick();
Is(mo.Children == 1, "stale daily question expires");
Mo("Argument_OnTimeChanged", seb, 1900);
Is(mo.Arguments == 1, "ordinary arguments available");
Mo("PushDialogue", seb, "morning");
Is(mo.Greetings == 1, "native MO greeting queue retained");
mo.Config.EnableDialogueCompat = false;
Mo("PushDialogue", seb, "immediate");
events.Tick();
Is(mo.Displays == 2 && mo.Greetings == 1, "immediate MO mode also yields");
Mo("ShowSpouseSpeech", seb, "once", "love");
events.Title(); events.Tick();
Is(mo.Displays == 2, "no display leaks across saves");
mo.Data.WentHungry = true;
Mo("Feeding_OnDayStarted", seb); Mo("Feeding_OnDayEnding", seb);
Is(mo.Meals == 0 && mo.Data.FedYesterday && !mo.Data.WentHungry, "feeding and old hunger");
cfg.DisableOverhaulFeeding = false;
Mo("Feeding_OnDayEnding", seb);
Is(mo.Meals == 1, "feeding opt-in");
mo.Data.WarningActive = mo.Data.PendingCheatReveal = true;
mo.Data.ConsecutiveLowDays = 7;
Mo("Cheating_OnDayStarted", seb); Mo("Cheating_OnDayEnding", seb);
Mo("Divorce_OnDayStarted", seb); Mo("Divorce_OnDayEnding", seb); Mo("TriggerDivorce");
Is(!mo.Data.PendingCheatReveal && !mo.Data.WarningActive && mo.Data.ConsecutiveLowDays == 0 && mo.Divorces == 0, "forced breakups and old pending flags blocked");
Is(mo.Warnings == 1, "warning logic still runs");
Mo("Sickness_OnDayStarted", seb);
Is(!seb.ignoreScheduleToday, "sickness cannot cancel schedule");
seb.ignoreScheduleToday = true; Mo("Sickness_OnDayStarted", seb);
Is(seb.ignoreScheduleToday, "preserves existing schedule override");
foreach (int gate in new[]{2750,3000,3500})
{
    mo.Points = gate + 10; Mo("ChangeSpouseFriendship", -80);
    Is(mo.Points == gate, "no MO loss below " + gate);
}
mo.Points = 3510;
Mo("RequestExpired");
Is(mo.Points == 3500, "internal MO call cannot inline past story gate");
mo.Points = 2550;
Game1.timeOfDay = 600;
Mo("ChangeSpouseFriendship", -15);
Is(mo.Points == 2535, "ordinary morning jealousy outside a story gate");
Game1.timeOfDay = 800;
mo.Points = 2550; Mo("ChangeSpouseFriendship", -80);
Is(mo.Points == 2470, "normal losses below story gates");
Game1.eventUp = true; Mo("ChangeSpouseFriendship", -40); Mo("ChangeSpouseFriendship", 200);
Is(mo.Points == 2670, "event permits positive changes only");
Game1.eventUp = false;
Is(Taste("(O)1") == 4, "default taste preserved");
cfg.KeepVampireGiftTastes = false;
foreach(string id in new[]{"64","879","248","(O)64","(O)879","(O)248"})
    Is(Taste(id) == 4, "explicit taste preserved " + id);
Is(Taste("(O)1") == 0, "ordinary taste may evolve on opt-in");
var content = typeof(M.SpouseContent);
var ext = typeof(M.ExtendedContent);
void CheckRotation(string key, int size, Func<string, string> draw)
{
    var expected = lines.Where(p => p.Key.StartsWith("line." + key + ".", StringComparison.Ordinal))
                        .Select(p => p.Value).ToHashSet();
    var seen = new HashSet<string>();
    string last = "";
    bool ok = true;
    for (int i = 0; i < 100; i++)
    {
        string text = draw(last);
        ok &= text != last && expected.Contains(text) && seen.Add(text);
        if ((i + 1) % size == 0)
        {
            ok &= seen.SetEquals(expected);
            seen.Clear();
        }
        last = text;
    }
    Is(expected.Count == size, $"expected {size} distinct lines for {key}");
    Is(ok, "100 draws, full cycles without repeats " + key);
}
foreach (var tier in Enum.GetValues<M.SpouseContent.MorningTier>())
{
    int size = tier switch { M.SpouseContent.MorningTier.VeryHigh => 12, M.SpouseContent.MorningTier.High => 8, _ => 6 };
    CheckRotation("GetMorningLine." + tier, size,
        last => (string)Text(content, "GetMorningLine", "Sebastian", tier, Random.Shared, last)!);
}
CheckRotation("GetJealousy", 6, _ => (string)Text(content, "GetJealousy", "Sebastian", Random.Shared)!);
CheckRotation("HoneymoonLine", 6, _ => (string)Text(ext, "HoneymoonLine", Random.Shared)!);
var badDay = (M.ExtendedContent.BadDayInfo)Text(ext, "GetBadDay", "Sebastian")!;
Is(badDay.Openers.Count == 3 && badDay.Openers.All(lines.ContainsValue), "all three bad day openers available");
var list = (List<M.ArgumentScenario>)Text(content, "GetArguments", "Sebastian")!;
Is(list.Count == 3 && list.Select(x=>x.Intro).Distinct().Count() == 3 && list.All(x=>lines.ContainsValue(x.GoodChoice)), "argument scenarios stay distinct");
var makeup = (M.MakeupInfo)Text(content, "GetMakeup", "Sebastian")!;
Is(makeup.Category == "nature" && lines.ContainsValue(makeup.Hint), "makeup category preserved");
var request = ((List<M.SpouseRequest>)Text(ext, "GetRequests", "Sebastian")!)[0];
Is(request.Id == "seb_part" && request.RewardItem == "item" && lines.ContainsValue(request.Note), "quest id and reward untouched");
Is(lines.ContainsValue((string)Text(ext, "HoneymoonLine", Random.Shared)!), "generic honeymoon for target");
cfg.UseAdaptedLines = false;
Is((string)Text(content, "GetJealousy", "Sebastian", Random.Shared)! == "original", "dialogue option off");
cfg.UseAdaptedLines = true;
player.spouse = "Abigail";
mo.Spouse = new NPC{Name=player.spouse};
Status();
Is(monitor.Last.Contains("no applicable"), "other spouse status");
Mo("Divorce_OnDayStarted", mo.Spouse);
Is(mo.Divorces == 1 && Mo("GetSpouse") == mo.Spouse, "other spouse still governed by MO");
Is((string)Text(ext, "HoneymoonLine", Random.Shared)! == "original", "other spouse generic line unchanged");
Is((string)Text(content, "GetJealousy", "Abigail", Random.Shared)! == "original", "other spouse named line unchanged");
player.spouse = "Sebastian"; mo.Spouse = seb; seb.Temporary = true;
new Harmony(c.ModManifest.UniqueID).UnpatchAll(c.ModManifest.UniqueID);
prior = M.HarmonyPatches.TalkCalls;
Talk();
Is(M.HarmonyPatches.TalkCalls == prior + 1 && Harmony.GetPatchInfo(action).Owners.Contains(upstream.Id), "unpatch leaves upstream active");
Console.WriteLine($"{passed} passed");
