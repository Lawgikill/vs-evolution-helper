using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using EvolutionHelper.Shared;
using Il2CppInterop.Runtime;
using Il2CppTMPro;
using Il2CppVampireSurvivors;
using Il2CppVampireSurvivors.Graphics;
using Il2CppVampireSurvivors.UI;
using MelonLoader;
using MelonLoader.Utils;
using UnityEngine;
using UnityEngine.UI;

namespace EvolutionHelper
{
    /// <summary>
    /// Developer aid: draws level-up cards through the real hint code and saves a screenshot, so formatting can be
    /// checked without playing to a level-up. Create UserData\EvolutionHelper.preview while the game runs; the result
    /// is UserData\EvolutionHelper_preview.png. Uses copies of the game's own card prefab (its scripts removed, so the
    /// copies only draw); falls back to look-alike cards if the prefab isn't loaded.
    /// </summary>
    internal static class CardPreview
    {
        private static float _nextCheck;
        private static GameObject _root;
        private static RectTransform _column;
        private static int _frames;
        private static bool _tall;
        private static readonly List<(TMP_Text Text, List<RichText.CardHint> Lines, string Priority, List<Advice.Warning> Warnings,
                                      PickRating Rating, Transform Card, TMP_Text Name, Image Background, GameObject[] Fade)> Pending = new();
        /// <summary>Samples treated as lying on the stage, to show the "pick it up there instead" warning.</summary>
        private static readonly HashSet<string> PreviewOnStage = new HashSet<string> { "Spinach", "Fire Wand" };
        /// <summary>A sample that shows the slot warning (as if a priority pick still needed the last weapon slot).</summary>
        private const string PreviewSlotWarning = "Runetracer";

        private static string Trigger => Path.Combine(MelonEnvironment.UserDataDirectory, "EvolutionHelper.preview");
        private static string Output => Path.Combine(MelonEnvironment.UserDataDirectory, "EvolutionHelper_preview.png");

        /// <summary>One card per kind of pick, best first (the column runs off a 1080p screen after about six cards).</summary>
        private static readonly (string Name, string Description)[] Samples =
        {
            ("Crown", "Gains 8% more experience."),          // gold, if it's a priority pick in the companion (else plain: new)
            ("Whip", "Base Damage up by 5."),                 // bright green: Hollow Heart is held
            ("King Bible", "Orbits around the character."),   // softer green: Spellbinder is missing
            ("Cherry Bomb", "Bounces around, then explodes."), // faint green: held, in no evolution
            // Plain: a new item. Too long to leave room for a full-size hint: exercises the last-resort path.
            ("Clock Lancet", "Chance to freeze enemies in time. Frozen enemies take extra damage and move slower for a while after thawing."),
            // Red: lying on the stage. Its partner isn't held either: shows a missing ingredient that must be maxed.
            ("Spinach", "Raises inflicted damage by 10%."),
            ("Runetracer", "Passes through enemies, bounces around."), // red: the slot warning
        };

        public static void Tick()
        {
            if (_root != null)
            {
                try { Step(); }
                catch (Exception ex) { MelonLogger.Warning("Card preview failed: " + ex); Cleanup(); }
                return;
            }
            if (Time.unscaledTime < _nextCheck) return;
            _nextCheck = Time.unscaledTime + 1f;
            if (!File.Exists(Trigger)) return;
            // The trigger file may hold a hint line height (%) to try out, or "tall" for cards grown like a page with room.
            _tall = false;
            try
            {
                var arg = File.ReadAllText(Trigger).Trim();
                if (int.TryParse(arg, out var lh) && lh > 0) CardAnnotator.HintLineHeight = lh;
                _tall = arg.Equals("tall", StringComparison.OrdinalIgnoreCase);
            }
            catch { }
            try { File.Delete(Trigger); } catch { }
            try { Build(); }
            catch (Exception ex) { MelonLogger.Warning("Card preview failed: " + ex); Cleanup(); }
        }

