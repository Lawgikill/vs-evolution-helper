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
    /// level moves no evolution forward. A new item is only an A when every other piece of an evolution is in your
    /// inventory and done (Hollow Heart once Whip is at level 8). D: anything else, other new items included.
    /// F: there's a warning against taking it (lying on the stage, a slot something else still needs). Only evolutions
    /// whose other pieces can still show up this run count: one whose partner is locked moves nothing forward.
    /// </summary>
    public enum PickTier { S, A, B, C, D, F }

    public sealed class PickRating
    {
        public PickTier Tier { get; set; }

        /// <summary>
        /// S: why it's a priority pick (<see cref="PriorityLogic.Reason"/>: "" for the item itself, else the evolution's
        /// name). A, B: the name of the evolution it moves forward (the closest, if several). Otherwise null.
        /// </summary>
        public string For { get; set; }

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
            // Something you already hold comes before anything new, unless the new item finishes a set: every other
            // piece in your inventory and at the level it needs (not just lying on the stage).
            if (held == null || !held.ContainsKey(offered))
            {
                foreach (var hint in EvolutionLogic.HintsFor(idx, offered, held, availability))
                    if (AllDone(hint)) return new PickRating { Tier = PickTier.A, For = hint.View.Name };
                return new PickRating { Tier = PickTier.D };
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

        /// <summary>Every other piece is in your inventory, maxed where the evolution needs it maxed.</summary>
        private static bool AllDone(OptionHint hint)
        {
            foreach (var part in hint.Others)
                if (part.State != PartState.Done) return false;
            return true;
        }

        private static bool Have(Part part, ICollection<string> onStage) =>
            part.State != PartState.Missing || (onStage != null && onStage.Contains(part.Id));

        public bool Same(PickRating other) => other != null && other.Tier == Tier && other.For == For;
    }
}
