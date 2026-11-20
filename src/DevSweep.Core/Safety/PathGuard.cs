namespace DevSweep.Core.Safety;

/// <summary>
/// Last line of defence: decides which paths must never be touched, whatever a rule says.
/// </summary>
public sealed class PathGuard
{
    private static readonly StringComparison Comparison =
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    private readonly string[] _forbiddenSubtrees;
    private readonly string[] _forbiddenExact;

    /// <param name="forbiddenSubtrees">Folders that are forbidden together with everything inside.</param>
    /// <param name="forbiddenExact">Folders that cannot be cleaned as a whole (their subfolders may be).</param>
    public PathGuard(IEnumerable<string?> forbiddenSubtrees, IEnumerable<string?> forbiddenExact)
    {
        _forbiddenSubtrees = Prepare(forbiddenSubtrees);
        _forbiddenExact = Prepare(forbiddenExact);
    }

    public static PathGuard CreateDefault()
    {
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var systemDrive = string.IsNullOrEmpty(windows) ? null : Path.GetPathRoot(windows);
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        var subtrees = new List<string?>
        {
            Combine(windows, "System32"),
            Combine(windows, "SysWOW64"),
            Combine(windows, "WinSxS"),      // only through DISM, never by hand
            Combine(windows, "Installer"),
            Combine(systemDrive, "Recovery"),
            Combine(systemDrive, "System Volume Information"),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            // user content
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
            Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
            Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
            Environment.GetFolderPath(Environment.SpecialFolder.MyMusic),
            Combine(profile, "Downloads"),
        };

        var exact = new List<string?>
        {
            systemDrive,
            windows,
            profile,
            Combine(profile, "AppData"),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        };

        return new PathGuard(subtrees, exact);
    }

    public bool IsForbidden(string path, out string reason)
    {
        var full = Normalize(path);

        var root = Path.GetPathRoot(full);
        if (root is not null && string.Equals(full, root, Comparison))
        {
            reason = "drive root";
            return true;
        }

        foreach (var exact in _forbiddenExact)
        {
            if (string.Equals(full, exact, Comparison))
            {
                reason = $"protected folder '{exact}'";
                return true;
            }
        }

        foreach (var subtree in _forbiddenSubtrees)
        {
            if (IsInsideNormalized(subtree, full))
            {
                reason = $"inside protected area '{subtree}'";
                return true;
            }
        }

        reason = "";
        return false;
    }

    /// <summary>True when <paramref name="path"/> is <paramref name="root"/> itself or lies inside it.</summary>
    public static bool IsInside(string root, string path) =>
        IsInsideNormalized(Normalize(root), Normalize(path));

    public static string Normalize(string path) =>
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    private static bool IsInsideNormalized(string root, string path)
    {
        if (string.Equals(root, path, Comparison))
        {
            return true;
        }

        var prefix = root.EndsWith(Path.DirectorySeparatorChar) ? root : root + Path.DirectorySeparatorChar;
        return path.StartsWith(prefix, Comparison);
    }

    private static string[] Prepare(IEnumerable<string?> paths) =>
        paths.Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(p => Normalize(p!))
            .Distinct(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal)
            .ToArray();

    private static string? Combine(string? a, string b) =>
        string.IsNullOrWhiteSpace(a) ? null : Path.Combine(a, b);
}
