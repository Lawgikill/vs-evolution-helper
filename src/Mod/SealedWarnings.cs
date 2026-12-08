using System;
using System.Collections.Generic;
using EvolutionHelper.Shared;
using Il2CppVampireSurvivors.Data.Characters;
using Il2CppVampireSurvivors.UI;
using MelonLoader;
using UnityEngine;
using CharacterController = Il2CppVampireSurvivors.Objects.Characters.CharacterController;

namespace EvolutionHelper
{
    /// <summary>
    /// Warnings about items sealed in the Collection: a character whose starting weapon is sealed, and priority picks
    /// that sealed items keep you from getting. Shown on the character selection screen (a red line under the
    /// character's description) and for a few seconds when a run starts.
    /// </summary>
    internal static class SealedWarnings
    {
        private const string Red = "#FF6A6A";
        private const float RunNoteSeconds = 10f;

        // Character selection
        private static CharacterSelectInfoPanel _panel;
        private static string _startingWeapon, _characterName, _appended;

        // Start of a run
        private static float _runStart = -1f, _showUntil;
        private static List<string> _runLines;
        private static GUIStyle _style;
        private static GUIContent _content;

        // ---- Character selection ----

        /// <summary>The info panel now shows this character (from its weapon icon being set).</summary>
        public static void OnCharacterShown(CharacterSelectInfoPanel panel, CharacterData data)
        {
            _panel = panel;
            _startingWeapon = StartingWeapon(data);
            _characterName = data?.charName;
            _appended = null; // the game writes the description anew for each character
        }

        /// <summary>Every frame: adds the warning to the description while the panel is up, if it isn't there yet.</summary>
        public static void LateUpdate()
        {
            var panel = _panel;
            if (panel == null) return;
            try
            {
                if (panel.WasCollected || !panel.gameObject.activeInHierarchy) return;
                var description = panel._description;
                if (description == null) return;
                var text = description.text ?? "";
                // Already there, as last written.
                if (_appended != null && text.EndsWith(_appended, StringComparison.Ordinal)) return;
                var lines = new List<string>();
                var weapon = SealedStartingWeapon(_startingWeapon);
                if (weapon != null) lines.Add($"<color={Red}>Starting weapon sealed: {weapon}</color>");
                var picks = PicksLine(PriorityPicks.AllIds());
                if (picks != null) lines.Add($"<color={Red}>{picks}</color>");
                if (lines.Count == 0) { _appended = ""; return; }
                _appended = "\n" + string.Join("\n", lines);
                description.text = text + _appended;
            }
            catch (Exception ex)
            {
                CardAnnotator.LogOnce("Character panel note failed: " + ex.Message);
                _panel = null;
            }
        }

        // ---- Start of a run ----

        public static void OnRunStart()
        {
            _runStart = Time.unscaledTime;
            _runLines = null;
            _showUntil = 0;
        }

        public static void OnRunEnd() { _runStart = -1f; _runLines = null; _showUntil = 0; }

        /// <summary>Every frame: half a second into a run (the stage's priority picks are chosen by then), work out the note.</summary>
        public static void Tick()
        {
            if (_runStart < 0 || Time.unscaledTime < _runStart + 0.5f) return;
            _runStart = -1f;
            try
            {
                var lines = new List<string>();
                var player = GameState.MainPlayer();
                string start = null;
                try { start = StartingWeapon(player?.CurrentCharacterData); } catch { }
                var weapon = SealedStartingWeapon(start);
                if (weapon != null) lines.Add($"Starting weapon sealed: {weapon}");
                var picks = PicksLine(PriorityPicks.Ids);
                if (picks != null) lines.Add(picks);
                if (lines.Count == 0) return;
                _runLines = lines;
                _showUntil = Time.unscaledTime + RunNoteSeconds;
                MelonLogger.Msg("Sealed: " + string.Join(" / ", lines));
            }
            catch (Exception ex) { CardAnnotator.LogOnce("Sealed items note failed: " + ex.Message); }
        }

        /// <summary>OnGUI (repaint): the note at the start of a run, near the top of the screen.</summary>
        public static void Draw()
        {
            if (_runLines == null || Time.unscaledTime > _showUntil) return;
            if (_style == null)
            {
                _style = new GUIStyle(GUI.skin.label) { richText = true, alignment = TextAnchor.MiddleCenter, fontSize = 18, wordWrap = true };
                _style.normal.textColor = Color.white;
                _content = new GUIContent();
            }
            _content.text = $"<b><color={Red}>SEALED</color></b>\n" + string.Join("\n", _runLines);
            float width = Mathf.Min(Screen.width * 0.8f, 900f);
            float height = _style.CalcHeight(_content, width);
            var box = new Rect((Screen.width - width) / 2f - 14f, Screen.height * 0.2f, width + 28f, height + 14f);
            var old = GUI.color;
            // Fades out over the last second.
            float alpha = Mathf.Clamp01(_showUntil - Time.unscaledTime);
            GUI.color = new Color(0f, 0f, 0f, 0.75f * alpha);
            GUI.DrawTexture(box, Texture2D.whiteTexture);
            GUI.color = new Color(1f, 1f, 1f, alpha);
            GUI.Label(box, _content, _style);
            GUI.color = old;
        }

        // ---- Shared ----

        private static string StartingWeapon(CharacterData data)
        {
            if (data == null) return null;
            var w = data.startingWeapon;
            return w != null && w.HasValue ? w.Value.ToString() : null;
        }

        /// <summary>The weapon's name if it's sealed, else null.</summary>
        private static string SealedStartingWeapon(string id)
        {
            if (id == null) return null;
            if (!Unlocks.SealedByPlayer().Contains(id)) return null;
            return CatalogBuilder.Index?.NameOf(id) ?? CatalogIndex.Prettify(id);
        }

        private static string PicksLine(IEnumerable<string> picks)
        {
            var sealedIds = Unlocks.SealedByPlayer();
            if (sealedIds.Count == 0) return null;
            var idx = CatalogBuilder.Index;
            return SealedLogic.PicksLine(idx, SealedLogic.Picks(idx, picks, sealedIds));
        }
    }
}
