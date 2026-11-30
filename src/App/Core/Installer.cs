using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace VSEvolutionHelper.Core
{
    internal sealed class InstallStatus
    {
        public string GameDir { get; set; }
        public bool GameFound => GameDir != null;
        public string SteamBuild { get; set; }
        public bool GameRunning { get; set; }

        /// <summary>FileVersion of MelonLoader\net6\MelonLoader.dll, or null.</summary>
        public Version MelonLoaderVersion { get; set; }
        /// <summary>Name of the active MelonLoader proxy dll (winhttp.dll / version.dll), or null.</summary>
        public string ActiveProxy { get; set; }
        /// <summary>A proxy renamed to *.disabled by "Disable mod".</summary>
        public string DisabledProxy { get; set; }
        public Version ModVersion { get; set; }

        public bool MelonLoaderInstalled => MelonLoaderVersion != null && (ActiveProxy != null || DisabledProxy != null);
        public bool ModInstalled => ModVersion != null;
        public bool Installed => MelonLoaderInstalled && ModInstalled;
        public bool Enabled => ActiveProxy != null;
    }

    /// <summary>Installs, updates, disables and removes MelonLoader + the mod in the game folder.</summary>
    internal static class Installer
    {
        public const string ModFile = "EvolutionHelper.dll";
        private static readonly string[] Proxies = { "winhttp.dll", "version.dll" };

        public static InstallStatus Status(string gameDir)
        {
            var s = new InstallStatus { GameDir = gameDir, GameRunning = GameLocator.IsRunning() };
            if (gameDir == null) return s;
            s.SteamBuild = GameLocator.SteamBuildId(gameDir);
            s.MelonLoaderVersion = FileVersion(Path.Combine(gameDir, "MelonLoader", "net6", "MelonLoader.dll"));
            s.ModVersion = FileVersion(Path.Combine(gameDir, "Mods", ModFile));
            foreach (var p in Proxies)
            {
                if (s.ActiveProxy == null && IsMelonProxy(Path.Combine(gameDir, p))) s.ActiveProxy = p;
                if (s.DisabledProxy == null && IsMelonProxy(Path.Combine(gameDir, p + ".disabled"))) s.DisabledProxy = p;
            }
            return s;
        }

        public static bool NeedsMelonLoader(InstallStatus s, ReleaseManifest m) =>
            !s.MelonLoaderInstalled || s.MelonLoaderVersion != Versions.Parse(m.MelonLoader.FileVersion);

        public static bool NeedsMod(InstallStatus s, ReleaseManifest m)
        {
            var latest = Versions.Parse(m.Mod.Version);
            // 1.0.0.0 is the compiler's default: the first test build of the mod carried no version at all.
            bool unversioned = s.ModVersion == new Version(1, 0, 0, 0);
            return !s.ModInstalled || unversioned || (latest != null && s.ModVersion < latest);
        }

        public static bool UpdateAvailable(InstallStatus s, ReleaseManifest m) =>
            s.Installed && m != null && (NeedsMelonLoader(s, m) || NeedsMod(s, m));

        /// <summary>Install or update everything to the given release. The game must be closed.</summary>
        public static async Task InstallAsync(string gameDir, ReleaseManifest m, IProgress<string> progress, bool forcePortableDotnet = false)
        {
            if (GameLocator.IsRunning()) throw new InvalidOperationException("Close Vampire Survivors first.");
            var s = Status(gameDir);

            if (NeedsMelonLoader(s, m))
            {
                var zip = await Updater.DownloadAsync(m.MelonLoader, $"MelonLoader-{m.MelonLoader.Version}.zip", progress);
                progress.Report("Installing MelonLoader…");
                await Task.Run(() =>
                {
                    RemoveMelonLoader(gameDir);
                    Extract(zip, gameDir);
                });
                Log.Info($"Installed MelonLoader {m.MelonLoader.Version} into {gameDir}");
            }
            else if (!s.Enabled)
            {
                SetEnabled(gameDir, true);
            }

            if (m.DotnetRuntime?.Url != null && (forcePortableDotnet || !DotnetAvailable(gameDir)))
            {
                // MelonLoader would otherwise download and run Microsoft's installer at first launch (an admin prompt
                // mid-launch, and a system-wide install). It looks in this folder first, so a private copy avoids both.
                var zip = await Updater.DownloadAsync(m.DotnetRuntime, $"dotnet-runtime-{m.DotnetRuntime.Version}-win-x64.zip", progress);
                progress.Report("Installing the .NET runtime MelonLoader needs…");
                await Task.Run(() =>
                {
                    var target = PortableDotnetDir(gameDir);
                    if (Directory.Exists(target)) Directory.Delete(target, true);
                    Extract(zip, target);
                });
                Log.Info($"Installed portable .NET runtime {m.DotnetRuntime.Version}");
            }

            if (NeedsMod(s, m))
            {
                var dll = await Updater.DownloadAsync(m.Mod, ModFile, progress);
                progress.Report("Installing the mod…");
                var mods = Path.Combine(gameDir, "Mods");
                Directory.CreateDirectory(mods);
                File.Copy(dll, Path.Combine(mods, ModFile), true);
                Log.Info($"Installed mod {m.Mod.Version}");
            }
        }

        /// <summary>Turns the mod on/off without removing anything, by renaming MelonLoader's proxy dll.</summary>
        public static void SetEnabled(string gameDir, bool enabled)
        {
            if (GameLocator.IsRunning()) throw new InvalidOperationException("Close Vampire Survivors first.");
            var s = Status(gameDir);
            if (enabled && s.ActiveProxy == null && s.DisabledProxy != null)
                File.Move(Path.Combine(gameDir, s.DisabledProxy + ".disabled"), Path.Combine(gameDir, s.DisabledProxy));
            else if (!enabled && s.ActiveProxy != null)
            {
                var target = Path.Combine(gameDir, s.ActiveProxy + ".disabled");
                if (File.Exists(target)) File.Delete(target);
                File.Move(Path.Combine(gameDir, s.ActiveProxy), target);
            }
            Log.Info(enabled ? "Mod enabled" : "Mod disabled");
        }

        public static void Uninstall(string gameDir)
        {
            if (GameLocator.IsRunning()) throw new InvalidOperationException("Close Vampire Survivors first.");
            TryDelete(Path.Combine(gameDir, "Mods", ModFile));
            RemoveMelonLoader(gameDir);
            foreach (var dir in new[] { "Mods", "Plugins", "UserLibs" })
            {
                var p = Path.Combine(gameDir, dir);
                try { if (Directory.Exists(p) && !Directory.EnumerateFileSystemEntries(p).Any()) Directory.Delete(p); } catch { }
            }
            Log.Info("Uninstalled MelonLoader and the mod");
        }

        /// <summary>Shows or hides MelonLoader's console window (UserData\Loader.cfg).</summary>
        public static bool? ConsoleHidden(string gameDir)
        {
            var cfg = Path.Combine(gameDir, "UserData", "Loader.cfg");
            if (!File.Exists(cfg)) return null;
            var m = Regex.Match(File.ReadAllText(cfg), @"(?m)^\s*hide_console\s*=\s*(true|false)");
            return m.Success ? m.Groups[1].Value == "true" : (bool?)null;
        }

        public static void SetConsoleHidden(string gameDir, bool hidden)
        {
            var cfg = Path.Combine(gameDir, "UserData", "Loader.cfg");
            var value = hidden ? "true" : "false";
            if (File.Exists(cfg))
            {
                var text = File.ReadAllText(cfg);
                var re = new Regex(@"(?m)^(\s*hide_console\s*=\s*)(true|false)");
                text = re.IsMatch(text) ? re.Replace(text, "${1}" + value) : text + Environment.NewLine + "[console]" + Environment.NewLine + "hide_console = " + value + Environment.NewLine;
                File.WriteAllText(cfg, text);
            }
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(cfg));
                File.WriteAllText(cfg, "[console]" + Environment.NewLine + "hide_console = " + value + Environment.NewLine);
            }
        }

        private static string PortableDotnetDir(string gameDir) => Path.Combine(gameDir, "MelonLoader", "Dependencies", "dotnet");

        /// <summary>Whether MelonLoader will find a .NET 6 runtime: installed system-wide, or a private copy in the game.</summary>
        public static bool DotnetAvailable(string gameDir)
        {
            bool Has6(string dotnetRoot)
            {
                try
                {
                    var shared = Path.Combine(dotnetRoot, "shared", "Microsoft.NETCore.App");
                    var fxr = Path.Combine(dotnetRoot, "host", "fxr");
                    return Directory.Exists(shared) && Directory.Exists(fxr) &&
                           Directory.EnumerateDirectories(shared, "6.*").Any() &&
                           Directory.EnumerateFiles(fxr, "hostfxr.dll", SearchOption.AllDirectories).Any();
                }
                catch { return false; }
            }
            var system = Environment.GetEnvironmentVariable("DOTNET_ROOT");
            var programFiles = Environment.GetEnvironmentVariable("ProgramW6432") ?? Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            return Has6(PortableDotnetDir(gameDir))
                || Has6(Path.Combine(gameDir, "dotnet"))
                || (!string.IsNullOrEmpty(system) && Has6(system))
                || Has6(Path.Combine(programFiles, "dotnet"));
        }

        private static void RemoveMelonLoader(string gameDir)
        {
            foreach (var p in Proxies)
            {
                foreach (var file in new[] { p, p + ".disabled" })
                {
                    var path = Path.Combine(gameDir, file);
                    if (IsMelonProxy(path)) TryDelete(path);
                }
            }
            var ml = Path.Combine(gameDir, "MelonLoader");
            if (!Directory.Exists(ml)) return;
            // Delete file by file: folders that another program is watching can't be removed, but their files can.
            foreach (var f in Directory.EnumerateFiles(ml, "*", SearchOption.AllDirectories).ToList()) TryDelete(f);
            foreach (var d in Directory.EnumerateDirectories(ml, "*", SearchOption.AllDirectories).OrderByDescending(x => x.Length).ToList())
                try { Directory.Delete(d); } catch { }
            try { Directory.Delete(ml); } catch { }
        }

        private static void Extract(string zipPath, string targetDir)
        {
            var root = Path.GetFullPath(targetDir).TrimEnd('\\') + "\\";
            Directory.CreateDirectory(root);
            using (var zip = ZipFile.OpenRead(zipPath))
            {
                foreach (var entry in zip.Entries)
                {
                    var dest = Path.GetFullPath(Path.Combine(root, entry.FullName));
                    if (!dest.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Unsafe path in archive: " + entry.FullName);
                    if (entry.FullName.EndsWith("/") || entry.FullName.EndsWith("\\")) { Directory.CreateDirectory(dest); continue; }
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    entry.ExtractToFile(dest, true);
                }
            }
        }

        private static bool IsMelonProxy(string path)
        {
            try
            {
                if (!File.Exists(path)) return false;
                var info = FileVersionInfo.GetVersionInfo(path);
                return (info.ProductName ?? "").IndexOf("MelonLoader", StringComparison.OrdinalIgnoreCase) >= 0
                    || (info.FileDescription ?? "").IndexOf("MelonLoader", StringComparison.OrdinalIgnoreCase) >= 0;
            }
            catch { return false; }
        }

        private static Version FileVersion(string path)
        {
            try { return File.Exists(path) ? Versions.Parse(FileVersionInfo.GetVersionInfo(path).FileVersion) : null; }
            catch { return null; }
        }

        private static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch (Exception ex) { Log.Warn($"Could not delete {path}: {ex.Message}"); }
        }
    }
}
