using System.Text;
using System.Text.Json;
using System.IO.Compression;
using DeepDungeon.Fsd.Core;

namespace DeepDungeon.Fsd.Dalamud;

/// <summary>One local log per U session; not subject to upstream ten-run rotation.</summary>
internal static class EurekaDiagnostics
{
    private static string? path;
    private static long nextError;

    internal static bool OwnConfig(string config, string identity) =>
        identity is "NewFolder3" or "NewFolder3UBLM" &&
        string.Equals(Path.GetFileName(Path.TrimEndingDirectorySeparator(config)), identity, StringComparison.OrdinalIgnoreCase);

    internal static string ConfigDirectory()
    {
        var config = Service.PluginInterface.GetPluginConfigDirectory();
        if (!OwnConfig(config, Service.PluginInterface.InternalName))
            throw new InvalidOperationException("U宫配置目录与当前插件标识不匹配。");
        return config;
    }

    internal static void Begin(FarmingPlan plan)
    {
        End("new-session");
        try
        {
            string config = ConfigDirectory();
            string directory = Path.Combine(config, "EurekaRuns");
            Directory.CreateDirectory(directory);
            path = Path.Combine(directory, $"{DateTime.UtcNow:yyyyMMdd-HHmmssfff}-{Guid.NewGuid():N}.jsonl");
            Record("session-start", new { version = Service.PluginInterface.Manifest.AssemblyVersion.ToString(), identity = Service.PluginInterface.InternalName, plan });
        }
        catch (Exception error) { path = null; Warn(error); }
    }

    internal static void Record(string type, object? data)
    {
        if (path == null) return;
        try
        {
            string line = JsonSerializer.Serialize(new { timestampUtc = DateTime.UtcNow, type, data });
            File.AppendAllText(path, line + "\n", new UTF8Encoding(false));
        }
        catch (Exception error) { Warn(error); }
    }

    internal static void End(string reason)
    {
        Record("session-stop", new { reason });
        path = null;
    }

    internal static string ExportToDesktop()
    {
        string config = ConfigDirectory();
        string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        string archivePath = Path.Combine(desktop, $"{Service.PluginInterface.InternalName}-U宫运行日志-{DateTime.Now:yyyyMMdd-HHmmssfff}.zip");
        var files = new[] { "EurekaRuns", "DeepDungeonRuns" }.SelectMany(folder =>
            Directory.Exists(Path.Combine(config, folder))
                ? Directory.EnumerateFiles(Path.Combine(config, folder), "*.jsonl") : [])
            .Where(file => File.GetLastWriteTimeUtc(file) >= DateTime.UtcNow.AddDays(-3)).ToArray();
        if (files.Length == 0) throw new InvalidOperationException("还没有可导出的U宫运行日志。");
        using var archive = ZipFile.Open(archivePath, ZipArchiveMode.Create);
        foreach (string file in files)
        {
            using var input = File.Open(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var output = archive.CreateEntry(Path.GetRelativePath(config, file).Replace('\\', '/'), CompressionLevel.Optimal).Open();
            input.CopyTo(output);
        }
        return archivePath;
    }

    private static void Warn(Exception error)
    {
        if (Environment.TickCount64 < nextError) return;
        nextError = Environment.TickCount64 + 60000;
        Service.Log.Warning($"[EurekaLoop] 独立日志暂时无法写入：{error.Message}");
    }
}
