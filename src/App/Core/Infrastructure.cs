using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace VSEvolutionHelper.Core
{
    internal static class Paths
    {
        public static readonly string DataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VSEvolutionHelper");

        public static string Settings => Path.Combine(DataDir, "settings.json");
        public static string CatalogCache => Path.Combine(DataDir, "catalog.json");
        public static string UnlocksCache => Path.Combine(DataDir, "unlocks.json");
        public static string ProgressCache => Path.Combine(DataDir, "progress.json");
        public static string LogFile => Path.Combine(DataDir, "app.log");
        public static string Downloads => Path.Combine(DataDir, "downloads");

        public static void Ensure() => Directory.CreateDirectory(DataDir);
    }

    /// <summary>Plain-text log in %LOCALAPPDATA%\VSEvolutionHelper\app.log, plus the recent lines for the Setup tab.</summary>
    internal static class Log
    {
        private static readonly object Gate = new object();
        private static readonly LinkedList<string> Recent = new LinkedList<string>();
        public static event Action<string> Line;

        public static void Init()
        {
            try
            {
                Paths.Ensure();
                var f = new FileInfo(Paths.LogFile);
                if (f.Exists && f.Length > 1_000_000) f.Delete();
            }
            catch { }
        }

        public static void Info(string message) => Write("INFO", message);
        public static void Warn(string message) => Write("WARN", message);
        public static void Error(string message, Exception ex = null) => Write("ERROR", ex == null ? message : message + ": " + ex);

        private static void Write(string level, string message)
        {
            var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{level}] {message}";
            lock (Gate)
            {
                Recent.AddLast(line);
                while (Recent.Count > 300) Recent.RemoveFirst();
                try { File.AppendAllText(Paths.LogFile, line + Environment.NewLine, Encoding.UTF8); } catch { }
            }
            Line?.Invoke(line);
        }

        public static string RecentText()
        {
            lock (Gate) return string.Join(Environment.NewLine, Recent);
        }
    }

    internal static class Json
    {
        private static JavaScriptSerializer Create() => new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 256 };
        public static T Parse<T>(string json) => Create().Deserialize<T>(json);
        public static string Write(object value) => Create().Serialize(value);
    }

    internal sealed class Settings
    {
        public string GamePathOverride { get; set; }
        /// <summary>Install updates as soon as they are found, without the popup.</summary>
        public bool SilentUpdates { get; set; }
        /// <summary>Where this exe lives; the mod reads it to open the app when the game starts.</summary>
        public string ExePath { get; set; }
        /// <summary>The mod opens this app when the game starts (read by the mod, see CompanionLauncher).</summary>
        public bool LaunchWithGame { get; set; } = true;
        /// <summary>If the app opened with the game, close it again when the game closes.</summary>
        public bool CloseWithGame { get; set; } = true;
        /// <summary>Unused since 0.3.0 (updates are announced with a popup); kept so older settings files load.</summary>
        public bool AutoUpdate { get; set; } = true;
        /// <summary>Items and evolutions to always pick (read by the mod too, to highlight them on level-up cards).</summary>
        public List<string> Priorities { get; set; } = new List<string>();
        /// <summary>Priority picks for particular stages, by the game's stage id ("BONEZONE"): on such a stage they replace
        /// <see cref="Priorities"/> (read by the mod too).</summary>
        public Dictionary<string, List<string>> StageProfiles { get; set; } = new Dictionary<string, List<string>>();
        public bool AlwaysOnTop { get; set; }
        /// <summary>The Banished tab's MOST BANISHED table: over how many of your last runs.</summary>
        public int BanishStatsRuns { get; set; } = 10;
        public double? Left { get; set; }
        public double? Top { get; set; }
        public double Width { get; set; } = 500;
        public double Height { get; set; } = 820;

        public static Settings Load()
        {
            try
            {
                if (File.Exists(Paths.Settings)) return Json.Parse<Settings>(File.ReadAllText(Paths.Settings)) ?? new Settings();
            }
            catch (Exception ex) { Log.Warn("Could not read settings: " + ex.Message); }
            return new Settings();
        }

        public void Save()
        {
            try
            {
                Paths.Ensure();
                File.WriteAllText(Paths.Settings, Json.Write(this));
            }
            catch (Exception ex) { Log.Warn("Could not save settings: " + ex.Message); }
        }
    }

    internal static class Versions
    {
        /// <summary>Parses "0.2.0", "0.7.4.2682" or "0.2.0+abc" into a comparable 4-part version.</summary>
        public static Version Parse(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            var core = new string(s.Trim().TakeWhile(c => char.IsDigit(c) || c == '.').ToArray());
            return Version.TryParse(core, out var v) ? Normalize(v) : null;
        }

        public static Version Normalize(Version v) =>
            v == null ? null : new Version(v.Major, v.Minor, Math.Max(v.Build, 0), Math.Max(v.Revision, 0));

        public static string Short(Version v) => v == null ? "?" : $"{v.Major}.{v.Minor}.{Math.Max(v.Build, 0)}";

        public static Version Current => Normalize(typeof(Versions).Assembly.GetName().Version);
    }
}
