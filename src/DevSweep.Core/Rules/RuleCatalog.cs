namespace DevSweep.Core.Rules;

public static class RuleCatalog
{
    private const string EmbeddedPrefix = "DevSweep.Rules.";

    /// <summary>
    /// Loads the built-in rules, which are compiled into the application, and optionally
    /// the user's rules from a folder. A user rule can never replace a built-in rule with the same id.
    /// </summary>
    public static RuleLoadResult LoadDefault(string? userDirectory) =>
        AddUserRules(LoadEmbedded(), userDirectory);

    /// <summary>Test helper: treats a folder as the built-in rules. The application never calls this.</summary>
    internal static RuleLoadResult Load(string builtInDirectory, string? userDirectory) =>
        AddUserRules(RuleLoader.LoadDirectory(builtInDirectory, RuleSource.BuiltIn), userDirectory);

    public static IReadOnlyList<CleanupRule> ForProfile(IEnumerable<CleanupRule> rules, string profile) =>
        rules.Where(r => r.Enabled && r.Profiles.Contains(profile, StringComparer.OrdinalIgnoreCase)).ToList();

    private static RuleLoadResult LoadEmbedded()
    {
        var result = new RuleLoadResult();
        var assembly = typeof(RuleCatalog).Assembly;
        var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var names = assembly.GetManifestResourceNames()
            .Where(n => n.StartsWith(EmbeddedPrefix, StringComparison.Ordinal) &&
                        n.EndsWith(".yaml", StringComparison.OrdinalIgnoreCase))
            .OrderBy(n => n, StringComparer.OrdinalIgnoreCase);

        foreach (var name in names)
        {
            using var stream = assembly.GetManifestResourceStream(name)
                               ?? throw new InvalidOperationException($"missing resource {name}");
            using var reader = new StreamReader(stream);
            var part = RuleLoader.LoadYaml(reader.ReadToEnd(), RuleSource.BuiltIn, name[EmbeddedPrefix.Length..], seenIds);
            result.Rules.AddRange(part.Rules);
            result.Errors.AddRange(part.Errors);
        }

        if (result.Rules.Count == 0 && result.Errors.Count == 0)
        {
            result.Errors.Add("no built-in cleanup rules found in the application");
        }

        return result;
    }

    private static RuleLoadResult AddUserRules(RuleLoadResult result, string? userDirectory)
    {
        if (userDirectory is null)
        {
            return result;
        }

        var user = RuleLoader.LoadDirectory(userDirectory, RuleSource.User);
        var known = new HashSet<string>(result.Rules.Select(r => r.Id), StringComparer.OrdinalIgnoreCase);

        foreach (var rule in user.Rules)
        {
            if (known.Add(rule.Id))
            {
                result.Rules.Add(rule);
            }
            else
            {
                result.Errors.Add($"user rule {rule.Id}: id is already used by a built-in rule");
            }
        }

        result.Errors.AddRange(user.Errors);
        return result;
    }
}
