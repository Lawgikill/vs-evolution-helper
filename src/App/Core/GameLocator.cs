using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace VSEvolutionHelper.Core
{
    /// <summary>Finds the Steam install of Vampire Survivors.</summary>
    internal static class GameLocator
    {
        public const string SteamAppId = "1794680";
        public const string ExeName = "VampireSurvivors.exe";
        public const string ProcessName = "VampireSurvivors";

        public static bool IsGameDir(string dir) =>
            !string.IsNullOrWhiteSpace(dir) && File.Exists(Path.Combine(dir, ExeName));

        public static string Find(string overridePath)
        {
            if (IsGameDir(overridePath)) return overridePath;
            foreach (var lib in SteamLibraries())
            {
                try
                {
                    var steamapps = Path.Combine(lib, "steamapps");
                    var manifest = Path.Combine(steamapps, $"appmanifest_{SteamAppId}.acf");
                    var installDir = File.Exists(manifest) ? Field(File.ReadAllText(manifest), "installdir") : null;
                    var dir = Path.Combine(steamapps, "common", installDir ?? "Vampire Survivors");
                    if (IsGameDir(dir)) return dir;
                }
                catch (Exception ex) { Log.Warn($"Skipping Steam library {lib}: {ex.Message}"); }
            }
            return null;
        }

        /// <summary>Steam's build id for the installed game, from its app manifest.</summary>
        public static string SteamBuildId(string gameDir)
        {
            try
            {
                var steamapps = Directory.GetParent(Directory.GetParent(gameDir).FullName).FullName; // ...\steamapps\common\<game>
                var manifest = Path.Combine(steamapps, $"appmanifest_{SteamAppId}.acf");
                return File.Exists(manifest) ? Field(File.ReadAllText(manifest), "buildid") : null;
            }
            catch { return null; }
        }

        public static bool IsRunning()
        {
            try { return Process.GetProcessesByName(ProcessName).Length > 0; }
            catch { return false; }
        }

        private static IEnumerable<string> SteamLibraries()
        {
            var steam = SteamPath();
            if (steam == null) yield break;
            yield return steam;

            var vdf = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
            string text = null;
            try { if (File.Exists(vdf)) text = File.ReadAllText(vdf); } catch { }
            if (text == null) yield break;
            foreach (Match m in Regex.Matches(text, "\"path\"\\s+\"([^\"]+)\""))
            {
                var path = m.Groups[1].Value.Replace("\\\\", "\\");
                if (!string.Equals(path.TrimEnd('\\'), steam.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                    yield return path;
            }
        }

        private static string SteamPath()
        {
            string Read(RegistryKey root, string key, string value)
            {
                try { using (var k = root.OpenSubKey(key)) return k?.GetValue(value) as string; } catch { return null; }
            }
            var candidates = new[]
            {
                Read(Registry.CurrentUser, @"Software\Valve\Steam", "SteamPath"),
                Read(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath"),
                Read(Registry.LocalMachine, @"SOFTWARE\Valve\Steam", "InstallPath"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam"),
            };
            return candidates
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .Select(p => p.Replace('/', '\\'))
                .FirstOrDefault(Directory.Exists);
        }

        private static string Field(string vdf, string name)
        {
            var m = Regex.Match(vdf, "\"" + Regex.Escape(name) + "\"\\s+\"([^\"]*)\"");
            return m.Success ? m.Groups[1].Value : null;
        }
    }
}
