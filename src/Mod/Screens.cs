using System;
using System.Collections.Generic;
using EvolutionHelper.Shared;
using Il2CppInterop.Runtime;
using Il2CppTMPro;
using Il2CppVampireSurvivors;
using Il2CppVampireSurvivors.UI;
using MelonLoader;
using UnityEngine;
using UnityEngine.UI;

namespace EvolutionHelper
{
    /// <summary>
    /// The screens besides level-up where you pick something: "Weapon Found!" (a weapon or passive to take) and the
    /// pick-any-one grid (Arma Dio: any passive; Candybox: any weapon). Tells the companion what they offer, and puts
    /// a note on the grid pointing to the companion, which has room for each option's full formulas.
    /// </summary>
    internal static class Screens
    {
        private const string NoteName = "EvolutionHelper.CompanionNote";
        private const string NoteText = "See the companion's Live tab for every item's evolutions.";
        private const float NoteBottom = 24f, NoteHeight = 46f, NoteSize = 20f;

        private static ItemFoundPage _found;
        private static WeaponSelectionPage _pick;
        private static float _nextFind, _nextNote;
        private static readonly HashSet<string> LoggedDisplayTypes = new();

        /// <summary>What the open "Weapon Found!" or pick-any-one screen offers (main thread, during a run).</summary>
        public static void Fill(LiveState state)
        {
            Find();
            if (_found != null && _found.gameObject.activeInHierarchy) state.Found = FoundWeapon(_found);
            if (_pick != null && _pick.gameObject.activeInHierarchy)
            {
                state.PickOffered = Offered(_pick);
                if (state.PickOffered.Count == 0) state.PickOffered = null;
            }
        }

        private static void Find()
        {
            if (_found != null && _pick != null) return;
            if (Time.unscaledTime < _nextFind) return;
            _nextFind = Time.unscaledTime + 2f;
            if (_found == null) _found = InScene<ItemFoundPage>();
            if (_pick == null) _pick = InScene<WeaponSelectionPage>();
        }

        private static T InScene<T>() where T : Component
        {
            var all = Resources.FindObjectsOfTypeAll(Il2CppType.Of<T>());
            for (int i = 0; i < all.Length; i++)
            {
                var c = all[i] != null ? all[i].TryCast<T>() : null;
                if (c != null && c.gameObject.scene.IsValid()) return c;
            }
            return null;
        }

        /// <summary>The weapon or passive on the page; null when it shows a relic or a pickup instead.</summary>
        private static string FoundWeapon(ItemFoundPage page)
        {
            var type = page._displayType;
            if (LoggedDisplayTypes.Add(type ?? "(none)"))
                MelonLogger.Msg($"[screens] item found page shows '{type}': weapon {page._weapon}, item {page._item}");
            bool weapon = type != null ? type.IndexOf("weapon", StringComparison.OrdinalIgnoreCase) >= 0 : page._weaponData != null;
            return weapon ? page._weapon.ToString() : null;
        }

        private static List<string> Offered(WeaponSelectionPage page)
        {
            var ids = new List<string>();
            var spawned = page._spawned;
            if (spawned == null) return ids;
            for (int i = 0; i < spawned.Count; i++)
            {
                var ui = spawned[i];
                if (ui == null || !ui.gameObject.activeInHierarchy) continue;
                ids.Add(ui.GetWeaponType().ToString());
            }
            return ids;
        }

        /// <summary>
        /// Every frame: the note at the bottom of the open pick-any-one grid, while the companion is connected and
        /// there's room under the grid's last row.
        /// </summary>
        public static void UpdateNote()
        {
            if (Time.unscaledTime < _nextNote) return;
            _nextNote = Time.unscaledTime + 0.25f;
            if (_pick == null || !_pick.gameObject.activeInHierarchy || _pick._Panel == null) return;
            var panel = _pick._Panel;
            var existing = panel.Find(NoteName);
            var note = existing != null ? existing.GetComponent<TextMeshProUGUI>() : null;
            if (note == null)
            {
                var font = FontSource(_pick);
                if (font == null) return;
                note = CreateNote(panel, font);
            }

            // Lined up with the grid's first column (the grid's container spans the whole panel); hidden if the grid's
            // rows come down to where it sits.
            var area = panel.rect;
            float leftmost = float.MaxValue, lowest = float.MaxValue;
            var spawned = _pick._spawned;
            if (spawned != null)
                for (int i = 0; i < spawned.Count; i++)
                {
                    var ui = spawned[i];
                    if (ui == null || !ui.gameObject.activeInHierarchy) continue;
                    var r = UiGeometry.Bounds(panel, ui.transform);
                    lowest = Math.Min(lowest, r.yMin);
                    leftmost = Math.Min(leftmost, r.xMin);
                }
            if (_pick._SkipButton != null && _pick._SkipButton.gameObject.activeInHierarchy)
            {
                var r = UiGeometry.Bounds(panel, _pick._SkipButton);
                lowest = Math.Min(lowest, r.yMin);
                leftmost = Math.Min(leftmost, r.xMin);
            }
            float left = leftmost < float.MaxValue ? Math.Max(16f, leftmost - area.xMin + 4f) : 24f;
            var rt = note.rectTransform;
            rt.offsetMin = new Vector2(left, NoteBottom);
            rt.offsetMax = new Vector2(-left, NoteBottom + NoteHeight);
            bool room = lowest > area.yMin + NoteBottom + NoteHeight + 8f;
            note.gameObject.SetActive(Bridge.Connected && room);
        }

        private static TMP_Text FontSource(WeaponSelectionPage page)
        {
            var spawned = page._spawned;
            if (spawned == null) return null;
            for (int i = 0; i < spawned.Count; i++)
                if (spawned[i] != null && spawned[i]._Name != null) return spawned[i]._Name;
            return null;
        }

        private static TextMeshProUGUI CreateNote(RectTransform panel, TMP_Text like)
        {
            var go = new GameObject(NoteName);
            var rt = go.AddComponent<RectTransform>();
            rt.SetParent(panel, false);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = Vector2.zero;
            go.AddComponent<LayoutElement>().ignoreLayout = true;
            var text = go.AddComponent<TextMeshProUGUI>();
            text.font = like.font;
            text.fontSharedMaterial = like.fontSharedMaterial; // the game's outline, so it reads like the names above
            text.fontSize = NoteSize;
            text.enableAutoSizing = false;
            text.color = new Color(1f, 1f, 1f, 0.85f);
            text.alignment = TextAlignmentOptions.MidlineLeft;
            text.raycastTarget = false;
            text.text = NoteText;
            MelonLogger.Msg("[screens] companion note added to the weapon selection screen");
            return text;
        }
    }
}
