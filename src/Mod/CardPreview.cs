using System;
using System.IO;
using System.Linq;
using EvolutionHelper.Shared;
using Il2CppInterop.Runtime;
using Il2CppTMPro;
using Il2CppVampireSurvivors;
using MelonLoader;
using MelonLoader.Utils;
using UnityEngine;
using UnityEngine.UI;

namespace EvolutionHelper
{
    /// <summary>
    /// Developer aid: draws sample level-up cards through the real hint code (text, icons, line fitting) and saves a
    /// screenshot, so formatting can be checked without playing to a level-up. Create
    /// UserData\EvolutionHelper.preview while the game runs; the result is UserData\EvolutionHelper_preview.png.
    /// </summary>
    internal static class CardPreview
    {
        private static float _nextCheck;
        private static GameObject _root;
        private static int _frames;

        private static string Trigger => Path.Combine(MelonEnvironment.UserDataDirectory, "EvolutionHelper.preview");
        private static string Output => Path.Combine(MelonEnvironment.UserDataDirectory, "EvolutionHelper_preview.png");

        public static void Tick()
        {
            if (_root != null)
            {
                _frames++;
                if (_frames == 4) ScreenCapture.CaptureScreenshot(Output);
                else if (_frames >= 10)
                {
                    UnityEngine.Object.Destroy(_root);
                    _root = null;
                    MelonLogger.Msg("Card preview saved: " + Output);
                }
                return;
            }
            if (Time.unscaledTime < _nextCheck) return;
            _nextCheck = Time.unscaledTime + 1f;
            if (!File.Exists(Trigger)) return;
            try { File.Delete(Trigger); } catch { }
            try { Build(); }
            catch (Exception ex)
            {
                MelonLogger.Warning("Card preview failed: " + ex);
                if (_root != null) UnityEngine.Object.Destroy(_root);
                _root = null;
            }
        }

        private static void Build()
        {
            var idx = CatalogBuilder.EnsureBuilt();
            if (idx == null) { MelonLogger.Warning("Card preview: game data not loaded yet"); return; }

            string Id(string name) => idx.Catalog.Items.FirstOrDefault(i => !i.Evolved && string.Equals(i.Name, name, StringComparison.OrdinalIgnoreCase))?.Id;
            HeldItem Held(string name, int level)
            {
                var id = Id(name);
                if (id == null) return null;
                int max = idx.Item(id)?.MaxLevel ?? 8;
                return new HeldItem { Id = id, Level = Math.Min(level, max), MaxLevel = max, IsMax = level >= max };
            }
            // Roughly the run in the screenshot that prompted this: Whip 5/8 + Hollow Heart, Magic Wand maxed, Empty Tome.
            var held = EvolutionLogic.HeldMap(new[]
            {
                Held("Whip", 5), Held("Hollow Heart", 1), Held("Magic Wand", 8), Held("Empty Tome", 1),
                Held("King Bible", 3), Held("Garlic", 2), Held("Clock Lancet", 2),
            }.Where(h => h != null));

            var template = FindDescriptionTemplate();
            _root = new GameObject("EvolutionHelper.CardPreview");
            UnityEngine.Object.DontDestroyOnLoad(_root);
            var canvas = _root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32000;

            var samples = new[]
            {
                ("Whip", "Base Damage up by 5."),
                ("Hollow Heart", "Max Health increases by 20%."),
                ("Empty Tome", "[All] Cooldown reduced by 8%."),
                ("Spellbinder", "Increases duration of weapon effects by 10%."),
                ("Gold Ring", "Gold Ring and Silver Ring together reduce the cooldown of weapons."),
            };
            float y = -20f;
            foreach (var (name, description) in samples)
            {
                var id = Id(name);
                if (id == null) continue;
                var tmp = MakeCard(_root.transform, template, name + IconAtlas.Tag(id), description, y);
                CardAnnotator.Apply(tmp, RichText.CardLines(idx, id, held));
                y -= 190f;
            }
            _frames = 0;
            MelonLogger.Msg($"Card preview: font '{template?.font?.name ?? "default"}', size {template?.fontSize ?? 0}, " +
                            $"area {template?.rectTransform.rect.width ?? 0}x{template?.rectTransform.rect.height ?? 0}");
        }

        /// <summary>The description text of the game's own level-up card (font, size, area), if one is loaded.</summary>
        private static TMP_Text FindDescriptionTemplate()
        {
            try
            {
                foreach (var o in Resources.FindObjectsOfTypeAll(Il2CppType.Of<LevelUpItemUI>()))
                {
                    var ui = o.TryCast<LevelUpItemUI>();
                    if (ui != null && ui._Description != null && ui._Description.font != null) return ui._Description;
                }
                foreach (var o in Resources.FindObjectsOfTypeAll(Il2CppType.Of<TextMeshProUGUI>()))
                {
                    var t = o.TryCast<TextMeshProUGUI>();
                    if (t != null && t.font != null) return t;
                }
            }
            catch (Exception ex) { MelonLogger.Warning("Card preview: no template text: " + ex.Message); }
            return null;
        }

        // Measured from a 1080p screenshot of a real level-up card; the prefab's own sizes are pre-layout placeholders.
        // Once a real card has been seen, the mod logs its actual metrics ("Card text: …") to refine these.
        private const float CardWidth = 606f, TextWidth = 560f, TextHeight = 66f, TitleSize = 24f, TextSize = 21f;

        private static TMP_Text MakeCard(Transform parent, TMP_Text template, string title, string description, float y)
        {
            float width = CardWidth, textHeight = TextHeight;

            var card = new GameObject("Card");
            var rt = card.AddComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.sizeDelta = new Vector2(width, textHeight + 70f);
            rt.anchoredPosition = new Vector2(0f, y);
            card.AddComponent<Image>().color = new Color(0.66f, 0.66f, 0.68f, 1f);

            Text(rt, template, title, new Vector2(110f, -12f), new Vector2(width - 130f, 40f), TitleSize, false);
            return Text(rt, template, description, new Vector2(20f, -58f), new Vector2(TextWidth, textHeight), TextSize, true);
        }

        private static TMP_Text Text(RectTransform parent, TMP_Text template, string text, Vector2 topLeft, Vector2 size, float fontSize, bool autoSize)
        {
            var go = new GameObject("Text");
            var rt = go.AddComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = topLeft;
            rt.sizeDelta = size;
            var tmp = go.AddComponent<TextMeshProUGUI>();
            if (template != null)
            {
                tmp.font = template.font;
                tmp.fontSharedMaterial = template.fontSharedMaterial;
            }
            tmp.fontSize = fontSize;
            tmp.enableAutoSizing = autoSize;
            tmp.fontSizeMax = fontSize;
            tmp.fontSizeMin = 8f;
            tmp.color = new Color(0.1f, 0.1f, 0.12f, 1f);
            tmp.alignment = TextAlignmentOptions.TopLeft;
            if (IconAtlas.Primary != null) tmp.spriteAsset = IconAtlas.Primary;
            tmp.text = text;
            return tmp;
        }
    }
}
