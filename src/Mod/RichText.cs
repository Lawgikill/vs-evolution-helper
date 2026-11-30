using System.Collections.Generic;
using System.Linq;
using EvolutionHelper.Shared;

namespace EvolutionHelper
{
    /// <summary>Rich-text rendering (works in both IMGUI and TextMeshPro) of the shared evolution logic.</summary>
    internal static class RichText
    {
        public const string Gold = "#FFD24A";
        public const string Green = "#6BE36B";
        public const string Yellow = "#F2E35C";
        public const string Red = "#FF6B6B";
        public const string Grey = "#A8A8A8";

        public static string Part(Part p)
        {
            switch (p.State)
            {
                case PartState.Done: return $"<color={Green}>{p.Name}</color>";
                case PartState.NeedsLevels:
                    var lv = p.Level > 0 && p.MaxLevel > 0 ? $" {p.Level}/{p.MaxLevel}" : " (max it)";
                    return $"<color={Yellow}>{p.Name}{lv}</color>";
                default: return $"<color={Red}>{p.Name}</color>";
            }
        }

        public static List<string> OverlayLines(CatalogIndex idx, Dictionary<string, HeldItem> held, int maxRows, Availability availability = null)
        {
            var lines = new List<string>();
            if (idx == null) { lines.Add($"<color={Grey}>Reading game data…</color>"); return lines; }

            var rows = EvolutionLogic.InReach(idx, held, availability);
            if (rows.Count == 0) { lines.Add($"<color={Grey}>No evolutions in reach yet.</color>"); return lines; }

            foreach (var v in rows.Take(maxRows))
            {
                var head = v.Ready
                    ? $"<color={Gold}><b>{v.Name}</b></color> <color={Gold}>READY</color>"
                    : $"<b>{v.Name}</b>";
                lines.Add($"{head} = {string.Join(" + ", v.Parts.Select(Part))}");
            }
            if (rows.Count > maxRows) lines.Add($"<color={Grey}>…and {rows.Count - maxRows} more</color>");
            return lines;
        }

        // Level-up cards have a light grey background with dark text, so they get darker shades than the overlay.
        public const string CardGold = "#7A4800";
        public const string CardGreen = "#17631A";
        public const string CardYellow = "#7A5F00";
        public const string CardRed = "#A01818";
        public const string CardGrey = "#33333C";

        /// <summary>
        /// One line per evolution this level-up choice moves forward, best first:
        ///   Ready to evolve -> Bloody Tear
        ///   Max Whip to Level 8 -> Bloody Tear
        ///   Empty Tome + Globus -> Nitesco          (other ingredients coloured: have / needs levels / missing)
        /// </summary>
        public static List<string> CardLines(CatalogIndex idx, string offered, Dictionary<string, HeldItem> held, Availability availability = null)
        {
            var lines = new List<string>();
            if (idx == null) return lines;
            foreach (var h in EvolutionLogic.HintsFor(idx, offered, held, availability))
            {
                var result = h.View.Name + IconAtlas.Tag(h.View.Recipe.Result);
                if (h.Ready)
                {
                    lines.Add($"<color={CardGold}>Ready to evolve -> {result}</color>");
                }
                else if (h.Completes)
                {
                    var maxes = string.Join(", ", h.StillLeveling.Select(p =>
                        p.Name + IconAtlas.Tag(p.Id) + (p.MaxLevel > 1 ? $" to Level {p.MaxLevel}" : "")));
                    lines.Add($"<color={CardGold}>Max {maxes} -> {result}</color>");
                }
                else
                {
                    var parts = new List<string> { h.Offered.Name + IconAtlas.Tag(h.Offered.Id) };
                    parts.AddRange(h.Others.Select(p => $"<color={CardColor(p.State)}>{p.Name}</color>{IconAtlas.Tag(p.Id)}"));
                    lines.Add($"{string.Join(" + ", parts)} -> {result}");
                }
            }
            return lines;
        }

        private static string CardColor(PartState state) =>
            state == PartState.Done ? CardGreen : state == PartState.NeedsLevels ? CardYellow : CardRed;
    }
}
