using System;
using System.Collections.Generic;
using System.Linq;
using EvolutionHelper.Shared;
using Il2CppTMPro;
using Il2CppVampireSurvivors;
using Il2CppVampireSurvivors.Data;
using Il2CppVampireSurvivors.Framework;
using MelonLoader;
using UnityEngine;
using CharacterController = Il2CppVampireSurvivors.Objects.Characters.CharacterController;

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
        internal const string Marker = "<link=\"evohelper\">";
        /// <summary>Line height for hint lines, in % of the hint text's (the card's line spacing still applies on top).</summary>
        internal static int HintLineHeight = 165;
        /// <summary>Hint text size on every card (the description's own size varies: the game shrinks long ones).</summary>
        private const float HintSize = 13f;
        /// <summary>Last resort when not even one hint line fits at <see cref="HintSize"/>.</summary>
        private const float SmallHintSize = 11f;

        private sealed class Card
        {
            public LevelUpItemUI Ui;
            public int Index;
            public string Offered;
            public List<RichText.CardHint> Lines;
            public string Description; // the game's own text, without hints
            /// <summary>Null, or why this is a priority pick ("" = the item itself, else the evolution it's for).</summary>
            public string Priority;
            /// <summary>How good a pick it is (null when cards aren't annotated): the card's colour.</summary>
            public PickRating Rating;
            /// <summary>The look it was given last (it depends on the other cards too, see <see cref="RefreshLooks"/>).</summary>
            public CardLook Look;
            /// <summary>A passive slot was free when the card was filled (or the limits weren't known).</summary>
            public bool PassiveSlotFree = true;
            public int PriorityVersion;
            /// <summary>Reasons not to take it (lying on the stage, a slot the priority picks need): the card is greyed
            /// out and pulses red, with the warning on top.</summary>
            public List<Advice.Warning> Warnings = new();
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
        /// <summary>Diagnostics logged so far, per kind of card ("card", "preview", "merchant").</summary>
        private static readonly Dictionary<string, int> _logged = new();
        private static int _measuresLogged;
        /// <summary>Some card on the open page couldn't show all its hints at full size: make the cards taller.
        /// Stays set until the page closes, so the layout doesn't flip back and forth.</summary>
        private static bool _pageNeedsRoom;

        private static string HintSizeTag(float size) =>
            $"<size={size.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)}>";

        public static void OnCardFilled(LevelUpItemUI ui, WeaponType type, int index)
        {
            if (ui == null) return;
            var id = type.ToString();
            List<RichText.CardHint> lines = null;
            string priority = null;
            PickRating rating = null;
            bool passiveSlotFree = true;
            var warnings = new List<Advice.Warning>();
            if (Mod.AnnotateCards.Value)
            {
                var idx = CatalogBuilder.EnsureBuilt();
                var player = PlayerFor(ui);
                var held = GameState.HeldMap(player);
                var onScreen = OfferedIds();
                onScreen.Add(id);
                var availability = GameState.AvailabilityNow(idx, held, onScreen);
                lines = RichText.CardLines(idx, id, held, availability, FloorItems.CurrentIds);
                var priorities = Advice.Priorities(idx, held, player);
                priority = PriorityLogic.Reason(idx, priorities, id, held);
                warnings = Advice.For(idx, id, held, player, priorities, availability);
                rating = PickRating.Rate(idx, id, held, FloorItems.CurrentIds, priorities, availability, warnings.Count > 0, Advice.Limits(player));
                passiveSlotFree = SlotLogic.Free(idx, held, Advice.Limits(player), true) != 0;
            }
            var card = new Card
            {
                Ui = ui, Index = index, Offered = id, Lines = lines, Description = ui._Description?.text,
                Priority = priority, Rating = rating, PassiveSlotFree = passiveSlotFree, PriorityVersion = PriorityPicks.Version, Warnings = warnings,
            };
            Cards[ui.Pointer] = card;
            RestoreSizing(ui._Description);
            if (HasText(card) && !Apply(ui._Description, lines, priority: priority, warnings: warnings)) _pageNeedsRoom = true;
            SetLook(card);
        }

        /// <summary>Gold for a priority pick, three greens from good to decent, greyed out and red for a warning, else as
        /// the game draws it.</summary>
        private static void SetLook(Card c)
        {
            c.Look = CardLooks.Of(c.Rating, Page());
            CardHighlight.Set(c.Ui.transform, NameText(c.Ui), c.Look, c.Ui._Background, CardHighlight.LevelUp, FadeParts(c.Ui));
        }

        /// <summary>The cards on the page, for the ones whose look depends on the others (<see cref="PickRating.OnPage"/>):
        /// when none is better than plain, new weapons that can evolve light up faintly, and failing that passives that pair.</summary>
        private static PickPage Page()
        {
            // Every frame: no list.
            var page = PickPage.Start(true);
            foreach (var c in Cards.Values)
            {
                if (!Alive(c)) continue;
                page.Add(c.Rating);
                if (!c.PassiveSlotFree) page.PassiveSlotFree = false;
            }
            return page;
        }

        /// <summary>A card's look depends on the others (filled one by one, rerolled): bring each up to date.</summary>
        private static void RefreshLooks()
        {
            var page = Page();
            foreach (var c in Cards.Values)
                if (Alive(c) && CardLooks.Of(c.Rating, page) != c.Look) SetLook(c);
        }

        /// <summary>What a warning greys out besides the text: the icon, name, level and "New!".</summary>
        internal static GameObject[] FadeParts(LevelUpItemUI ui) => new[]
        {
            ui._Icon != null ? ui._Icon.gameObject : null,
            ui._Name != null ? ui._Name.gameObject : null,
            ui._Level != null ? ui._Level.gameObject : null,
            ui._New != null ? ui._New.gameObject : null,
        };

        /// <summary>The card now shows something that isn't a weapon or passive (gold, chicken, limit break).</summary>
        public static void Forget(LevelUpItemUI ui)
        {
            if (ui == null) return;
            Cards.Remove(ui.Pointer);
            RestoreSizing(ui._Description);
            CardHighlight.Set(ui.transform, NameText(ui), CardLook.Plain, ui._Background, CardHighlight.LevelUp, FadeParts(ui));
        }

        private static bool HasText(Card c) => (c.Lines != null && c.Lines.Count > 0) || c.Priority != null || c.Warnings.Count > 0;

        private static TMP_Text NameText(LevelUpItemUI ui) => ui._Name != null ? ui._Name.GetComponent<TextMeshProUGUI>() : null;

        private static CharacterController PlayerFor(LevelUpItemUI ui)
        {
            var player = ui._page != null ? ui._page.GetCharacterControllingUi() : null;
            if (player == null) player = GameState.MainPlayer();
            return player;
        }

        public static List<string> OfferedIds() =>
            Cards.Values.Where(Alive).OrderBy(c => c.Index).Select(c => c.Offered).ToList();

        private static bool Alive(Card c) => c.Ui != null && !c.Ui.WasCollected;

        /// <summary>
        /// Appends as many hint lines as fit at the description's normal size. Also used by the card preview.
        /// </summary>
        /// <returns>False if hint lines had to be left out or shrunk, i.e. the card could use more room.</returns>
        public static bool Apply(TMP_Text tmp, List<RichText.CardHint> lines, bool preview = false, string priority = null,
                                 List<Advice.Warning> warnings = null, string logTag = null)
        {
            if (tmp == null || ((lines == null || lines.Count == 0) && priority == null && (warnings == null || warnings.Count == 0))) return true;
            lines = lines ?? new List<RichText.CardHint>();
            var text = tmp.text ?? string.Empty;
            if (text.Contains(Marker)) return true;

            var description = TrimTrailingBreaks(text);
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
            var metrics = Measure(tmp, area.width, lines);
            // Same size on every card, never bigger than the description itself.
            float hintSize = Math.Min(HintSize, size);
            string priorityLine = priority == null ? null : PriorityLine(tmp, priority);
            var warningLines = WarningLines(tmp, warnings);
            // A warned card is greyed out: everything but the warning fades, so the warning is what you read.
            bool faded = warningLines.Count > 0;
            string Compose(int shown, bool showMore, float atSize)
            {
                var block = new List<string>(warningLines);
                if (priorityLine != null) block.Add(priorityLine);
                foreach (var h in lines.Take(shown))
                {
                    var formula = RichText.FormatCard(h, atSize, metrics);
                    block.Add(faded ? RichText.Fade(formula) : formula);
                }
                int hidden = lines.Count - shown;
                if (hidden > 0 && showMore)
                {
                    var more = $"<color={RichText.CardGrey}>+{hidden} more</color>";
                    block.Add(faded ? RichText.Fade(more) : more);
                }
                // Absolute size so hints match across cards; the card's own line spacing is very tight, so hint lines
                // (and the gap above them) get a little more air.
                return (faded ? RichText.Fade(description) : description) + HintSizeTag(atSize) +
                       $"<line-height={HintLineHeight}%>\n" + Marker + string.Join("\n", block) + "</link></line-height></size>";
            }
            // Measured by laying the candidate out in the real text box: TMP's preferred-height estimate runs high
            // (it said "doesn't fit" for text that renders inside the box).
            bool Fits(string candidate)
            {
                tmp.text = candidate;
                tmp.ForceMeshUpdate(false, false);
                return !tmp.isTextOverflowing;
            }

            // As many lines as fit (up to the setting), with "+N more" on its own line, then one line without it. If not
            // even that fits, only the hint gets smaller: the game's description always keeps its size. (Handing the card
            // back to the game's auto-size made hint lines vanish in real cards.)
            string chosen = null;
            int shownLines = 0;
            int fewest = lines.Count == 0 ? 0 : 1; // with no formulas, the priority / stage line alone
            for (int shown = Math.Min(Math.Max(1, Mod.CardLines.Value), lines.Count); shown >= fewest && chosen == null; shown--)
            {
                foreach (var showMore in new[] { true, false })
                {
                    if (!showMore && (shown > 1 || shown == lines.Count)) break; // drop "+N more" only as the last try
                    var candidate = Compose(shown, showMore, hintSize);
                    if (Fits(candidate)) { chosen = candidate; shownLines = shown; break; }
                }
            }
            bool fits = chosen != null;
            bool complete = fits && shownLines >= Math.Min(Math.Max(1, Mod.CardLines.Value), lines.Count);
            if (!fits)
            {
                shownLines = Math.Min(1, lines.Count);
                chosen = Compose(shownLines, showMore: false, Math.Min(SmallHintSize, hintSize));
                fits = Fits(chosen); // shown regardless; logged for diagnostics
            }
            tmp.text = chosen;

            // Diagnostics for the first few cards of each kind per session (the real card's text box is the reference).
            var tag = logTag ?? (preview ? "preview" : "card");
            _logged.TryGetValue(tag, out var logged);
            _logged[tag] = logged + 1;
            if (logged < 4)
            {
                tmp.ForceMeshUpdate(false, false);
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
            return complete;
        }

        /// <summary>The game ends some descriptions with "&lt;br&gt;" (weapon level-ups): an empty line that left too
        /// little room, so those cards fell back to the smallest hint size.</summary>
        internal static string TrimTrailingBreaks(string text)
        {
            var s = (text ?? string.Empty).TrimEnd();
            while (s.EndsWith("<br>", StringComparison.OrdinalIgnoreCase) || s.EndsWith("<br/>", StringComparison.OrdinalIgnoreCase))
                s = s.Substring(0, s.LastIndexOf('<')).TrimEnd();
            return s;
        }

        /// <summary>Widths in this text box, per point of font size, for laying formulas out in columns.</summary>
        private static RichText.CardMetrics Measure(TMP_Text tmp, float boxWidth, List<RichText.CardHint> hints)
        {
            // Laid out for real and read from the character positions (GetPreferredValues ran ~30% wide here).
            // Changes tmp.text; the caller sets it again afterwards.
            const float at = 20f;
            float Span(string s, int from, int to)
            {
                tmp.text = $"<size={at}>{s}</size>";
                tmp.ForceMeshUpdate(false, false);
                var info = tmp.textInfo;
                if (info == null || info.characterCount <= to) return -1f;
                return info.characterInfo[to].origin - info.characterInfo[from].origin;
            }
            var m = new RichText.CardMetrics { BoxWidth = boxWidth > 1 ? boxWidth : 600f };
            float zeros = Span("0000000000", 0, 9);
            m.CharPerPt = zeros > 0 ? zeros / 9f / at : 0.6f;
            // Icons differ in width (their sprites' shapes): columns allow for the widest one on this card.
            var icons = new HashSet<string>();
            foreach (var h in hints)
                foreach (var c in h.Cells)
                    if (c.Icon.Length > 0) icons.Add(c.Icon);
            foreach (var icon in icons)
            {
                float iconSpan = Span(icon + "0", 0, 2); // sprite, space, then the "0"
                m.IconPerPt = Math.Max(m.IconPerPt, iconSpan > 0 ? iconSpan / at : 1.6f);
            }
            try { if (tmp.font != null && !tmp.font.HasCharacter('…', true, false)) m.Ellipsis = "."; }
            catch { m.Ellipsis = "."; }
            if (_measuresLogged++ < 2)
                MelonLogger.Msg($"[card] columns: box {m.BoxWidth:0.#}, char {m.CharPerPt * HintSize:0.##}, icon {m.IconPerPt * HintSize:0.##} at {HintSize}pt, ellipsis '{m.Ellipsis}'");
            return m;
        }

        internal static void RestoreSizing(TMP_Text tmp)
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
                if (gm == null || !gm.IsLevelUpPageOpen)
                {
                    Cards.Clear();
                    _pageNeedsRoom = false;
                    CardHeights.RestoreLuck();
                    CardHighlight.ClearAll();
                    return;
                }
                List<IntPtr> dead = null;
                foreach (var (ptr, card) in Cards)
                {
                    if (!Alive(card)) { (dead ??= new()).Add(ptr); continue; }
                    var tmp = card.Ui._Description;
                    if (tmp == null) continue;

                    // Priority picks changed in the companion while this screen is open.
                    if (card.PriorityVersion != PriorityPicks.Version && Mod.AnnotateCards.Value)
                    {
                        card.PriorityVersion = PriorityPicks.Version;
                        var idx = CatalogBuilder.Index;
                        var player = PlayerFor(card.Ui);
                        var held = GameState.HeldMap(player);
                        var priorities = Advice.Priorities(idx, held, player);
                        var priority = PriorityLogic.Reason(idx, priorities, card.Offered, held);
                        var availability = GameState.AvailabilityNow(idx, held, OfferedIds());
                        var warnings = Advice.For(idx, card.Offered, held, player, priorities, availability);
                        var rating = PickRating.Rate(idx, card.Offered, held, FloorItems.CurrentIds, priorities, availability, warnings.Count > 0, Advice.Limits(player));
                        if (priority != card.Priority || !Advice.Same(warnings, card.Warnings) || !rating.Same(card.Rating))
                        {
                            card.Priority = priority;
                            card.Warnings = warnings;
                            card.Rating = rating;
                            SetLook(card);
                            if (card.Description != null && (tmp.text ?? string.Empty).Contains(Marker))
                            {
                                RestoreSizing(tmp);
                                tmp.text = card.Description;
                            }
                        }
                    }

                    if (!HasText(card)) continue;
                    if ((tmp.text ?? string.Empty).Contains(Marker)) continue;
                    // The game rewrote the description (or the priority changed): give it back its own sizing, then add
                    // the hints again.
                    card.Description = tmp.text;
                    RestoreSizing(tmp);
                    if (!Apply(tmp, card.Lines, priority: card.Priority, warnings: card.Warnings)) _pageNeedsRoom = true;
                }
                if (dead != null) foreach (var p in dead) Cards.Remove(p);
                RefreshLooks();
                if (Mod.AnnotateCards.Value) UpdateHeights();
            }
            catch (Exception ex)
            {
                Cards.Clear();
                LogOnce("Card annotation refresh failed: " + ex.Message);
            }
        }

        /// <summary>Taller cards when the page has room; cards whose box changed get their hints laid out again.</summary>
        private static void UpdateHeights()
        {
            var any = Cards.Values.FirstOrDefault(Alive);
            var page = any?.Ui._page;
            if (page == null) return;
            var luck = page._luck != null ? page._luck.GetComponent<TMP_Text>() : null;
            var changed = CardHeights.Update(page.Container, luck, grow: _pageNeedsRoom);
            if (changed == null) return;
            foreach (var ui in changed)
            {
                if (!Cards.TryGetValue(ui.Pointer, out var card) || !HasText(card)) continue;
                var tmp = ui._Description;
                if (tmp == null || card.Description == null) continue;
                RestoreSizing(tmp);
                tmp.text = card.Description;
                if (!Apply(tmp, card.Lines, priority: card.Priority, warnings: card.Warnings)) _pageNeedsRoom = true;
            }
        }

        /// <summary>"⚠ ON THIS STAGE: pick it up there instead", "⚠ LAST WEAPON SLOT: keep it for Pentagram (Gorgeous
        /// Moon)": bold, in the cards' dark red, above everything else on the card.</summary>
        private static List<string> WarningLines(TMP_Text tmp, List<Advice.Warning> warnings)
        {
            var list = new List<string>();
            if (warnings == null || warnings.Count == 0) return list;
            var mark = CardHighlight.HasGlyph(tmp, '⚠') ? "⚠ " : "! ";
            foreach (var w in warnings)
                list.Add($"<color={RichText.CardRed}><b>{mark}{w.Head}: {w.Text}</b></color>");
            return list;
        }

        /// <summary>"★ PRIORITY PICK" (+ " for Bloody Tear") above the formulas, in the cards' dark gold.</summary>
        private static string PriorityLine(TMP_Text tmp, string reason)
        {
            var star = CardHighlight.HasGlyph(tmp, '★') ? "★ " : "";
            return $"<color={RichText.CardGold}><b>{star}PRIORITY PICK</b>{(reason.Length > 0 ? " for " + reason : "")}</color>";
        }

        public static void LogOnce(string message)
        {
            if (_loggedError) return;
            _loggedError = true;
            MelonLogger.Warning(message);
        }
    }
}
