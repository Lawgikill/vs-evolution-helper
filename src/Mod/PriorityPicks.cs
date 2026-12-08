using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using MelonLoader;
using UnityEngine;

namespace EvolutionHelper
{
    /// <summary>
    /// The player's priority picks, set in the companion app and kept in its settings file. Re-read whenever the file
    /// changes (checked every couple of seconds), so changes show up without restarting, and it works even when the
    /// app isn't open. A stage can have its own picks ("StageProfiles", by stage id): on that stage they replace the
    /// default ones ("Priorities").
    /// </summary>
    internal static class PriorityPicks
    {
        private static string SettingsFile => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VSEvolutionHelper", "settings.json");

        private static DateTime _stamp = DateTime.MinValue;
        private static float _nextFile, _nextStage;
        private static HashSet<string> _default = new HashSet<string>();
        private static Dictionary<string, HashSet<string>> _profiles = new Dictionary<string, HashSet<string>>();
        private static string _stage;

        public static HashSet<string> Ids { get; private set; } = new HashSet<string>();
        /// <summary>Every pick in any list: the default ones and all stage profiles (in that order).</summary>
        public static List<string> AllIds()
        {
            var all = new List<string>(_default);
            foreach (var p in _profiles.Values) foreach (var id in p) if (!all.Contains(id)) all.Add(id);
            return all;
        }

        /// <summary>Bumped whenever <see cref="Ids"/> changes.</summary>
        public static int Version { get; private set; }

        /// <summary>Main thread, every frame.</summary>
        public static void Tick()
        {
            bool changed = false;
            // The stage, often: a level-up can come in the first seconds of a run.
            if (Time.unscaledTime >= _nextStage)
            {
                _nextStage = Time.unscaledTime + 0.25f;
                var stage = GameState.StageId(Il2CppVampireSurvivors.Framework.GM.Core);
                if (stage != _stage) { _stage = stage; changed = true; }
            }
            if (Time.unscaledTime >= _nextFile)
            {
                _nextFile = Time.unscaledTime + 2f;
                changed |= ReadFile();
            }
            if (changed) Choose();
        }

        /// <summary>True when the file was read anew.</summary>
        private static bool ReadFile()
        {
            try
            {
                var info = new FileInfo(SettingsFile);
                if (!info.Exists)
                {
                    if (_default.Count == 0 && _profiles.Count == 0) return false;
                    _default = new HashSet<string>(); _profiles = new Dictionary<string, HashSet<string>>(); _stamp = DateTime.MinValue;
                    return true;
                }
                if (info.LastWriteTimeUtc == _stamp) return false;

                var picks = new HashSet<string>();
                var profiles = new Dictionary<string, HashSet<string>>();
                using (var doc = JsonDocument.Parse(File.ReadAllText(SettingsFile)))
                {
                    if (doc.RootElement.TryGetProperty("Priorities", out var list)) picks = Read(list);
                    if (doc.RootElement.TryGetProperty("StageProfiles", out var map) && map.ValueKind == JsonValueKind.Object)
                        foreach (var p in map.EnumerateObject())
                            if (!string.IsNullOrEmpty(p.Name)) profiles[p.Name] = Read(p.Value);
                }
                _stamp = info.LastWriteTimeUtc; // only once read completely: a half-written file is simply read again next time
                _default = picks;
                _profiles = profiles;
                return true;
            }
            catch (IOException) { }
            catch (JsonException) { }
            catch (Exception ex) { MelonLogger.Warning("Couldn't read priority picks: " + ex.Message); _nextFile = Time.unscaledTime + 30f; }
            return false;
        }

        private static HashSet<string> Read(JsonElement list)
        {
            var ids = new HashSet<string>();
            if (list.ValueKind == JsonValueKind.Array)
                foreach (var e in list.EnumerateArray())
                    if (e.ValueKind == JsonValueKind.String && !string.IsNullOrEmpty(e.GetString())) ids.Add(e.GetString());
            return ids;
        }

        /// <summary>The stage's own picks if it has a profile, else the default ones.</summary>
        private static void Choose()
        {
            var profile = _stage != null && _profiles.TryGetValue(_stage, out var p) ? p : null;
            var ids = profile ?? _default;
            if (ids.SetEquals(Ids)) return;
            Ids = new HashSet<string>(ids);
            Version++;
            MelonLogger.Msg("Priority picks" + (profile != null ? $" ({_stage} profile)" : "") + ": " + (ids.Count == 0 ? "none" : string.Join(", ", ids)));
        }
    }
}
