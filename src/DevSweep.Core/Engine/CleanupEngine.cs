using System.Diagnostics;
using System.IO.Enumeration;
using DevSweep.Core.Platform;
using DevSweep.Core.Rules;
using DevSweep.Core.Safety;

namespace DevSweep.Core.Engine;

/// <summary>Runs cleanup rules. Safe by default: dry-run, guarded paths, no symlink traversal.</summary>
public sealed class CleanupEngine
{
    private const int MaxErrorsPerRule = 20;

    private readonly PathGuard _guard;
    private readonly IRecycleBinService _recycleBin;
    private readonly Func<string, bool> _isProcessRunning;

    public CleanupEngine(
        PathGuard guard,
        IRecycleBinService? recycleBin = null,
        Func<string, bool>? isProcessRunning = null)
    {
        _guard = guard;
        _recycleBin = recycleBin ?? new WindowsRecycleBin();
        _isProcessRunning = isProcessRunning ?? IsProcessRunning;
    }

    public CleanupReport Run(
        IEnumerable<CleanupRule> rules,
        CleanupOptions options,
        IProgress<RuleResult>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var now = options.Now ?? DateTimeOffset.UtcNow;
        var report = new CleanupReport
        {
            DryRun = options.DryRun,
            IsElevated = options.IsElevated,
            StartedAt = now,
        };

        foreach (var rule in rules)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var result = new RuleResult { RuleId = rule.Id, RuleName = rule.Name, Group = rule.Group };
            try
            {
                var skipReason = GetSkipReason(rule, options);
                if (skipReason is not null)
                {
                    result.Status = RuleStatus.Skipped;
                    result.Message = skipReason;
                }
                else if (FindRunningBlockers(rule) is { Count: > 0 } running)
                {
                    // Cleaning the cache of a running browser leaves it with a broken cache index,
                    // so the rule waits until the program is closed.
                    result.Status = RuleStatus.Skipped;
                    result.BlockedBy.AddRange(running);
                    result.Message = $"close {string.Join(", ", running)} first";
                }
                else if (rule.Type == RuleType.Files)
                {
                    RunFilesRule(rule, options, now, result, cancellationToken);
                }
                else if (rule.Type == RuleType.RecycleBin)
                {
                    RunRecycleBinRule(options, result);
                }
                else if (options.DryRun)
                {
                    result.Status = RuleStatus.Skipped;
                    result.Message = $"dry-run: would run `{rule.Command}`";
                }
                else
                {
                    RunCommandRule(rule, result, cancellationToken);
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                result.Status = RuleStatus.Failed;
                result.Message = ex.Message;
            }

            report.Results.Add(result);
            progress?.Report(result);
        }

        report.FinishedAt = DateTimeOffset.UtcNow;
        return report;
    }

    private static string? GetSkipReason(CleanupRule rule, CleanupOptions options)
    {
        if (!rule.Enabled)
        {
            return "disabled";
        }

        // User rules never run in an elevated process: otherwise a user-editable file
        // would be a way to get things deleted with admin rights.
        if (rule.Source == RuleSource.User && options.IsElevated)
        {
            return "user-defined rules are not run with administrator rights";
        }

        // Least privilege. File rules walk folders that ordinary programs can change (for example %TEMP%).
        // If such a folder is swapped for a junction while we hold administrator rights, we could delete
        // system files. So elevated runs only do file work that really needs administrator rights.
        if (rule.Type == RuleType.Files && !rule.Admin && options.IsElevated)
        {
            return "file rules that do not need administrator rights are not run in an elevated process";
        }

        if (rule.Admin && !options.IsElevated)
        {
            return "requires administrator rights";
        }

        if (rule.Risk == RiskLevel.High && !options.AllowHighRisk)
        {
            return "high-risk rule: needs explicit consent";
        }

        return null;
    }

    private List<string> FindRunningBlockers(CleanupRule rule) =>
        rule.BlockingProcesses.Where(_isProcessRunning).ToList();

    private static bool IsProcessRunning(string name)
    {
        var processes = Process.GetProcessesByName(name);
        try
        {
            return processes.Length > 0;
        }
        finally
        {
            foreach (var process in processes)
            {
                process.Dispose();
            }
        }
    }

    private void RunFilesRule(
        CleanupRule rule,
        CleanupOptions options,
        DateTimeOffset now,
        RuleResult result,
        CancellationToken ct)
    {
        DateTime? cutoff = rule.OlderThanDays is int days ? now.UtcDateTime.AddDays(-days) : null;

        var enumeration = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            ReturnSpecialDirectories = false,
            // Do not follow symlinks / junctions: they could lead outside the root.
            AttributesToSkip = FileAttributes.ReparsePoint,
        };

