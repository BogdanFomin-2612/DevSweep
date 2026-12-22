namespace DevSweep.Core.Rules;

public enum RuleType { Files, Command, RecycleBin }

public enum RiskLevel { Low, Medium, High }

/// <summary>Where a rule came from. Built-in rules live in the install folder, user rules in %APPDATA%.</summary>
public enum RuleSource { BuiltIn, User }

public sealed class CleanupRule
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public string Group { get; init; } = "Other";
    public string Description { get; init; } = "";

    /// <summary>Disabled rules are never executed.</summary>
    public bool Enabled { get; init; } = true;

    public RuleType Type { get; init; }
    public RiskLevel Risk { get; init; } = RiskLevel.Low;

    /// <summary>The rule needs administrator rights.</summary>
    public bool Admin { get; init; }

    /// <summary>Folders to clean (type = files). Environment variables are expanded.</summary>
    public IReadOnlyList<string> Paths { get; init; } = Array.Empty<string>();

    /// <summary>File name patterns (* and ?). Default: everything.</summary>
    public IReadOnlyList<string> Include { get; init; } = new[] { "*" };

    /// <summary>Only files not modified for this many days are removed.</summary>
    public int? OlderThanDays { get; init; }

    /// <summary>Command line (type = command), run through cmd.exe.</summary>
    public string? Command { get; init; }

    public int TimeoutSec { get; init; } = 60;

    /// <summary>
    /// Names of programs (without ".exe") that must be closed while the rule works, for example a browser
    /// whose cache is being cleaned. While one of them runs, the rule is skipped.
    /// </summary>
    public IReadOnlyList<string> BlockingProcesses { get; init; } = Array.Empty<string>();

    /// <summary>Profiles (quick / deep / dev) this rule belongs to.</summary>
    public IReadOnlyList<string> Profiles { get; init; } = Array.Empty<string>();

    public RuleSource Source { get; init; }
}
