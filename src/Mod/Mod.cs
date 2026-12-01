using System;
using System.Collections.Generic;
using EvolutionHelper.Shared;
using MelonLoader;
using UnityEngine;

[assembly: MelonInfo(typeof(EvolutionHelper.Mod), "Evolution Helper", EvolutionHelper.BuildInfo.Version, EvolutionHelper.BuildInfo.RepoOwner,
    "https://github.com/" + EvolutionHelper.BuildInfo.RepoOwner + "/" + EvolutionHelper.BuildInfo.RepoName)]
[assembly: MelonGame("poncle", "Vampire Survivors")]
[assembly: HarmonyDontPatchAll] // hooks are applied individually in Patches.Apply

namespace EvolutionHelper
{
    public sealed class Mod : MelonMod
    {
        internal static MelonPreferences_Entry<bool> ShowOverlay;
        internal static MelonPreferences_Entry<bool> HideOverlayWithCompanion;
        internal static MelonPreferences_Entry<bool> AnnotateCards;
        internal static MelonPreferences_Entry<int> CardLines;
        internal static MelonPreferences_Entry<bool> ShowIcons;
        internal static MelonPreferences_Entry<KeyCode> ToggleKey;
        internal static MelonPreferences_Entry<float> OverlayX;
        internal static MelonPreferences_Entry<float> OverlayY;
        internal static MelonPreferences_Entry<int> FontSize;
        internal static MelonPreferences_Entry<int> MaxRows;
        internal static MelonPreferences_Entry<bool> ShowMinimap;
        internal static MelonPreferences_Entry<KeyCode> MinimapKey;
        internal static MelonPreferences_Entry<float> MinimapWidth;
        internal static MelonPreferences_Entry<float> MinimapZoom;
        internal static MelonPreferences_Entry<KeyCode> PauseKey;
        private bool _minimapKeyDown, _pauseKeyDown; // IMGUI repeats KeyDown while a key is held: one toggle per press

        private const float StateSeconds = 0.25f;
        private const float OverlaySeconds = 0.5f;
        private float _nextState, _nextOverlay;
        private int _publishedCatalog = -1;
        private bool _inRun;
        private bool _showWhileCompanion; // F8 while the companion hides the overlay
        private Dictionary<string, HeldItem> _held = new();
        private Availability _availability = Availability.Everything;

        private string _overlayText;
        private GUIStyle _style;
        private GUIContent _content;
        private Vector2 _size;
        private bool _sizeDirty = true;
        private bool _guiFailed;

        public override void OnInitializeMelon()
        {
            var cat = MelonPreferences.CreateCategory("EvolutionHelper", "Evolution Helper");
            ShowOverlay = cat.CreateEntry("ShowOverlay", true, "Show the in-game evolution overlay during runs");
            HideOverlayWithCompanion = cat.CreateEntry("HideOverlayWithCompanion", true, "Hide the in-game overlay while the companion app is connected");
            AnnotateCards = cat.CreateEntry("AnnotateCards", true, "Add evolution hints to level-up options");
            CardLines = cat.CreateEntry("CardLines", 2, "Hint lines per level-up option (more are summarised as '+N more')");
            ShowIcons = cat.CreateEntry("ShowIcons", true, "Show item icons in the hints");
            ToggleKey = cat.CreateEntry("ToggleKey", KeyCode.F8, "Key that shows/hides the in-game overlay");
            OverlayX = cat.CreateEntry("OverlayX", 12f, "Overlay left edge, in pixels");
            OverlayY = cat.CreateEntry("OverlayY", 160f, "Overlay top edge, in pixels");
            FontSize = cat.CreateEntry("FontSize", 15, "Overlay font size");
            MaxRows = cat.CreateEntry("MaxRows", 12, "Maximum evolutions listed in the overlay");
            ShowMinimap = cat.CreateEntry("ShowMinimap", true, "Show a small copy of the pause screen's map in the top-right corner during runs (when you have the map)");
            MinimapKey = cat.CreateEntry("MinimapKey", KeyCode.M, "Key that shows/hides the minimap");
            MinimapWidth = cat.CreateEntry("MinimapWidth", 300f, "Minimap width, in the game's UI units");
            MinimapZoom = cat.CreateEntry("MinimapZoom", 0f, "Minimap zoom (set with its + and - buttons; 0 = the game's default)");
            PauseKey = cat.CreateEntry("PauseKey", KeyCode.P, "Key that pauses the run without the pause screen (the Pause key works too)");

            Patches.Apply(HarmonyInstance);
            Bridge.Start(BuildInfo.Version);
            CompanionLauncher.TryStart();
            LoggerInstance.Msg($"Loaded v{BuildInfo.Version}. Overlay toggle key: {ToggleKey.Value}");
        }

        public override void OnDeinitializeMelon() => Bridge.Stop();

