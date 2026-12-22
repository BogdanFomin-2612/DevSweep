# DevSweep

A simple and safe cleaner for Windows. It removes temporary files, browser caches and the Recycle Bin, and can trim memory caches on demand. Early version.

## Screenshots

![Home page: scan and clean](docs/screenshots/home.png)

![Memory page](docs/screenshots/memory.png)

## Download

1. Open the [latest release](https://github.com/BogdanFomin-2612/DevSweep/releases/latest).
2. Under **Assets**, download the `DevSweep-...-win-x64.zip` file (not "Source code").
3. Unzip it to any folder, for example `Documents\DevSweep`.
4. Run `DevSweep.exe`.

No installation and no extra software needed. Works on 64-bit Windows 10 and 11.

> **"Windows protected your PC"?** The app is not signed with a paid certificate yet, so Windows SmartScreen warns about unknown publishers. Click **More info → Run anyway**.

## What it does

- **Scan** shows how much space can be freed without deleting anything.
- **Clean** removes the selected categories:
  - temporary files (`%TEMP%`, files older than 3 days);
  - browser caches (Chrome, Edge, Firefox, Brave);
  - the Recycle Bin (emptied completely, this cannot be undone).
- **Clean memory** trims memory caches like Mem Reduct does. It needs administrator rights: right-click `DevSweep.exe` → **Run as administrator**. In administrator mode DevSweep does not delete files (this is safer), so run it normally to clean files.

Cookies, history, passwords and sessions of browsers are never touched. Files that are in use are skipped. A browser's cache is cleaned only while that browser is closed: DevSweep asks you to close it first.

## Safety

- Nothing is deleted until you press **Clean** and confirm.
- Protected places (Windows, Program Files, your documents, drive roots, ...) are never cleaned.
- Symlinks and junctions are not followed.
- Built-in cleanup rules are compiled into the app, so editing files on disk cannot change them.

## For developers

Requires the .NET 10 SDK.

```
src/DevSweep.Core   rules, YAML loader, PathGuard, cleanup engine
src/DevSweep.Cli    `devsweep` command line tool (dry-run by default)
src/DevSweep.App    WPF window
tests/              xUnit tests (temporary folders only)
rules/builtin       built-in cleanup rules (YAML, embedded into the app at build time)
```

```
dotnet build
dotnet test
dotnet run --project src/DevSweep.App                   # the window
dotnet run --project src/DevSweep.Cli -- run            # dry-run: shows what would be cleaned
dotnet run --project src/DevSweep.Cli -- run --apply    # really deletes
dotnet run --project src/DevSweep.Cli -- memory         # memory status; add --apply as administrator to clean
```

Build a release package:

```
dotnet publish src/DevSweep.App -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
```

Zip the `publish` folder. The cleanup rules are built into `DevSweep.exe`, so no other files are needed.
