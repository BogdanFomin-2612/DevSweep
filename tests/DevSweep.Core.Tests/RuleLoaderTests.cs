using DevSweep.Core.Rules;
using DevSweep.Core.Safety;

namespace DevSweep.Core.Tests;

public class RuleLoaderTests
{
    private const string Valid = """
rules:
  - id: t.one
    name: One
    group: Test
    type: files
    risk: medium
    paths:
      - 'C:\x'
    include: ['*.tmp']
    older_than_days: 5
    profiles: [Quick]
""";

    [Fact]
    public void Parses_a_valid_rule()
    {
        var result = RuleLoader.LoadYaml(Valid, RuleSource.BuiltIn);

        Assert.Empty(result.Errors);
        var rule = Assert.Single(result.Rules);
        Assert.Equal("t.one", rule.Id);
        Assert.Equal(RuleType.Files, rule.Type);
        Assert.Equal(RiskLevel.Medium, rule.Risk);
        Assert.Equal(5, rule.OlderThanDays);
        Assert.Equal(new[] { "*.tmp" }, rule.Include);
        Assert.Equal(new[] { "quick" }, rule.Profiles);
        Assert.True(rule.Enabled);
        Assert.Equal(RuleSource.BuiltIn, rule.Source);
    }

    [Fact]
    public void Enabled_false_is_respected_and_excluded_from_profiles()
    {
        var yaml = Valid.Replace("type: files", "type: files\n    enabled: false");
        var result = RuleLoader.LoadYaml(yaml, RuleSource.BuiltIn);

        var rule = Assert.Single(result.Rules);
        Assert.False(rule.Enabled);
        Assert.Empty(RuleCatalog.ForProfile(result.Rules, "quick"));
    }

    [Fact]
    public void Reports_unknown_type_and_risk()
    {
        var yaml = Valid.Replace("type: files", "type: explode").Replace("risk: medium", "risk: scary");
        var result = RuleLoader.LoadYaml(yaml, RuleSource.BuiltIn);

        Assert.Empty(result.Rules);
        Assert.Contains(result.Errors, e => e.Contains("'type'"));
        Assert.Contains(result.Errors, e => e.Contains("'risk'"));
    }

    [Fact]
    public void Parses_a_recycle_bin_rule_without_paths()
    {
        var yaml = """
rules:
  - id: t.bin
    name: Bin
    type: recyclebin
""";
        var result = RuleLoader.LoadYaml(yaml, RuleSource.BuiltIn);

        Assert.Empty(result.Errors);
        Assert.Equal(RuleType.RecycleBin, Assert.Single(result.Rules).Type);
    }

    [Fact]
    public void Files_rule_needs_paths()
    {
        var yaml = """
rules:
  - id: t.nopaths
    name: No paths
    type: files
""";
        var result = RuleLoader.LoadYaml(yaml, RuleSource.BuiltIn);

        Assert.Empty(result.Rules);
        Assert.Contains(result.Errors, e => e.Contains("paths"));
    }

    [Fact]
    public void Command_rule_needs_command()
    {
        var yaml = """
rules:
  - id: t.nocmd
    name: No command
    type: command
""";
        var result = RuleLoader.LoadYaml(yaml, RuleSource.BuiltIn);

        Assert.Empty(result.Rules);
        Assert.Contains(result.Errors, e => e.Contains("command"));
    }

    [Fact]
    public void User_rules_cannot_require_admin()
    {
        var yaml = Valid.Replace("type: files", "type: files\n    admin: true");
        var result = RuleLoader.LoadYaml(yaml, RuleSource.User);

        Assert.Empty(result.Rules);
        Assert.Contains(result.Errors, e => e.Contains("administrator"));
    }

    [Fact]
    public void Duplicate_ids_are_rejected()
    {
        var yaml = """
rules:
  - id: t.same
    name: A
    type: files
    paths: ['C:\a']
  - id: t.same
    name: B
    type: files
    paths: ['C:\b']
""";
        var result = RuleLoader.LoadYaml(yaml, RuleSource.BuiltIn);

        Assert.Single(result.Rules);
        Assert.Contains(result.Errors, e => e.Contains("duplicate"));
    }

    [Fact]
    public void Invalid_yaml_is_reported_not_thrown()
    {
        var result = RuleLoader.LoadYaml("rules: [unclosed", RuleSource.BuiltIn, "broken.yaml");

        Assert.Empty(result.Rules);
        Assert.Contains(result.Errors, e => e.StartsWith("broken.yaml"));
    }