        public override void OnUpdate()
        {
            try
            {
                CatalogBuilder.Tick();
                CardPreview.Tick();
                SelectionPreview.Tick();
                DevTools.Tick();
                PriorityPicks.Tick();
                var idx = CatalogBuilder.Index;
                if (idx != null && CatalogBuilder.Version != _publishedCatalog)
                {
                    _publishedCatalog = CatalogBuilder.Version;
                    Bridge.PublishCatalog(idx.Catalog, idx.Catalog.GameVersion);
                }
                UnlockGuideBuilder.Tick(_inRun);
                Minimap.Tick(_inRun);
                QuickPause.Tick();

                float now = Time.unscaledTime;
                if (now >= _nextState)
                {
                    _nextState = now + StateSeconds;
                    var state = GameState.Capture();
                    if (state.InRun && !_inRun) { CatalogBuilder.OnDataChanged(Il2CppVampireSurvivors.Framework.GM.Core?.DataManager); Unlocks.NewRun(); } // refresh for this run
                    if (!state.InRun && _inRun) UnlockGuideBuilder.ProgressSoon(); // a run just ended: unlocks may have changed
                    _inRun = state.InRun;
                    _held = EvolutionLogic.HeldMap(state.Held);
                    _availability = CatalogBuilder.Index == null ? Availability.Everything
                        : Availability.ForRun(CatalogBuilder.Index, _held.Keys, state.Pool, CatalogBuilder.Index.Catalog.Unlocked);
                    Bridge.PublishState(state);
                }

                if (now >= _nextOverlay)
                {
                    _nextOverlay = now + OverlaySeconds;
                    RefreshOverlayText();
                }
            }
            catch (Exception ex)
            {
                LoggerInstance.Warning("Update failed: " + ex.Message);
                _nextState = _nextOverlay = Time.unscaledTime + 5f; // back off instead of spamming
            }
        }

        public override void OnLateUpdate()
        {
            CardAnnotator.LateUpdate();
            SelectionAnnotator.LateUpdate();
            try { CardHighlight.Pulse(); } catch (Exception ex) { CardAnnotator.LogOnce("Card highlight failed: " + ex.Message); }
            try { Screens.UpdateNote(); } catch (Exception ex) { CardAnnotator.LogOnce("Companion note failed: " + ex.Message); }
        }

        private bool CompanionHidesOverlay => HideOverlayWithCompanion.Value && Bridge.Connected;
        private bool OverlayVisible => _inRun && (CompanionHidesOverlay ? _showWhileCompanion : ShowOverlay.Value);

        private void RefreshOverlayText()
        {
            if (!_inRun) { _overlayText = null; return; }
            var lines = new List<string>
            {
                $"<b>EVOLUTIONS</b>  <color={RichText.Grey}><size={Math.Max(9, FontSize.Value - 3)}>[{ToggleKey.Value}] hide</size></color>",
            };
            lines.AddRange(RichText.OverlayLines(CatalogBuilder.Index, _held, MaxRows.Value, _availability));
            var text = string.Join("\n", lines);
            if (text != _overlayText) { _overlayText = text; _sizeDirty = true; }
        }

        private void Toggle()
        {
            if (CompanionHidesOverlay) { _showWhileCompanion = !_showWhileCompanion; return; }
            ShowOverlay.Value = !ShowOverlay.Value;
            MelonPreferences.Save();
        }

        public override void OnGUI()
        {
            if (_guiFailed) return;
            try
            {
                // Hotkey via IMGUI events: the legacy UnityEngine.Input API is not safe to call in this game.
                var e = Event.current;
                if (e != null && e.type == EventType.KeyDown && e.keyCode == ToggleKey.Value) Toggle();
                if (e != null && e.keyCode == MinimapKey.Value && e.keyCode != KeyCode.None)
                {
                    if (e.type == EventType.KeyDown && !_minimapKeyDown) { _minimapKeyDown = true; if (_inRun) Minimap.Toggle(); }
                    else if (e.type == EventType.KeyUp) _minimapKeyDown = false;
                }
                if (e != null && e.keyCode != KeyCode.None && (e.keyCode == PauseKey.Value || e.keyCode == KeyCode.Pause))
                {
                    if (e.type == EventType.KeyDown && !_pauseKeyDown) { _pauseKeyDown = true; if (_inRun) QuickPause.Toggle(); }
                    else if (e.type == EventType.KeyUp) _pauseKeyDown = false;
                }
                if (e != null && e.type == EventType.Repaint) QuickPause.Draw();

                if (!OverlayVisible || string.IsNullOrEmpty(_overlayText)) return;

                if (_style == null)
                {
                    _style = new GUIStyle(GUI.skin.label) { richText = true, wordWrap = false };
                    _style.normal.textColor = Color.white;
                    _content = new GUIContent();
                }
                if (_style.fontSize != FontSize.Value) { _style.fontSize = FontSize.Value; _sizeDirty = true; }
                if (_sizeDirty)
                {
                    _content.text = _overlayText;
                    _size = _style.CalcSize(_content);
                    _sizeDirty = false;
                }

                const float pad = 8f;
                var box = new Rect(OverlayX.Value, OverlayY.Value, _size.x + pad * 2, _size.y + pad * 2);
                var old = GUI.color;
                GUI.color = new Color(0f, 0f, 0f, 0.72f);
                GUI.DrawTexture(box, Texture2D.whiteTexture);
                GUI.color = old;
                GUI.Label(new Rect(box.x + pad, box.y + pad, _size.x, _size.y), _overlayText, _style);
            }
            catch (Exception ex)
            {
                _guiFailed = true;
                LoggerInstance.Warning("Overlay drawing failed, overlay disabled for this session: " + ex.Message);
            }
        }
    }
}
