using DevSweep.Core.Safety;

namespace DevSweep.Core.Tests;

public class PathGuardTests : IDisposable
{
    private readonly DirectoryInfo _tmp = Directory.CreateTempSubdirectory("devsweep-guard-");

    public void Dispose()
    {
        try { _tmp.Delete(true); } catch (IOException) { }
    }

    private string P(params string[] parts) => Path.Combine(new[] { _tmp.FullName }.Concat(parts).ToArray());

    [Fact]
    public void IsInside_true_for_child_and_for_root_itself()
    {
        Assert.True(PathGuard.IsInside(P("a"), P("a", "b", "c.txt")));
        Assert.True(PathGuard.IsInside(P("a"), P("a")));
    }

    [Fact]
    public void IsInside_false_for_sibling_with_same_prefix()
    {
        Assert.False(PathGuard.IsInside(P("a"), P("a2", "x.txt")));
    }

    [Fact]
    public void IsInside_false_after_dotdot_escape()
    {
        Assert.False(PathGuard.IsInside(P("a"), Path.Combine(P("a"), "..", "x.txt")));
    }

    [Fact]
    public void Forbidden_subtree_covers_children()
    {
        var guard = new PathGuard(new[] { P("secret") }, Array.Empty<string>());

        Assert.True(guard.IsForbidden(P("secret"), out _));
        Assert.True(guard.IsForbidden(P("secret", "deep", "file.txt"), out _));
        Assert.False(guard.IsForbidden(P("public"), out _));
    }

    [Fact]
    public void Forbidden_exact_blocks_only_that_folder()
    {
        var guard = new PathGuard(Array.Empty<string>(), new[] { P("home") });

        Assert.True(guard.IsForbidden(P("home"), out _));
        Assert.False(guard.IsForbidden(P("home", "cache"), out _));
    }

    [Fact]
    public void Drive_root_is_always_forbidden()
    {
        var guard = new PathGuard(Array.Empty<string>(), Array.Empty<string>());
        Assert.True(guard.IsForbidden(Path.GetPathRoot(_tmp.FullName)!, out _));
    }

    [Fact]
    public void Default_guard_protects_windows_and_user_folders()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var guard = PathGuard.CreateDefault();
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);

        Assert.True(guard.IsForbidden(Path.Combine(windows, "System32", "drivers"), out _));
        Assert.True(guard.IsForbidden(Path.Combine(windows, "WinSxS"), out _));
        Assert.True(guard.IsForbidden(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), out _));
        Assert.True(guard.IsForbidden(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), out _));
        Assert.True(guard.IsForbidden(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), out _));
        Assert.False(guard.IsForbidden(Path.GetTempPath(), out _));
    }
}
