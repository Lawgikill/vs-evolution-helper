using System;
using System.Collections.Generic;
using EvolutionHelper.Shared;
using Il2CppTMPro;
using Il2CppVampireSurvivors;
using Il2CppVampireSurvivors.Data;
using Il2CppVampireSurvivors.UI;
using MelonLoader;
using UnityEngine;
using CharacterController = Il2CppVampireSurvivors.Objects.Characters.CharacterController;

namespace EvolutionHelper
{
    /// <summary>
    /// The grid where you pick any passive (Arma Dio) or base weapon (Candybox): each cell gets one short hint
    /// under its name ("+ Whip 1/8 = Bloody Tear") and priority picks light up gold, like on the level-up cards. A cell
    /// with a warning (lying on the stage, a slot the priority picks need) is greyed out and pulses red instead, with the
    /// warning as its hint.
    /// The cells are small, so only the best evolution is shown, and the hint is left out rather than squeezing the
    /// name if it doesn't fit.
    /// </summary>
    internal static class SelectionAnnotator
    {
        private const string Marker = "<link=\"evohelper\">";
        /// <summary>Hint sizes to try, largest first: the largest that keeps the hint on one line wins.</summary>
        private static readonly float[] HintSizes = { 14f, 13f, 12f, 11f, 10f };

        private sealed class Item
        {
            public WeaponSelectionItemUI Ui;
            public string Id;
            /// <summary>The game's own name text, before the hint was added.</summary>
            public string Name;
            public List<Advice.Warning> Warnings = new();
            public string Hint;
            public string ShortHint; // just "= Result", when the whole formula is too wide
            public string Priority;
            /// <summary>How good a pick it is (null when cards aren't annotated): the cell's colour.</summary>
            public PickRating Rating;
            /// <summary>The look it was given last (it depends on the other cells too, see <see cref="RefreshLooks"/>).</summary>
            public CardLook Look;
            /// <summary>A passive slot was free when the cell was filled (or the limits weren't known).</summary>
            public bool PassiveSlotFree = true;
            public int PriorityVersion;
        }

        private sealed class Sizing
        {
            public bool AutoSize;
            public float FontSize;
            public TMP_SpriteAsset SpriteAsset;
            public float Height;
        }

        private static readonly Dictionary<IntPtr, Item> Items = new();
        private static readonly Dictionary<IntPtr, Sizing> Original = new();
        private static int _logged;

        public static void OnFilled(WeaponSelectionItemUI ui, WeaponType type)
        {
            if (ui == null) return;
            var item = new Item { Ui = ui, Id = type.ToString(), PriorityVersion = PriorityPicks.Version, Name = ui._Name?.text };
            Fill(item);
            Items[ui.Pointer] = item;
            Restore(ui._Name);
            Apply(item);
            SetLook(item);
        }

        /// <summary>The cell's hint, priority and warnings, for what you hold now.</summary>
        private static void Fill(Item item)
        {
            item.Hint = item.ShortHint = item.Priority = null;
            item.Rating = null;
            item.PassiveSlotFree = true;
            item.Warnings = new List<Advice.Warning>();
            if (!Mod.AnnotateCards.Value) return;
            var idx = CatalogBuilder.EnsureBuilt();
            var player = PlayerFor(item.Ui);
            var held = GameState.HeldMap(player);
            var availability = GameState.AvailabilityNow(idx, held);
            var hints = RichText.CardLines(idx, item.Id, held, availability, FloorItems.CurrentIds);
            item.Hint = RichText.CompactHint(hints);
            item.ShortHint = RichText.CompactHint(hints, resultOnly: true);
            var priorities = Advice.Priorities(idx, held, player);
            item.Priority = PriorityLogic.Reason(idx, priorities, item.Id, held);
            item.Warnings = Advice.For(idx, item.Id, held, player, priorities, availability);
            item.Rating = PickRating.Rate(idx, item.Id, held, FloorItems.CurrentIds, priorities, availability, item.Warnings.Count > 0, Advice.Limits(player));
            item.PassiveSlotFree = SlotLogic.Free(idx, held, Advice.Limits(player), true) != 0;
            if (item.Warnings.Count > 0)
            {
                // The warning replaces the formula: it's what matters for this cell.
                var w = item.Warnings[0];
                var mark = CardHighlight.HasGlyph(item.Ui._Name, '⚠') ? "⚠ " : "! ";
                item.Hint = $"<color={RichText.Red}><b>{mark}{w.Cell}</b></color>";
                item.ShortHint = $"<color={RichText.Red}><b>{mark}{w.Short}</b></color>";
            }
        }

        private static void SetLook(Item item)
        {
            var ui = item.Ui;
            item.Look = CardLooks.Of(item.Rating, Page());
            CardHighlight.Set(ui.transform, ui._Name, item.Look, ui._BackgroundImage, CardHighlight.Selection, new[]
            {
                ui._Icon != null ? ui._Icon.gameObject : null,
                ui._WeaponFrame != null ? ui._WeaponFrame.gameObject : null,
                ui._Description != null ? ui._Description.gameObject : null,
            });
        }

        private static bool Shown(Item item) => item.Ui != null && !item.Ui.WasCollected && item.Ui.gameObject.activeInHierarchy;

        /// <summary>The cells in the grid, for the ones whose look depends on the others (<see cref="PickRating.OnPage"/>):
        /// when none is better than plain, new weapons that can evolve light up faintly, and failing that passives that pair.</summary>
        private static PickPage Page()
        {
            // Every frame: no list.
            var page = PickPage.Start(true);
            foreach (var item in Items.Values)
            {
                if (!Shown(item)) continue;
                page.Add(item.Rating);
                if (!item.PassiveSlotFree) page.PassiveSlotFree = false;
            }
            return page;
        }