        private static void Step()
        {
            _frames++;
            if (_frames == 2)
            {
                // Layout has run: the cards have their real sizes now, so the hints can be fitted like in a run.
                if (_column != null) LayoutRebuilder.ForceRebuildLayoutImmediate(_column);
                foreach (var (text, lines, priority, warnings, rating, card, name, background, fade) in Pending)
                {
                    // Only the text box grows here (enough to check what fits), not the card behind it.
                    if (_tall) text.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, text.rectTransform.rect.height + CardHeights.MaxExtra);
                    CardAnnotator.Apply(text, lines, preview: true, priority: priority, warnings: warnings);
                    CardHighlight.Set(card, name, CardLooks.Of(rating), background, "preview", fade);
                }
                Pending.Clear();
            }
            else if (_frames == 5) ScreenCapture.CaptureScreenshot(Output);
            else if (_frames >= 12)
            {
                Cleanup();
                MelonLogger.Msg("Card preview saved: " + Output);
            }
        }

        private static void Cleanup()
        {
            if (_root != null) UnityEngine.Object.Destroy(_root);
            _root = null;
            _column = null;
            Pending.Clear();
        }

        private static void Build()
        {
            var idx = CatalogBuilder.EnsureBuilt();
            if (idx == null) { MelonLogger.Warning("Card preview: game data not loaded yet"); return; }

            // Roughly the runs in the screenshots that prompted this.
            var held = EvolutionLogic.HeldMap(new[]
            {
                Held(idx, "Whip", 5), Held(idx, "Hollow Heart", 1), Held(idx, "Magic Wand", 1), Held(idx, "Empty Tome", 1),
                Held(idx, "King Bible", 3), Held(idx, "Garlic", 2), Held(idx, "Santa Water", 2), Held(idx, "Umbra", 1),
                Held(idx, "Cherry Bomb", 1),
            }.Where(h => h != null));

            _root = new GameObject("EvolutionHelper.CardPreview");
            UnityEngine.Object.DontDestroyOnLoad(_root);
            var canvas = _root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32000;
            _frames = 0;

            if (!BuildFromGamePrefab(idx, held)) BuildLookAlike(idx, held);
        }

        /// <summary>The preview's pretend stage items, as ids (missing ones show in blue in the formulas).</summary>
        private static HashSet<string> StageIds(CatalogIndex idx)
        {
            var ids = new HashSet<string>();
            foreach (var name in PreviewOnStage) { var id = Id(idx, name); if (id != null) ids.Add(id); }
            return ids;
        }

        private static List<Advice.Warning> Warnings(CatalogIndex idx, string id, string name, Dictionary<string, HeldItem> held)
        {
            var list = new List<Advice.Warning>();
            if (PreviewOnStage.Contains(name) && FloorLogic.SuggestSkip(idx, id, held, new HashSet<string> { id }, PriorityPicks.Ids))
                list.Add(new Advice.Warning { Head = "ON THIS STAGE", Text = "pick it up there instead" });
            if (name == PreviewSlotWarning && !held.ContainsKey(id))
                list.Add(new Advice.Warning { Head = "LAST WEAPON SLOT", Text = "keep it for Pentagram (Gorgeous Moon)" });
            return list;
        }

        private static PickRating Rate(CatalogIndex idx, string id, Dictionary<string, HeldItem> held, List<Advice.Warning> warnings) =>
            PickRating.Rate(idx, id, held, StageIds(idx), PriorityPicks.Ids, GameState.AvailabilityNow(idx, held), warnings.Count > 0, Advice.Limits(GameState.MainPlayer()));

        private static HeldItem Held(CatalogIndex idx, string name, int level)
        {
            var id = Id(idx, name);
            if (id == null) return null;
            int max = idx.Item(id)?.MaxLevel ?? 8;
            return new HeldItem { Id = id, Level = Math.Min(level, max), MaxLevel = max, IsMax = level >= max };
        }

