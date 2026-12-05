using System.IO;
using System.Runtime.InteropServices;

namespace PcCleaner.App;

public class CleanResult
{
    public int FilesDeleted { get; set; }
    public int FoldersDeleted { get; set; }
    public long BytesFreed { get; set; }
    public int TargetsRun { get; set; }
    public List<string> Errors { get; } = new();

    public string Summary =>
        $"Cleaned {TargetsRun} target(s): deleted {FilesDeleted} files, {FoldersDeleted} folders, freed {FormatBytes(BytesFreed)}." +
        (Errors.Count > 0 ? $" Skipped {Errors.Count} item(s)." : "");

    public static string FormatBytes(long bytes)
    {
        string[] sizes = ["B", "KB", "MB", "GB", "TB"];
        double len = Math.Max(0, bytes);
        int order = 0;
        while (len >= 1024 && order < sizes.Length - 1) { order++; len /= 1024; }
        return $"{len:0.##} {sizes[order]}";
    }
}

public class CleanProgress
{
    public string CurrentTarget { get; init; } = "";
    public int TargetIndex { get; init; }
    public int TargetCount { get; init; }
    public int FilesDeleted { get; init; }
    public long BytesFreed { get; init; }
    public string Message { get; init; } = "";
}

public class CleanerService
{
    public CleanResult Clean(AppSettings settings, IProgress<CleanProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        var result = new CleanResult();
        var enabled = settings.Targets.Where(t => t.IsEnabled).ToList();
        int total = enabled.Count;

        for (int i = 0; i < enabled.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var target = enabled[i];
            progress?.Report(new CleanProgress
            {
                CurrentTarget = target.Name,
                TargetIndex = i + 1,
                TargetCount = total,
                FilesDeleted = result.FilesDeleted,
                BytesFreed = result.BytesFreed,
                Message = $"Cleaning {i + 1}/{total}: {target.Name}..."
            });

            try
            {
                CleanTarget(target, result, cancellationToken);
                result.TargetsRun++;
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                result.Errors.Add($"{target.Name}: {ex.Message}");
            }

            progress?.Report(new CleanProgress
            {
                CurrentTarget = target.Name,
                TargetIndex = i + 1,
                TargetCount = total,
                FilesDeleted = result.FilesDeleted,
                BytesFreed = result.BytesFreed,
                Message = $"Done {i + 1}/{total}: {target.Name} ({result.FilesDeleted} files, {CleanResult.FormatBytes(result.BytesFreed)})"
            });
        }

        if (total == 0)
        {
            progress?.Report(new CleanProgress { Message = "No targets selected." });
        }
        else
        {
            progress?.Report(new CleanProgress
            {
                CurrentTarget = "Done",
                TargetIndex = total,
                TargetCount = total,
                FilesDeleted = result.FilesDeleted,
                BytesFreed = result.BytesFreed,
                Message = result.Summary
            });
        }

        return result;
    }

    private static void CleanTarget(CleanTarget target, CleanResult result, CancellationToken ct)
    {
        if (string.Equals(target.Id, "recycle-bin", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(target.Path, "shell:RecycleBinFolder", StringComparison.OrdinalIgnoreCase))
        {
            TryEmptyRecycleBin(result);
            return;
        }

        var path = Environment.ExpandEnvironmentVariables(target.Path ?? "").Trim();
        if (string.IsNullOrWhiteSpace(path)) return;

        // Pattern support (e.g. *.tmp folder pattern in a path)
        if (path.Contains('*') || path.Contains('?'))
        {
            var parent = Path.GetDirectoryName(path);
            var pattern = Path.GetFileName(path);
            if (!string.IsNullOrWhiteSpace(parent) && Directory.Exists(parent))
            {
                foreach (var match in Directory.EnumerateDirectories(parent, pattern, SearchOption.TopDirectoryOnly))
                {
                    ct.ThrowIfCancellationRequested();
                    CleanDirectoryContents(match, result, ct, deleteRoot: true);
                }
            }
            return;
        }

        if (Directory.Exists(path))
        {
            CleanDirectoryContents(path, result, ct, deleteRoot: false);
        }
        else if (File.Exists(path))
        {
            TryDeleteFile(path, result);
        }
        // missing paths are silently ignored (common for caches that don't exist)
    }

    private static void CleanDirectoryContents(string path, CleanResult result, CancellationToken ct, bool deleteRoot)
    {
        IEnumerable<string> files = Array.Empty<string>();
        try { files = Directory.EnumerateFiles(path); }
        catch (Exception ex) { result.Errors.Add($"{path}: {ex.Message}"); }

        foreach (var file in files)
        {
            ct.ThrowIfCancellationRequested();
            TryDeleteFile(file, result);
        }

        IEnumerable<string> dirs = Array.Empty<string>();
        try { dirs = Directory.EnumerateDirectories(path); }
        catch (Exception ex) { result.Errors.Add($"{path}: {ex.Message}"); }

        foreach (var dir in dirs)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                long size = SafeGetDirectorySize(dir);
                Directory.Delete(dir, recursive: true);
                result.FoldersDeleted++;
                result.BytesFreed += size;
            }
            catch (Exception ex)
            {
                result.Errors.Add($"{dir}: {ex.Message}");
            }
        }

        if (deleteRoot)
        {
            try
            {
                if (Directory.Exists(path) && !Directory.EnumerateFileSystemEntries(path).Any())
                {
                    Directory.Delete(path, false);
                    result.FoldersDeleted++;
                }
            }
            catch { /* ignore */ }
        }
    }

    private static void TryDeleteFile(string file, CleanResult result)
    {
        try
        {
            var info = new FileInfo(file);
            long size = info.Exists ? info.Length : 0;
            try { if (info.IsReadOnly) info.IsReadOnly = false; } catch { }
            info.Delete();
            result.FilesDeleted++;
            result.BytesFreed += size;
        }
        catch (Exception ex)
        {
            result.Errors.Add($"{file}: {ex.Message}");
        }
    }

    private static long SafeGetDirectorySize(string path)
    {
        try
        {
            return Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories)
                .Sum(f => { try { return new FileInfo(f).Length; } catch { return 0L; } });
        }
        catch { return 0; }
    }

    private static void TryEmptyRecycleBin(CleanResult result)
    {
        try
        {
            uint flags = 0x00000001 /* SHERB_NOCONFIRMATION */ | 0x00000002 /* SHERB_NOPROGRESSUI */ | 0x00000004 /* SHERB_NOSOUND */;
            _ = SHEmptyRecycleBin(IntPtr.Zero, null, flags);
        }
        catch (Exception ex)
        {
            result.Errors.Add($"Recycle Bin: {ex.Message}");
        }
    }

    [DllImport("Shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHEmptyRecycleBin(IntPtr hwnd, string? pszRootPath, uint dwFlags);
}
