using System.Collections.Generic;
using System.Linq;
using EvolutionHelper.Shared;
using VSEvolutionHelper.Core;

namespace VSEvolutionHelper.UI
{
    /// <summary>
    /// Warnings about items sealed in the game's Collection (from the save, via the mod): the selected character's sealed
    /// starting weapon, and priority picks that sealed items keep you from getting, in any list.
    /// </summary>
    internal static class SealedNotes
    {
        /// <summary>Sealed in the save, or empty if unknown (older mod, or the game hasn't run yet).</summary>
        public static HashSet<string> Sealed(Session session) => new HashSet<string>(session?.Progress?.Sealed ?? new List<string>());

        /// <summary>What keeps <paramref name="pick"/> from being had (sealed items), or an empty list.</summary>
        public static List<string> Blocking(Session session, string pick) => SealedLogic.Blocking(session?.Index, pick, Sealed(session));

        /// <summary>The warning lines, or none.</summary>
        public static List<string> Lines(Session session)
        {
            var lines = new List<string>();
            var sealedIds = Sealed(session);
            if (sealedIds.Count == 0) return lines;
            var idx = session.Index;

            // The character selected in the game: its starting weapon.
            var charId = session.Progress?.SelectedCharacter;
            var character = session.Unlocks?.Characters?.FirstOrDefault(c => c?.Id == charId);
            var weapon = character?.StartingWeapon;
            if (weapon != null && sealedIds.Contains(weapon))
                lines.Add($"{character.Name ?? CatalogIndex.Prettify(charId)}'s starting weapon, {Name(idx, weapon)}, is sealed.");

            // Priority picks, in every list: the default ones and each stage profile.
            var lists = new List<KeyValuePair<string, IReadOnlyList<string>>> { new KeyValuePair<string, IReadOnlyList<string>>(null, PriorityStore.IdsOf(null)) };
            foreach (var p in PriorityStore.Profiles) lists.Add(new KeyValuePair<string, IReadOnlyList<string>>(p, PriorityStore.IdsOf(p)));
            var picks = SealedLogic.Picks(idx, lists.SelectMany(l => l.Value), sealedIds);
            foreach (var p in picks)
            {
                var where = lists.Where(l => l.Value.Contains(p.Pick)).Select(l => l.Key).ToList();
                var inProfiles = where.Contains(null) ? "" // in the default picks: that says enough
                    : " (" + string.Join(", ", where.Select(s => StageProfiles.Name(session, s))) + " profile" + (where.Count > 1 ? "s" : "") + ")";
                bool itself = p.Sealed.Count == 1 && p.Sealed[0] == p.Pick;
                lines.Add(itself
                    ? $"Priority pick {Name(idx, p.Pick)}{inProfiles} is sealed."
                    : $"Priority pick {Name(idx, p.Pick)}{inProfiles} can't be made: {string.Join(", ", p.Sealed.Select(s => Name(idx, s)))} {(p.Sealed.Count == 1 ? "is" : "are")} sealed.");
            }
            return lines;
        }

        private static string Name(CatalogIndex idx, string id) => idx?.NameOf(id) ?? CatalogIndex.Prettify(id);
    }
}
