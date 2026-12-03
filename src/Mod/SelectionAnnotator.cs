using System;
using System.Collections.Generic;
using EvolutionHelper.Shared;
using Il2CppTMPro;
using Il2CppVampireSurvivors;
using Il2CppVampireSurvivors.Data;
using Il2CppVampireSurvivors.UI;
using MelonLoader;
using UnityEngine;

namespace EvolutionHelper
{
    /// <summary>
    /// The grid where you pick any passive (Arma Dio) or base weapon (Candybox): each cell gets one short hint
    /// under its name ("+ Whip 1/8 = Bloody Tear") and priority picks light up gold, like on the level-up cards.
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
            public string Hint;
            public string ShortHint; // just "= Result", when the whole formula is too wide
            public string Priority;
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
            var item = new Item { Ui = ui, Id = type.ToString(), PriorityVersion = PriorityPicks.Version };
            if (Mod.AnnotateCards.Value)
            {
                var idx = CatalogBuilder.EnsureBuilt();
                var held = HeldFor(ui);
                var hints = RichText.CardLines(idx, item.Id, held, GameState.AvailabilityNow(idx, held), FloorItems.CurrentIds);
                item.Hint = RichText.CompactHint(hints);
                item.ShortHint = RichText.CompactHint(hints, resultOnly: true);
                item.Priority = PriorityLogic.Reason(idx, PriorityPicks.Ids, item.Id, held);
                if (FloorLogic.SuggestSkip(idx, item.Id, held, FloorItems.CurrentIds, PriorityPicks.Ids))
                {
                    // Lying on the stage: taking it here would waste the pick (it's free to grab there).
                    var mark = CardHighlight.HasGlyph(ui._Name, '⚠') ? "⚠ " : "! ";
                    item.Hint = $"<color={RichText.Red}>{mark}On stage: skip it</color>";
                    item.ShortHint = $"<color={RichText.Red}>{mark}On stage</color>";
                }
            }
            Items[ui.Pointer] = item;
            Restore(ui._Name);
            Apply(item);
            CardHighlight.Set(ui.transform, ui._Name, item.Priority != null, ui._BackgroundImage, CardHighlight.Selection);
        }

        private static Dictionary<string, HeldItem> HeldFor(WeaponSelectionItemUI ui)
        {
            var page = ui._page != null ? ui._page.TryCast<WeaponSelectionPage>() : null;
            var player = page != null ? page.GetCharacterControllingUi() : null;
            if (player == null) player = GameState.MainPlayer();
            return GameState.HeldMap(player);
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
                    var candidate = $"{name}<size={hintSize.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)}>\n{Marker}{hint}</link></size>";
                    tmp.text = candidate;
                    tmp.ForceMeshUpdate(false, false);
                    int lines = tmp.textInfo != null ? tmp.textInfo.lineCount : 99;
                    if (!tmp.isTextOverflowing && lines <= nameLines + 1) { chosen = candidate; break; }
                }
            }
            if (chosen == null) rt.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, original.Height);
            // Doesn't fit: the name alone (the marker keeps it from being tried again every frame).
            tmp.text = chosen ?? name + Marker + "</link>";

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
                    if (item.PriorityVersion != PriorityPicks.Version && Mod.AnnotateCards.Value)
                    {
                        item.PriorityVersion = PriorityPicks.Version;
                        var priority = PriorityLogic.Reason(CatalogBuilder.Index, PriorityPicks.Ids, item.Id, HeldFor(item.Ui));
                        if (priority != item.Priority)
                        {
                            item.Priority = priority;
                            CardHighlight.Set(item.Ui.transform, tmp, priority != null, item.Ui._BackgroundImage, CardHighlight.Selection);
                        }
                    }
                    if (tmp != null && item.Hint != null && !(tmp.text ?? string.Empty).Contains(Marker))
                    {
                        Restore(tmp);
                        Apply(item);
                    }
                }
                if (dead != null) foreach (var p in dead) Items.Remove(p);
            }
            catch (Exception ex)
            {
                Items.Clear();
                CardAnnotator.LogOnce("Selection hints refresh failed: " + ex.Message);
            }
        }
    }
}
