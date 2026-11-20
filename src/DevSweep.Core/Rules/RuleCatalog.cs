namespace DevSweep.Core.Rules;

public static class RuleCatalog
{
    /// <summary>
    /// Loads built-in rules and, optionally, user rules. A user rule can never replace
    /// a built-in rule with the same id.
    /// </summary>
    public static RuleLoadResult Load(string builtInDirectory, string? userDirectory)
    {
        var result = RuleLoader.LoadDirectory(builtInDirectory, RuleSource.BuiltIn);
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

    public static IReadOnlyList<CleanupRule> ForProfile(IEnumerable<CleanupRule> rules, string profile) =>
        rules.Where(r => r.Enabled && r.Profiles.Contains(profile, StringComparer.OrdinalIgnoreCase)).ToList();
}
