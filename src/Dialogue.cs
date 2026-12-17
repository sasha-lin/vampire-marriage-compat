using System.Collections;
using System.Reflection;

namespace VampireMarriageCompat;

public sealed partial class ModEntry
{
    private readonly Dictionary<string, int> lastLines = new();
    private string? Text(string key)
    {
        var line = Helper.Translation.Get(key);
        return line.HasValue() ? line.ToString() : null;
    }
    // Keep indices, not translated strings, so a language change takes effect immediately.
    private readonly Dictionary<string, List<int>> remainingLines = new();
    private string? Pick(string key, string? avoid = null)
    {
        if (!remainingLines.TryGetValue(key, out var pool))
            remainingLines[key] = pool = new();
        int last = lastLines.GetValueOrDefault(key, -1);
        // Retry once with a fresh pool if MO already showed the only remaining line.
        for (int attempt = 0; attempt < 2; attempt++)
        {
            if (pool.Count == 0)
            {
                for (int i = 0; !string.IsNullOrWhiteSpace(Text($"{key}.{i}")); i++)
                    pool.Add(i);
            }
            if (pool.Count == 0) return null;
            int start = Random.Shared.Next(pool.Count);
            for (int offset = 0; offset < pool.Count; offset++)
            {
                int slot = (start + offset) % pool.Count;
                int index = pool[slot];
                string? line = Text($"{key}.{index}");
                if (index == last || line == avoid) continue;
                pool.RemoveAt(slot);
                lastLines[key] = index;
                return line;
            }
            pool.Clear();
        }
        return null;
    }
    private static bool Adapt => TargetSpouse && self.config.UseAdaptedLines;
    private static void ReplaceLine(object[] __args, MethodBase __originalMethod, ref string __result)
    {
        if (!Adapt) return;
        string name = __originalMethod.Name;
        var a = __args;
        string key = "line." + name;
        // Generic MO lines have no NPC argument. Only adapt within this marriage.
        if ((name.StartsWith("Get", StringComparison.Ordinal) || name == "VisitorComment")
            && a[0] as string != Policy.Sebastian) return;
        try
        {
            string? line = name switch
            {
                "GetMorningLine" => self.Pick(key + "." + a[1], a[3] as string),
                "GetMilestone" => self.Text(key + "." + a[1]),
                "ChoreLine" => self.Text(key + "." + a[0] + ((bool)a[1] ? ".high" : ".normal")),
                "GetHelpfulBirthdayLine" or "VisitorComment" => self.Text(key)?.Replace("{value}", a[1]?.ToString()),
                "GetSkillMilestone" => self.Text(key)?.Replace("{value}", a[1]?.ToString()).Replace("{level}", a[2]?.ToString()),
                "ChildWarmLine" or "ChildConcernLine" or "ChildAskLine" => self.Text(key)?.Replace("{child}", a[0]?.ToString()),
                _ => self.Pick(key)
            };
            if (!string.IsNullOrWhiteSpace(line)) __result = line;
        }
        catch { self.Monitor.Log("VSMC: retained original MO text.", StardewModdingAPI.LogLevel.Trace); }
    }

    private static void ReplaceRecord<T>(string __0, MethodBase __originalMethod, ref T __result) where T : class
    {
        if (!Adapt || __0 != Policy.Sebastian || __result is null) return;
        try
        {
            string key = "line." + __originalMethod.Name;
            if (__result is IList list)
            {
                var output = (IList)Activator.CreateInstance(list.GetType())!;
                for (int i = 0; i < list.Count; ++i)
                {
                    object? item = list[i];
                    if (item is null) { output.Add(null); continue; }
                    string suffix = __originalMethod.Name == "GetRequests" ? Read(item, "Id") as string ?? "" : i.ToString();
                    string part = key + "." + suffix;
                    output.Add(item is string ? self.Text(part) ?? item : self.CopyRecord(item, part));
                }
                __result = (T)output;
            }
            else __result = (T)self.CopyRecord(__result, key);
        }
        catch { self.Monitor.Log("VSMC: retained original MO record.", StardewModdingAPI.LogLevel.Trace); }
    }

    private object CopyRecord(object item, string key)
    {
        var type = item.GetType();
        object copy = Activator.CreateInstance(type)!;
        foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public))
        {
            var value = field.GetValue(item);
            string path = key + "." + field.Name;
            if (value is List<string> lines && field.Name == "Openers")
            {
                var openers = lines.Select((line, i) => Text(path + "." + i) ?? line).ToList();
                while (Text(path + "." + openers.Count) is string extra && !string.IsNullOrWhiteSpace(extra))
                    openers.Add(extra);
                value = openers;
            }
            else if (value is string && field.Name is not ("Id" or "Category" or "GiftItem" or "RewardItem"))
            {
                if (field.Name != "Hint" || Read(item, "Category") as string == "nature")
                    value = Text(path) ?? value;
            }
            field.SetValue(copy, value);
        }
        return copy;
    }
}
