using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

namespace BloodborneTrainer.Services;

public sealed record RuntimeEnvironmentInfo(
    string GameTitleId,
    string GameAppVersion,
    string GameDisplay,
    string LauncherDisplay);

public static class RuntimeEnvironmentDetector
{
    public static RuntimeEnvironmentInfo Detect(string? attachedProcessPath)
    {
        string? gameRoot = ResolveGameRoot(attachedProcessPath);
        string titleId = string.Empty;
        string appVer = string.Empty;

        if (!string.IsNullOrEmpty(gameRoot) && Directory.Exists(gameRoot))
        {
            string? cusaDir = Directory.EnumerateDirectories(gameRoot, "CUSA*", SearchOption.TopDirectoryOnly)
                .OrderBy(d => d, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();
            if (!string.IsNullOrEmpty(cusaDir))
            {
                titleId = Path.GetFileName(cusaDir);
                string sfoPath = Path.Combine(cusaDir, "sce_sys", "param.sfo");
                if (File.Exists(sfoPath))
                {
                    appVer = ReadSfoAppVer(sfoPath);
                }
            }
        }

        string gameDisplay = BuildGameDisplay(titleId, appVer);
        string launcherDisplay = DetectLauncher(gameRoot);
        return new RuntimeEnvironmentInfo(titleId, appVer, gameDisplay, launcherDisplay);
    }

    private static string BuildGameDisplay(string titleId, string appVer)
    {
        string cleanId = string.IsNullOrEmpty(titleId) ? "CUSA03173" : titleId;
        if (string.IsNullOrEmpty(appVer))
            return $"v1.09 ({cleanId})";

        string cleanVer = appVer.Trim();
        if (cleanVer.StartsWith("0", StringComparison.Ordinal) && cleanVer.Length >= 4 && cleanVer[1] != '.')
            cleanVer = "v" + cleanVer.TrimStart('0');
        else if (!cleanVer.StartsWith("v", StringComparison.OrdinalIgnoreCase))
            cleanVer = "v" + cleanVer;
        if (appVer == "01.09")
            cleanVer = "v1.09";
        return $"{cleanVer} ({cleanId})";
    }

    public static string? ResolveSaveDirectory(string? attachedProcessPath)
    {
        string? gameRoot = ResolveGameRoot(attachedProcessPath);
        if (string.IsNullOrEmpty(gameRoot))
            return null;

        string saveRoot = Path.Combine(gameRoot, "user", "savedata");
        if (!Directory.Exists(saveRoot))
            return null;

        try
        {
            string? bestDir = null;
            DateTime bestTime = DateTime.MinValue;

            foreach (string candidate in Directory.EnumerateDirectories(saveRoot, "SPRJ0005", SearchOption.AllDirectories))
            {
                string slot0 = Path.Combine(candidate, "userdata0000");
                string profile = Path.Combine(candidate, "userdata0010");
                if (!File.Exists(slot0) && !File.Exists(profile))
                    continue;

                DateTime newest = DateTime.MinValue;
                foreach (string f in Directory.EnumerateFiles(candidate, "userdata*"))
                {
                    DateTime wt = File.GetLastWriteTimeUtc(f);
                    if (wt > newest)
                        newest = wt;
                }

                if (bestDir == null || newest > bestTime)
                {
                    bestDir = candidate;
                    bestTime = newest;
                }
            }

            return bestDir;
        }
        catch
        {
            return null;
        }
    }

    public static string? ResolveGameRoot(string? attachedProcessPath)
    {
        if (!string.IsNullOrEmpty(attachedProcessPath))
        {
            DirectoryInfo? dir = Directory.GetParent(attachedProcessPath);
            for (int i = 0; i < 4 && dir != null; i++)
            {
                if (Directory.EnumerateDirectories(dir.FullName, "CUSA*", SearchOption.TopDirectoryOnly).Any() ||
                    Directory.Exists(Path.Combine(dir.FullName, "user", "savedata")) ||
                    File.Exists(Path.Combine(dir.FullName, "Lantern Engine.exe")))
                {
                    return dir.FullName;
                }
                dir = dir.Parent;
            }
        }

        foreach (string procName in new[] { "Lantern Engine", "Bloodborne.Launcher", "Bloodborne" })
        {
            try
            {
                Process[] procs = Process.GetProcessesByName(procName);
                if (procs.Length > 0)
                {
                    string? path = procs[0].MainModule?.FileName;
                    if (!string.IsNullOrEmpty(path))
                        return Path.GetDirectoryName(path);
                }
            }
            catch
            {
                // Ignore protected process query errors
            }
        }

        return Directory.Exists(@"D:\Bloodborne") ? @"D:\Bloodborne" : null;
    }

    private static string DetectLauncher(string? gameRoot)
    {
        if (!string.IsNullOrEmpty(gameRoot))
        {
            string pkgJson = Path.Combine(gameRoot, "package.json");
            if (File.Exists(pkgJson))
            {
                try
                {
                    using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(pkgJson));
                    if (doc.RootElement.TryGetProperty("version", out var vProp))
                    {
                        string? verStr = vProp.GetString();
                        if (!string.IsNullOrWhiteSpace(verStr))
                            return $"Lantern Engine {verStr.Trim()}";
                    }
                }
                catch
                {
                    // Fall back to executable version metadata
                }
            }

            string lanternExe = Path.Combine(gameRoot, "Lantern Engine.exe");
            if (File.Exists(lanternExe))
            {
                string ver = ReadCleanVersion(lanternExe);
                return string.IsNullOrEmpty(ver) ? "Lantern Engine" : $"Lantern Engine {ver}";
            }

            string bbLauncher = Path.Combine(gameRoot, "Bloodborne.Launcher.exe");
            if (File.Exists(bbLauncher))
            {
                string ver = ReadCleanVersion(bbLauncher);
                return string.IsNullOrEmpty(ver) ? "Bloodborne.Launcher" : $"Bloodborne.Launcher {ver}";
            }
        }

        return "Lantern Engine 0.9.43";
    }

