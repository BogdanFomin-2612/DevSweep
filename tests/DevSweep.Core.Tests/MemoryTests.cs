using DevSweep.Core.Platform;

namespace DevSweep.Core.Tests;

public class MemoryTests
{
    [Fact]
    public void UsedPercent_is_calculated_from_total_and_available()
    {
        var status = new MemoryStatus(1000, 250);

        Assert.Equal(75, status.UsedPercent, 1);
    }

    [Fact]
    public void UsedPercent_is_zero_when_total_is_unknown()
    {
        Assert.Equal(0, new MemoryStatus(0, 0).UsedPercent);
    }

    [Fact]
    public void GetStatus_reports_physical_memory_on_windows()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var status = MemoryCleaner.GetStatus();

        Assert.NotNull(status);
        Assert.True(status!.TotalBytes > 0);
    }

    [Fact]
    public void Clean_without_administrator_rights_does_nothing()
    {
        // Never touches real memory: skipped when the tests run elevated.
        if (!OperatingSystem.IsWindows() || ElevationHelper.IsElevated())
        {
            return;
        }

        var result = MemoryCleaner.Clean(MemoryCleaner.DefaultTargets);

        Assert.Empty(result.Performed);
        Assert.NotEmpty(result.Errors);
    }
}
