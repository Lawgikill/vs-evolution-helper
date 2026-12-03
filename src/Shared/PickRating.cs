using System.Collections.Generic;

// How good a choice is, best to worst, for the colour of the level-up cards, the Arma Dio / Candybox grid and the
// companion's Live tab (never shown as a grade).
// Shared by the mod and the app. Plain loops: the mod's build fails with CS0656 on some lambdas.
namespace EvolutionHelper.Shared
{
    /// <summary>
    /// How good a pick is, best first. Only for ordering and colour: it's never shown as a grade. S: a priority pick.
    /// A, B and C are another level of something you hold, which beats a new item: A, it moves an evolution forward and
    /// you hold every piece of it; B, it moves an evolution forward, but a piece is still missing; C, a weapon whose
    /// level moves no evolution forward. A new item is only an A when taking it makes an evolution ready for the next
    /// chest: every other piece in your inventory and done, and the item itself needing no more levels (Hollow Heart
    /// once Whip is at level 8; not a new Fire Wand, which still needs 8 levels). D: anything else, other new items
    /// included. On a page where nothing is above D (a level-up or the Arma Dio grid), a new item that would complete an
    /// evolution with what's in your inventory and what's lying on the stage is a C instead (see <see cref="OnPage"/>).
    /// F: there's a warning against taking it (lying on the stage, a slot something else still needs). Only evolutions
    /// whose other pieces can still show up this run count: one whose partner is locked moves nothing forward.
    /// </summary>
    public enum PickTier { S, A, B, C, D, F }

    public sealed class PickRating
    {
        public PickTier Tier { get; set; }

        /// <summary>
        /// S: why it's a priority pick (<see cref="PriorityLogic.Reason"/>: "" for the item itself, else the evolution's
        /// name, or for Arma Dio the passives it could give). A, B: the name of the evolution it moves forward (the closest, if several). Otherwise null.
        /// </summary>
        public string For { get; set; }

        /// <summary>A new item (D) that would complete an evolution with pieces in your inventory or lying on the stage
        /// (free to pick up): a C on a page with nothing better.</summary>
        public bool Completable { get; set; }

        /// <summary>
        /// Rates taking <paramref name="offered"/>. <paramref name="warned"/>: a warning applies (F). Items lying on the
        /// stage count as pieces you have (they're free to pick up); <paramref name="priorities"/> should be the picks
        /// that can still be made.
        /// </summary>
        public static PickRating Rate(CatalogIndex idx, string offered, IDictionary<string, HeldItem> held, ICollection<string> onStage,
                                      ICollection<string> priorities, Availability availability, bool warned)
        {
            if (warned) return new PickRating { Tier = PickTier.F };
            if (idx == null || offered == null) return new PickRating { Tier = PickTier.D };
            var reason = PriorityLogic.Reason(idx, priorities, offered, held);
            if (reason != null) return new PickRating { Tier = PickTier.S, For = reason };
            // Something you already hold comes before anything new, unless taking the new item makes an evolution
            // ready for the next chest (every other piece in your inventory and done, not just lying on the stage, and
            // the item itself needing no more levels).
            if (held == null || !held.ContainsKey(offered))
            {
                string completes = null;
                foreach (var hint in EvolutionLogic.HintsFor(idx, offered, held, availability))
                {
                    if (hint.Ready) return new PickRating { Tier = PickTier.A, For = hint.View.Name };
                    if (completes == null && AllPieces(hint, onStage)) completes = hint.View.Name;
                }
                return new PickRating { Tier = PickTier.D, For = completes, Completable = completes != null };
            }

            // Another level only moves an evolution forward when it needs this item maxed. Best first: the first one you
            // hold every piece of, else the closest. (HintsFor leaves out evolutions whose other pieces can't show up
            // this run: locked, banished, no slot left.)
            string toward = null;
            foreach (var hint in EvolutionLogic.HintsFor(idx, offered, held, availability))
            {
                if (AllPieces(hint, onStage)) return new PickRating { Tier = PickTier.A, For = hint.View.Name };
                if (toward == null) toward = hint.View.Name;
            }
            if (toward != null) return new PickRating { Tier = PickTier.B, For = toward };
            return new PickRating { Tier = idx.IsPassive(offered) ? PickTier.D : PickTier.C };
        }

        /// <summary>You hold every other piece of the evolution (or could pick the rest up on the stage).</summary>
        private static bool AllPieces(OptionHint hint, ICollection<string> onStage)
        {
            foreach (var part in hint.Others)
                if (!Have(part, onStage)) return false;
            return true;
        }

        private static bool Have(Part part, ICollection<string> onStage) =>
            part.State != PartState.Missing || (onStage != null && onStage.Contains(part.Id));

        public bool Same(PickRating other) => other != null && other.Tier == Tier && other.For == For && other.Completable == Completable;

        /// <summary>
        /// The tier among the other choices on the same page (a level-up, the Arma Dio grid): when none of them is above
        /// D (red ones don't count), a <see cref="Completable"/> new item is a C. <paramref name="nothingBetter"/> comes
        /// from <see cref="NothingAbovePlain"/>.
        /// </summary>
        public PickTier OnPage(bool nothingBetter) => nothingBetter && Tier == PickTier.D && Completable ? PickTier.C : Tier;

        /// <summary>No choice on the page is rated above D (S, A, B or C).</summary>
        public static bool NothingAbovePlain(IEnumerable<PickRating> page)
        {
            if (page == null) return true;
            foreach (var r in page)
                if (r != null && r.Tier < PickTier.D) return false;
            return true;
        }
    }
}
