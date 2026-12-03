using System.Collections.Generic;

// How good a choice is, from S to F, for the level-up cards, the Arma Dio / Candybox grid and the companion's Live tab.
// Shared by the mod and the app. Plain loops: the mod's build fails with CS0656 on some lambdas.
namespace EvolutionHelper.Shared
{
    /// <summary>
    /// S: a priority pick. A: moves an evolution forward and you'd hold every piece of it. B: moves an evolution
    /// forward, but a piece is still missing (for a passive, one it evolves with must be in your build already: with
    /// the DLCs nearly every passive is in some evolution, and one that pairs with nothing you have is no better than
    /// any other). C: a weapon that moves no evolution forward. D: anything else. F: there's a warning against taking
    /// it (lying on the stage, a slot something else still needs).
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

        public string Letter => Tier.ToString();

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

            // Best first: the first one you'd hold every piece of, else the closest.
            bool passive = idx.IsPassive(offered);
            string toward = null;
            foreach (var hint in EvolutionLogic.HintsFor(idx, offered, held, availability))
            {
                if (AllPieces(hint, onStage)) return new PickRating { Tier = PickTier.A, For = hint.View.Name };
                if (toward == null && (!passive || AnyPiece(hint, onStage))) toward = hint.View.Name;
            }
            if (toward != null) return new PickRating { Tier = PickTier.B, For = toward };
            return new PickRating { Tier = passive ? PickTier.D : PickTier.C };
        }

        /// <summary>Taking it, you'd hold every piece of the evolution (or could pick the rest up on the stage).</summary>
        private static bool AllPieces(OptionHint hint, ICollection<string> onStage)
        {
            foreach (var part in hint.Others)
                if (!Have(part, onStage)) return false;
            return true;
        }

        /// <summary>Another piece of the evolution is in your build already (or lying on the stage).</summary>
        private static bool AnyPiece(OptionHint hint, ICollection<string> onStage)
        {
            foreach (var part in hint.Others)
                if (Have(part, onStage)) return true;
            return false;
        }

        private static bool Have(Part part, ICollection<string> onStage) =>
            part.State != PartState.Missing || (onStage != null && onStage.Contains(part.Id));

        /// <summary>"PRIORITY PICK", "GREAT PICK", "GOOD PICK", "DECENT PICK", "NEUTRAL", "SKIP IT".</summary>
        public static string Label(PickTier tier)
        {
            switch (tier)
            {
                case PickTier.S: return "PRIORITY PICK";
                case PickTier.A: return "GREAT PICK";
                case PickTier.B: return "GOOD PICK";
                case PickTier.C: return "DECENT PICK";
                case PickTier.D: return "NEUTRAL";
                default: return "SKIP IT";
            }
        }

        /// <summary>
        /// One sentence for a tooltip: "A · Great pick: you'll have every piece of Bloody Tear." The F one is general:
        /// the warning itself says why.
        /// </summary>
        public string Sentence()
        {
            switch (Tier)
            {
                case PickTier.S: return "S · " + PriorityLogic.Label(For) + ".";
                case PickTier.A: return "A · Great pick: you'll have every piece of " + For + ".";
                case PickTier.B: return "B · Good pick: works toward " + For + " (a piece is still missing).";
                case PickTier.C: return "C · Decent pick: a weapon, though it doesn't move an evolution forward.";
                case PickTier.D: return "D · Neutral: doesn't move an evolution you've started forward.";
                default: return "F · Skip it: see the warning.";
            }
        }

        public bool Same(PickRating other) => other != null && other.Tier == Tier && other.For == For;
    }
}
