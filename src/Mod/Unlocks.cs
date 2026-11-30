using System;
using System.Collections.Generic;
using Il2CppVampireSurvivors.Framework;
using MelonLoader;

namespace EvolutionHelper
{
    /// <summary>
    /// What can still be offered in the current run: the game's level-up store, already filtered for unlocks, seals,
    /// banishes, switched-off DLC content and character restrictions. (Outside a run the game has no complete
    /// "unlocked" list: the save only records achievement unlocks, so the app remembers the last run's store instead.)
    /// </summary>
    internal static class Unlocks
    {
        private static bool _loggedPool;

        /// <summary>The run's level-up store, or null if it can't be read.</summary>
        public static List<string> Pool()
        {
            try
            {
                var store = LevelUpFactory._weaponStore;
                if (store == null) return null;
                var result = new List<string>(store.Count);
                int guard = store.Count + 1;
                for (var node = store.First; node != null && guard-- > 0; node = node.Next)
                    result.Add(node.Value.ToString());
                if (!_loggedPool)
                {
                    _loggedPool = true;
                    var idx = CatalogBuilder.Index;
                    int passives = 0;
                    if (idx != null) foreach (var id in result) if (idx.IsPassive(id)) passives++;
                    MelonLogger.Msg($"Run store: {result.Count} items ({passives} passives)");
                }
                return result;
            }
            catch (Exception ex)
            {
                MelonLogger.Warning("Couldn't read the run's item store: " + ex.Message);
                return null;
            }
        }

        public static void NewRun() => _loggedPool = false;
    }
}