        private static string Id(CatalogIndex idx, string name) =>
            idx.Catalog.Items.FirstOrDefault(i => !i.Evolved && string.Equals(i.Name, name, StringComparison.OrdinalIgnoreCase))?.Id;

        // ---------------------------------------------------------------------------------- the game's own card

        private static bool BuildFromGamePrefab(CatalogIndex idx, Dictionary<string, HeldItem> held)
        {
            LevelUpItemUI prefab = null;
            foreach (var o in Resources.FindObjectsOfTypeAll(Il2CppType.Of<LevelUpItemUI>()))
            {
                prefab = o.TryCast<LevelUpItemUI>();
                if (prefab != null) break;
            }
            if (prefab == null) return false;

            // Scale like the game's UI.
            var scaler = _root.AddComponent<CanvasScaler>();
            foreach (var o in Resources.FindObjectsOfTypeAll(Il2CppType.Of<CanvasScaler>()))
            {
                var s = o.TryCast<CanvasScaler>();
                if (s == null || !s.isActiveAndEnabled) continue;
                scaler.uiScaleMode = s.uiScaleMode;
                scaler.referenceResolution = s.referenceResolution;
                scaler.screenMatchMode = s.screenMatchMode;
                scaler.matchWidthOrHeight = s.matchWidthOrHeight;
                scaler.scaleFactor = s.scaleFactor;
                scaler.referencePixelsPerUnit = s.referencePixelsPerUnit;
                MelonLogger.Msg($"Card preview: UI scale from '{s.gameObject.name}': mode {s.uiScaleMode}, reference {s.referenceResolution}, match {s.matchWidthOrHeight}");
                break;
            }

            // A column the width of the level-up page's card container.
            float width = 0f;
            foreach (var o in Resources.FindObjectsOfTypeAll(Il2CppType.Of<LevelUpPage>()))
            {
                var page = o.TryCast<LevelUpPage>();
                if (page?.Container != null) { width = page.Container.rect.width; break; }
            }
            var prefabRect = prefab.GetComponent<RectTransform>();
            if (width < 100f && prefabRect != null) width = prefabRect.rect.width;
            if (width < 100f) width = 300f;

            var holder = new GameObject("Column");
            holder.SetActive(false); // the copies' scripts are removed before anything wakes up
            _column = holder.AddComponent<RectTransform>();
            _column.SetParent(_root.transform, false);
            _column.anchorMin = _column.anchorMax = _column.pivot = new Vector2(0.5f, 0.5f);
            _column.sizeDelta = new Vector2(width, 100f);
            var layout = holder.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 4f;
            layout.childControlWidth = true;
            layout.childForceExpandWidth = true;
            layout.childControlHeight = false;
            layout.childForceExpandHeight = false;
            holder.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            foreach (var (name, description) in Samples)
            {
                var id = Id(idx, name);
                if (id == null) continue;
                var copy = UnityEngine.Object.Instantiate(prefab.gameObject, _column);
                var ui = copy.GetComponent<LevelUpItemUI>();
                var desc = ui._Description;
                var level = ui._Level;
                var fresh = ui._New;
                var icon = ui._Icon;
                var background = ui._Background;
                var fade = CardAnnotator.FadeParts(ui);
                var nameLocalizer = ui._Name;
                var nameText = nameLocalizer != null ? nameLocalizer.GetComponent<TextMeshProUGUI>() : null;
                if (nameLocalizer != null) UnityEngine.Object.DestroyImmediate(nameLocalizer);
                UnityEngine.Object.DestroyImmediate(ui);

                bool isHeld = held.TryGetValue(id, out var h);
                if (nameText != null) nameText.text = name;
                if (level != null) level.text = isHeld ? $"level:{h.Level + 1}" : "";
                if (fresh != null) fresh.text = isHeld ? "" : "New!";
                if (icon != null)
                {
                    var data = CatalogBuilder.DataFor(id);
                    var sprite = data != null ? SpriteManager.GetSprite(data.frameName, data.texture, true) : null;
                    if (sprite != null) icon.sprite = sprite;
                }
                if (desc != null)
                {
                    desc.text = description;
                    var warnings = Warnings(idx, id, name, held);
                    Pending.Add((desc, RichText.CardLines(idx, id, held, GameState.AvailabilityNow(idx, held), StageIds(idx)),
                        PriorityLogic.Reason(idx, PriorityPicks.Ids, id, held), warnings, Rate(idx, id, held, warnings), copy.transform, nameText, background, fade));
                }
            }
            holder.SetActive(true);
            MelonLogger.Msg($"Card preview: {Pending.Count} copies of the game's card, column width {width:0.#}");
            return true;
        }

