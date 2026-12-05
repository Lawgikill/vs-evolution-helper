using System;
using System.Collections.Generic;
using EvolutionHelper.Shared;
using Il2CppTMPro;
using MelonLoader;
using UnityEngine;
using UnityEngine.UI;

namespace EvolutionHelper
{
    /// <summary>How a card should look: as the game draws it, lit up gold (a priority pick), one of three greens (good
    /// to decent, see <see cref="PickTier"/>) or warned red (don't).</summary>
    internal enum CardLook { Plain, Priority, Great, Good, Decent, Warning }

    internal static class CardLooks
    {
        /// <summary>The look for a rating (D, and no rating at all, look as the game draws them).
        /// <paramref name="page"/>: the other choices on the same page (<see cref="PickRating.OnPage"/>); none, the
        /// rating alone.</summary>
        public static CardLook Of(PickRating rating, PickPage page = default)
        {
            if (rating == null) return CardLook.Plain;
            switch (rating.OnPage(page))
            {
                case PickTier.S: return CardLook.Priority;
                case PickTier.A: return CardLook.Great;
                case PickTier.B: return CardLook.Good;
                case PickTier.C: return CardLook.Decent;
                case PickTier.F: return CardLook.Warning;
                default: return CardLook.Plain;
            }
        }
    }

    /// <summary>
    /// Makes a card loud. A priority pick gets a pulsing gold layer over the card's background (above the game's
    /// background, below its text and icons, never catching clicks) and a gold star before the name. Another level of
    /// something you hold gets a pulsing green layer instead: brightest and fastest when it moves forward an evolution
    /// you hold every piece of, softer when a piece is still missing, faint for a weapon whose level moves none forward. A new item glows
    /// brightest only when taking it makes an evolution ready for the next chest. A warned card gets a fast-blinking
    /// red layer, and its icon and name are greyed out (the card's text fades too, see <see cref="RichText.Fade"/>), so
    /// only the warning stays sharp. The layer and the fading are our own objects, so turning them off leaves the game's
    /// card exactly as it was.
    /// </summary>
    internal static class CardHighlight
    {
        private const string LayerName = "EvolutionHelper.Priority";
        private static readonly Color Gold = new Color(1f, 0.80f, 0.18f, 1f);
        // Best to worst: a vivid green, a deeper sage, a pale mint. The mint is light on purpose: on the game's light grey
        // card a greyish green only darkens it a little and can't be seen.
        private static readonly Color GreatGreen = new Color(0.15f, 0.95f, 0.25f, 1f);
        private static readonly Color GoodGreen = new Color(0.30f, 0.78f, 0.36f, 1f);
        private static readonly Color DecentGreen = new Color(0.55f, 0.95f, 0.55f, 1f);
        private static readonly Color Red = new Color(0.95f, 0.08f, 0.08f, 1f);
        /// <summary>What a warned card's greyed-out parts keep of their opacity.</summary>
        public const float FadedAlpha = 0.4f;

        private sealed class Lit
        {
            public CardLook Look;
            public Image Layer;
            public TMP_Text Name;
            public string Prefix;
            public string Group; // which screen lit it, so closing one screen doesn't switch off another's
            public List<CanvasGroup> Faded;
        }

        public const string LevelUp = "levelup";
        public const string Selection = "selection";
        public const string Merchant = "merchant";

        private static readonly Dictionary<IntPtr, Lit> Cards = new();
        /// <summary>The CanvasGroups we added for greying out. Any other is the game's, and never touched.</summary>
        private static readonly HashSet<IntPtr> OwnGroups = new();
        private static bool _loggedGlyphs, _loggedGameGroup;

        /// <summary>
        /// Give a card a look. <paramref name="card"/> is the card's root object; <paramref name="background"/> the game's
        /// background image for it, if it has its own object (the layer goes right above that); <paramref name="fade"/>
        /// the parts to grey out for a warning (icon, name and so on).
        /// </summary>
        public static void Set(Transform card, TMP_Text name, CardLook look, Image background, string group, GameObject[] fade = null)
        {
            if (card == null) return;
            var key = card.Pointer;
            if (Cards.TryGetValue(key, out var old))
            {
                if (old.Look == look && old.Group == group) return; // already so
                TurnOff(old);
                Cards.Remove(key);
            }
            else
            {
                // A card object the game reuses may still show an earlier look.
                TurnOff(new Lit { Layer = FindLayer(card), Name = name, Prefix = PrefixFor(name), Faded = Groups(fade, false) });
            }
            if (look == CardLook.Plain) return;

            var layer = FindLayer(card) ?? CreateLayer(card);
            layer.gameObject.SetActive(true);
            // Drawn right after the card's background (the card itself, or its own background object), before its contents.
            int index = 0;
            if (background != null && !background.WasCollected && background.transform.parent != null && background.transform.parent.Pointer == card.Pointer)
                index = background.transform.GetSiblingIndex() + 1;
            if (layer.transform.GetSiblingIndex() < index) index--; // moving it down shifts the ones after it
            layer.transform.SetSiblingIndex(index);
            var lit = new Lit
            {
                Look = look, Layer = layer, Name = name, Group = group,
                Prefix = look == CardLook.Priority ? PrefixFor(name) : null,
                Faded = look == CardLook.Warning ? Groups(fade, true) : null,
            };
            Cards[key] = lit;
            AddStar(lit);
            Fade(lit);
            Paint(lit);
        }

