using System.Collections.Generic;
using EvolutionHelper.Shared;

namespace VSEvolutionHelper.UI
{
    /// <summary>
    /// The weapons and passives lying on the stage in the current run (set by the Live tab from each update), so
    /// formulas can show a missing ingredient you can still pick up there in blue instead of red.
    /// </summary>
    internal static class StageItems
    {
        private static Dictionary<string, FloorItem> _current = new Dictionary<string, FloorItem>();

        public static void Set(IEnumerable<FloorItem> items)
        {
            var map = new Dictionary<string, FloorItem>();
            if (items != null)
                foreach (var f in items)
                    if (f?.Id != null && !map.ContainsKey(f.Id)) map[f.Id] = f;
            _current = map;
        }

        public static FloorItem Get(string id) => id != null && _current.TryGetValue(id, out var f) ? f : null;

        public static ICollection<string> Ids => _current.Keys;

        /// <summary>The hint's missing ingredients can all be picked up on the stage (and there is at least one).</summary>
        public static bool CompletesWithStage(OptionHint hint)
        {
            if (hint == null || hint.Completes) return false;
            bool any = false;
            foreach (var p in hint.Others)
            {
                if (p.State != PartState.Missing) continue;
                if (Get(p.Id) == null) return false;
                any = true;
            }
            return any;
        }
    }
}