    private static string ReadCleanVersion(string exePath)
    {
        try
        {
            FileVersionInfo fvi = FileVersionInfo.GetVersionInfo(exePath);
            if (!string.IsNullOrWhiteSpace(fvi.ProductVersion))
                return fvi.ProductVersion.Split('+')[0].Trim();
            if (!string.IsNullOrWhiteSpace(fvi.FileVersion))
                return $"{fvi.FileMajorPart}.{fvi.FileMinorPart}.{fvi.FileBuildPart}";
        }
        catch
        {
            // Ignore unreadable file metadata
        }
        return string.Empty;
    }

    private static string ReadSfoAppVer(string sfoPath)
    {
        try
        {
            byte[] data = File.ReadAllBytes(sfoPath);
            if (data.Length < 20 || data[0] != 0 || data[1] != 'P' || data[2] != 'S' || data[3] != 'F')
                return string.Empty;

            int keyTableOffset = BitConverter.ToInt32(data, 8);
            int dataTableOffset = BitConverter.ToInt32(data, 12);
            int entryCount = BitConverter.ToInt32(data, 16);

            for (int i = 0; i < entryCount; i++)
            {
                int entryOff = 20 + i * 16;
                if (entryOff + 16 > data.Length)
                    break;

                ushort keyOff = BitConverter.ToUInt16(data, entryOff);
                ushort fmt = BitConverter.ToUInt16(data, entryOff + 2);
                int dataLen = BitConverter.ToInt32(data, entryOff + 4);
                int valOff = BitConverter.ToInt32(data, entryOff + 12);

                int keyAbs = keyTableOffset + keyOff;
                if (keyAbs >= data.Length) continue;
                int keyEnd = Array.IndexOf(data, (byte)0, keyAbs);
                if (keyEnd < 0) continue;

                string key = Encoding.ASCII.GetString(data, keyAbs, keyEnd - keyAbs);
                if (key == "APP_VER" && fmt == 0x0204 && dataTableOffset + valOff + dataLen <= data.Length)
                {
                    return Encoding.UTF8.GetString(data, dataTableOffset + valOff, dataLen).TrimEnd('\0').Trim();
                }
            }
        }
        catch
        {
            // Ignore malformed param.sfo
        }
        return string.Empty;
    }
}
