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
        private static Dictionary<string, int> _copies = new Dictionary<string, int>();

        public static void Set(IEnumerable<FloorItem> items)
        {
            var map = new Dictionary<string, FloorItem>();
            var copies = new Dictionary<string, int>();
            if (items != null)
                foreach (var f in items)
                {
                    if (f?.Id == null) continue;
                    if (!map.ContainsKey(f.Id)) map[f.Id] = f;
                    copies[f.Id] = copies.TryGetValue(f.Id, out var n) ? n + 1 : 1;
                }
            _current = map;
            _copies = copies;
        }

        public static FloorItem Get(string id) => id != null && _current.TryGetValue(id, out var f) ? f : null;

        /// <summary>How many of <paramref name="id"/> are lying on the stage.</summary>
        public static int Copies(string id) => id != null && _copies.TryGetValue(id, out var n) ? n : 0;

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
