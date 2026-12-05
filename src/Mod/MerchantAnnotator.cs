using System;
using System.Collections.Generic;
using System.Text;
using EvolutionHelper.Shared;
using Il2CppTMPro;
using Il2CppVampireSurvivors;
using Il2CppVampireSurvivors.Data;
using Il2CppVampireSurvivors.UI;
using MelonLoader;
using UnityEngine;
using UnityEngine.UI;
using CharacterController = Il2CppVampireSurvivors.Objects.Characters.CharacterController;

namespace EvolutionHelper
{
    /// <summary>
    /// The merchant's shop ("Fancy a new vizard?"): each weapon or passive on sale gets what its level-up card would
    /// get. The priority line, warnings and evolution formulas go under its description, and the card lights up gold, green
    /// or red the same way. Eggs, relics and other items are left alone. Buying something changes what you hold, so
    /// every card is judged again.
    /// </summary>
    internal static class MerchantAnnotator
    {
        private sealed class Item
        {
            public ShopItemUI Ui;
            public string Id;
            /// <summary>The game's own description, without our lines.</summary>
            public string Description;
            public List<RichText.CardHint> Lines;
            public string Priority;
            public List<Advice.Warning> Warnings = new();
            public PickRating Rating;
            public CardLook Look;
            public bool PassiveSlotFree = true;
            public int PriorityVersion;
            /// <summary>What you held when it was judged.</summary>
            public string HeldKey;
        }

        private static readonly Dictionary<IntPtr, Item> Items = new();
        /// <summary>Some card has been on screen since the last fill: when none is anymore, the shop has closed.</summary>
        private static bool _seen;
        /// <summary>The shop closed since the cards were judged: judge them again when it shows.</summary>
        private static bool _reopened;
        private static float _nextHeldCheck;
        private static bool _loggedLayout;

        public static void OnFilled(ShopItemUI ui)
        {
            if (ui == null) return;
            var item = new Item { Ui = ui, Id = ui._weaponType.ToString(), PriorityVersion = PriorityPicks.Version };
            var tmp = Text(ui._Description);
            var text = tmp != null ? tmp.text : null;
            // A card used again may still show our lines (the game hasn't written the new description yet): keep the
            // game's part. When it writes the new one, LateUpdate takes that.
            if (text != null && text.Contains(CardAnnotator.Marker))
                text = Items.TryGetValue(ui.Pointer, out var old) ? old.Description : null;
            item.Description = text;
            Items[ui.Pointer] = item;
            Fill(item);
            ApplyText(item);
            SetLook(item);
            LogLayout(ui);
        }

        /// <summary>The card now sells something else (an egg, a relic).</summary>
        public static void Forget(ShopItemUI ui)
        {
            if (ui == null || !Items.TryGetValue(ui.Pointer, out var item)) return;
            Items.Remove(ui.Pointer);
            var tmp = Text(ui._Description);
            if (tmp != null && (tmp.text ?? "").Contains(CardAnnotator.Marker) && item.Description != null) tmp.text = item.Description;
            CardAnnotator.RestoreSizing(tmp);
            CardHighlight.Set(ui.transform, Text(ui._Name), CardLook.Plain, Background(ui), CardHighlight.Merchant, FadeParts(ui));
        }

        /// <summary>The card's priority, warnings, formulas and rating, for what you hold now.</summary>
        private static void Fill(Item item)
        {
            item.Lines = null;
            item.Priority = null;
            item.Rating = null;
            item.PassiveSlotFree = true;
            item.Warnings = new List<Advice.Warning>();
            if (!Mod.AnnotateCards.Value || item.Ui.IsSoldOut || item.Ui._isBanished) return;
            var idx = CatalogBuilder.EnsureBuilt();
            if (idx == null || idx.Item(item.Id) == null) return; // not a weapon or passive we know
            var player = PlayerFor(item.Ui);
            var held = GameState.HeldMap(player);
            item.HeldKey = HeldKey(held);
            var availability = GameState.AvailabilityNow(idx, held, OnSale());
            item.Lines = RichText.CardLines(idx, item.Id, held, availability, FloorItems.CurrentIds);
            var priorities = Advice.Priorities(idx, held, player);
            item.Priority = PriorityLogic.Reason(idx, priorities, item.Id, held);
            item.Warnings = Advice.For(idx, item.Id, held, player, priorities, availability);
            item.Rating = PickRating.Rate(idx, item.Id, held, FloorItems.CurrentIds, priorities, availability, item.Warnings.Count > 0, Advice.Limits(player));
            item.PassiveSlotFree = SlotLogic.Free(idx, held, Advice.Limits(player), true) != 0;
        }

