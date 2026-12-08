using System;
using System.Collections.Generic;
using Il2CppVampireSurvivors.Data;
using Il2CppVampireSurvivors.Framework;
using Il2CppVampireSurvivors.Objects;
using MelonLoader;

namespace EvolutionHelper
{
    /// <summary>
    /// What the player can get.
    /// Outside a run: the save's unlocked items (the same list the game's LevelUpFactory starts a run from), minus
    /// sealed items and switched-off DLC content.
    /// In a run: the factory's weighted store, i.e. exactly what IsAvailableAsLevelUpOption allows (unlocked, not
    /// banished or sealed, allowed for this stage and character). The factory's other list, _weaponStore, holds every
    /// item in the game and is not a pool.
    /// </summary>
    internal static class Unlocks
    {
        private static PlayerOptions _options;
        internal static PlayerOptions Options => _options ?? GM.Core?.PlayerOptions;
        private static bool _loggedPool;

        /// <summary>From the PlayerOptions hooks: the save was applied or something got unlocked.</summary>
        public static void OnOptions(PlayerOptions options)
        {
            if (options == null) return;
            _options = options;
            CatalogBuilder.MarkDirty();
            UnlockGuideBuilder.ProgressSoon();
        }

        /// <summary>Unlocked minus sealed (incl. DLC content switched off), or null if the save isn't available yet.</summary>
        public static List<string> Unlocked()
        {
            try
            {
                var options = _options ?? GM.Core?.PlayerOptions;
                var config = options?.Config;
                var unlocked = config?.UnlockedWeapons;
                if (unlocked == null || unlocked.Count == 0) return null;

                var excluded = new HashSet<WeaponType>();
                void Exclude(Il2CppSystem.Collections.Generic.List<WeaponType> l)
                {
                    if (l != null) for (int i = 0; i < l.Count; i++) excluded.Add(l[i]);
                }
                Exclude(config.SealedWeapons);
                Exclude(config.ContentGroupSealedWeapons);

                var result = new List<string>(unlocked.Count);
                for (int i = 0; i < unlocked.Count; i++)
                    if (!excluded.Contains(unlocked[i])) result.Add(unlocked[i].ToString());
                return result;
            }
            catch (Exception ex)
            {
                MelonLogger.Warning("Couldn't read unlocks: " + ex.Message);
                return null;
            }
        }

        /// <summary>What can still be offered in this run (distinct ids), or null if it can't be read.</summary>
        public static List<string> Pool()
        {
            try
            {
                var store = LevelUpFactory._weightedStore;
                if (store == null) return null;
                var seen = new HashSet<WeaponType>();
                var result = new List<string>();
                for (int i = 0; i < store.Count; i++)
                    if (seen.Add(store[i].Weapon)) result.Add(store[i].Weapon.ToString());
                // Empty outside a run (e.g. at the menu): that means "unknown", not "nothing can show up".
                if (result.Count == 0) return null;
                if (!_loggedPool)
                {
                    _loggedPool = true;
                    var idx = CatalogBuilder.Index;
                    int passives = 0;
                    if (idx != null) foreach (var id in result) if (idx.IsPassive(id)) passives++;
                    MelonLogger.Msg($"Run pool: {result.Count} items can be offered ({passives} passives)");
                }
                return result;
            }
            catch (Exception ex)
            {
                MelonLogger.Warning("Couldn't read the run's item pool: " + ex.Message);
                return null;
            }
        }

        public static void NewRun() => _loggedPool = false;

        /// <summary>Items the player sealed in the Collection (not DLC content switched off); empty if the save isn't available.</summary>
        public static HashSet<string> SealedByPlayer()
        {
            var result = new HashSet<string>();
            try
            {
                var list = Options?.Config?.SealedWeapons;
                if (list != null) for (int i = 0; i < list.Count; i++) result.Add(list[i].ToString());
            }
            catch { }
            return result;
        }

        /// <summary>Sealed items (incl. DLC content switched off); empty if the save isn't available.</summary>
        public static HashSet<string> Sealed()
        {
            var result = new HashSet<string>();
            try
            {
                var config = Options?.Config;
                if (config == null) return result;
                void Add(Il2CppSystem.Collections.Generic.List<WeaponType> l)
                {
                    if (l != null) for (int i = 0; i < l.Count; i++) result.Add(l[i].ToString());
                }
                Add(config.SealedWeapons);
                Add(config.ContentGroupSealedWeapons);
            }
            catch { }
            return result;
        }
    }
}
