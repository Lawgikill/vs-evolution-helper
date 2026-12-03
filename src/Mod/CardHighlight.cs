using System;
using System.Collections.Generic;
using EvolutionHelper.Shared;
using Il2CppTMPro;
using MelonLoader;
using UnityEngine;
using UnityEngine.UI;

namespace EvolutionHelper
{
    /// <summary>How a card should look: as the game draws it, or rated S (Priority) to F (Warning), see
    /// <see cref="PickTier"/>.</summary>
    internal enum CardLook { Plain, Priority, Great, Good, Decent, Neutral, Warning }

    internal static class CardLooks
    {
        public static CardLook Of(PickRating rating)
        {
            if (rating == null) return CardLook.Plain;
            switch (rating.Tier)
            {
                case PickTier.S: return CardLook.Priority;
                case PickTier.A: return CardLook.Great;
                case PickTier.B: return CardLook.Good;
                case PickTier.C: return CardLook.Decent;
                case PickTier.D: return CardLook.Neutral;
                default: return CardLook.Warning;
            }
        }
    }

    /// <summary>
    /// Makes a card's rating loud. Every rated card gets its tier letter before the name, in the tier's colour. The good
    /// ones get a layer over the card's background (above the game's background, below its text and icons, never
    /// catching clicks): pulsing gold for a priority pick (S, with a star), breathing green for A, a steady purple for
    /// B. A warned card (F) gets a fast-blinking red layer, and its icon and name are greyed out (the card's text fades
    /// too, see <see cref="RichText.Fade"/>), so only the warning stays sharp. The layer and the fading are our own
    /// objects, so turning them off leaves the game's card exactly as it was.
    /// </summary>
    internal static class CardHighlight
    {
        private const string LayerName = "EvolutionHelper.Priority";
        private static readonly Color Gold = new Color(1f, 0.80f, 0.18f, 1f);
        private static readonly Color Green = new Color(0.25f, 0.88f, 0.30f, 1f);
        private static readonly Color Purple = new Color(0.60f, 0.38f, 1f, 1f);
        private static readonly Color Red = new Color(0.95f, 0.08f, 0.08f, 1f);
        /// <summary>What a warned card's greyed-out parts keep of their opacity.</summary>
        public const float FadedAlpha = 0.4f;

        private sealed class Lit
        {
            public CardLook Look;
            public bool HasLayer;
            public Image Layer;
            public TMP_Text Name;
            public string Prefix;
            public string Group; // which screen lit it, so closing one screen doesn't switch off another's
            public List<CanvasGroup> Faded;
        }

        public const string LevelUp = "levelup";
        public const string Selection = "selection";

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
                TurnOff(new Lit { Layer = FindLayer(card), Name = name, Faded = Groups(fade, false) });
                StripAnyPrefix(name);
            }
            if (look == CardLook.Plain) return;