        // ---------------------------------------------------------------------------------- look-alike fallback

        // The real card's description box, as logged from a run ("[card] area 648.7x73.8 size 18 auto (12-18)
        // align MidlineLeft lineSpacing -30 canvas 0.9"), in canvas units.
        private const float CanvasScale = 0.9f, CardWidth = 720f, TextWidth = 648.7f, TextHeight = 73.8f,
            TitleSize = 20f, TextSize = 18f, TextMinSize = 12f, TextLineSpacing = -30f;

        private static void BuildLookAlike(CatalogIndex idx, Dictionary<string, HeldItem> held)
        {
            TMP_Text template = null;
            foreach (var o in Resources.FindObjectsOfTypeAll(Il2CppType.Of<TextMeshProUGUI>()))
            {
                var t = o.TryCast<TextMeshProUGUI>();
                if (t != null && t.font != null && (t.font.name ?? "").StartsWith("Courier")) { template = t; break; }
                if (t != null && t.font != null && template == null) template = t;
            }
            var scaler = _root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            scaler.scaleFactor = CanvasScale;
            float y = -20f;
            foreach (var (name, description) in Samples)
            {
                var id = Id(idx, name);
                if (id == null) continue;
                var card = new GameObject("Card");
                var rt = card.AddComponent<RectTransform>();
                rt.SetParent(_root.transform, false);
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
                rt.pivot = new Vector2(0.5f, 1f);
                rt.sizeDelta = new Vector2(CardWidth, TextHeight + 70f);
                rt.anchoredPosition = new Vector2(0f, y);
                card.AddComponent<Image>().color = new Color(0.66f, 0.66f, 0.68f, 1f);
                var title = Text(rt, template, name + IconAtlas.Tag(id), new Vector2(110f, -12f), new Vector2(CardWidth - 130f, 40f), TitleSize, false);
                var desc = Text(rt, template, description, new Vector2(20f, -58f), new Vector2(TextWidth, TextHeight), TextSize, true);
                var warnings = Warnings(idx, id, name, held);
                Pending.Add((desc, RichText.CardLines(idx, id, held, GameState.AvailabilityNow(idx, held), StageIds(idx)),
                    PriorityLogic.Reason(idx, PriorityPicks.Ids, id, held), warnings, Rate(idx, id, held, warnings), rt, title, null, new[] { title.gameObject }));
                y -= 190f;
            }
            MelonLogger.Msg("Card preview: game card prefab not loaded, using look-alike cards");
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
            tmp.fontSizeMin = autoSize ? TextMinSize : 8f;
            tmp.color = Color.white; // the real card: white text with the font material's dark outline
            tmp.alignment = autoSize ? TextAlignmentOptions.MidlineLeft : TextAlignmentOptions.TopLeft;
            if (autoSize) tmp.lineSpacing = TextLineSpacing;
            if (IconAtlas.Primary != null) tmp.spriteAsset = IconAtlas.Primary;
            tmp.text = text;
            return tmp;
        }
    }
}
