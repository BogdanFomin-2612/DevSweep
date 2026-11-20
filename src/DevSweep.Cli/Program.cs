using DevSweep.Core;
using DevSweep.Core.Engine;
using DevSweep.Core.Rules;
using DevSweep.Core.Safety;

if (args.Length == 0 || args[0] is "help" or "-h" or "--help")
{
    PrintHelp();
    return 0;
}

var command = args[0];
string? profile = null;
string? rulesDir = null;
var apply = false;

for (var i = 1; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--profile" when i + 1 < args.Length:
            profile = args[++i];
            break;
        case "--rules" when i + 1 < args.Length:
            rulesDir = args[++i];
            break;
        case "--apply":
            apply = true;
            break;
        default:
            Console.Error.WriteLine($"Unknown argument: {args[i]}");
            return 2;
    }
}

var elevated = ElevationHelper.IsElevated();
var catalog = RuleCatalog.Load(rulesDir ?? AppPaths.BuiltInRulesDir, elevated ? null : AppPaths.UserRulesDir);
foreach (var error in catalog.Errors)
{
    Console.Error.WriteLine($"rule error: {error}");
}

if (command == "list")
{
    foreach (var rule in catalog.Rules.OrderBy(r => r.Group).ThenBy(r => r.Id))
    {
        var state = rule.Enabled ? "on " : "off";
        Console.WriteLine($"[{state}] {rule.Id,-26} {rule.Risk.ToString().ToLowerInvariant(),-7} {rule.Name}");
    }

    return catalog.Errors.Count == 0 ? 0 : 3;
}

if (command == "run")
{
    var selected = RuleCatalog.ForProfile(catalog.Rules, profile ?? "quick");
    Console.WriteLine(apply
        ? "Mode: APPLY (files will be deleted)"
        : "Mode: DRY-RUN (nothing will be deleted; add --apply to clean)");

    var engine = new CleanupEngine(PathGuard.CreateDefault());
    var report = engine.Run(selected, new CleanupOptions { DryRun = !apply, IsElevated = elevated });

    foreach (var r in report.Results)
    {
        var amount = apply
            ? $"freed {ByteSize.Format(r.BytesFreed)} in {r.FilesDeleted} files"
            : $"would free {ByteSize.Format(r.BytesFound)} in {r.FilesFound} files";
        var note = r.Status == RuleStatus.Completed ? "" : $"  ({r.Message})";
        Console.WriteLine($"[{r.Status,-9}] {r.RuleId,-26} {amount}{note}");

        foreach (var err in r.Errors.Take(3))
        {
            Console.WriteLine($"             - {err}");
        }

        if (r.FilesSkipped > 0)
        {
            Console.WriteLine($"             - {r.FilesSkipped} files skipped (probably in use)");
        }
    }

    Console.WriteLine();
    Console.WriteLine(apply
        ? $"Total freed: {ByteSize.Format(report.TotalBytesFreed)}"
        : $"Total that can be freed: {ByteSize.Format(report.TotalBytesFound)}");

    return report.HasFailures ? 1 : 0;
}

Console.Error.WriteLine($"Unknown command: {command}");
PrintHelp();
return 2;

static void PrintHelp()
{
    Console.WriteLine("""
        DevSweep CLI

        Usage:
          devsweep list                       show all rules (on/off)
          devsweep run [--profile quick]      dry-run: show what would be cleaned
          devsweep run --apply                really delete the files

        Options:
          --profile <name>   quick (default)
          --rules <dir>      use rules from this folder instead of the built-in ones
          --apply            turn dry-run off
        """);
}
