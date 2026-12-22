namespace DevSweep.Core.Engine;

public enum RuleStatus { Completed, Skipped, Failed }

public sealed class CleanupOptions
{
    /// <summary>Only count what would be removed. This is the default.</summary>
    public bool DryRun { get; init; } = true;

    /// <summary>The process runs with administrator rights.</summary>
    public bool IsElevated { get; init; }

    /// <summary>The user explicitly agreed to run high-risk rules.</summary>
    public bool AllowHighRisk { get; init; }

    public DateTimeOffset? Now { get; init; }
}

public sealed class RuleResult
{
    public required string RuleId { get; init; }
    public required string RuleName { get; init; }
    public required string Group { get; init; }
    public RuleStatus Status { get; set; } = RuleStatus.Completed;
    public string? Message { get; set; }
    public long FilesFound { get; set; }
    public long BytesFound { get; set; }
    public long FilesDeleted { get; set; }
    public long BytesFreed { get; set; }
    public long FilesSkipped { get; set; }
    public int? ExitCode { get; set; }
    public List<string> Errors { get; } = new();

    /// <summary>Programs that were running and made the rule wait (for example a browser).</summary>
    public List<string> BlockedBy { get; } = new();
}

public sealed class CleanupReport
{
    public bool DryRun { get; init; }
    public bool IsElevated { get; init; }
    public DateTimeOffset StartedAt { get; init; }
    public DateTimeOffset FinishedAt { get; set; }
    public List<RuleResult> Results { get; } = new();

    public long TotalBytesFound => Results.Sum(r => r.BytesFound);
    public long TotalBytesFreed => Results.Sum(r => r.BytesFreed);
    public bool HasFailures => Results.Any(r => r.Status == RuleStatus.Failed);
}