        foreach (var rawPath in rule.Paths)
        {
            ct.ThrowIfCancellationRequested();

            var expanded = Environment.ExpandEnvironmentVariables(rawPath);
            if (expanded.Contains('%'))
            {
                Reject(result, $"unresolved environment variable in '{rawPath}'");
                continue;
            }

            // A relative path would be resolved against the current directory: refuse it.
            if (!Path.IsPathFullyQualified(expanded))
            {
                Reject(result, $"path is not absolute: '{rawPath}'");
                continue;
            }

            foreach (var candidate in ExpandWildcards(expanded))
            {
                ct.ThrowIfCancellationRequested();
                CleanRoot(candidate, rule, options, cutoff, enumeration, result, ct);
            }
        }
    }

    private void CleanRoot(
        string candidate,
        CleanupRule rule,
        CleanupOptions options,
        DateTime? cutoff,
        EnumerationOptions enumeration,
        RuleResult result,
        CancellationToken ct)
    {
        var root = PathGuard.Normalize(candidate);
        if (_guard.IsForbidden(root, out var reason))
        {
            Reject(result, $"'{root}' is forbidden: {reason}");
            return;
        }

        if (!Directory.Exists(root))
        {
            return;
        }

        if (new DirectoryInfo(root).Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            Reject(result, $"'{root}' is a symlink or junction");
            return;
        }

        foreach (var file in new DirectoryInfo(root).EnumerateFiles("*", enumeration))
        {
            ct.ThrowIfCancellationRequested();

            if (!MatchesAny(file.Name, rule.Include))
            {
                continue;
            }

            if (cutoff is DateTime limit && file.LastWriteTimeUtc >= limit)
            {
                continue;
            }

            // Defence in depth: stay inside the root and out of protected areas.
            if (!PathGuard.IsInside(root, file.FullName) || _guard.IsForbidden(file.FullName, out _))
            {
                continue;
            }

            long length;
            try
            {
                length = file.Length;
            }
            catch (IOException)
            {
                continue;
            }

            result.FilesFound++;
            result.BytesFound += length;

            if (options.DryRun)
            {
                continue;
            }

            try
            {
                if (file.IsReadOnly)
                {
                    file.IsReadOnly = false;
                }

                file.Delete();
                result.FilesDeleted++;
                result.BytesFreed += length;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Usually the file is in use. Not an error for the whole rule.
                result.FilesSkipped++;
                AddError(result, $"{file.FullName}: {ex.Message}");
            }
        }
    }

    /// <summary>
    /// Expands '*' and '?' in folder names (e.g. every browser profile). Without wildcards
    /// the path is returned as is. Symlinked folders are not followed.
    /// </summary>
    private static IEnumerable<string> ExpandWildcards(string absolutePath)
    {
        var wildcards = new[] { '*', '?' };
        if (absolutePath.IndexOfAny(wildcards) < 0)
        {
            return new[] { absolutePath };
        }

        var pathRoot = Path.GetPathRoot(absolutePath) ?? "";
        if (pathRoot.IndexOfAny(wildcards) >= 0)
        {
            return Array.Empty<string>();
        }

        var segments = absolutePath[pathRoot.Length..]
            .Split(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar }, StringSplitOptions.RemoveEmptyEntries);

        var options = new EnumerationOptions
        {
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint,
        };

        var current = new List<string> { pathRoot };
        foreach (var segment in segments)
        {
            var next = new List<string>();
            foreach (var dir in current)
            {
                if (segment.IndexOfAny(wildcards) < 0)
                {
                    next.Add(Path.Combine(dir, segment));
                }
                else if (Directory.Exists(dir))
                {
                    next.AddRange(Directory.EnumerateDirectories(dir, segment, options));
                }
            }

            current = next;
        }

        return current;
    }

    private void RunRecycleBinRule(CleanupOptions options, RuleResult result)
    {
        var info = _recycleBin.Query();
        result.FilesFound = info.Items;
        result.BytesFound = info.Bytes;

        if (options.DryRun || info.Items == 0)
        {
            return;
        }

        _recycleBin.Empty();
        result.FilesDeleted = info.Items;
        result.BytesFreed = info.Bytes;
    }

    private static void RunCommandRule(CleanupRule rule, RuleResult result, CancellationToken ct)
    {
        if (!OperatingSystem.IsWindows())
        {
            result.Status = RuleStatus.Skipped;
            result.Message = "commands are only supported on Windows";
            return;
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = $"/d /s /c \"{rule.Command}\"",
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        using var process = Process.Start(startInfo)
                            ?? throw new InvalidOperationException("could not start cmd.exe");
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(rule.TimeoutSec));

        try
        {
            process.WaitForExitAsync(timeout.Token).GetAwaiter().GetResult();
        }
        catch (OperationCanceledException)
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (Exception)
            {
                // already finished
            }

            if (ct.IsCancellationRequested)
            {
                throw;
            }

            result.Status = RuleStatus.Failed;
            result.Message = $"timed out after {rule.TimeoutSec} s";
            return;
        }

        Task.WaitAll(new Task[] { stdout, stderr }, TimeSpan.FromSeconds(5));

        result.ExitCode = process.ExitCode;
        var output = (stdout.IsCompletedSuccessfully ? stdout.Result : "") +
                     (stderr.IsCompletedSuccessfully ? stderr.Result : "");
        output = output.Trim();
        result.Message = output.Length > 500 ? "..." + output[^500..] : output;

        if (process.ExitCode != 0)
        {
            result.Status = RuleStatus.Failed;
            AddError(result, $"exit code {process.ExitCode}");
        }
    }

    private static bool MatchesAny(string fileName, IReadOnlyList<string> patterns)
    {
        foreach (var pattern in patterns)
        {
            if (FileSystemName.MatchesSimpleExpression(pattern, fileName, ignoreCase: true))
            {
                return true;
            }
        }

        return false;
    }

    private static void Reject(RuleResult result, string message)
    {
        result.Status = RuleStatus.Failed;
        AddError(result, message);
    }

    private static void AddError(RuleResult result, string message)
    {
        if (result.Errors.Count < MaxErrorsPerRule)
        {
            result.Errors.Add(message);
        }
    }
}
