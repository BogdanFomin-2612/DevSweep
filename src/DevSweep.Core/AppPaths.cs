namespace DevSweep.Core;

public static class AppPaths
{
    /// <summary>Rules shipped with the app (read-only, next to the executable).</summary>
    public static string BuiltInRulesDir => Path.Combine(AppContext.BaseDirectory, "rules", "builtin");

    /// <summary>Per-user data: config, user rules, reports of non-elevated runs.</summary>
    public static string UserDataDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DevSweep");

    public static string UserRulesDir => Path.Combine(UserDataDir, "rules");

    public static string UserReportsDir => Path.Combine(UserDataDir, "reports");

    /// <summary>Machine-wide data: reports of elevated runs.</summary>
    public static string MachineDataDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "DevSweep");

    public static string MachineReportsDir => Path.Combine(MachineDataDir, "reports");
}
