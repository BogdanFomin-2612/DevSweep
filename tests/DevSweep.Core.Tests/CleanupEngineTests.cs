using DevSweep.Core.Engine;
using DevSweep.Core.Platform;
using DevSweep.Core.Rules;
using DevSweep.Core.Safety;

namespace DevSweep.Core.Tests;

public class CleanupEngineTests : IDisposable
{
    private readonly DirectoryInfo _tmp = Directory.CreateTempSubdirectory("devsweep-engine-");

    public void Dispose()
    {
        try { _tmp.Delete(true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private string P(params string[] parts) => Path.Combine(new[] { _tmp.FullName }.Concat(parts).ToArray());

    private string Make(string relative, int size = 10, int ageDays = 0)
    {
        var path = Path.Combine(_tmp.FullName, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[size]);
        if (ageDays > 0)
        {
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-ageDays));
        }

        return path;
    }

    private static CleanupEngine NewEngine(params string[] forbiddenSubtrees) =>
        new(new PathGuard(forbiddenSubtrees, Array.Empty<string>()));

    private static CleanupRule FilesRule(
        string path,
        int? olderThanDays = null,
        string[]? include = null,
        RiskLevel risk = RiskLevel.Low,
        bool admin = false,
        bool enabled = true,
        RuleSource source = RuleSource.BuiltIn,
        string[]? blockingProcesses = null) => new()
    {
        Id = "t.rule",
        Name = "Test rule",
        Type = RuleType.Files,
        Paths = new[] { path },
        OlderThanDays = olderThanDays,
        Include = include ?? new[] { "*" },
        Risk = risk,
        Admin = admin,
        Enabled = enabled,
        Source = source,
        BlockingProcesses = blockingProcesses ?? Array.Empty<string>(),
    };

    private static RuleResult RunOne(CleanupEngine engine, CleanupRule rule, CleanupOptions options) =>
        Assert.Single(engine.Run(new[] { rule }, options).Results);

    [Fact]
    public void DryRun_counts_files_but_deletes_nothing()
    {
        var a = Make(@"cache\a.bin", 100);
        var b = Make(@"cache\sub\b.bin", 50);

        var result = RunOne(NewEngine(), FilesRule(P("cache")), new CleanupOptions());

        Assert.Equal(RuleStatus.Completed, result.Status);
        Assert.Equal(2, result.FilesFound);
        Assert.Equal(150, result.BytesFound);
        Assert.Equal(0, result.FilesDeleted);
        Assert.True(File.Exists(a));
        Assert.True(File.Exists(b));
    }

    [Fact]
    public void Apply_deletes_files_recursively_and_keeps_the_root_folder()
    {
        var a = Make(@"cache\a.bin", 100);
        var b = Make(@"cache\sub\b.bin", 50);

        var result = RunOne(NewEngine(), FilesRule(P("cache")), new CleanupOptions { DryRun = false });

        Assert.Equal(2, result.FilesDeleted);
        Assert.Equal(150, result.BytesFreed);
        Assert.False(File.Exists(a));
        Assert.False(File.Exists(b));
        Assert.True(Directory.Exists(P("cache")));
    }

    [Fact]
    public void OlderThanDays_keeps_recent_files()
    {
        var old = Make(@"t\old.tmp", ageDays: 10);
        var fresh = Make(@"t\fresh.tmp");

        RunOne(NewEngine(), FilesRule(P("t"), olderThanDays: 3), new CleanupOptions { DryRun = false });

        Assert.False(File.Exists(old));
        Assert.True(File.Exists(fresh));
    }

    [Fact]
    public void Include_patterns_limit_what_is_deleted()
    {
        var tmp = Make(@"t\a.tmp");
        var keep = Make(@"t\a.txt");

        RunOne(NewEngine(), FilesRule(P("t"), include: new[] { "*.tmp" }), new CleanupOptions { DryRun = false });

        Assert.False(File.Exists(tmp));
        Assert.True(File.Exists(keep));
    }

    [Fact]
    public void Wildcard_folders_are_expanded()
    {
        var a = Make(@"profiles\a\cache\x.bin");
        var b = Make(@"profiles\b\cache\y.bin");
        var keep = Make(@"profiles\b\keep\z.bin");

        var rule = FilesRule(Path.Combine(_tmp.FullName, "profiles", "*", "cache"));
        var result = RunOne(NewEngine(), rule, new CleanupOptions { DryRun = false });

        Assert.Equal(2, result.FilesDeleted);
        Assert.False(File.Exists(a));
        Assert.False(File.Exists(b));
        Assert.True(File.Exists(keep));
    }

    [Fact]
    public void Forbidden_root_is_rejected_and_nothing_is_deleted()
    {
        var file = Make(@"protected\important.txt");

        var result = RunOne(NewEngine(P("protected")), FilesRule(P("protected")), new CleanupOptions { DryRun = false });

        Assert.Equal(RuleStatus.Failed, result.Status);
        Assert.True(File.Exists(file));
    }

    [Fact]
    public void Forbidden_folder_inside_the_root_is_left_alone()
    {
        var protectedFile = Make(@"root\protected\keep.txt");
        var normalFile = Make(@"root\normal\drop.txt");

        RunOne(NewEngine(P("root", "protected")), FilesRule(P("root")), new CleanupOptions { DryRun = false });

        Assert.True(File.Exists(protectedFile));
        Assert.False(File.Exists(normalFile));
    }

    [Fact]
    public void Unresolved_environment_variable_is_rejected()
    {
        var result = RunOne(NewEngine(), FilesRule(@"%DEVSWEEP_NO_SUCH_VAR%\x"), new CleanupOptions { DryRun = false });

        Assert.Equal(RuleStatus.Failed, result.Status);
    }

    [Fact]
    public void Relative_path_is_rejected()
    {
        var result = RunOne(NewEngine(), FilesRule(Path.Combine("relative", "dir")), new CleanupOptions { DryRun = false });

        Assert.Equal(RuleStatus.Failed, result.Status);
    }

    [Fact]
    public void Missing_folder_is_not_an_error()
    {
        var result = RunOne(NewEngine(), FilesRule(P("does-not-exist")), new CleanupOptions { DryRun = false });

        Assert.Equal(RuleStatus.Completed, result.Status);
        Assert.Equal(0, result.FilesFound);
    }

    [Fact]
    public void Disabled_rule_is_skipped()
    {
        var file = Make(@"t\a.tmp");

        var result = RunOne(NewEngine(), FilesRule(P("t"), enabled: false), new CleanupOptions { DryRun = false });

        Assert.Equal(RuleStatus.Skipped, result.Status);
        Assert.True(File.Exists(file));
    }

    [Fact]
    public void High_risk_rule_needs_explicit_consent()
    {
        var file = Make(@"t\a.tmp");
        var rule = FilesRule(P("t"), risk: RiskLevel.High);

        var refused = RunOne(NewEngine(), rule, new CleanupOptions { DryRun = false });
        Assert.Equal(RuleStatus.Skipped, refused.Status);
        Assert.True(File.Exists(file));

        var allowed = RunOne(NewEngine(), rule, new CleanupOptions { DryRun = false, AllowHighRisk = true });
        Assert.Equal(RuleStatus.Completed, allowed.Status);
        Assert.False(File.Exists(file));
    }

    [Fact]
    public void Admin_rule_is_skipped_without_elevation()
    {
        var file = Make(@"t\a.tmp");

        var result = RunOne(NewEngine(), FilesRule(P("t"), admin: true), new CleanupOptions { DryRun = false });

        Assert.Equal(RuleStatus.Skipped, result.Status);
        Assert.True(File.Exists(file));
    }

    [Fact]
    public void User_rules_are_not_run_when_elevated()
    {
        var file = Make(@"t\a.tmp");

        var result = RunOne(
            NewEngine(),
            FilesRule(P("t"), source: RuleSource.User),
            new CleanupOptions { DryRun = false, IsElevated = true });

        Assert.Equal(RuleStatus.Skipped, result.Status);
        Assert.True(File.Exists(file));
    }

    [Fact]
    public void File_rules_that_do_not_need_admin_are_not_run_when_elevated()
    {
        var file = Make(@"t\a.tmp");

        var result = RunOne(
            NewEngine(),
            FilesRule(P("t")),
            new CleanupOptions { DryRun = false, IsElevated = true });

        Assert.Equal(RuleStatus.Skipped, result.Status);
        Assert.Contains("elevated", result.Message);
        Assert.True(File.Exists(file));
    }

    [Fact]
    public void Admin_file_rules_still_run_when_elevated()
    {
        var file = Make(@"t\a.tmp");

        var result = RunOne(
            NewEngine(),
            FilesRule(P("t"), admin: true),
            new CleanupOptions { DryRun = false, IsElevated = true });

        Assert.Equal(RuleStatus.Completed, result.Status);
        Assert.False(File.Exists(file));
    }

    private static CleanupEngine EngineWithRunning(params string[] running) =>
        new(new PathGuard(Array.Empty<string>(), Array.Empty<string>()), null,
            name => running.Contains(name, StringComparer.OrdinalIgnoreCase));

    [Fact]
    public void Rule_is_skipped_while_a_blocking_program_runs()
    {
        var file = Make(@"t\a.tmp");
        var rule = FilesRule(P("t"), blockingProcesses: new[] { "chrome" });

        var scan = RunOne(EngineWithRunning("chrome"), rule, new CleanupOptions());
        var clean = RunOne(EngineWithRunning("chrome"), rule, new CleanupOptions { DryRun = false });

        Assert.Equal(RuleStatus.Skipped, scan.Status);
        Assert.Equal(new[] { "chrome" }, scan.BlockedBy);
        Assert.Equal(0, scan.FilesFound);
        Assert.Equal(RuleStatus.Skipped, clean.Status);
        Assert.True(File.Exists(file));
    }

    [Fact]
    public void Rule_runs_when_the_blocking_program_is_closed()
    {
        var file = Make(@"t\a.tmp");
        var rule = FilesRule(P("t"), blockingProcesses: new[] { "chrome" });

        var result = RunOne(EngineWithRunning("firefox"), rule, new CleanupOptions { DryRun = false });

        Assert.Equal(RuleStatus.Completed, result.Status);
        Assert.Empty(result.BlockedBy);
        Assert.False(File.Exists(file));
    }

    [Fact]
    public void Command_rule_is_not_executed_in_dry_run()
    {
        var marker = P("marker.txt");
        var rule = new CleanupRule
        {
            Id = "t.cmd",
            Name = "Command",
            Type = RuleType.Command,
            Command = $"echo x > \"{marker}\"",
        };

        var result = RunOne(NewEngine(), rule, new CleanupOptions());

        Assert.Equal(RuleStatus.Skipped, result.Status);
        Assert.Contains("dry-run", result.Message);
        Assert.False(File.Exists(marker));
    }

    [Fact]
    public void Symlinked_folders_are_not_followed()
    {
        var outside = Make(@"outside\secret.txt");
        Directory.CreateDirectory(P("root"));
        Make(@"root\normal.txt");

        try
        {
            Directory.CreateSymbolicLink(P("root", "link"), P("outside"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            return; // creating symlinks needs developer mode or admin rights on Windows
        }

        RunOne(NewEngine(), FilesRule(P("root")), new CleanupOptions { DryRun = false });

        Assert.True(File.Exists(outside));
        Assert.False(File.Exists(P("root", "normal.txt")));
    }

    private sealed class FakeRecycleBin : IRecycleBinService
    {
        public long Items { get; set; } = 3;
        public long Bytes { get; set; } = 300;
        public int EmptyCalls { get; private set; }

        public RecycleBinInfo Query() => new(Items, Bytes);

        public void Empty()
        {
            EmptyCalls++;
            Items = 0;
            Bytes = 0;
        }
    }

    private static RuleResult RunBin(FakeRecycleBin bin, CleanupOptions options)
    {
        var engine = new CleanupEngine(new PathGuard(Array.Empty<string>(), Array.Empty<string>()), bin);
        var rule = new CleanupRule { Id = "t.bin", Name = "Recycle Bin", Type = RuleType.RecycleBin };
        return RunOne(engine, rule, options);
    }

    [Fact]
    public void RecycleBin_dry_run_reports_size_but_does_not_empty()
    {
        var bin = new FakeRecycleBin();

        var result = RunBin(bin, new CleanupOptions());

        Assert.Equal(3, result.FilesFound);
        Assert.Equal(300, result.BytesFound);
        Assert.Equal(0, result.FilesDeleted);
        Assert.Equal(0, bin.EmptyCalls);
    }

    [Fact]
    public void RecycleBin_apply_empties_it()
    {
        var bin = new FakeRecycleBin();

        var result = RunBin(bin, new CleanupOptions { DryRun = false });

        Assert.Equal(RuleStatus.Completed, result.Status);
        Assert.Equal(300, result.BytesFreed);
        Assert.Equal(1, bin.EmptyCalls);
    }

    [Fact]
    public void RecycleBin_apply_does_nothing_when_already_empty()
    {
        var bin = new FakeRecycleBin { Items = 0, Bytes = 0 };

        var result = RunBin(bin, new CleanupOptions { DryRun = false });

        Assert.Equal(RuleStatus.Completed, result.Status);
        Assert.Equal(0, bin.EmptyCalls);
    }
}