        private static bool HasText(Item item) =>
            (item.Lines != null && item.Lines.Count > 0) || item.Priority != null || item.Warnings.Count > 0;

        /// <summary>Our lines under the game's description (as many as fit), or the game's text alone.</summary>
        private static void ApplyText(Item item)
        {
            var tmp = Text(item.Ui._Description);
            if (tmp == null) return;
            if ((tmp.text ?? "").Contains(CardAnnotator.Marker) && item.Description != null) tmp.text = item.Description;
            CardAnnotator.RestoreSizing(tmp);
            if (HasText(item)) CardAnnotator.Apply(tmp, item.Lines, priority: item.Priority, warnings: item.Warnings, logTag: "merchant");
        }

        private static void SetLook(Item item)
        {
            var ui = item.Ui;
            item.Look = CardLooks.Of(item.Rating, Page());
            CardHighlight.Set(ui.transform, Text(ui._Name), item.Look, Background(ui), CardHighlight.Merchant, FadeParts(ui));
        }

        private static bool Shown(Item item) => item.Ui != null && !item.Ui.WasCollected && item.Ui.gameObject.activeInHierarchy;

        /// <summary>The weapons and passives on sale, for the page rules (<see cref="PickRating.OnPage"/>).</summary>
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

        private static List<string> OnSale()
        {
            var ids = new List<string>();
            foreach (var item in Items.Values)
                if (item.Ui != null && !item.Ui.WasCollected && !item.Ui.IsSoldOut) ids.Add(item.Id);
            return ids;
        }

        /// <summary>"WHIP:3;GARLIC:1;..." in a fixed order: buying something changes it.</summary>
        private static string HeldKey(Dictionary<string, HeldItem> held)
        {
            var keys = new List<string>();
            if (held != null) foreach (var (id, h) in held) keys.Add(id + ":" + (h?.Level ?? 0));
            keys.Sort(StringComparer.Ordinal);
            var sb = new StringBuilder();
            foreach (var k in keys) sb.Append(k).Append(';');
            return sb.ToString();
        }

        private static CharacterController PlayerFor(ShopItemUI ui)
        {
            var page = ui._page != null ? ui._page.TryCast<MerchantUIPage>() : null;
            var player = page != null ? page.GetCharacterControllingUi() : null;
            if (player == null) player = GameState.MainPlayer();
            return player;
        }

        private static TMP_Text Text(Component c) => c != null ? c.GetComponent<TMP_Text>() : null;

        /// <summary>What a warning greys out besides the text: the icon and the name.</summary>
        private static GameObject[] FadeParts(ShopItemUI ui) => new[]
        {
            ui._Icon != null ? ui._Icon.gameObject : null,
            ui._Name != null ? ui._Name.gameObject : null,
        };

        /// <summary>
        /// The card's grey background, if it's an object of its own: a direct child Image covering the card that isn't
        /// one of its known parts. Null when the card's own Image is the background (the layer then goes first).
        /// </summary>
        private static Image Background(ShopItemUI ui)
        {
            var card = ui.GetComponent<RectTransform>();
            if (card == null) return null;
            var size = card.rect.size;
            for (int i = 0; i < ui.transform.childCount; i++)
            {
                var child = ui.transform.GetChild(i);
                if (child.name == "EvolutionHelper.Priority") continue;
                var image = child.GetComponent<Image>();
                if (image == null || IsPart(ui, image)) continue;
                var r = child.GetComponent<RectTransform>();
                if (r == null || r.rect.width < size.x * 0.9f || r.rect.height < size.y * 0.9f) continue;
                return image;
            }
            return null;
        }

        private static bool IsPart(ShopItemUI ui, Image image)
        {
            var p = image.Pointer;
            if ((ui._Icon != null && ui._Icon.Pointer == p) || (ui._Fader != null && ui._Fader.Pointer == p) ||
                (ui._LockIcon != null && ui._LockIcon.Pointer == p) || (ui._CoinIcon != null && ui._CoinIcon.Pointer == p))
                return true;
            // The shine that sweeps across the card.
            return ui._SheenAnimation != null && ui._SheenAnimation.gameObject.Pointer == image.gameObject.Pointer;
        }

