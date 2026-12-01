using System;
using System.Collections.Generic;
using Il2CppTMPro;
using MelonLoader;
using UnityEngine;
using UnityEngine.UI;

namespace EvolutionHelper
{
    /// <summary>
    /// Makes a level-up card loud for a priority pick: a pulsing gold layer over the card's background (above the
    /// game's background, below its text and icons, never catching clicks) and a gold star before the name.
    /// The layer is our own object, so turning it off leaves the game's card exactly as it was.
    /// </summary>
    internal static class CardHighlight
    {
        private const string LayerName = "EvolutionHelper.Priority";
        private static readonly Color Gold = new Color(1f, 0.80f, 0.18f, 1f);
        private const float AlphaLow = 0.22f, AlphaHigh = 0.55f, Speed = 3.4f;

        private sealed class Lit
        {
            public Image Layer;
            public TMP_Text Name;
            public string Prefix;
            public string Group; // which screen lit it, so closing one screen doesn't switch off another's
        }

        public const string LevelUp = "levelup";
        public const string Selection = "selection";

        private static readonly Dictionary<IntPtr, Lit> Cards = new();
        private static bool _loggedGlyphs;

        /// <summary>
        /// Light up a card (or turn it off). <paramref name="card"/> is the card's root object; <paramref name="background"/>
        /// the game's background image for it, if it has its own object (the layer goes right above that).
        /// </summary>
        public static void Set(Transform card, TMP_Text name, bool on, Image background = null, string group = LevelUp)
        {
            if (card == null) return;
            var key = card.Pointer;
            if (!on)
            {
                if (Cards.TryGetValue(key, out var old)) { TurnOff(old); Cards.Remove(key); }
                else TurnOff(new Lit { Layer = FindLayer(card), Name = name, Prefix = PrefixFor(name) });
                return;
            }

            var layer = FindLayer(card) ?? CreateLayer(card);
            layer.gameObject.SetActive(true);
            // Drawn right after the card's background (the card itself, or its own background object), before its contents.
            int index = 0;
            if (background != null && !background.WasCollected && background.transform.parent != null && background.transform.parent.Pointer == card.Pointer)
                index = background.transform.GetSiblingIndex() + 1;
            if (layer.transform.GetSiblingIndex() < index) index--; // moving it down shifts the ones after it
            layer.transform.SetSiblingIndex(index);
            var lit = new Lit { Layer = layer, Name = name, Prefix = PrefixFor(name), Group = group };
            Cards[key] = lit;
            AddStar(lit);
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
            float t = (Mathf.Sin(Time.unscaledTime * Speed) + 1f) * 0.5f;
            var c = Gold;
            c.a = Mathf.Lerp(AlphaLow, AlphaHigh, t);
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

        private static void TurnOff(Lit lit)
        {
            if (lit.Layer != null && !lit.Layer.WasCollected) lit.Layer.gameObject.SetActive(false);
            if (lit.Name != null && !lit.Name.WasCollected && lit.Prefix != null)
            {
                var text = lit.Name.text ?? "";
                if (text.StartsWith(lit.Prefix, StringComparison.Ordinal)) lit.Name.text = text.Substring(lit.Prefix.Length);
            }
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
