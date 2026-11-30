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

        public static List<string> OverlayLines(CatalogIndex idx, Dictionary<string, HeldItem> held, int maxRows)
        {
            var lines = new List<string>();
            if (idx == null) { lines.Add($"<color={Grey}>Reading game data…</color>"); return lines; }

            var rows = EvolutionLogic.InReach(idx, held);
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

        /// <summary>Short hint for a level-up option, or null if it feeds no evolution.</summary>
        public static string CardHint(CatalogIndex idx, string offered, Dictionary<string, HeldItem> held, int maxLines)
        {
            if (idx == null) return null;
            var hints = EvolutionLogic.HintsFor(idx, offered, held);
            if (hints.Count == 0) return null;

            var lines = new List<string>();
            foreach (var h in hints.Take(maxLines))
            {
                if (h.Completes)
                {
                    var line = $"<color={Gold}>>> Completes {h.View.Name}</color>";
                    if (h.StillLeveling.Count > 0) line += $" <color={Grey}>(max {string.Join(", ", h.StillLeveling)})</color>";
                    lines.Add(line);
                }
                else
                {
                    lines.Add($"-> {h.View.Name}: {string.Join(" + ", h.Others.Select(Part))}");
                }
            }
            if (hints.Count > maxLines) lines.Add($"<color={Grey}>+{hints.Count - maxLines} more</color>");
            return string.Join("\n", lines);
        }
    }
}