        /// <summary>A cell's look depends on the others: bring each up to date.</summary>
        private static void RefreshLooks()
        {
            var page = Page();
            foreach (var item in Items.Values)
                if (Shown(item) && CardLooks.Of(item.Rating, page) != item.Look) SetLook(item);
        }

        private static CharacterController PlayerFor(WeaponSelectionItemUI ui)
        {
            var page = ui._page != null ? ui._page.TryCast<WeaponSelectionPage>() : null;
            var player = page != null ? page.GetCharacterControllingUi() : null;
            if (player == null) player = GameState.MainPlayer();
            return player;
        }

        /// <summary>
        /// The hint on a line of its own under the name. The name keeps the size the game gave it; its box grows to the
        /// cell's height (the game's box only fits the name), and the hint takes the largest size that keeps it on one
        /// line, else just "= Result". Left out if even that doesn't fit.
        /// </summary>
        private static void Apply(Item item)
        {
            var tmp = item.Ui._Name;
            if (tmp == null || item.Hint == null) return;
            var name = tmp.text ?? string.Empty;
            if (name.Contains(Marker)) return;
            // A warned cell is greyed out: its name fades, the warning under it doesn't.
            var shownName = item.Warnings.Count > 0 ? RichText.Fade(name) : name;

            var key = tmp.Pointer;
            var rt = tmp.rectTransform;
            if (!Original.ContainsKey(key))
                Original[key] = new Sizing { AutoSize = tmp.enableAutoSizing, FontSize = tmp.fontSize, SpriteAsset = tmp.spriteAsset, Height = rt.rect.height };
            var original = Original[key];
            if (IconAtlas.Primary != null) tmp.spriteAsset = IconAtlas.Primary;
            tmp.ForceMeshUpdate(false, false);
            float size = tmp.fontSize;
            tmp.enableAutoSizing = false;
            tmp.fontSize = size;
            int nameLines = Math.Max(1, tmp.textInfo != null ? tmp.textInfo.lineCount : 1);

            var cell = item.Ui.GetComponent<RectTransform>();
            float room = cell != null ? cell.rect.height - 8f : original.Height;
            rt.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, Math.Max(original.Height, room));

            string chosen = null;
            foreach (var hint in new[] { item.Hint, item.ShortHint })
            {
                if (hint == null || chosen != null) continue;
                foreach (var hintSize in HintSizes)
                {
                    if (hintSize > size) continue;
                    var candidate = $"{shownName}<size={hintSize.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)}>\n{Marker}{hint}</link></size>";
                    tmp.text = candidate;
                    tmp.ForceMeshUpdate(false, false);
                    int lines = tmp.textInfo != null ? tmp.textInfo.lineCount : 99;
                    if (!tmp.isTextOverflowing && lines <= nameLines + 1) { chosen = candidate; break; }
                }
            }
            if (chosen == null) rt.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, original.Height);
            // Doesn't fit: the name alone (the marker keeps it from being tried again every frame).
            tmp.text = chosen ?? shownName + Marker + "</link>";

            if (_logged++ < 4)
            {
                var r = rt.rect;
                MelonLogger.Msg($"[selection] {item.Id}: name box {r.width:0.#}x{r.height:0.#} (was {original.Height:0.#}, cell {(cell != null ? cell.rect.height : 0f):0.#}) " +
                                $"size {size:0.#} auto {original.AutoSize} align {tmp.alignment} => {(chosen != null ? "hint shown" : "no room")}: " +
                                (chosen ?? name).Replace("\n", "\\n"));
            }
        }

        private static void Restore(TMP_Text tmp)
        {
            if (tmp == null || !Original.TryGetValue(tmp.Pointer, out var s)) return;
            tmp.enableAutoSizing = s.AutoSize;
            tmp.fontSize = s.FontSize;
            tmp.spriteAsset = s.SpriteAsset;
            if (s.Height > 0f) tmp.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, s.Height);
        }

        /// <summary>Every frame: put hints back if the game rewrote a name, follow priority-pick changes.</summary>
        public static void LateUpdate()
        {
            if (Items.Count == 0) return;
            try
            {
                List<IntPtr> dead = null;
                foreach (var (ptr, item) in Items)
                {
                    if (item.Ui == null || item.Ui.WasCollected) { (dead ??= new()).Add(ptr); continue; }
                    if (!item.Ui.gameObject.activeInHierarchy) continue;
                    var tmp = item.Ui._Name;
                    // Priority picks changed in the companion while the grid is open: hints and looks may change too.
                    if (item.PriorityVersion != PriorityPicks.Version && Mod.AnnotateCards.Value)
                    {
                        item.PriorityVersion = PriorityPicks.Version;
                        var (hint, priority, warnings, rating) = (item.Hint, item.Priority, item.Warnings, item.Rating);
                        Fill(item);
                        if (hint != item.Hint || priority != item.Priority || !Advice.Same(warnings, item.Warnings) ||
                            !(item.Rating == null ? rating == null : item.Rating.Same(rating)))
                        {
                            SetLook(item); // takes off the old look (and its star) first
                            if (tmp != null && item.Name != null)
                            {
                                Restore(tmp);
                                tmp.text = item.Name;
                                Apply(item);
                            }
                        }
                    }
                    if (tmp != null && item.Hint != null && !(tmp.text ?? string.Empty).Contains(Marker))
                    {
                        item.Name = tmp.text; // the game rewrote it
                        Restore(tmp);
                        Apply(item);
                    }
                }
                if (dead != null) foreach (var p in dead) Items.Remove(p);
                RefreshLooks();
            }
            catch (Exception ex)
            {
                Items.Clear();
                CardAnnotator.LogOnce("Selection hints refresh failed: " + ex.Message);
            }
        }
    }
}