        /// <summary>Every frame (LateUpdate): pulse, and put the star back if the game rewrote the name.</summary>
        public static void Pulse()
        {
            if (Cards.Count == 0) return;
            List<IntPtr> dead = null;
            foreach (var (key, lit) in Cards)
            {
                if (lit.Layer == null || lit.Layer.WasCollected) { (dead ??= new()).Add(key); continue; }
                Paint(lit);
                AddStar(lit);
            }
            if (dead != null) foreach (var k in dead) Cards.Remove(k);
        }

        /// <summary>A screen closed: turn off what it lit.</summary>
        public static void ClearAll(string group = LevelUp)
        {
            List<IntPtr> done = null;
            foreach (var (key, lit) in Cards)
            {
                if (lit.Group != group) continue;
                TurnOff(lit);
                (done ??= new()).Add(key);
            }
            if (done != null) foreach (var k in done) Cards.Remove(k);
        }

        private static void Paint(Lit lit)
        {
            // Red blinks fastest, so it never reads as a good pick. The greens pulse weaker and slower the less good the
            // pick is.
            Color c;
            float speed, low, high;
            switch (lit.Look)
            {
                case CardLook.Warning: c = Red; speed = 6f; low = 0.10f; high = 0.45f; break;
                case CardLook.Great: c = GreatGreen; speed = 3.2f; low = 0.20f; high = 0.52f; break;
                case CardLook.Good: c = GoodGreen; speed = 2.5f; low = 0.10f; high = 0.32f; break;
                case CardLook.Decent: c = DecentGreen; speed = 1.8f; low = 0.14f; high = 0.30f; break;
                default: c = Gold; speed = 3.4f; low = 0.22f; high = 0.55f; break;
            }
            float t = (Mathf.Sin(Time.unscaledTime * speed) + 1f) * 0.5f;
            c.a = Mathf.Lerp(low, high, t);
            lit.Layer.color = c;
        }

        private static Image FindLayer(Transform card)
        {
            var t = card.Find(LayerName);
            return t != null ? t.GetComponent<Image>() : null;
        }

        private static Image CreateLayer(Transform card)
        {
            var go = new GameObject(LayerName);
            var rt = go.AddComponent<RectTransform>();
            rt.SetParent(card, false);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(4f, 4f);   // stay inside the card's frame
            rt.offsetMax = new Vector2(-4f, -4f);
            var image = go.AddComponent<Image>();
            image.raycastTarget = false;          // clicks still reach the card
            go.AddComponent<LayoutElement>().ignoreLayout = true;
            return image;
        }

        /// <summary>
        /// Our CanvasGroup on each part to grey out (added once; at alpha 1 it changes nothing). A part that has a
        /// CanvasGroup of the game's own isn't greyed out: its alpha is the game's to set.
        /// </summary>
        private static List<CanvasGroup> Groups(GameObject[] parts, bool create)
        {
            var list = new List<CanvasGroup>();
            if (parts == null) return list;
            foreach (var go in parts)
            {
                if (go == null || go.WasCollected) continue;
                var group = go.GetComponent<CanvasGroup>();
                if (group == null)
                {
                    if (!create) continue;
                    group = go.AddComponent<CanvasGroup>();
                    OwnGroups.Add(group.Pointer);
                }
                else if (!OwnGroups.Contains(group.Pointer))
                {
                    if (!_loggedGameGroup) { _loggedGameGroup = true; MelonLogger.Msg($"[card] '{go.name}' has the game's own CanvasGroup: not greyed out"); }
                    continue;
                }
                list.Add(group);
            }
            return list;
        }

        private static void Fade(Lit lit)
        {
            if (lit.Faded == null) return;
            foreach (var g in lit.Faded)
                if (g != null && !g.WasCollected) g.alpha = FadedAlpha;
        }

        private static void TurnOff(Lit lit)
        {
            if (lit.Layer != null && !lit.Layer.WasCollected) lit.Layer.gameObject.SetActive(false);
            if (lit.Name != null && !lit.Name.WasCollected && lit.Prefix != null)
            {
                var text = lit.Name.text ?? "";
                if (text.StartsWith(lit.Prefix, StringComparison.Ordinal)) lit.Name.text = text.Substring(lit.Prefix.Length);
            }
            if (lit.Faded != null)
                foreach (var g in lit.Faded)
                    if (g != null && !g.WasCollected) g.alpha = 1f;
        }

        private static void AddStar(Lit lit)
        {
            if (lit.Name == null || lit.Name.WasCollected || lit.Prefix == null) return;
            var text = lit.Name.text ?? "";
            if (!text.StartsWith(lit.Prefix, StringComparison.Ordinal)) lit.Name.text = lit.Prefix + text;
        }

        /// <summary>A gold star if the name's font has one, else a plain gold marker.</summary>
        private static string PrefixFor(TMP_Text name)
        {
            if (name == null) return null;
            bool star = HasGlyph(name, '★');
            if (!_loggedGlyphs)
            {
                _loggedGlyphs = true;
                MelonLogger.Msg($"[card] priority star in the name font ({name.font?.name}): {(star ? "yes" : "no, using a marker")}");
            }
            return star ? "<color=#FFD24A>★</color> " : "<color=#FFD24A>>></color> ";
        }

        public static bool HasGlyph(TMP_Text tmp, char c)
        {
            try { return tmp != null && tmp.font != null && tmp.font.HasCharacter(c, true, false); }
            catch { return false; }
        }
    }
}
