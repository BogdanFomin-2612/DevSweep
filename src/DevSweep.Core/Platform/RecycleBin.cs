using System.Runtime.InteropServices;

namespace DevSweep.Core.Platform;

public readonly record struct RecycleBinInfo(long Items, long Bytes);

public interface IRecycleBinService
{
    RecycleBinInfo Query();

    void Empty();
}

/// <summary>Recycle Bin of all drives of the current user, through the Windows shell API.</summary>
public sealed class WindowsRecycleBin : IRecycleBinService
{
    private const uint NoConfirmation = 0x1;
    private const uint NoProgressUi = 0x2;
    private const uint NoSound = 0x4;
    private const int EUnexpected = unchecked((int)0x8000FFFF); // returned for an already empty bin
    private const int EInvalidArg = unchecked((int)0x80070057);

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct ShQueryRbInfo
    {
        public uint CbSize;
        public long Size;
        public long NumItems;
    }

    // Same data with the default 8-byte alignment; used if the packed layout is rejected.
    [StructLayout(LayoutKind.Sequential)]
    private struct ShQueryRbInfoAligned
    {
        public uint CbSize;
        public long Size;
        public long NumItems;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHQueryRecycleBin(string? rootPath, ref ShQueryRbInfo info);

    [DllImport("shell32.dll", EntryPoint = "SHQueryRecycleBin", CharSet = CharSet.Unicode)]
    private static extern int SHQueryRecycleBinAligned(string? rootPath, ref ShQueryRbInfoAligned info);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHEmptyRecycleBin(IntPtr hwnd, string? rootPath, uint flags);

    public RecycleBinInfo Query()
    {
        EnsureWindows();
        var info = new ShQueryRbInfo { CbSize = (uint)Marshal.SizeOf<ShQueryRbInfo>() };
        var hr = SHQueryRecycleBin(null, ref info);
        if (hr >= 0)
        {
            return new RecycleBinInfo(info.NumItems, info.Size);
        }

        if (hr == EInvalidArg)
        {
            var aligned = new ShQueryRbInfoAligned { CbSize = (uint)Marshal.SizeOf<ShQueryRbInfoAligned>() };
            hr = SHQueryRecycleBinAligned(null, ref aligned);
            if (hr >= 0)
            {
                return new RecycleBinInfo(aligned.NumItems, aligned.Size);
            }
        }

        throw new InvalidOperationException($"SHQueryRecycleBin failed (HRESULT 0x{hr:X8})");
    }

    public void Empty()
    {
        EnsureWindows();
        var hr = SHEmptyRecycleBin(IntPtr.Zero, null, NoConfirmation | NoProgressUi | NoSound);
        if (hr < 0 && hr != EUnexpected)
        {
            throw new InvalidOperationException($"SHEmptyRecycleBin failed (HRESULT 0x{hr:X8})");
        }
    }

    private static void EnsureWindows()
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("The Recycle Bin is only available on Windows.");
        }
    }
}