            Image layer = null;
            if (HasLayer(look))
            {
                layer = FindLayer(card) ?? CreateLayer(card);
                layer.gameObject.SetActive(true);
                // Drawn right after the card's background (the card itself, or its own background object), before its contents.
                int index = 0;
                if (background != null && !background.WasCollected && background.transform.parent != null && background.transform.parent.Pointer == card.Pointer)
                    index = background.transform.GetSiblingIndex() + 1;
                if (layer.transform.GetSiblingIndex() < index) index--; // moving it down shifts the ones after it
                layer.transform.SetSiblingIndex(index);
            }
            var lit = new Lit
            {
                Look = look, HasLayer = layer != null, Layer = layer, Name = name, Group = group,
                Prefix = PrefixFor(look, name),
                Faded = look == CardLook.Warning ? Groups(fade, true) : null,
            };
            Cards[key] = lit;
            AddPrefix(lit);
            Fade(lit);
            if (lit.HasLayer) Paint(lit);
        }

        /// <summary>S, A, B and F light up the card; C and D only get their letter.</summary>
        private static bool HasLayer(CardLook look) =>
            look == CardLook.Priority || look == CardLook.Great || look == CardLook.Good || look == CardLook.Warning;

        /// <summary>Every frame (LateUpdate): pulse, and put the tier letter back if the game rewrote the name.</summary>
        public static void Pulse()
        {
            if (Cards.Count == 0) return;
            List<IntPtr> dead = null;
            foreach (var (key, lit) in Cards)
            {
                bool gone = lit.HasLayer ? lit.Layer == null || lit.Layer.WasCollected : lit.Name == null || lit.Name.WasCollected;
                if (gone) { (dead ??= new()).Add(key); continue; }
                if (lit.HasLayer) Paint(lit);
                AddPrefix(lit);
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
            // Each at its own pace, so none reads as another: red blinks fast, gold pulses, green breathes slowly,
            // purple holds still.
            Color c;
            float speed, low, high;
            switch (lit.Look)
            {
                case CardLook.Warning: c = Red; speed = 6f; low = 0.10f; high = 0.45f; break;
                case CardLook.Priority: c = Gold; speed = 3.4f; low = 0.22f; high = 0.55f; break;
                case CardLook.Great: c = Green; speed = 2.2f; low = 0.14f; high = 0.40f; break;
                default: c = Purple; speed = 0f; low = high = 0.20f; break;
            }
            float t = speed > 0f ? (Mathf.Sin(Time.unscaledTime * speed) + 1f) * 0.5f : 0f;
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

        private static void AddPrefix(Lit lit)
        {
            if (lit.Name == null || lit.Name.WasCollected || lit.Prefix == null) return;
            var text = lit.Name.text ?? "";
            if (!text.StartsWith(lit.Prefix, StringComparison.Ordinal)) lit.Name.text = lit.Prefix + text;
        }

        /// <summary>The tier letter in the tier's colour (S with a star, if the name's font has one).</summary>
        private static string PrefixFor(CardLook look, TMP_Text name)
        {
            if (name == null) return null;
            switch (look)
            {
                case CardLook.Priority:
                    bool star = HasGlyph(name, '★');
                    if (!_loggedGlyphs)
                    {
                        _loggedGlyphs = true;
                        MelonLogger.Msg($"[card] priority star in the name font ({name.font?.name}): {(star ? "yes" : "no, the letter alone")}");
                    }
                    return star ? PrefixStar : Prefix(TierS, "S");
                case CardLook.Great: return Prefix(TierA, "A");
                case CardLook.Good: return Prefix(TierB, "B");
                case CardLook.Decent: return Prefix(TierC, "C");
                case CardLook.Neutral: return Prefix(TierD, "D");
                case CardLook.Warning: return Prefix(TierF, "F");
                default: return null;
            }
        }

        // Bright, like the gold star the name had before tiers.
        private const string TierS = "#FFD24A", TierA = "#6BE36B", TierB = "#B48CFF", TierC = "#C8CCD8", TierD = "#8C8C99", TierF = "#FF5A5A";
        private static string Prefix(string color, string letter) => $"<color={color}><b>{letter}</b></color> ";
        private static readonly string PrefixStar = $"<color={TierS}><b>S</b>★</color> ";
        private static readonly string[] AllPrefixes =
        {
            PrefixStar, Prefix(TierS, "S"), Prefix(TierA, "A"), Prefix(TierB, "B"), Prefix(TierC, "C"), Prefix(TierD, "D"), Prefix(TierF, "F"),
        };

        /// <summary>Takes off a tier letter an earlier look left on a name the game reuses.</summary>
        private static void StripAnyPrefix(TMP_Text name)
        {
            if (name == null || name.WasCollected) return;
            var text = name.text ?? "";
            foreach (var p in AllPrefixes)
                if (text.StartsWith(p, StringComparison.Ordinal)) { name.text = text.Substring(p.Length); return; }
        }

        public static bool HasGlyph(TMP_Text tmp, char c)
        {
            try { return tmp != null && tmp.font != null && tmp.font.HasCharacter(c, true, false); }
            catch { return false; }
        }
    }
}
