using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using EvolutionHelper.Shared;
using Il2CppVampireSurvivors.Data;
using Il2CppVampireSurvivors.Framework;
using MelonLoader;

namespace EvolutionHelper
{
    /// <summary>
    /// What gets banished in each run, kept in the companion's folder (<see cref="BanishLog"/>) so the companion can show
    /// it later, even if it wasn't open during the run.
    /// Two sources: a hook on LevelUpFactory.Banish (the level-up screen's banish button; the merchant has none), and the game's own
    /// banish list read during the run (in case a banish doesn't go through that method). Sealed items are left out: the
    /// game puts them on the same list at the start of a run. So are items already on the list when the run was first
    /// seen, in case the list still held the previous run's.
    /// </summary>
    internal static class BanishTracker
    {
        private static string LogFile => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VSEvolutionHelper", BanishLog.FileName);

        private static BanishLog _log;
        private static BanishedRun _run;
        private static HashSet<string> _before = new HashSet<string>();
        private static bool _dirty;
        private static bool _loggedError;

        /// <summary>This run's banishes so far (null outside a run).</summary>
        public static List<string> Current => _run == null ? null : new List<string>(_run.Banished);

        /// <summary>A run was just seen starting: a new entry at the top of the log.</summary>
        public static void NewRun(LiveState state)
        {
            _log = Load();
            _run = new BanishedRun { Started = DateTime.UtcNow.ToString("o"), Character = state.Character, Stage = state.Stage };
            _log.Runs.Insert(0, _run);
            if (_log.Runs.Count > BanishLog.MaxRuns) _log.Runs.RemoveRange(BanishLog.MaxRuns, _log.Runs.Count - BanishLog.MaxRuns);
            _before = new HashSet<string>(GameList() ?? new List<string>());
            _dirty = true;
        }

        public static void EndRun()
        {
            Save();
            _run = null;
            _log = null;
        }

        /// <summary>From the LevelUpFactory.Banish hook.</summary>
        public static void OnBanish(WeaponType t)
        {
            if (_run == null) return; // setting up a run (sealed items): not the player's doing
            var id = t.ToString();
            if (Unlocks.Sealed().Contains(id)) return;
            Add(id);
        }

        /// <summary>Every state capture in a run: catch up with the game's list, fill in names, save if anything changed.</summary>
        public static void Tick(LiveState state)
        {
            if (_run == null) return;
            if (_run.Character == null && state.Character != null) { _run.Character = state.Character; _dirty = true; }
            if (_run.Stage == null && state.Stage != null) { _run.Stage = state.Stage; _dirty = true; }
            var game = GameList();
            if (game == null) { state.Banished = Current; Save(); return; }
            // An item the game took off its list (a new run reusing it) can count again if it comes back.
            _before.IntersectWith(game);
            var sealedIds = Unlocks.Sealed();
            foreach (var id in game)
                if (!_before.Contains(id) && !sealedIds.Contains(id)) Add(id);
            state.Banished = Current;
            Save();
        }

        private static void Add(string id)
        {
            if (_run.Banished.Contains(id)) return;
            _run.Banished.Add(id);
            _dirty = true;
            MelonLogger.Msg("Banished this run: " + string.Join(", ", _run.Banished));
        }

        /// <summary>The game's banish list (sealed items included), or null if it can't be read.</summary>
        private static List<string> GameList()
        {
            var result = new List<string>();
            try
            {
                var list = LevelUpFactory._banishedWeapons;
                if (list == null) return result;
                var node = list.First;
                for (int guard = 0; node != null && guard < 1000; guard++)
                {
                    result.Add(node.Value.ToString());
                    node = node.Next;
                    if (node != null && node.Pointer == list.First.Pointer) break; // a circular list, just in case
                }
            }
            catch (Exception ex) { LogOnce("Couldn't read the game's banish list: " + ex.Message); return null; }
            return result;
        }

        private static BanishLog Load()
        {
            try
            {
                if (File.Exists(LogFile))
                {
                    var log = JsonSerializer.Deserialize<BanishLog>(File.ReadAllText(LogFile));
                    if (log?.Runs != null)
                    {
                        log.Runs.RemoveAll(r => r == null);
                        foreach (var r in log.Runs) r.Banished ??= new List<string>();
                        return log;
                    }
                }
            }
            catch (Exception ex) { LogOnce("Couldn't read the banish log, starting a new one: " + ex.Message); }
            return new BanishLog();
        }

        private static void Save()
        {
            if (!_dirty || _log == null) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LogFile));
                var temp = LogFile + ".tmp";
                File.WriteAllText(temp, JsonSerializer.Serialize(_log));
                File.Copy(temp, LogFile, true);
                File.Delete(temp);
                _dirty = false;
            }
            catch (Exception ex) { LogOnce("Couldn't save the banish log: " + ex.Message); } // tried again next capture
        }

        private static void LogOnce(string message)
        {
            if (_loggedError) return;
            _loggedError = true;
            MelonLogger.Warning(message);
        }
    }
}
