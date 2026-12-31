// BIG DOLLAR - standalone portable update helper (BigDollarUpdater.exe).
// Safely replaces launcher binaries while BIG DOLLAR.exe is closed, preserving all user data, configs, saves, caches, and mods.
// Usage:
//   BigDollarUpdater.exe --wait=<pid> --zip=<update.zip> --to=<appDir> [--exe="BIG DOLLAR.exe"] [--relaunch] [--silent]
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Threading;

[assembly: AssemblyTitle("BIG DOLLAR Updater")]
[assembly: AssemblyProduct("BIG DOLLAR")]
[assembly: AssemblyCompany("Ubaid Bilal")]
[assembly: AssemblyDescription("Portable update helper for BIG DOLLAR Launcher")]
[assembly: AssemblyVersion("5.9.3.0")]
[assembly: AssemblyFileVersion("5.9.3.0")]

static class UpdateHelper
{
    static readonly HashSet<string> PreservedFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "potato.ini",
        "controls.ini"
    };
    static readonly HashSet<string> PreservedTopDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "data", "cache", "saves", "save-backups", "mods", "mods-backup", "sets", "config-backups", "logs"
    };

    static string LogPath;
    static void Log(string msg)
    {
        try
        {
            if (string.IsNullOrEmpty(LogPath)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(LogPath));
            File.AppendAllText(LogPath, DateTime.Now.ToString("s") + " " + msg + Environment.NewLine);
        }
        catch { }
    }

    static string Arg(string[] args, string name)
    {
        string pfx = "--" + name + "=";
        var hit = args.FirstOrDefault(a => a.StartsWith(pfx, StringComparison.OrdinalIgnoreCase));
        return hit == null ? null : hit.Substring(pfx.Length).Trim('"');
    }

    static int Main(string[] args)
    {
        string zip = Arg(args, "zip");
        string to = Arg(args, "to");
        string exe = Arg(args, "exe") ?? "BIG DOLLAR.exe";
        string waitStr = Arg(args, "wait");
        bool relaunch = args.Any(a => a.Equals("--relaunch", StringComparison.OrdinalIgnoreCase));
        bool silent = args.Any(a => a.Equals("--silent", StringComparison.OrdinalIgnoreCase));

        if (string.IsNullOrWhiteSpace(zip) || string.IsNullOrWhiteSpace(to))
        {
            if (!silent) Console.Error.WriteLine("Usage: BigDollarUpdater.exe --zip=<path> --to=<dir> [--wait=<pid>] [--exe=<name>] [--relaunch] [--silent]");
            return 2;
        }

        to = Path.GetFullPath(to).TrimEnd('\\');
        LogPath = Path.Combine(to, "logs", "updater.log");
        Log("Updater started: zip=" + zip + " to=" + to + " exe=" + exe + " relaunch=" + relaunch);

        try
        {
            if (!File.Exists(zip)) throw new FileNotFoundException("Update package not found: " + zip);

            // Wait for running launcher instance to exit cleanly.
            int pid;
            if (int.TryParse(waitStr ?? "", out pid) && pid > 0)
            {
                try
                {
                    using (var p = Process.GetProcessById(pid))
                    {
                        Log("Waiting for process " + pid + " to exit...");
                        if (!p.WaitForExit(30000)) Log("Timed out waiting for process " + pid + ", proceeding with retry loop.");
                    }
                }
                catch (ArgumentException) { }
            }
            Thread.Sleep(500);

            // Snapshot user configs before modifying anything in the target folder.
            BackupConfigs(to);

            string me = Path.GetFullPath(Assembly.GetExecutingAssembly().Location);
            int updated = 0, skipped = 0;

            using (var archive = ZipFile.OpenRead(zip))
            {
                var fileEntries = archive.Entries.Where(e => !string.IsNullOrEmpty(e.Name) && !e.FullName.EndsWith("/") && !e.FullName.EndsWith("\\")).ToList();
                if (fileEntries.Count == 0) throw new InvalidDataException("Update package contains no files.");

                // Strip single top-level wrapper folder (e.g. "BIG DOLLAR Portable/").
                string prefix = DetectCommonRoot(fileEntries);
                string rootFull = to + "\\";

                foreach (var entry in fileEntries)
                {
                    string rel = entry.FullName.Replace('/', '\\');
                    if (!string.IsNullOrEmpty(prefix) && rel.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                        rel = rel.Substring(prefix.Length);
                    rel = rel.TrimStart('\\');
                    if (string.IsNullOrEmpty(rel)) continue;

                    string top = rel.Contains("\\") ? rel.Substring(0, rel.IndexOf('\\')) : "";
                    if (top != "" && PreservedTopDirs.Contains(top)) { skipped++; continue; }

                    string dest = Path.GetFullPath(Path.Combine(to, rel));
                    if (!dest.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Blocked unsafe path in update package: " + rel);

                    // Preserve user configs if they already exist (still install defaults on clean folder).
                    if (top == "" && PreservedFiles.Contains(rel) && File.Exists(dest))
                    {
                        skipped++;
                        continue;
                    }

                    // Do not overwrite the currently executing updater binary itself while running.
                    if (string.Equals(dest, me, StringComparison.OrdinalIgnoreCase))
                    {
                        string nextUpdater = dest + ".next";
                        Directory.CreateDirectory(Path.GetDirectoryName(dest));
                        entry.ExtractToFile(nextUpdater, true);
                        Log("Staged updater self-update: " + nextUpdater);
                        skipped++;
                        continue;
                    }

                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    ExtractAtomic(entry, dest);
                    updated++;
                }
            }

            Log("Update applied cleanly: updated=" + updated + " preserved=" + skipped);

            // Clean up downloaded zip only after successful install.
            try
            {
                if (zip.IndexOf(Path.Combine("logs", "update"), StringComparison.OrdinalIgnoreCase) >= 0)
                    File.Delete(zip);
            }
            catch { }

            if (relaunch)
            {
                string exePath = Path.Combine(to, exe);
                if (File.Exists(exePath))
                {
                    Log("Relaunching: " + exePath);
                    Process.Start(new ProcessStartInfo(exePath) { WorkingDirectory = to, UseShellExecute = true });
                }
            }
            return 0;
        }
        catch (Exception ex)
        {
            Log("ERROR " + ex);
            if (!silent) Console.Error.WriteLine("Update failed: " + ex.Message);
            return 1;
        }
    }

    static string DetectCommonRoot(List<ZipArchiveEntry> entries)
    {
        string firstRoot = null;
        foreach (var e in entries)
        {
            string rel = e.FullName.Replace('/', '\\').TrimStart('\\');
            int slash = rel.IndexOf('\\');
            if (slash <= 0) return "";
            string root = rel.Substring(0, slash + 1);
            if (firstRoot == null) firstRoot = root;
            else if (!string.Equals(firstRoot, root, StringComparison.OrdinalIgnoreCase)) return "";
        }
        return firstRoot ?? "";
    }

    static void BackupConfigs(string to)
    {
        try
        {
            string bak = Path.Combine(to, "config-backups", "before-update-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
            bool copied = false;
            foreach (var name in PreservedFiles)
            {
                string src = Path.Combine(to, name);
                if (!File.Exists(src)) continue;
                Directory.CreateDirectory(bak);
                File.Copy(src, Path.Combine(bak, name), true);
                copied = true;
            }
            if (copied) Log("Backed up user config to " + bak);
        }
        catch (Exception ex) { Log("Config backup warning: " + ex.Message); }
    }

    static void ExtractAtomic(ZipArchiveEntry entry, string dest)
    {
        string tmp = dest + ".new";
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                entry.ExtractToFile(tmp, true);
                if (File.Exists(dest)) File.Delete(dest);
                File.Move(tmp, dest);
                return;
            }
            catch (Exception ex)
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                if (attempt >= 12) throw new IOException("Could not replace " + Path.GetFileName(dest) + ": " + ex.Message, ex);
                Thread.Sleep(400);
            }
        }
    }
}
