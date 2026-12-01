using System.Collections.Generic;

// Weapons and passives lying on the stage. Picked up there, they don't take one of the level-up slots (with 6
// passives you can still pick up the stage's passives), so taking one as a new item at level-up wastes the slot.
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
    }
}
