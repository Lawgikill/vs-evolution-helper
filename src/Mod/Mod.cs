using System;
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
        internal static MelonPreferences_Entry<bool> AnnotateCards;
        internal static MelonPreferences_Entry<int> CardLines;
        internal static MelonPreferences_Entry<bool> ShowIcons;
        internal static MelonPreferences_Entry<bool> ShowMinimap;
        internal static MelonPreferences_Entry<KeyCode> MinimapKey;
        internal static MelonPreferences_Entry<float> MinimapWidth;
        internal static MelonPreferences_Entry<float> MinimapZoom;
        internal static MelonPreferences_Entry<float> MinimapOpacity;
        internal static MelonPreferences_Entry<KeyCode> PauseKey;
        private bool _minimapKeyDown, _pauseKeyDown; // IMGUI repeats KeyDown while a key is held: one toggle per press

        private const float StateSeconds = 0.25f;
        private float _nextState;
        private int _publishedCatalog = -1;
        private bool _inRun;
        private bool _guiFailed;

        public override void OnInitializeMelon()
        {
            var cat = MelonPreferences.CreateCategory("EvolutionHelper", "Evolution Helper");
            AnnotateCards = cat.CreateEntry("AnnotateCards", true, "Add evolution hints to level-up options");
            CardLines = cat.CreateEntry("CardLines", 2, "Hint lines per level-up option (more are summarised as '+N more')");
            ShowIcons = cat.CreateEntry("ShowIcons", true, "Show item icons in the hints");
            ShowMinimap = cat.CreateEntry("ShowMinimap", true, "Show a small copy of the pause screen's map in the top-right corner during runs (when you have the map)");
            MinimapKey = cat.CreateEntry("MinimapKey", KeyCode.M, "Key that shows/hides the minimap");
            MinimapWidth = cat.CreateEntry("MinimapWidth", 300f, "Minimap width, in the game's UI units");
            MinimapZoom = cat.CreateEntry("MinimapZoom", 0f, "Minimap zoom: the game's zoom factor, bigger shows more (its + and - buttons, or the companion; 0 = the game's default)");
            MinimapOpacity = cat.CreateEntry("MinimapOpacity", 0.9f, "Minimap opacity, 0.1 to 1 (the companion's Minimap tab)");
            PauseKey = cat.CreateEntry("PauseKey", KeyCode.P, "Key that pauses the run without the pause screen (the Pause key works too)");

            Patches.Apply(HarmonyInstance);
            Bridge.Start(BuildInfo.Version);
            CompanionLauncher.TryStart();
            LoggerInstance.Msg($"Loaded v{BuildInfo.Version}. Minimap key: {MinimapKey.Value}, pause key: {PauseKey.Value}");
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
                CompanionInbox.Tick();
                var idx = CatalogBuilder.Index;
                if (idx != null && CatalogBuilder.Version != _publishedCatalog)
                {
                    _publishedCatalog = CatalogBuilder.Version;
                    Bridge.PublishCatalog(idx.Catalog, idx.Catalog.GameVersion);
                }
                UnlockGuideBuilder.Tick(_inRun);
                Minimap.Tick(_inRun);
                Minimap.SaveIfChanged();
                QuickPause.Tick();
                SealedWarnings.Tick();

                float now = Time.unscaledTime;
                if (now >= _nextState)
                {
                    _nextState = now + StateSeconds;
                    var state = GameState.Capture();
                    if (state.InRun && !_inRun) { CatalogBuilder.OnDataChanged(Il2CppVampireSurvivors.Framework.GM.Core?.DataManager); Unlocks.NewRun(); BanishTracker.NewRun(state); SealedWarnings.OnRunStart(); } // refresh for this run
                    if (!state.InRun && _inRun) { UnlockGuideBuilder.ProgressSoon(); BanishTracker.EndRun(); SealedWarnings.OnRunEnd(); } // a run just ended: unlocks may have changed
                    if (state.InRun) BanishTracker.Tick(state);
                    _inRun = state.InRun;
                    Bridge.PublishState(state);
                }
            }
            catch (Exception ex)
            {
                LoggerInstance.Warning("Update failed: " + ex.Message);
                _nextState = Time.unscaledTime + 5f; // back off instead of spamming
            }
        }

        public override void OnLateUpdate()
        {
            CardAnnotator.LateUpdate();
            SelectionAnnotator.LateUpdate();
            MerchantAnnotator.LateUpdate();
            try { CardHighlight.Pulse(); } catch (Exception ex) { CardAnnotator.LogOnce("Card highlight failed: " + ex.Message); }
            try { SealedWarnings.LateUpdate(); } catch (Exception ex) { CardAnnotator.LogOnce("Sealed note failed: " + ex.Message); }
            try { Screens.UpdateNote(); } catch (Exception ex) { CardAnnotator.LogOnce("Companion note failed: " + ex.Message); }
        }

        /// <summary>The M and P keys, and the "PAUSED" note.</summary>
        public override void OnGUI()
        {
            if (_guiFailed) return;
            try
            {
                // Keys via IMGUI events: the legacy UnityEngine.Input API is not safe to call in this game.
                var e = Event.current;
                if (e == null) return;
                if (e.keyCode != KeyCode.None && e.keyCode == MinimapKey.Value)
                {
                    if (e.type == EventType.KeyDown && !_minimapKeyDown) { _minimapKeyDown = true; if (_inRun) Minimap.Toggle(); }
                    else if (e.type == EventType.KeyUp) _minimapKeyDown = false;
                }
                if (e.keyCode != KeyCode.None && (e.keyCode == PauseKey.Value || e.keyCode == KeyCode.Pause))
                {
                    if (e.type == EventType.KeyDown && !_pauseKeyDown) { _pauseKeyDown = true; if (_inRun) QuickPause.Toggle(); }
                    else if (e.type == EventType.KeyUp) _pauseKeyDown = false;
                }
                if (e.type == EventType.Repaint) { QuickPause.Draw(); SealedWarnings.Draw(); }
            }
            catch (Exception ex)
            {
                _guiFailed = true;
                LoggerInstance.Warning("Keys and the pause note failed, off for this session: " + ex.Message);
            }
        }
    }
}