        /// <summary>Once per session: the card's objects, to check where the colour layer goes.</summary>
        private static void LogLayout(ShopItemUI ui)
        {
            if (_loggedLayout) return;
            _loggedLayout = true;
            try
            {
                var sb = new StringBuilder("[merchant] card " + ui.name);
                var own = ui.GetComponent<Image>();
                var rt = ui.GetComponent<RectTransform>();
                sb.Append($" {(rt != null ? rt.rect.width : 0f):0.#}x{(rt != null ? rt.rect.height : 0f):0.#}, own image {(own != null ? "yes" : "no")}; children:");
                for (int i = 0; i < ui.transform.childCount; i++)
                {
                    var child = ui.transform.GetChild(i);
                    var r = child.GetComponent<RectTransform>();
                    sb.Append($" [{i}] {child.name} {(r != null ? r.rect.width : 0f):0.#}x{(r != null ? r.rect.height : 0f):0.#}" +
                              $"{(child.GetComponent<Image>() != null ? " image" : "")}{(child.GetComponent<TMP_Text>() != null ? " text" : "")};");
                }
                var bg = Background(ui);
                sb.Append(" background: " + (bg != null ? bg.name : "the card's own"));
                var desc = Text(ui._Description);
                if (desc != null) sb.Append($"; description box {desc.rectTransform.rect.width:0.#}x{desc.rectTransform.rect.height:0.#}");
                MelonLogger.Msg(sb.ToString());
            }
            catch (Exception ex) { MelonLogger.Msg("[merchant] layout log failed: " + ex.Message); }
        }

        /// <summary>Every frame: put our lines back if the game rewrote a description, judge every card again after a
        /// purchase or a priority change, and switch the colours off when the shop closes.</summary>
        public static void LateUpdate()
        {
            if (Items.Count == 0) return;
            try
            {
                List<IntPtr> dead = null;
                bool anyShown = false;
                foreach (var (ptr, item) in Items)
                {
                    if (item.Ui == null || item.Ui.WasCollected) { (dead ??= new()).Add(ptr); continue; }
                    if (Shown(item)) anyShown = true;
                }
                if (dead != null) foreach (var p in dead) Items.Remove(p);
                if (!anyShown)
                {
                    // Filled before the shop shows: wait. Shown before and now gone: the shop closed.
                    if (_seen) Close();
                    return;
                }
                _seen = true;
                bool reopened = _reopened;
                _reopened = false;

                // Something bought (what you hold changed) or the priority picks changed: judge the card again.
                bool checkHeld = Time.unscaledTime >= _nextHeldCheck;
                if (checkHeld) _nextHeldCheck = Time.unscaledTime + 0.5f;
                foreach (var item in Items.Values)
                {
                    if (!Shown(item)) continue;
                    var tmp = Text(item.Ui._Description);
                    bool soldOut = item.Ui.IsSoldOut;
                    bool bought = checkHeld && item.Rating != null && HeldKey(GameState.HeldMap(PlayerFor(item.Ui))) != item.HeldKey;
                    if (reopened || bought || item.PriorityVersion != PriorityPicks.Version || (soldOut && item.Rating != null))
                    {
                        item.PriorityVersion = PriorityPicks.Version;
                        if (tmp != null && !(tmp.text ?? "").Contains(CardAnnotator.Marker)) item.Description = tmp.text;
                        Fill(item);
                        ApplyText(item);
                        SetLook(item);
                        continue;
                    }
                    // The game rewrote the description: take its new text, then add our lines again.
                    if (tmp != null && HasText(item) && !(tmp.text ?? "").Contains(CardAnnotator.Marker))
                    {
                        item.Description = tmp.text;
                        ApplyText(item);
                    }
                }
                RefreshLooks();
            }
            catch (Exception ex)
            {
                Items.Clear();
                CardAnnotator.LogOnce("Merchant hints refresh failed: " + ex.Message);
            }
        }

        /// <summary>A card's look depends on the others: bring each up to date.</summary>
        private static void RefreshLooks()
        {
            var page = Page();
            foreach (var item in Items.Values)
                if (Shown(item) && CardLooks.Of(item.Rating, page) != item.Look) SetLook(item);
        }

        /// <summary>The shop closed: colours off. The cards are kept in case it opens again without being filled anew;
        /// they're judged again then (filled anew, they're replaced).</summary>
        private static void Close()
        {
            CardHighlight.ClearAll(CardHighlight.Merchant);
            foreach (var item in Items.Values) item.Look = CardLook.Plain;
            _seen = false;
            _reopened = true;
        }
    }
}
