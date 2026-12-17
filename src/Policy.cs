namespace VampireMarriageCompat;

internal enum StoryStage { Unknown, BeforeMain, MainInProgress, AfterMain }
internal static class Policy
{
    internal const string Sebastian = "Sebastian";
    internal const string Start = "Juppa.VS_nightmare";
    internal const string Main = "Juppa.VS_fissure";
    internal const string Ending = "Juppa.VS_light";
    private static readonly HashSet<string> Topics = new(StringComparer.OrdinalIgnoreCase)
        { "nightmare", "fall", "finale", "bite", "sebastianFrog", "sebastianFrog2", "passOutHospital" };
    // Game-generated follow-ups use different keys from explicit event commands.
    internal static bool ReservedTopic(string s) => Topics.Contains(s)
        || s.StartsWith("eventSeen_Juppa.VS_", StringComparison.OrdinalIgnoreCase)
        || s.Equals("eventSeen_future", StringComparison.OrdinalIgnoreCase)
        || s.Equals("eventSeen_47", StringComparison.OrdinalIgnoreCase)
        || s.Equals("eventSeen_4081148", StringComparison.OrdinalIgnoreCase);
    internal static StoryStage Stage(IEnumerable<string>? seen)
    {
        if (seen is null) return StoryStage.Unknown;
        var ids = seen as ICollection<string> ?? seen.ToHashSet(StringComparer.Ordinal);
        if (ids.Contains(Main) && ids.Contains(Ending)) return StoryStage.AfterMain;
        if (ids.Contains(Start) || ids.Contains(Main) || ids.Contains(Ending)) return StoryStage.MainInProgress;
        return StoryStage.BeforeMain;
    }
    // Only cap losses introduced by MO. Conditions can apply after the main story too.
    internal static int LimitLoss(int points, int delta)
    {
        int floor = points >= 3500 ? 3500 : points >= 3000 ? 3000 : points >= 2750 ? 2750 : 0;
        return Math.Max(delta, floor - points);
    }
    internal static bool PreserveTaste(string? id, bool all) =>
        all || id is "64" or "879" or "248" or "(O)64" or "(O)879" or "(O)248";
}
