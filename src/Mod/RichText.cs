using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using EvolutionHelper.Shared;

namespace EvolutionHelper
{
    /// <summary>TextMeshPro rich text for the hints on the game's cards, from the shared evolution logic.</summary>
    internal static class RichText
    {
        public const string Gold = "#FFD24A";
        public const string Green = "#6BE36B";
        public const string Yellow = "#F2E35C";
        public const string Red = "#FF6B6B";
        public const string Grey = "#A8A8A8";

        // Level-up cards have a light grey background with dark text, so they get darker shades than the overlay.
        public const string CardGold = "#7A4800";
        public const string CardGreen = "#17631A";
        public const string CardYellow = "#7A5F00";
        public const string CardRed = "#A01818";
        public const string CardGrey = "#33333C";
        /// <summary>Missing, but lying on the stage: pick it up there.</summary>
        public const string CardBlue = "#0B4A9E";
        /// <summary>B tier ("GOOD PICK") on the card's light text area.</summary>
        public const string CardPurple = "#5A2A9E";
        public const string Blue = "#6CC4FF";

        /// <summary>One item in a card formula: icon, name, a suffix that must stay visible ("5/8", "\u00B7 max") and a colour.</summary>
        internal sealed class CardCell
        {
            public string Icon = "";   // "<sprite \u2026> " or empty
            public string Name;
            public string Suffix = "";
            public string Color;       // null = the card's own text colour
        }

        /// <summary>One evolution as a formula: ingredients\u2026 then the result (the last cell).</summary>
        internal sealed class CardHint
        {
            public List<CardCell> Cells = new List<CardCell>();
        }

        /// <summary>The card's text box, measured once per card: per-point widths, so they scale with the hint size.</summary>
        internal sealed class CardMetrics
        {
            public float BoxWidth;
            public float CharPerPt;   // the card font is monospaced (Courier)
            public float IconPerPt;   // a sprite plus the space after it
            public string Ellipsis = "\u2026";
        }

        /// <summary>
        /// One formula per evolution this level-up choice moves forward, best first, like the companion:
        ///   [icon] Whip 5/8 + [icon] Hollow Heart = [icon] Bloody Tear
        /// The choice is plain (yellow with its level if held), other ingredients green / yellow / red, the result
        /// gold when this pick gives you every ingredient.
        /// </summary>
        public static List<CardHint> CardLines(CatalogIndex idx, string offered, Dictionary<string, HeldItem> held, Availability availability = null,
                                               ICollection<string> onStage = null)
        {
            var hints = new List<CardHint>();
            if (idx == null) return hints;
            foreach (var h in EvolutionLogic.HintsFor(idx, offered, held, availability))
            {
                var hint = new CardHint();
                hint.Cells.Add(CardItem(h.Offered, isChoice: true, onStage));
                foreach (var p in h.Others) hint.Cells.Add(CardItem(p, isChoice: false, onStage));
                hint.Cells.Add(new CardCell
                {
                    Icon = Icon(h.View.Recipe.Result), Name = h.View.Name, Color = h.Completes ? CardGold : null,
                });
                hints.Add(hint);
            }
            return hints;
        }

        /// <summary>
        /// Lays a formula out in fixed columns, like the companion's same-width boxes: each item starts at the same
        /// place on every card, with "+" / "=" centred in the gaps. Names too long for their column are cut with "\u2026".
        /// </summary>
        public static string FormatCard(CardHint hint, float size, CardMetrics m)
        {
            int n = hint.Cells.Count;
            float gap = n >= 4 ? 3f : 4f;                       // % of the box between columns
            float slot = (100f - (n - 1) * gap) / n;            // % of the box per item
            float charPct = m.CharPerPt * size / m.BoxWidth * 100f;
            var sb = new StringBuilder();
            for (int i = 0; i < n; i++)
            {
                float start = i * (slot + gap);
                if (i > 0)
                {
                    sb.Append($"<pos={Pct(start - gap / 2 - charPct / 2)}%>{(i == n - 1 ? "=" : "+")}");
                    sb.Append($"<pos={Pct(start)}%>");
                }
                sb.Append(CellText(hint.Cells[i], slot / 100f * m.BoxWidth, size, m));
            }
            return sb.ToString();
        }

