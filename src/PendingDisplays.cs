using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using StardewModdingAPI;

namespace VampireMarriageCompat;

public sealed partial class ModEntry
{
    // Only keep the display payload. Replaying the originating event would also
    // re-run its rewards, friendship changes and other game logic.
    private sealed record Line(string Text, string? Emotion);
    private sealed record Display(Line? Message, bool Daily = false, Action? Callback = null);
    private sealed record Snapshot(int Day, Line[] Lines);
    private static MethodInfo narration = null!;
    private static MemberInfo absoluteDay = null!;
    private readonly Queue<Display> displays = new();
    private bool replayingDisplay;
    private int savedLines;

    private static bool DeferSpeech(object __0, string __1, string __2)
    {
        if (self.replayingDisplay || !Target(__0)) return true;
        if (!string.IsNullOrWhiteSpace(__1))
            self.displays.Enqueue(new(new(__1, __2 ?? "neutral")));
        return false;
    }

    private static bool DeferNarration(string __0)
    {
        if (self.replayingDisplay || !TargetSpouse) return true;
        if (!string.IsNullOrWhiteSpace(__0)) self.displays.Enqueue(new(new(__0, null)));
        return false;
    }

    // An unrecognized closure can be delayed, but must never be serialized.
    private static bool DeferDisplay(Action __0)
    {
        if (self.replayingDisplay || !TargetSpouse) return true;
        self.displays.Enqueue(new(null, Daily: true, Callback: __0));
        return false;
    }

    private void ShowNext(object npc)
    {
        Display next = displays.Dequeue();
        replayingDisplay = true;
        try
        {
            if (next.Message is not Line line) next.Callback?.Invoke();
            else if (line.Emotion is null) narration.Invoke(Overhaul, new object[] { line.Text });
            else speech.Invoke(Overhaul, new object[] { npc, line.Text, line.Emotion });
        }
        finally { replayingDisplay = false; }
        if (savedLines > 0)
        {
            savedLines--;
            WriteSnapshot();
        }
    }

    private void EndDisplays()
    {
        childQuestion = null;
        for (int i = displays.Count; i > 0; i--)
        {
            var next = displays.Dequeue();
            if (!next.Daily) displays.Enqueue(next);
        }
    }

    // The file is local to this mod. The folder name is never used as a path.
    private static string? CachePath()
    {
        if (Context.IsMultiplayer || string.IsNullOrWhiteSpace(Constants.SaveFolderName)) return null;
        var key = SHA256.HashData(Encoding.UTF8.GetBytes(Constants.SaveFolderName));
        return $"data/deferred-{Convert.ToHexString(key)}.json";
    }

    private void RememberDisplays()
    {
        if (!installed || !TargetSpouse) return;
        // Saved occurs after DayEnding. Only this prefix of the queue belongs
        // to the completed save. New interactions must not survive an unsaved exit.
        savedLines = displays.TakeWhile(d => !d.Daily && d.Message != null).Count();
        if (savedLines > 0) WriteSnapshot();
    }

    private void WriteSnapshot()
    {
        try
        {
            if (CachePath() is not string path) return;
            var lines = displays.Take(savedLines).Select(d => d.Message!).ToArray();
            int day = (int)ReadMember(absoluteDay, Overhaul)!;
            Helper.Data.WriteJsonFile<Snapshot>(path, lines.Length == 0 ? null : new(day, lines));
        }
        catch { Monitor.Log("VSMC: could not update deferred text cache.", LogLevel.Warn); }
    }

    private void RestoreDisplays()
    {
        if (!installed || !TargetSpouse || displays.Count != 0) return;
        try
        {
            if (CachePath() is not string path) return;
            var snapshot = Helper.Data.ReadJsonFile<Snapshot>(path);
            if (snapshot?.Lines is null || !snapshot.Day.Equals(ReadMember(absoluteDay, Overhaul))) return;
            foreach (var line in snapshot.Lines)
                if (!string.IsNullOrWhiteSpace(line?.Text)) displays.Enqueue(new(line));
            savedLines = displays.Count;
        }
        catch { Monitor.Log("VSMC: skipped unreadable deferred text cache.", LogLevel.Warn); }
    }
}
