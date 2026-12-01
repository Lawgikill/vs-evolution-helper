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
    /// app isn't open.
    /// </summary>
    internal static class PriorityPicks
    {
        private static string SettingsFile => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VSEvolutionHelper", "settings.json");

        private static DateTime _stamp = DateTime.MinValue;
        private static float _next;

        public static HashSet<string> Ids { get; private set; } = new HashSet<string>();
        /// <summary>Bumped whenever <see cref="Ids"/> changes.</summary>
        public static int Version { get; private set; }

        /// <summary>Main thread, every frame.</summary>
        public static void Tick()
        {
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 2f;
            try
            {
                var info = new FileInfo(SettingsFile);
                if (!info.Exists) { Set(new HashSet<string>()); return; }
                if (info.LastWriteTimeUtc == _stamp) return;

                var ids = new HashSet<string>();
                using (var doc = JsonDocument.Parse(File.ReadAllText(SettingsFile)))
                    if (doc.RootElement.TryGetProperty("Priorities", out var list) && list.ValueKind == JsonValueKind.Array)
                        foreach (var e in list.EnumerateArray())
                            if (e.ValueKind == JsonValueKind.String && !string.IsNullOrEmpty(e.GetString())) ids.Add(e.GetString());
                _stamp = info.LastWriteTimeUtc; // only once read completely: a half-written file is simply read again next time
                Set(ids);
            }
            catch (IOException) { }
            catch (JsonException) { }
            catch (Exception ex) { MelonLogger.Warning("Couldn't read priority picks: " + ex.Message); _next = Time.unscaledTime + 30f; }
        }

        private static void Set(HashSet<string> ids)
        {
            if (ids.SetEquals(Ids)) return;
            Ids = ids;
            Version++;
            MelonLogger.Msg("Priority picks: " + (ids.Count == 0 ? "none" : string.Join(", ", ids)));
        }
    }
}