        private static string CellText(CardCell c, float width, float size, CardMetrics m)
        {
            float avail = width - (c.Icon.Length > 0 ? m.IconPerPt * size : 0) - m.CharPerPt * size * 0.5f; // half a char of slack
            int maxChars = Math.Max(1, (int)(avail / (m.CharPerPt * size)));
            var text = c.Name + c.Suffix;
            if (text.Length > maxChars)
            {
                int keep = maxChars - c.Suffix.Length - m.Ellipsis.Length;
                text = keep >= 3
                    ? c.Name.Substring(0, keep).TrimEnd() + m.Ellipsis + c.Suffix
                    : c.Name.Substring(0, Math.Max(1, Math.Min(c.Name.Length, maxChars - m.Ellipsis.Length))).TrimEnd() + m.Ellipsis;
            }
            text = c.Icon + text;
            return c.Color == null ? text : $"<color={c.Color}>{text}</color>";
        }

        /// <summary>
        /// The best formula, short, for the small cells of the Arma Dio / Candybox grid: the other ingredients and the
        /// result, "+ Whip 1/8 = Bloody Tear", in the bright colours (those cells have white text on grey), with
        /// "+N" when the choice moves more evolutions forward. Null when it moves none.
        /// </summary>
        public static string CompactHint(List<CardHint> hints, bool resultOnly = false)
        {
            if (hints == null || hints.Count == 0) return null;
            var cells = hints[0].Cells;
            if (cells.Count < 2) return null;
            var sb = new StringBuilder();
            if (!resultOnly)
                for (int i = 1; i < cells.Count - 1; i++) sb.Append("+ ").Append(Bright(cells[i])).Append(' ');
            sb.Append("= ").Append(Bright(cells[cells.Count - 1]));
            if (hints.Count > 1) sb.Append($" <color={Grey}>+{hints.Count - 1}</color>");
            return sb.ToString();
        }

        private static string Bright(CardCell c)
        {
            var text = c.Icon + c.Name + c.Suffix;
            string color = c.Color == CardGreen ? Green : c.Color == CardYellow ? Yellow : c.Color == CardRed ? Red
                         : c.Color == CardGold ? Gold : c.Color == CardBlue ? Blue : null;
            return color == null ? text : $"<color={color}>{text}</color>";
        }

        /// <summary>How much of its opacity a warned card's text keeps (hex alpha, as TMP's &lt;alpha&gt; takes it).</summary>
        public const string FadedAlpha = "66";

        private static readonly Regex HexColor = new Regex("<color=(#[0-9A-Fa-f]{6})>", RegexOptions.Compiled);

        /// <summary>
        /// Greys out rich text: all of it at <paramref name="alpha"/> opacity, coloured parts included (#RRGGBB colours
        /// get the alpha added; TMP's &lt;alpha&gt; only lasts until the next &lt;/color&gt;, so it's set again after
        /// each). Full opacity again after it.
        /// </summary>
        public static string Fade(string rich, string alpha = FadedAlpha)
        {
            if (string.IsNullOrEmpty(rich)) return rich;
            var s = HexColor.Replace(rich, "<color=${1}" + alpha + ">"); // ${1}: "$166" would mean group 166
            s = s.Replace("</color>", "</color><alpha=#" + alpha + ">");
            return "<alpha=#" + alpha + ">" + s + "<alpha=#FF>";
        }

        private static string Pct(float v) => Math.Max(0f, v).ToString("0.##", CultureInfo.InvariantCulture);

        private static string Icon(string id)
        {
            var tag = IconAtlas.Tag(id).Trim();
            return tag.Length == 0 ? "" : tag + " ";
        }

        /// <summary>One ingredient like the companion's boxes: the choice itself plain (or with its level if held),
        /// others green (have) / yellow with level (needs levels) / red with "max" if it must be maxed (missing).</summary>
        private static CardCell CardItem(Part p, bool isChoice, ICollection<string> onStage)
        {
            var cell = new CardCell { Icon = Icon(p.Id), Name = p.Name };
            switch (p.State)
            {
                case PartState.Done:
                    if (!isChoice) cell.Color = CardGreen;
                    break;
                case PartState.NeedsLevels:
                    cell.Color = CardYellow;
                    if (p.Level > 0 && p.MaxLevel > 0) cell.Suffix = $" {p.Level}/{p.MaxLevel}";
                    break;
                default:
                    if (isChoice) break;
                    // Missing, but lying on the stage: blue, you can pick it up there.
                    cell.Color = onStage != null && onStage.Contains(p.Id) ? CardBlue : CardRed;
                    if (p.NeedsMax) cell.Suffix = " \u00B7 max";
                    break;
            }
            return cell;
        }
    }
}