    [Fact]
    public void Id_must_be_lowercase_slug()
    {
        var result = RuleLoader.LoadYaml(Valid.Replace("t.one", "Bad Id!"), RuleSource.BuiltIn);

        Assert.Empty(result.Rules);
        Assert.Contains(result.Errors, e => e.Contains("'id'"));
    }

    [Fact]
    public void User_rule_cannot_replace_a_builtin_rule()
    {
        var builtIn = Directory.CreateTempSubdirectory("devsweep-b-");
        var user = Directory.CreateTempSubdirectory("devsweep-u-");
        try
        {
            File.WriteAllText(Path.Combine(builtIn.FullName, "a.yaml"), Valid);
            File.WriteAllText(Path.Combine(user.FullName, "a.yaml"), Valid.Replace("'C:\\x'", "'C:\\evil'"));

            var result = RuleCatalog.Load(builtIn.FullName, user.FullName);

            var rule = Assert.Single(result.Rules);
            Assert.Equal(RuleSource.BuiltIn, rule.Source);
            Assert.Contains(result.Errors, e => e.Contains("already used"));
        }
        finally
        {
            builtIn.Delete(true);
            user.Delete(true);
        }
    }

    [Fact]
    public void Blocking_processes_are_parsed_and_validated()
    {
        var ok = RuleLoader.LoadYaml(
            Valid.Replace("type: files", "type: files\n    blocking_processes: [Chrome, msedge]"), RuleSource.BuiltIn);
        Assert.Empty(ok.Errors);
        Assert.Equal(new[] { "Chrome", "msedge" }, Assert.Single(ok.Rules).BlockingProcesses);

        var bad = RuleLoader.LoadYaml(
            Valid.Replace("type: files", "type: files\n    blocking_processes: ['..\\evil']"), RuleSource.BuiltIn);
        Assert.Empty(bad.Rules);
        Assert.Contains(bad.Errors, e => e.Contains("blocking_processes"));
    }

    [Fact]
    public void Browser_cache_rules_wait_for_the_browser_to_close()
    {
        var rules = RuleCatalog.LoadDefault(null).Rules.Where(r => r.Group == "Browsers").ToList();

        Assert.NotEmpty(rules);
        Assert.All(rules, r => Assert.NotEmpty(r.BlockingProcesses));
    }

    [Fact]
    public void Shipped_rules_load_without_errors()
    {
        var result = RuleCatalog.LoadDefault(null);

        Assert.Empty(result.Errors);
        Assert.NotEmpty(result.Rules);
        Assert.All(result.Rules, r => Assert.Equal(RuleSource.BuiltIn, r.Source));
    }

    /// <summary>
    /// Safety lock: this stage ships only %TEMP% and browser caches. Enabling anything else
    /// must be a deliberate change that updates this list.
    /// </summary>
    [Fact]
    public void Only_temp_and_browser_cache_rules_are_enabled()
    {
        var result = RuleCatalog.LoadDefault(null);

        var enabled = result.Rules.Where(r => r.Enabled).Select(r => r.Id).OrderBy(x => x).ToArray();

        Assert.Equal(
            new[] { "browser.brave-cache", "browser.chrome-cache", "browser.edge-cache", "browser.firefox-cache", "win.recycle-bin", "win.user-temp" },
            enabled);
        Assert.All(result.Rules.Where(r => r.Enabled), r =>
        {
            Assert.Contains(r.Type, new[] { RuleType.Files, RuleType.RecycleBin });
            Assert.False(r.Admin);
            Assert.Equal(r.Id == "win.recycle-bin" ? RiskLevel.Medium : RiskLevel.Low, r.Risk);
        });
    }

    [Fact]
    public void Enabled_shipped_rules_never_point_into_protected_places()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var guard = PathGuard.CreateDefault();
        var rules = RuleCatalog.LoadDefault(null).Rules.Where(r => r.Enabled);

        foreach (var rule in rules)
        {
            foreach (var path in rule.Paths)
            {
                var expanded = Environment.ExpandEnvironmentVariables(path);
                Assert.DoesNotContain('%', expanded);
                // Check the fixed part in front of the first wildcard.
                var cut = expanded.IndexOfAny(new[] { '*', '?' });
                var fixedPart = cut < 0 ? expanded : expanded[..cut].TrimEnd('\\', '/');
                Assert.False(guard.IsForbidden(fixedPart, out var reason), $"{rule.Id}: {path} -> {reason}");
            }
        }
    }
}
