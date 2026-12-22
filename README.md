# DevSweep

A safe Windows cleaner for developers. Early stage.

**Current scope (intentionally small):** the user `%TEMP%` folder, browser caches
(Chrome, Edge, Firefox, Brave) and the Recycle Bin. Every other rule in `rules/builtin` is switched
off with `enabled: false`. Cookies, history, passwords and sessions of browsers are never touched.
Emptying the Recycle Bin cannot be undone.

A separate manual command, `devsweep memory`, trims RAM caches (needs administrator rights).

## Layout

```
src/DevSweep.Core   rule model, YAML loader, PathGuard, cleanup engine
src/DevSweep.Cli    `devsweep` command line tool (dry-run by default)
src/DevSweep.App    WPF window (dark theme): scan, clean, memory
tests/              xUnit tests (temp folders only, nothing outside them is touched)
rules/builtin       built-in rules in YAML
```

## Requirements

.NET 10 SDK.

## Build, test, run

```
dotnet build
dotnet test
dotnet run --project src/DevSweep.Cli -- list
dotnet run --project src/DevSweep.Cli -- run            # dry-run: only shows what would be cleaned
dotnet run --project src/DevSweep.Cli -- run --apply    # really deletes
dotnet run --project src/DevSweep.Cli -- memory         # memory status; add --apply as administrator to clean
dotnet run --project src/DevSweep.App                   # the window
```

## Safety rules

- Dry-run is the default; deleting needs `--apply`.
- `PathGuard` refuses protected places (Windows, System32, WinSxS, Program Files, user documents, drive roots, ...).
- Symlinks and junctions are never followed; relative paths and unresolved `%VARS%` are refused.
- Files in use are skipped, not forced.
- Disabled, admin-only and high-risk rules do not run (tests lock the list of enabled rules).
