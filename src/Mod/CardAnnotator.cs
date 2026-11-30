using System;
using System.Collections.Generic;
using System.Linq;
using Il2CppTMPro;
using Il2CppVampireSurvivors;
using Il2CppVampireSurvivors.Data;
using Il2CppVampireSurvivors.Framework;
using MelonLoader;

namespace EvolutionHelper
{
    /// <summary>
    /// Tracks the options on the level-up screen and adds evolution hints under their descriptions.
    /// The description keeps the size the game gives it; hints are added only as far as they fit
    /// (up to <see cref="Mod.CardLines"/> lines, then "+N more"). They are re-applied every frame while the page
    /// is open in case the game rewrites the text.
    /// </summary>
    internal static class CardAnnotator
    {
        private const string Marker = "<link=\"evohelper\">";
        /// <summary>Line height for hint lines, in % of the font's (the card's line spacing still applies on top).</summary>
        internal static int HintLineHeight = 130;

        private sealed class Card
        {
            public LevelUpItemUI Ui;
            public int Index;
            public string Offered;
            public List<string> Lines;
        }

        /// <summary>How the game had sized a description before we touched it.</summary>
        private sealed class Sizing
        {
            public bool AutoSize;
            public float FontSize;
            public TMP_SpriteAsset SpriteAsset;
        }

        private static readonly Dictionary<IntPtr, Card> Cards = new();
        private static readonly Dictionary<IntPtr, Sizing> Original = new(); // grows by one entry per card object
        private static bool _loggedError;
        private static int _cardsLogged;
        private static int _previewLogged;

        public static void OnCardFilled(LevelUpItemUI ui, WeaponType type, int index)
        {
            if (ui == null) return;
            var id = type.ToString();
            List<string> lines = null;
            if (Mod.AnnotateCards.Value)
            {
                var idx = CatalogBuilder.EnsureBuilt();
                var player = ui._page != null ? ui._page.GetCharacterControllingUi() : null;
                if (player == null) player = GameState.MainPlayer();
                var held = GameState.HeldMap(player);
                var onScreen = OfferedIds();
                onScreen.Add(id);
                lines = RichText.CardLines(idx, id, held, GameState.AvailabilityNow(idx, held, onScreen));
            }
            var card = new Card { Ui = ui, Index = index, Offered = id, Lines = lines };
            Cards[ui.Pointer] = card;
            RestoreSizing(ui._Description);
            if (lines != null && lines.Count > 0) Apply(ui._Description, lines);
        }

        /// <summary>The card now shows something that isn't a weapon or passive (gold, chicken, limit break).</summary>
        public static void Forget(LevelUpItemUI ui)
        {
            if (ui == null) return;
            Cards.Remove(ui.Pointer);
            RestoreSizing(ui._Description);
        }

        public static List<string> OfferedIds() =>
            Cards.Values.Where(Alive).OrderBy(c => c.Index).Select(c => c.Offered).ToList();

        private static bool Alive(Card c) => c.Ui != null && !c.Ui.WasCollected;

