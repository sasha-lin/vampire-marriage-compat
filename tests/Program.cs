using System.Reflection;
using HarmonyLib;
using StardewModdingAPI;
using StardewValley;
using VampireMarriageCompat;
using M = MarriageOverhaul;

int n = 0;
void Is(bool x, string label)
{
    if (!x) throw new Exception("FAIL: " + label);
    Console.WriteLine("PASS: " + label); n++;
}

// Install a fake MO prefix on the game fixture before the real compatibility code starts.
var upstream = new Harmony("Test.MarriageOverhaul");
upstream.Patch(AccessTools.Method(typeof(NPC), "checkAction"),
    prefix: new HarmonyMethod(AccessTools.Method(typeof(M.HarmonyPatches), "CheckAction_Prefix")));
upstream.Patch(AccessTools.Method(typeof(NPC), "receiveGift"),
    prefix: new HarmonyMethod(AccessTools.Method(typeof(M.HarmonyPatches), "ReceiveGift_Prefix")),
    postfix: new HarmonyMethod(AccessTools.Method(typeof(M.HarmonyPatches), "ReceiveGift_Postfix")));
upstream.Patch(AccessTools.Method(typeof(NPC), "getGiftTasteForThisItem"),
    postfix: new HarmonyMethod(AccessTools.Method(typeof(M.HarmonyPatches), "GiftTaste_Postfix")));
var wrong = new ModEntry();
wrong.Helper.ModRegistry.MoVersion = "1.7.5";
wrong.Entry(wrong.Helper); wrong.Helper.Events.Launch();
Is(((CaptureMonitor)wrong.Monitor).Errors.Count == 1, "unverified version refused");
var compat = new ModEntry();
compat.Entry(compat.Helper); compat.Helper.Events.Launch();
Is(((CaptureMonitor)compat.Monitor).Errors.Count == 0, "all production hooks install");
var mo = M.ModEntry.Instance;
var player = Game1.player;
var seb = mo.Spouse;
var other = new NPC { Name = "Abigail" };
object? Call(Type t, object? target, string name, params object?[] args) =>
    t.GetMethods(AccessTools.allDeclared).Single(m=>m.Name==name && m.GetParameters().Length==args.Length).Invoke(target,args);
object? Mo(string name, params object?[] args) => Call(typeof(M.ModEntry), mo, name, args);
void Gift(string name, params object?[] args) => Call(typeof(M.HarmonyPatches), null, name, args);
void Talk(NPC npc) => Call(typeof(NPC), npc, "checkAction", player);

Is(Policy.Stage(null) == StoryStage.Unknown, "unknown progression");
Is(Mo("GetSpouse") is null, "pre-story overhaul lifecycle paused");
Talk(seb);
Is(seb.VanillaCalls == 1 && M.HarmonyPatches.TalkCalls == 0, "already-registered MO prefix bypassed; vanilla interaction still runs");
Gift("ReceiveGift_Prefix", seb); Gift("ReceiveGift_Postfix", other);
Is(M.HarmonyPatches.GiftCalls == 0, "MO gift bonus and jealousy paused during protection");
Call(typeof(NPC), seb, "receiveGift");
Is(seb.VanillaGifts == 1 && M.HarmonyPatches.GiftCalls == 0, "rebuilt gift wrapper keeps vanilla gift and skips both MO hooks");
Mo("Feeding_OnDayEnding", seb);
Is(mo.Count == 0, "no overhaul feeding during protection");
player.eventsSeen!.Add(Policy.Start);
Is(Policy.Stage(player.eventsSeen) == StoryStage.MainInProgress, "14-heart entry detected");
player.eventsSeen.Add(Policy.Main);
Is(Mo("GetSpouse") is null, "first end flag alone is insufficient");
player.eventsSeen.Add(Policy.Ending);
Is(ReferenceEquals(Mo("GetSpouse"), seb), "post-main overhaul lifecycle resumes");
Talk(seb);
Is(M.HarmonyPatches.TalkCalls == 1, "quiet post-main interaction reaches MO");
seb.CurrentDialogue.Push("reserved"); Talk(seb); seb.CurrentDialogue.Clear();
Is(seb.VanillaCalls == 2 && M.HarmonyPatches.TalkCalls == 1, "queued dialogue precedes MO");
seb.currentMarriageDialogue.Add("reserved"); Talk(seb); seb.currentMarriageDialogue.Clear();
Is(seb.VanillaCalls == 3, "marriage dialogue queue precedes MO");
seb.Temporary = true; Talk(seb); seb.Temporary = false;
Is(seb.VanillaCalls == 4, "temporary dialogue precedes MO");
player.activeDialogueEvents!.Add("bite", 1);
Is(Mo("GetSpouse") is null, "follow-up topic reactivates protection");
player.activeDialogueEvents.Clear(); Game1.eventUp = true;
Is(Mo("GetSpouse") is null, "active event reactivates protection");
Game1.eventUp = false;
player.activeDialogueEvents = null;
Is(Mo("GetSpouse") is null, "unknown topic state fails protected");
player.activeDialogueEvents = new();
Gift("ReceiveGift_Postfix", seb);
Is(M.HarmonyPatches.GiftCalls == 1, "post-main normal gift reactions are available");
Call(typeof(NPC), seb, "getGiftTasteForThisItem", new Item());
Is(M.HarmonyPatches.TasteCalls == 0, "vampire taste wins");
Gift("GiftTaste_Postfix", other, new Item());
Is(M.HarmonyPatches.TasteCalls == 1, "other NPC gift taste untouched");
Is(Policy.PreserveTaste("(O)248", false) && !Policy.PreserveTaste("(O)1", false), "opt-in evolution still protects explicit vampire IDs");
Mo("Feeding_OnDayStarted", seb); Mo("Divorce_OnDayEnding", seb);
Is(mo.Count == 0, "post-main fridge and forced breakup remain disabled by default");
Is((string?)Call(typeof(M.SpouseContent), null, "GetJealousy", "Sebastian") == "line.GetJealousy", "adapted jealousy line");
var adapted = (M.SpouseContent.Makeup)Call(typeof(M.SpouseContent), null, "GetMakeup", "Sebastian")!;
Is(adapted.Category == "nature" && adapted.Reconcile == "line.GetMakeup.Reconcile", "adapted makeup preserves gift category");
var argsList = (List<M.SpouseContent.Scenario>)Call(typeof(M.SpouseContent), null, "GetArguments", "Sebastian")!;
Is(argsList.Count == 1 && argsList[0].Intro == "line.GetArguments.Intro", "adapted argument uses replacement instances");
player.spouse = "Abigail"; mo.Spouse = other;
Is(ReferenceEquals(Mo("GetSpouse"), other), "other spouse lifecycle untouched");
Mo("Feeding_OnDayEnding", other);
Is(mo.Count == 1, "other spouse feeding untouched");
Is((string?)Call(typeof(M.SpouseContent), null, "GetJealousy", "Abigail") == "MO", "other spouse lines untouched");
new Harmony("Evance.VampireMarriageCompat").UnpatchAll("Evance.VampireMarriageCompat");
Talk(seb);
Is(M.HarmonyPatches.TalkCalls == 2, "unpatch leaves upstream patch installed");
Console.WriteLine($"{n} passed; fixture game and MO, real SMAPI-bundled Harmony.");
