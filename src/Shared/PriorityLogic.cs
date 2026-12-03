using System.Collections.Generic;

// "Priority picks": items and evolutions the player always wants. Shared by the mod (highlights the level-up card)
// and the app (marks the choice on the Live tab). Keep to APIs that exist in .NET Framework 4.8 too.
namespace EvolutionHelper.Shared
{
    /// <summary>
    /// The priority picks that can still be made this run (no slot missing for them), and with <see cref="All"/> the
    /// whole list: Arma Dio counts every pick, since it seems to give a passive even with every slot taken.
    /// </summary>
    public sealed class ReachablePicks : HashSet<string>
    {
        public ReachablePicks(IEnumerable<string> reachable, IEnumerable<string> all) : base(reachable)
        {
            All = new HashSet<string>(all);
        }

        public HashSet<string> All { get; }
    }

    public static class PriorityLogic
    {
        private static readonly Dictionary<string, HeldItem> NoneHeld = new Dictionary<string, HeldItem>();

        /// <summary>Arma Dio: taking it lets you choose any passive.</summary>
        public const string ArmaDio = "ARMADIO";

        /// <summary>
        /// Whether taking <paramref name="offered"/> is a priority pick: null if not, "" if the item itself is one, or the
        /// name of the priority evolution it's an ingredient of. An evolution's ingredients count while they still move
        /// it forward (missing, or held but not yet at the max level it needs) and until it has been made. Evolutions
        /// made from other evolutions pass this on to the ingredients of those. Arma Dio (choose any passive) is one
        /// while a passive would be one if it were offered: then the reason is that passive's name.
        /// </summary>
        public static string Reason(CatalogIndex idx, ICollection<string> priorities, string offered, IDictionary<string, HeldItem> held)
        {
            if (idx == null || priorities == null || offered == null) return null;
            if (priorities.Contains(offered)) return "";
            held = held ?? NoneHeld;
            if (offered == ArmaDio)
            {
                // Out of reach or not: Arma Dio gives a passive anyway.
                var all = priorities is ReachablePicks reachable ? reachable.All : priorities;
                if (all.Contains(offered)) return "";
                return all.Count == 0 ? null : AnyPassive(idx, all, held, EvolutionLogic.CompletedResults(idx, held));
            }
            if (priorities.Count == 0) return null;
            return ForEvolution(idx, priorities, offered, held, EvolutionLogic.CompletedResults(idx, held));
        }

        /// <summary>
        /// Arma Dio lets you choose any passive: the passives that would be priority picks if a level-up offered them
        /// (held ones too, until they're maxed; lying on the stage, banished or locked, they still count), as "Crown",
        /// "Crown or Spinach", "Crown, Spinach +1 more"; null if there are none.
        /// </summary>
        private static string AnyPassive(CatalogIndex idx, ICollection<string> priorities, IDictionary<string, HeldItem> held, HashSet<string> completed)
        {
            var names = new List<string>();
            foreach (var item in idx.Catalog.Items)
            {
                if (item == null || item.Id == null || !item.Passive || item.Evolved || idx.IsResult(item.Id)) continue;
                if (held.TryGetValue(item.Id, out var h) && (h.IsMax || (h.MaxLevel > 0 && h.Level >= h.MaxLevel))) continue; // can't be offered
                bool wanted = priorities.Contains(item.Id) || ForEvolution(idx, priorities, item.Id, held, completed) != null;
                var name = idx.NameOf(item.Id);
                if (wanted && !names.Contains(name)) names.Add(name);
            }
            if (names.Count == 0) return null;
            if (names.Count == 1) return names[0];
            if (names.Count == 2) return names[0] + " or " + names[1];
            return names[0] + ", " + names[1] + " +" + (names.Count - 2) + " more";
        }

        /// <summary>The priority evolution <paramref name="offered"/> still moves forward (its name), or null.</summary>
        private static string ForEvolution(CatalogIndex idx, ICollection<string> priorities, string offered, IDictionary<string, HeldItem> held,
                                           HashSet<string> completed)
        {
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