        /// <summary>
        /// Appends as many hint lines as fit at the description's normal size. Also used by the card preview.
        /// </summary>
        public static void Apply(TMP_Text tmp, List<string> lines, bool preview = false)
        {
            if (tmp == null || lines == null || lines.Count == 0) return;
            var text = tmp.text ?? string.Empty;
            if (text.Contains(Marker)) return;

            var description = text.TrimEnd();
            var key = tmp.Pointer;
            if (!Original.ContainsKey(key)) Original[key] = new Sizing { AutoSize = tmp.enableAutoSizing, FontSize = tmp.fontSize, SpriteAsset = tmp.spriteAsset };
            if (IconAtlas.Primary != null) tmp.spriteAsset = IconAtlas.Primary; // so <sprite name="…"> finds item icons

            // Let the game's auto-size pick the size for the description alone, then freeze it so hints can't shrink it.
            tmp.text = description;
            tmp.ForceMeshUpdate(false, false);
            float size = tmp.fontSize;
            tmp.enableAutoSizing = false;
            tmp.fontSize = size;

            var area = tmp.rectTransform.rect;
            string Compose(int shown, bool moreInline, int sizePercent = 85)
            {
                var block = lines.Take(shown).ToList();
                int hidden = lines.Count - shown;
                if (hidden > 0)
                {
                    var more = $"<color={RichText.CardGrey}>+{hidden} more</color>";
                    if (moreInline) block[block.Count - 1] += "  " + more;
                    else block.Add(more);
                }
                // The card's own line spacing is very tight; hint lines (and the gap above them) get a little more air.
                return description + $"<line-height={HintLineHeight}%>\n" + Marker + $"<size={sizePercent}%>" + string.Join("\n", block)
                       + "</size></link></line-height>";
            }
            // Measured by laying the candidate out in the real text box: TMP's preferred-height estimate runs high
            // (it said "doesn't fit" for text that renders inside the box).
            bool Fits(string candidate)
            {
                tmp.text = candidate;
                tmp.ForceMeshUpdate(false, false);
                return !tmp.isTextOverflowing;
            }

            // As many lines as fit (up to the setting), with "+N more" on its own line or, if that doesn't fit, at the
            // end of the last line. If not even one line fits, only the hint gets smaller: the game's description always
            // keeps its size. (Handing the card back to the game's auto-size made hint lines vanish in real cards.)
            string chosen = null;
            int shownLines = 0;
            for (int shown = Math.Min(Math.Max(1, Mod.CardLines.Value), lines.Count); shown >= 1 && chosen == null; shown--)
            {
                foreach (var inline in new[] { false, true })
                {
                    if (inline && shown == lines.Count) break; // nothing hidden, so no "+N more" to move
                    var candidate = Compose(shown, inline);
                    if (Fits(candidate)) { chosen = candidate; shownLines = shown; break; }
                }
            }
            bool fits = chosen != null;
            if (!fits)
            {
                shownLines = 1;
                chosen = Compose(1, moreInline: true, sizePercent: 70);
                fits = Fits(chosen); // shown regardless; logged for diagnostics
            }
            tmp.text = chosen;

            // Diagnostics for the first few cards of each kind per session (the real card's text box is the reference).
            int logged = preview ? _previewLogged++ : _cardsLogged++;
            if (logged < 4)
            {
                tmp.ForceMeshUpdate(false, false);
                var tag = preview ? "preview" : "card";
                MelonLogger.Msg($"[{tag}] area {area.width:0.#}x{area.height:0.#} size {size:0.#} auto {Original[key].AutoSize} " +
                                $"({tmp.fontSizeMin:0.#}-{tmp.fontSizeMax:0.#}) overflow {tmp.overflowMode} align {tmp.alignment} " +
                                $"wrap {tmp.textWrappingMode} maxLines {tmp.maxVisibleLines} maxChars {tmp.maxVisibleCharacters} " +
                                $"page {tmp.pageToDisplay} linked {tmp.linkedTextComponent != null} overrideColors {tmp.overrideColorTags} " +
                                $"lineSpacing {tmp.lineSpacing} paragraphSpacing {tmp.paragraphSpacing} canvas {tmp.canvas?.scaleFactor:0.##} " +
                                $"margin {tmp.margin} material '{tmp.fontSharedMaterial?.name}' shader '{tmp.fontSharedMaterial?.shader?.name}' " +
                                $"color {tmp.color} gradient {tmp.enableVertexGradient} " +
                                $"=> {shownLines}/{lines.Count} lines, fits {fits}, rendered lines {tmp.textInfo?.lineCount}, " +
                                $"overflowing {tmp.isTextOverflowing}, truncated {tmp.isTextTruncated}");
                MelonLogger.Msg($"[{tag}] text: {chosen.Replace("\n", "\\n")}");
            }
        }

        private static void RestoreSizing(TMP_Text tmp)
        {
            if (tmp == null || !Original.TryGetValue(tmp.Pointer, out var s)) return;
            tmp.enableAutoSizing = s.AutoSize;
            tmp.fontSize = s.FontSize;
            tmp.spriteAsset = s.SpriteAsset;
        }

        public static void LateUpdate()
        {
            if (Cards.Count == 0) return;
            try
            {
                var gm = GM.Core;
                if (gm == null || !gm.IsLevelUpPageOpen) { Cards.Clear(); return; }
                List<IntPtr> dead = null;
                foreach (var (ptr, card) in Cards)
                {
                    if (!Alive(card)) { (dead ??= new()).Add(ptr); continue; }
                    var tmp = card.Ui._Description;
                    if (card.Lines == null || card.Lines.Count == 0 || tmp == null) continue;
                    if ((tmp.text ?? string.Empty).Contains(Marker)) continue;
                    // The game rewrote the description: give it back its own sizing, then add the hints again.
                    RestoreSizing(tmp);
                    Apply(tmp, card.Lines);
                }
                if (dead != null) foreach (var p in dead) Cards.Remove(p);
            }
            catch (Exception ex)
            {
                Cards.Clear();
                LogOnce("Card annotation refresh failed: " + ex.Message);
            }
        }

        public static void LogOnce(string message)
        {
            if (_loggedError) return;
            _loggedError = true;
            MelonLogger.Warning(message);
        }
    }
}
