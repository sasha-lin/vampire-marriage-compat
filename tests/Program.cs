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
upstream.Patch(AccessTools.Method(typeof(NPC), "receiveGift"), prefix: Bind("ReceiveGift_Prefix"), postfix: Bind("ReceiveGift_Postfix"));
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
try
{
    ModEntry.Readable<IEnumerable<string>>(typeof(Game1.FakePlayer), "eventsSeen");
    Is(false, "incorrect collection type");
}
catch (MissingMemberException) { Is(true, "event collection type mismatch rejected"); }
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
    seb.Dialogue![topic] = "follow-up";
    player.activeDialogueEvents![topic] = 1;
    Vanilla("follow-up priority " + ++topicNumber);
    player.activeDialogueEvents.Clear();
}
const string follow = "eventSeen_Juppa.VS_sample";
player.activeDialogueEvents![follow] = 2;
mo.Talked = true;
Vanilla("ordinary talk did not consume follow-up");
mo.Points = 3200; Mo("ChangeSpouseFriendship", -15);
Is(mo.Points == 3200, "unread follow-up protects penalty after ordinary talk");
player.mailReceived!.Add("Sebastian_" + follow);
mo.Talked = false;
int prior = M.HarmonyPatches.TalkCalls;
Talk();
Is(M.HarmonyPatches.TalkCalls == prior + 1, "read topic no longer blocks next morning");
player.activeDialogueEvents["bite"] = 1;
player.mailReceived.Add("Sam_bite");
Vanilla("second unread topic after a read one, other NPC marker ignored");
player.mailReceived.Add("Sebastian_bite");
player.activeDialogueEvents["eventSeen_Juppa.VS_unknown_memory"] = 4;
prior = M.HarmonyPatches.TalkCalls;
Talk();
Is(M.HarmonyPatches.TalkCalls == prior + 1, "no matching dialogue for memory key");
Mo("ChangeSpouseFriendship", -15);
Is(mo.Points == 3185, "unmatched memory does not suppress ordinary loss");
player.mailReceived.Clear();
var received = player.mailReceived;
player.mailReceived = null;
Vanilla("unavailable read markers fail safe");
player.mailReceived = received;
var dialogue = seb.Dialogue;
seb.Dialogue = null;
Vanilla("unavailable topic text fails safe");
seb.Dialogue = dialogue;
Is(received.Count == 0 && player.activeDialogueEvents.Count == 3, "no story markers or topics changed");
void Give(NPC npc, int tasteCode, float input = 1f) =>
    Call(typeof(NPC), npc, "receiveGift", new StardewValley.Object { Taste = tasteCode }, player, input);
Give(seb, 6);
Is(mo.Gifts == 1 && seb.VanillaGifts == 1, "gift still reaches both accounting paths exactly once");
foreach (float bonus in new[] { 1f, 1.15f, 1.5f, 1.15f * 1.5f })
{
    mo.GiftBonus = bonus;
    foreach (int code in new[] { 0, 2, 4, 6, 8 })
    {
        Give(seb, code, 2f);
        var expected = code is 4 or 6 ? 2f : 2f * bonus;
        Is(seb.ReceivedMultiplier == expected, $"gift multiplier taste {code} bonus {bonus}");
    }
}
mo.Makeup = true;
Give(seb, 6);
Is(seb.ReceivedMultiplier == 0.5f, "negative gift retains makeup reduction only");
Give(seb, 0);
Is(seb.ReceivedMultiplier == mo.GiftBonus * 0.5f, "positive gift keeps makeup and bonus");
mo.Makeup = false;
mo.GiftBonus = 1f;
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
var files = c.Helper.Data.Files;
mo.Shown.Clear();
Mo("PushDialogue", seb, "obsolete daily");
Mo("ShowSpouseSpeech", seb, "birthday", "love");
Mo("ShowNarration", "thanks");
events.End(); mo.AbsoluteDay++; events.Save();
Is(files.Count == 1 && !files.Keys.Single().Contains("Farm-A") && !files.Values.Single().Contains("obsolete daily"),
    "save only one-off text outside player save, no daily greetings");
events.Title(); Constants.SaveFolderName = "Farm-B"; events.Load(); events.Tick();
Is(mo.Shown.Count == 0, "no delayed message in another save");
events.Title(); Constants.SaveFolderName = "Farm-A"; mo.AbsoluteDay++; events.Load(); events.Tick();
Is(mo.Shown.Count == 0, "wrong date cache ignored");
events.Title(); mo.AbsoluteDay--; events.Load();
Game1.eventUp = true; events.Tick(); Game1.eventUp = false;
Is(mo.Shown.Count == 0, "restored birthday still yields to story");
Mo("ShowSpouseSpeech", seb, "unsaved", "love");
events.Tick();
Is(mo.Shown.SequenceEqual(new[]{"birthday"}) && !files.Values.Single().Contains("unsaved"),
    "restore only saved prefix and display once");
events.Title(); events.Load(); events.Tick(); events.Tick();
Is(mo.Shown.SequenceEqual(new[]{"birthday","thanks"}) && files.Count == 0,
    "restore remaining narration in order and delete consumed cache");
events.Title(); events.Load(); events.Tick();
Is(mo.Shown.Count == 2, "no replay on subsequent reload");
c.Helper.Data.ReadOnly = true;
Mo("ShowSpouseSpeech", seb, "fallback", "neutral"); events.End(); events.Save(); events.Tick();
Is(mo.Shown.Last() == "fallback", "unwritable cache keeps in-memory delivery");
c.Helper.Data.ReadOnly = false;
events.Title(); Context.IsMultiplayer = true;
Mo("ShowNarration", "multiplayer"); events.End(); events.Save();
Is(files.Count == 0, "no shared multiplayer cache");
events.Title(); Context.IsMultiplayer = false;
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
mo.GiftBonus = 1.5f; Give(mo.Spouse, 6);
Is(mo.Spouse.ReceivedMultiplier == 1.5f, "other spouse retains original MO bonus");
Is(mo.Divorces == 1 && Mo("GetSpouse") == mo.Spouse, "other spouse still governed by MO");
Is((string)Text(ext, "HoneymoonLine", Random.Shared)! == "original", "other spouse generic line unchanged");
Is((string)Text(content, "GetJealousy", "Abigail", Random.Shared)! == "original", "other spouse named line unchanged");
player.spouse = "Sebastian"; mo.Spouse = seb; seb.Temporary = true;
new Harmony(c.ModManifest.UniqueID).UnpatchAll(c.ModManifest.UniqueID);
prior = M.HarmonyPatches.TalkCalls;
Talk();
Is(M.HarmonyPatches.TalkCalls == prior + 1 && Harmony.GetPatchInfo(action).Owners.Contains(upstream.Id), "unpatch leaves upstream active");
Console.WriteLine($"{passed} passed");
