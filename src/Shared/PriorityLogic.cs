using System.Collections.Generic;

// "Priority picks": items and evolutions the player always wants. Shared by the mod (highlights the level-up card)
// and the app (marks the choice on the Live tab). Keep to APIs that exist in .NET Framework 4.8 too.
namespace EvolutionHelper.Shared
{
    public static class PriorityLogic
    {
        private static readonly Dictionary<string, HeldItem> NoneHeld = new Dictionary<string, HeldItem>();

        /// <summary>
        /// Whether taking <paramref name="offered"/> is a priority pick: null if not, "" if the item itself is one, or the
        /// name of the priority evolution it's an ingredient of. An evolution's ingredients count while they still move
        /// it forward (missing, or held but not yet at the max level it needs) and until it has been made. Evolutions
        /// made from other evolutions pass this on to the ingredients of those.
        /// </summary>
        public static string Reason(CatalogIndex idx, ICollection<string> priorities, string offered, IDictionary<string, HeldItem> held)
        {
            if (idx == null || priorities == null || priorities.Count == 0 || offered == null) return null;
            if (priorities.Contains(offered)) return "";
            held = held ?? NoneHeld;
            var completed = EvolutionLogic.CompletedResults(idx, held);
            bool have = held.TryGetValue(offered, out var current);

            foreach (var root in priorities)
            {
                if (root == null || !idx.IsResult(root)) continue;
                var seen = new HashSet<string>();
                var queue = new Queue<string>();
                queue.Enqueue(root);
                while (queue.Count > 0)
                {
                    var result = queue.Dequeue();
                    if (completed.Contains(result) || held.ContainsKey(result) || !seen.Add(result)) continue;
                    foreach (var r in idx.RecipesProducing(result))
                        foreach (var ing in r.Ingredients)
                        {
                            if (ing == offered)
                            {
                                if (!have || (r.NeedMax.Contains(ing) && !current.IsMax)) return idx.NameOf(root);
                            }
                            else if (idx.IsResult(ing)) queue.Enqueue(ing);
                        }
                }
            }
            return null;
        }

        /// <summary>A short label for the reason: "Priority pick" or "Priority pick for Bloody Tear".</summary>
        public static string Label(string reason) =>
            reason == null ? null : reason.Length == 0 ? "Priority pick" : "Priority pick for " + reason;
    }
}
