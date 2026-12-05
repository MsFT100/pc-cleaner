using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PcCleaner.App;

public class CleanTarget
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    public string Path { get; set; } = "";
    public bool IsEnabled { get; set; }
    public bool IsCustom { get; set; }
    public string Group { get; set; } = "Custom";
    public string? Note { get; set; }

    [JsonIgnore]
    public string Display => string.IsNullOrWhiteSpace(Note) ? Name : $"{Name} ({Note})";
}

public class AppSettings
{
    public bool RunOnStartup { get; set; } = true;
    public bool StartMinimized { get; set; } = false; // normal open by default
    public bool ScheduleEnabled { get; set; } = false;
    public int ScheduleHour { get; set; } = 12;
    public int ScheduleMinute { get; set; } = 0;
    public string ScheduleMode { get; set; } = "Daily"; // Daily, Interval
    public int IntervalValue { get; set; } = 24;
    public string IntervalUnit { get; set; } = "Hours"; // Minutes, Hours, Days
    public string Theme { get; set; } = "Light"; // Light or Dark

    public DateTime? LastRunAt { get; set; }
    public string LastResultSummary { get; set; } = "No runs yet.";

    public List<CleanTarget> Targets { get; set; } = new();

    public static AppSettings Load(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                var json = File.ReadAllText(path);
                var s = JsonSerializer.Deserialize<AppSettings>(json);
                if (s != null)
                {
                    s.EnsureDefaults();
                    return s;
                }
            }
        }
        catch { }
        var fresh = new AppSettings();
        fresh.EnsureDefaults();
        return fresh;
    }

    public void Save(string path)
    {
        var json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(path, json);
    }

    public void EnsureDefaults()
    {
        // Migrate/ensure known targets exist; keep user custom targets and enabled states.
        var defaults = DefaultTargets();
        var byId = Targets.Where(t => !string.IsNullOrWhiteSpace(t.Id)).ToDictionary(t => t.Id, StringComparer.OrdinalIgnoreCase);
        // Add missing defaults
        foreach (var d in defaults)
        {
            if (!byId.ContainsKey(d.Id))
            {
                // also avoid duplicate by path+name
                if (!Targets.Any(t => !t.IsCustom && string.Equals(t.Path, d.Path, StringComparison.OrdinalIgnoreCase) && string.Equals(t.Name, d.Name, StringComparison.OrdinalIgnoreCase)))
                    Targets.Add(d);
            }
        }
        // Ensure custom targets have ids
        foreach (var t in Targets) if (string.IsNullOrWhiteSpace(t.Id)) t.Id = Guid.NewGuid().ToString("N");
    }

    public static List<CleanTarget> DefaultTargets()
    {
        string user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        string temp = Path.GetTempPath();

        List<CleanTarget> list = new()
        {
            T("temp-user", "User Temp", temp, "System", true, "safe"),
            T("temp-user-local", "Local Temp", Path.Combine(local, "Temp"), "System", true, "safe"),
            T("temp-windows", "Windows Temp", Path.Combine(win, "Temp"), "System", false, "may require admin"),
            T("prefetch", "Windows Prefetch", Path.Combine(win, "Prefetch"), "System", false, "may require admin"),
            T("recycle-bin", "Recycle Bin", "shell:RecycleBinFolder", "System", false, "empties Recycle Bin"),

            T("cache-edge", "Microsoft Edge Cache", Path.Combine(local, @"Microsoft\Edge\User Data\Default\Cache"), "Browsers", false),
            T("cache-chrome", "Google Chrome Cache", Path.Combine(local, @"Google\Chrome\User Data\Default\Cache"), "Browsers", false),
            T("cache-brave", "Brave Cache", Path.Combine(local, @"BraveSoftware\Brave-Browser\User Data\Default\Cache"), "Browsers", false),
            T("cache-firefox", "Firefox Profiles Cache", Path.Combine(local, @"Mozilla\Firefox\Profiles"), "Browsers", false, "cleans cache folders inside profiles"),
            T("cache-d3d", "DirectX Shader Cache (D3DSCache)", Path.Combine(local, "D3DSCache"), "System", false),
            T("cache-dxcompiler", "DirectX Compiler Shader Cache", Path.Combine(local, "DxcCache"), "System", false),
            T("cache-nvidia-dx", "NVIDIA DX Shader Cache", Path.Combine(local, @"NVIDIA\DXCache"), "System", false),
            T("cache-nvidia-gl", "NVIDIA GL Shader Cache", Path.Combine(local, @"NVIDIA\GLCache"), "System", false),
            T("cache-amd-dx", "AMD DX Shader Cache", Path.Combine(local, @"AMD\DxCache"), "System", false),
            T("cache-amd-dxc", "AMD DXC Shader Cache", Path.Combine(local, @"AMD\DxcCache"), "System", false),
            T("cache-intel-shader", "Intel Shader Cache", Path.Combine(local, @"Intel\ShaderCache"), "System", false),
            T("cache-thumbnails", "Explorer Thumbnail Cache", Path.Combine(local, @"Microsoft\Windows\Explorer"), "System", false, "thumbcache files; Explorer rebuilds"),
            T("cache-inet", "Windows INetCache", Path.Combine(local, @"Microsoft\Windows\INetCache"), "System", false),
            T("cache-webcache", "Windows WebCache (IE/legacy)", Path.Combine(local, @"Microsoft\Windows\WebCache"), "System", false, "may be in use"),
            T("cache-temp-low", "Low Integrity Temp (sandboxed apps)", Path.Combine(local, @"Temp\Low"), "System", false),
            T("cache-wer-user", "Windows Error Reports (User)", Path.Combine(local, @"Microsoft\Windows\WER\ReportArchive"), "System", false),
            T("cache-wer-system", "Windows Error Reports (System/ProgramData)", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Microsoft\Windows\WER"), "System", false, "may require admin"),
            T("cache-crashdumps", "User Crash Dumps", Path.Combine(local, "CrashDumps"), "System", false),
            T("cache-minidumps", "Windows Minidumps", Path.Combine(win, "Minidump"), "System", false, "may require admin"),
            T("cache-livekernel", "Live Kernel Reports", Path.Combine(win, "LiveKernelReports"), "System", false, "may require admin"),
            T("cache-delivery-opt", "Delivery Optimization Cache", Path.Combine(win, @"SoftwareDistribution\DeliveryOptimization"), "System", false, "may require admin"),
            T("cache-package-cache", "ProgramData Package Cache (installers)", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Package Cache"), "System", false, "can break uninstall/repair for some apps"),

            T("dev-npm", "npm Cache", Path.Combine(roaming, "npm-cache"), "Dev Caches", false),
            T("dev-pip", "pip Cache", Path.Combine(local, @"pip\Cache"), "Dev Caches", false),
            T("dev-nuget", "NuGet v3 Cache", Path.Combine(local, @"NuGet\v3-cache"), "Dev Caches", false),
            T("dev-gradle-caches", "Gradle Caches", Path.Combine(user, @".gradle\caches"), "Dev Caches", false, "large, re-downloads"),
            T("dev-gradle-tmp", "Gradle Temp", Path.Combine(user, @".gradle\.tmp"), "Dev Caches", false),
            T("dev-vscode-cache", "VS Code Cache", Path.Combine(roaming, @"Code\Cache"), "Dev Caches", false),
            T("dev-vscode-cacheddata", "VS Code CachedData", Path.Combine(roaming, @"Code\CachedData"), "Dev Caches", false),

            T("android-cache", "Android .android Cache", Path.Combine(user, @".android\cache"), "Android", false),
            T("android-avd-tmp", "Android AVD Temp", Path.Combine(user, @".android\avd\*.tmp"), "Android", false, "pattern"),
            T("android-sdk-temp", "Android SDK Temp", Path.Combine(local, @"Android\Sdk\.temp"), "Android", false),
            T("android-sdk-cache", "Android SDK Cache", Path.Combine(local, @"Android\Sdk\.cache"), "Android", false),

            T("agent-opencode-cache", "OpenCode Cache", Path.Combine(user, @".cache\opencode"), "Agent Caches", false),
            T("agent-opencode-logs", "OpenCode Logs", Path.Combine(user, @".local\share\opencode\log"), "Agent Caches", false),
            T("agent-opencode-tooloutput", "OpenCode Tool Output", Path.Combine(user, @".local\share\opencode\tool-output"), "Agent Caches", false),
            T("agent-opencode-shell", "OpenCode Shell Temp", Path.Combine(user, @".local\share\opencode\shell"), "Agent Caches", false),

            T("agent-claude-cache", "Claude Cache", Path.Combine(user, @".claude\cache"), "Agent Caches", false),
            T("agent-claude-downloads", "Claude Downloads", Path.Combine(user, @".claude\downloads"), "Agent Caches", false),
            T("agent-claude-paste", "Claude Paste Cache", Path.Combine(user, @".claude\paste-cache"), "Agent Caches", false),
            T("agent-claude-filehistory", "Claude File History", Path.Combine(user, @".claude\file-history"), "Agent Caches", false),
            T("agent-claude-shellsnap", "Claude Shell Snapshots", Path.Combine(user, @".claude\shell-snapshots"), "Agent Caches", false),
            T("agent-claude-oldlogs", "Claude Local Logs", Path.Combine(local, @"Claude\logs"), "Agent Caches", false),

            T("agent-codex-cache", "Codex Cache", Path.Combine(user, @".codex\cache"), "Agent Caches", false),
            T("agent-codex-tmp", "Codex Temp", Path.Combine(user, @".codex\.tmp"), "Agent Caches", false),
            T("agent-codex-shellsnap", "Codex Shell Snapshots", Path.Combine(user, @".codex\shell_snapshots"), "Agent Caches", false),
        };
        return list;
    }

    private static CleanTarget T(string id, string name, string path, string group, bool enabled, string? note = null)
        => new() { Id = id, Name = name, Path = path, Group = group, IsEnabled = enabled, IsCustom = false, Note = note };
}
