using System.Collections.Generic;

// Weapons and passives lying on the stage. Picked up there, they don't take one of the level-up slots (with 6
// passives you can still pick up the stage's passives), so taking one as a new item at level-up wastes the slot.
// Picking up one you hold gives it a level, and once it's maxed the copies still lying there vanish.
// Shared by the mod (the warning on level-up cards and the Arma Dio grid) and the app (the same on the Live tab).
namespace EvolutionHelper.Shared
{
    public static class FloorLogic
    {
        /// <summary>
        /// Whether to suggest not taking <paramref name="offered"/> here: it's lying on the stage, you don't have it yet
        /// (so it would take a new slot), and it isn't a priority pick (those are always worth taking).
        /// </summary>
        public static bool SuggestSkip(CatalogIndex idx, string offered, IDictionary<string, HeldItem> held,
                                       ICollection<string> onStage, ICollection<string> priorities)
        {
            if (offered == null || onStage == null || !onStage.Contains(offered)) return false;
            if (held != null && held.ContainsKey(offered)) return false;
            return PriorityLogic.Reason(idx, priorities, offered, held) == null;
        }

        /// <summary>
        /// Whether to suggest not taking another level of <paramref name="offered"/> here: you hold it, and the
        /// <paramref name="copies"/> lying on the stage (however far) already take it to its max level, so this level
        /// would be lost (at max the copies still lying there vanish). Not for a priority pick (gold wins). Weapons and
        /// passives alike.
        /// </summary>
        public static bool LevelWasted(CatalogIndex idx, string offered, IDictionary<string, HeldItem> held, int copies,
                                       ICollection<string> priorities)
        {
            if (idx == null || offered == null || held == null || copies <= 0) return false;
            if (!held.TryGetValue(offered, out var h) || h == null || h.IsMax) return false;
            int max = h.MaxLevel > 0 ? h.MaxLevel : idx.Item(offered)?.MaxLevel ?? 0;
            if (max <= 0 || h.Level >= max || h.Level + copies < max) return false;
            return PriorityLogic.Reason(idx, priorities, offered, held) == null;
        }
    }
}
