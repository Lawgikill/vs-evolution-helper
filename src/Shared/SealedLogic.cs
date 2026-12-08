using System.Collections.Generic;

namespace EvolutionHelper.Shared
{
    /// <summary>A priority pick that sealed items keep you from getting.</summary>
    public sealed class SealedPick
    {
        public string Pick { get; set; }
        /// <summary>What's sealed: the pick itself, or the ingredients that keep every recipe for it from being made.</summary>
        public List<string> Sealed { get; set; } = new List<string>();
    }

    /// <summary>
    /// Items sealed in the game's Collection never come up in a run. These warn about priority picks that can't be had
    /// because of that, and about a character's sealed starting weapon. (Plain loops: see PickRating.)
    /// </summary>
    public static class SealedLogic
    {
        /// <summary>
        /// The sealed items that keep you from getting <paramref name="pick"/>: the pick itself if it's sealed; for an
        /// evolution or union, the sealed ingredients, when every recipe for it needs one. Empty when it can be had.
        /// </summary>
        public static List<string> Blocking(CatalogIndex idx, string pick, ICollection<string> sealedIds) =>
            Blocking(idx, pick, sealedIds, 0);

        private static List<string> Blocking(CatalogIndex idx, string pick, ICollection<string> sealedIds, int depth)
        {
            var result = new List<string>();
            if (pick == null || sealedIds == null || sealedIds.Count == 0) return result;
            if (sealedIds.Contains(pick)) { result.Add(pick); return result; }
            if (idx == null || depth > 4) return result;
            var recipes = idx.RecipesProducing(pick);
            if (recipes.Count == 0) return result;
            var union = new List<string>();
            foreach (var r in recipes)
            {
                var blockers = new List<string>();
                foreach (var ing in r.Ingredients)
                    foreach (var b in Blocking(idx, ing, sealedIds, depth + 1))
                        if (!blockers.Contains(b)) blockers.Add(b);
                if (blockers.Count == 0) return result; // this recipe can still be made
                foreach (var b in blockers) if (!union.Contains(b)) union.Add(b);
            }
            return union;
        }

        /// <summary>The picks (in their order, each once) that sealed items keep you from getting.</summary>
        public static List<SealedPick> Picks(CatalogIndex idx, IEnumerable<string> picks, ICollection<string> sealedIds)
        {
            var result = new List<SealedPick>();
            if (picks == null || sealedIds == null || sealedIds.Count == 0) return result;
            var seen = new HashSet<string>();
            foreach (var p in picks)
            {
                if (p == null || !seen.Add(p)) continue;
                var blocking = Blocking(idx, p, sealedIds);
                if (blocking.Count > 0) result.Add(new SealedPick { Pick = p, Sealed = blocking });
            }
            return result;
        }

        /// <summary>"Crown" when the pick itself is sealed, else "Crimson Shroud (Laurel)".</summary>
        public static string Describe(CatalogIndex idx, SealedPick p)
        {
            string Name(string id) => idx?.NameOf(id) ?? CatalogIndex.Prettify(id);
            if (p.Sealed.Count == 1 && p.Sealed[0] == p.Pick) return Name(p.Pick);
            var names = new List<string>();
            foreach (var s in p.Sealed) names.Add(Name(s));
            return Name(p.Pick) + " (" + string.Join(", ", names) + ")";
        }

        /// <summary>One line: "Sealed priority picks: Crown, Crimson Shroud (Laurel)", or null if none.</summary>
        public static string PicksLine(CatalogIndex idx, List<SealedPick> picks)
        {
            if (picks == null || picks.Count == 0) return null;
            var parts = new List<string>();
            foreach (var p in picks) parts.Add(Describe(idx, p));
            return (picks.Count == 1 ? "Sealed priority pick: " : "Sealed priority picks: ") + string.Join(", ", parts);
        }
    }
}
