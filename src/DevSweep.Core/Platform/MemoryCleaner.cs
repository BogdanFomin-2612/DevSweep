using System.Diagnostics;
using System.Runtime.InteropServices;

namespace DevSweep.Core.Platform;

[Flags]
public enum MemoryCleanTargets
{
    None = 0,
    WorkingSets = 1,
    ModifiedList = 2,
    LowPriorityStandbyList = 4,
    StandbyList = 8,
    SystemFileCache = 16,
}

public sealed record MemoryStatus(long TotalBytes, long AvailableBytes)
{
    public double UsedPercent => TotalBytes <= 0 ? 0 : (1.0 - (double)AvailableBytes / TotalBytes) * 100.0;
}

public sealed class MemoryCleanResult
{
    public MemoryStatus? Before { get; init; }
    public MemoryStatus? After { get; set; }
    public List<string> Performed { get; } = new();
    public List<string> Errors { get; } = new();

    public long FreedBytes =>
        Before is null || After is null ? 0 : Math.Max(0, After.AvailableBytes - Before.AvailableBytes);
}

/// <summary>
/// Manual RAM cleanup like Mem Reduct: trims working sets and drops cached memory lists.
/// Needs administrator rights. Windows refills these caches on its own, so the effect is temporary.
/// </summary>
public static class MemoryCleaner
{
    public const MemoryCleanTargets DefaultTargets =
        MemoryCleanTargets.WorkingSets | MemoryCleanTargets.LowPriorityStandbyList | MemoryCleanTargets.SystemFileCache;

    private const int SystemMemoryListInformation = 80;
    private const int CommandEmptyWorkingSets = 2;
    private const int CommandFlushModifiedList = 3;
    private const int CommandPurgeStandbyList = 4;
    private const int CommandPurgeLowPriorityStandbyList = 5;

    private const uint TokenAdjustPrivileges = 0x20;
    private const uint TokenQuery = 0x8;
    private const int PrivilegeEnabled = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatusEx
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct TokenPrivileges
    {
        public int Count;
        public long Luid;
        public int Attributes;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);

    [DllImport("ntdll.dll")]
    private static extern int NtSetSystemInformation(int infoClass, ref int info, int length);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetSystemFileCacheSize(IntPtr minimum, IntPtr maximum, uint flags);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool LookupPrivilegeValue(string? systemName, string name, out long luid);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AdjustTokenPrivileges(
        IntPtr token, [MarshalAs(UnmanagedType.Bool)] bool disableAll, ref TokenPrivileges state, int bufferLength, IntPtr previous, IntPtr returnLength);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);

    public static MemoryStatus? GetStatus()
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        var status = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        return GlobalMemoryStatusEx(ref status)
            ? new MemoryStatus((long)status.TotalPhys, (long)status.AvailPhys)
            : null;
    }

    public static MemoryCleanResult Clean(MemoryCleanTargets targets)
    {
        var result = new MemoryCleanResult { Before = GetStatus() };

        if (!OperatingSystem.IsWindows())
        {
            result.Errors.Add("memory cleanup is only supported on Windows");
            return result;
        }

        if (!ElevationHelper.IsElevated())
        {
            result.Errors.Add("administrator rights are required");
            return result;
        }

        EnablePrivilege("SeProfileSingleProcessPrivilege", result);
        EnablePrivilege("SeIncreaseQuotaPrivilege", result);

        RunMemoryList(targets, MemoryCleanTargets.WorkingSets, CommandEmptyWorkingSets, "working sets", result);
        RunMemoryList(targets, MemoryCleanTargets.ModifiedList, CommandFlushModifiedList, "modified page list", result);
        RunMemoryList(targets, MemoryCleanTargets.LowPriorityStandbyList, CommandPurgeLowPriorityStandbyList, "low-priority standby list", result);
        RunMemoryList(targets, MemoryCleanTargets.StandbyList, CommandPurgeStandbyList, "standby list", result);

        if (targets.HasFlag(MemoryCleanTargets.SystemFileCache))
        {
            if (SetSystemFileCacheSize(new IntPtr(-1), new IntPtr(-1), 0))
            {
                result.Performed.Add("system file cache");
            }
            else
            {
                result.Errors.Add($"system file cache: error {Marshal.GetLastWin32Error()}");
            }
        }

        result.After = GetStatus();
        return result;
    }

    private static void RunMemoryList(
        MemoryCleanTargets selected, MemoryCleanTargets target, int command, string name, MemoryCleanResult result)
    {
        if (!selected.HasFlag(target))
        {
            return;
        }

        var value = command;
        var status = NtSetSystemInformation(SystemMemoryListInformation, ref value, sizeof(int));
        if (status == 0)
        {
            result.Performed.Add(name);
        }
        else
        {
            result.Errors.Add($"{name}: NTSTATUS 0x{status:X8}");
        }
    }

    private static void EnablePrivilege(string privilege, MemoryCleanResult result)
    {
        if (!OpenProcessToken(Process.GetCurrentProcess().Handle, TokenAdjustPrivileges | TokenQuery, out var token))
        {
            result.Errors.Add($"{privilege}: cannot open process token");
            return;
        }

        try
        {
            if (!LookupPrivilegeValue(null, privilege, out var luid))
            {
                result.Errors.Add($"{privilege}: unknown privilege");
                return;
            }

            var state = new TokenPrivileges { Count = 1, Luid = luid, Attributes = PrivilegeEnabled };
            AdjustTokenPrivileges(token, false, ref state, 0, IntPtr.Zero, IntPtr.Zero);
            if (Marshal.GetLastWin32Error() != 0)
            {
                result.Errors.Add($"{privilege}: could not be enabled");
            }
        }
        finally
        {
            CloseHandle(token);
        }
    }
}
