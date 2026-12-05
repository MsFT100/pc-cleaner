# pc-cleaner
A lightweight PC cleaner for Windows 11 (C# / WPF).

## Features
- Visual desktop app (WPF) with app/tray icon
- Opens normally; closing the window hides it to the system tray (keeps running in background)
- Run on Windows startup (optional, starts hidden with `--autostart`)
- Manual **Clean now** with interactive progress (current target, files freed, progress bar)
- Automatic cleaning schedule:
  - Daily at a specific time, or
  - Every N minutes/hours/days
- Light/Dark mode (saved in settings)
- Configurable cleanup targets (check/uncheck), including:
  - User/Windows temp, Recycle Bin (optional)
  - Browser caches (Chrome/Edge/Brave/Firefox profile caches, Service Worker/Code Cache)
  - Shader caches (DirectX/DXC/NVIDIA/AMD/Intel), thumbnail cache
  - Crash dumps / minidumps / Live Kernel Reports / Windows Error Reports
  - Delivery Optimization cache, low-integrity/sandboxed temp, INet/WebCache
  - Dev/build caches (npm, pip, NuGet, Gradle, VS Code cache)
  - Android caches (`.android`, SDK temp/cache)
  - Agent caches (OpenCode, Claude, Codex cache/temp/log folders)
  - ProgramData leftovers candidate (Package Cache, off by default)
- Add your own custom folder path (name + path) as a checkable target

## How it works
- Tray menu: **Open**, **Run clean now**, **Exit**.
- Settings are stored at `%APPDATA%\PcCleaner\settings.json`.
- Startup registration uses `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` (no admin required).
- Silent scheduled/startup runs show a tray notification.

## Build / run
Requires .NET SDK 10.0.404+ (Windows).

```powershell
dotnet build PcCleaner.sln -c Debug
dotnet run --project src/PcCleaner.App/PcCleaner.App.csproj -- --show
```

For dev auto-reload:
```powershell
dotnet watch --project src/PcCleaner.App/PcCleaner.App.csproj run -- --show
```

## Debug / change the UI
- `src/PcCleaner.App/MainWindow.xaml` – UI layout/styles
- `src/PcCleaner.App/MainWindow.xaml.cs` – UI behavior
- `src/PcCleaner.App/App.xaml.cs` – tray/startup/scheduling/app lifecycle
- `src/PcCleaner.App/CleanerService.cs` – cleanup logic
- `src/PcCleaner.App/AppSettings.cs` – settings + default targets
- `src/PcCleaner.App/Themes/*.xaml` – light/dark theme colors

In VS Code, run the .NET launch config for `src/PcCleaner.App/PcCleaner.App.csproj` (F5). Use `--show` when debugging. Closing the window hides to tray; use tray **Exit** or stop debugging to quit.

## Notes / safety
- The cleaner skips files/folders that are in use and reports skipped items.
- Some targets require Administrator (Windows Temp/Prefetch/minidumps/Delivery Optimization/ProgramData locations).
- Risky targets are off by default (Recycle Bin, ProgramData Package Cache, thumbnail/WebCache, etc.). Review targets before enabling.
- "Folders left behind by uninstalled apps" varies by app; use **Add custom path** for known leftover folders you want cleaned.
