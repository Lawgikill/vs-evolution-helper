using System;
using System.Collections.Generic;
using Il2CppTMPro;
using Il2CppVampireSurvivors;
using Il2CppVampireSurvivors.UI;
using MelonLoader;
using UnityEngine;
using UnityEngine.UI;

namespace EvolutionHelper
{
    /// <summary>
    /// Makes the level-up cards taller when some card's hints don't all fit and the page has room for it.
    /// The cards sit in a scroll view's vertical layout that doesn't control their height; every card on the page
    /// grows by the same amount: an even share of the free space (above "Increase your Luck" when that shows), at
    /// most <see cref="MaxExtra"/>. Card contents keep their place relative to the card's top; the description box
    /// takes the extra height. Sizes are always set from the card's original ones, so reused cards don't keep growing.
    /// </summary>
    internal static class CardHeights
    {
        /// <summary>About one more hint line.</summary>
        public const float MaxExtra = 24f;
        private const float Margin = 6f;

        private sealed class Saved
        {
            public float Height;
            public float Applied;
            public readonly List<(RectTransform Rt, float Y, bool IsDescription, float DescHeight)> Children = new();
        }

        private static readonly Dictionary<IntPtr, Saved> Originals = new();
        private static bool _logged;

        /// <summary>
        /// Sizes every card on the page. Returns the cards whose description box changed size (their hints need
        /// laying out again), or null if nothing changed.
        /// </summary>
        public static List<LevelUpItemUI> Update(RectTransform container, TMP_Text luckText, bool grow)
        {
            if (container == null) return null;
            var cards = new List<(LevelUpItemUI Ui, RectTransform Rt)>();
            foreach (var child in container)
            {
                var t = child.Cast<Transform>();
                if (!t.gameObject.activeSelf) continue;
                var ui = t.GetComponent<LevelUpItemUI>();
                var rt = t.TryCast<RectTransform>();
                if (ui != null && rt != null) cards.Add((ui, rt));
            }
            if (cards.Count == 0) return null;

            var luck = luckText != null ? luckText.rectTransform : null;
            RestoreLuck(); // measure from where the game put it
            float extra = 0f, push = 0f;
            if (grow) (extra, push) = Plan(container, luckText, cards);
            if (push > 0 && luck != null) PushLuck(luck, container, push);
            List<LevelUpItemUI> changed = null;
            foreach (var (ui, rt) in cards)
            {
                var saved = Remember(ui, rt);
                bool sizeLost = Math.Abs(rt.rect.height - (saved.Height + saved.Applied)) > 0.5f; // the game reset it
                if (!sizeLost && Math.Abs(saved.Applied - extra) < 0.5f) continue;
                Resize(rt, saved, extra);
                (changed ??= new()).Add(ui);
            }
            if (changed != null) LayoutRebuilder.MarkLayoutForRebuild(container);
            if (changed != null && !_logged)
            {
                _logged = true;
                MelonLogger.Msg($"[card] heights: {cards.Count} cards, +{extra:0.#} each, Luck text moved down {push:0.#}");
            }
            return changed;
        }

        /// <summary>Puts the "Increase your Luck" text back where the game had it (also when the page closes).</summary>
        public static void RestoreLuck()
        {
            if (_luck != null && !_luck.WasCollected) _luck.anchoredPosition = _luckOrigin;
            _luck = null;
        }

        private static RectTransform _luck;
        private static Vector2 _luckOrigin;

        private static void PushLuck(RectTransform luck, RectTransform container, float push)
        {
            // push is in the container's units; the text moves in its parent's.
            float scale = luck.parent != null && luck.parent.lossyScale.y != 0 ? container.lossyScale.y / luck.parent.lossyScale.y : 1f;
            _luck = luck;
            _luckOrigin = luck.anchoredPosition;
            luck.anchoredPosition = new Vector2(_luckOrigin.x, _luckOrigin.y - push * scale);
        }

        /// <summary>
        /// How much taller each card gets, and how far the Luck text (shown under 3 cards) moves down to make room.
        /// Cards may use the visible area down to its bottom, minus room for the Luck text when it shows.
        /// </summary>
        private static (float Extra, float Push) Plan(RectTransform container, TMP_Text luckText, List<(LevelUpItemUI Ui, RectTransform Rt)> cards)
        {
            var corners = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Vector3>(4);
            var viewport = container.parent != null ? container.parent.TryCast<RectTransform>() : null;
            if (viewport == null) return (0, 0);
            viewport.GetWorldCorners(corners);
            float limit = container.InverseTransformPoint(corners[0]).y + Margin; // container space, y up
            float? luckTop = null;
            if (luckText != null && luckText.gameObject.activeInHierarchy && !string.IsNullOrWhiteSpace(luckText.text))
            {
                var b = luckText.textBounds;
                var t = luckText.transform;
                float top = container.InverseTransformPoint(t.TransformPoint(new Vector3(b.center.x, b.max.y, 0))).y;
                float bottom = container.InverseTransformPoint(t.TransformPoint(new Vector3(b.center.x, b.min.y, 0))).y;
                limit += (top - bottom) + Margin; // keep room for the text between the cards and the area's bottom
                luckTop = top;
            }

            var layout = container.GetComponent<VerticalLayoutGroup>();
            float used = layout != null ? layout.padding.top + layout.spacing * (cards.Count - 1) : 0;
            foreach (var (ui, rt) in cards) used += Remember(ui, rt).Height;
            float roomTop = container.rect.yMax;
            float extra = Math.Max(0f, Math.Min(MaxExtra, (roomTop - limit - used) / cards.Count));
            float cardsBottom = roomTop - used - extra * cards.Count;
            float push = luckTop.HasValue ? Math.Max(0f, luckTop.Value - (cardsBottom - Margin)) : 0f;
            return (extra, push);
        }

        private static Saved Remember(LevelUpItemUI ui, RectTransform rt)
        {
            if (Originals.TryGetValue(ui.Pointer, out var saved)) return saved;
            saved = new Saved { Height = rt.rect.height };
            var desc = ui._Description != null ? ui._Description.rectTransform : null;
            foreach (var child in rt)
            {
                var c = child.Cast<Transform>().TryCast<RectTransform>();
                if (c == null || Math.Abs(c.anchorMin.y - c.anchorMax.y) > 0.001f) continue; // stretches with the card
                bool isDesc = desc != null && c.Pointer == desc.Pointer;
                saved.Children.Add((c, c.anchoredPosition.y, isDesc, isDesc ? c.rect.height : 0));
            }
            Originals[ui.Pointer] = saved;
            return saved;
        }

        private static void Resize(RectTransform card, Saved saved, float extra)
        {
            card.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, saved.Height + extra);
            foreach (var (c, y, isDesc, descHeight) in saved.Children)
            {
                if (c == null || c.WasCollected) continue;
                // The card grows downwards; an anchor at height a (0 = bottom) moves down by extra*(1-a) from the top.
                float shift = extra * (1 - c.anchorMin.y);
                if (isDesc)
                {
                    c.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, descHeight + extra);
                    shift -= extra * (1 - c.pivot.y); // keep its top where it was; it grows downwards
                }
                var p = c.anchoredPosition;
                c.anchoredPosition = new Vector2(p.x, y + shift);
            }
            saved.Applied = extra;
        }
    }
}
