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
    internal static bool ReservedTopic(string s) => Topics.Contains(s);
    internal static StoryStage Stage(IEnumerable<string>? seen)
    {
        if (seen is null) return StoryStage.Unknown;
        var ids = seen as ICollection<string> ?? seen.ToHashSet(StringComparer.Ordinal);
        if (ids.Contains(Main) && ids.Contains(Ending)) return StoryStage.AfterMain;
        if (ids.Contains(Start) || ids.Contains(Main) || ids.Contains(Ending)) return StoryStage.MainInProgress;
        return StoryStage.BeforeMain;
    }
    internal static bool Protect(StoryStage stage, bool busy, bool? reserved) =>
        stage != StoryStage.AfterMain || busy || reserved != false;
    internal static bool PreserveTaste(string? id, bool all) =>
        all || id is "64" or "879" or "248" or "(O)64" or "(O)879" or "(O)248";
}
