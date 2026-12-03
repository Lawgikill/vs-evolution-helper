using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using EvolutionHelper.Shared;
using Il2CppInterop.Runtime;
using Il2CppVampireSurvivors;
using Il2CppVampireSurvivors.Data;
using Il2CppVampireSurvivors.Data.Weapons;
using Il2CppVampireSurvivors.UI;
using MelonLoader;
using MelonLoader.Utils;
using UnityEngine;
using UnityEngine.UI;

namespace EvolutionHelper
{
    /// <summary>
    /// Developer aid: shows cells of the Arma Dio / Candybox grid with their hints and saves a screenshot, so they can
    /// be checked without finding an Arma Dio. Create UserData\EvolutionHelper.selection during a run; the result is
    /// UserData\EvolutionHelper_selection.png. The cells are copies of the game's own cell, filled by the game's own
    /// SetData (so the real hook adds the hints), on a layer of their own that takes no clicks, removed right after.
    /// The game's selection screen is never opened: opened without an Arma Dio behind it, its Skip did nothing.
    /// </summary>
    internal static class SelectionPreview
    {
        private const int Columns = 4, Cells = 8;
        private static float _nextCheck;
        private static GameObject _root;
        private static int _frames;

        private static string Trigger => Path.Combine(MelonEnvironment.UserDataDirectory, "EvolutionHelper.selection");
        private static string Output => Path.Combine(MelonEnvironment.UserDataDirectory, "EvolutionHelper_selection.png");

        public static void Tick()
        {
            if (_root != null)
            {
                try { Step(); }
                catch (Exception ex) { MelonLogger.Warning("Selection preview failed: " + ex); Cleanup(); }
                return;
            }
            if (Time.unscaledTime < _nextCheck) return;
            _nextCheck = Time.unscaledTime + 1f;
            if (!File.Exists(Trigger)) return;
            // The trigger file may list the items to show (game ids, comma-separated); otherwise they're picked.
            string wanted = null;
            try { wanted = File.ReadAllText(Trigger).Trim(); } catch { }
            try { File.Delete(Trigger); } catch { }
            try { Build(wanted); }
            catch (Exception ex) { MelonLogger.Warning("Selection preview failed: " + ex); Cleanup(); }
        }

        private static void Step()
        {
            _frames++;
            if (_frames == 5) ScreenCapture.CaptureScreenshot(Output);
            else if (_frames >= 12)
            {
                Cleanup();
                MelonLogger.Msg("Selection preview saved: " + Output);
            }
        }

        private static void Cleanup()
        {
            if (_root != null) UnityEngine.Object.Destroy(_root);
            _root = null;
        }

        private static void Build(string wanted)
        {
            var idx = CatalogBuilder.EnsureBuilt();
            var dm = CatalogBuilder.Source;
            var player = GameState.MainPlayer();
            var page = FindPage();
            if (idx == null || dm == null || player == null || page == null || page._WeaponPrefab == null)
            {
                MelonLogger.Msg("Selection preview: start a run first");
                return;
            }
            var held = GameState.HeldMap(player);
            var ids = string.IsNullOrEmpty(wanted) ? Pick(idx, held) : new List<string>(wanted.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            var weapons = dm.GetConvertedWeapons();

            _root = new GameObject("EvolutionHelper.SelectionPreview");
            var canvas = _root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32000;
            CopyScaler(_root.AddComponent<CanvasScaler>());
            var group = _root.AddComponent<CanvasGroup>();
            group.interactable = false;
            group.blocksRaycasts = false;

            var prefabRt = page._WeaponPrefab.GetComponent<RectTransform>();
            var cell = prefabRt != null && prefabRt.rect.width > 10f ? prefabRt.rect.size : new Vector2(300f, 95f);
            var gridObject = new GameObject("Grid");
            gridObject.SetActive(false); // the copies wake up together, once they're in place
            var gridRt = gridObject.AddComponent<RectTransform>();
            gridRt.SetParent(_root.transform, false);
            gridRt.anchorMin = gridRt.anchorMax = gridRt.pivot = new Vector2(0.5f, 0.5f);
            gridRt.sizeDelta = new Vector2(cell.x * Columns + 4f * (Columns - 1), cell.y * 2f + 4f);
            var grid = gridObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = cell;
            grid.spacing = new Vector2(4f, 4f);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = Columns;

            var made = new List<(WeaponSelectionItemUI Ui, WeaponType Type, WeaponData Data)>();
            foreach (var id in ids)
            {
                if (!Enum.TryParse(id, out WeaponType type) || !weapons.ContainsKey(type)) continue;
                var list = weapons[type];
                if (list == null || list.Count == 0) continue;
                var copy = UnityEngine.Object.Instantiate(page._WeaponPrefab, gridRt);
                var ui = copy.GetComponent<WeaponSelectionItemUI>();
                if (ui != null) made.Add((ui, type, list[0]));
            }
            gridObject.SetActive(true);
            foreach (var (ui, type, data) in made) ui.SetData(page, type, data); // the game's own fill; our hook adds the hints
            _frames = 0;
            MelonLogger.Msg($"Selection preview: {made.Count} cells ({string.Join(", ", ids)}), cell {cell.x:0}x{cell.y:0}");
        }

        /// <summary>Passives you don't hold: priority picks first, then ones that would complete a recipe, then ones
        /// that move one forward, then the rest.</summary>
        private static List<string> Pick(CatalogIndex idx, Dictionary<string, HeldItem> held)
        {
            var availability = GameState.AvailabilityNow(idx, held);
            var scored = new List<(int Score, string Id)>();
            foreach (var item in idx.Catalog.Items)
            {
                if (!item.Passive || item.Evolved || item.Hidden || held.ContainsKey(item.Id)) continue;
                int score = 0;
                if (PriorityLogic.Reason(idx, PriorityPicks.Ids, item.Id, held) != null) score += 100;
                var hints = RichText.CardLines(idx, item.Id, held, availability, FloorItems.CurrentIds);
                if (hints.Count > 0)
                {
                    score += 10 + hints.Count;
                    var cells = hints[0].Cells;
                    if (cells[cells.Count - 1].Color == RichText.CardGold) score += 50;
                }
                scored.Add((score, item.Id));
            }
            return scored.OrderByDescending(s => s.Score).Take(Cells).Select(s => s.Id).ToList();
        }

        private static WeaponSelectionPage FindPage()
        {
            foreach (var o in Resources.FindObjectsOfTypeAll(Il2CppType.Of<WeaponSelectionPage>()))
            {
                var p = o.TryCast<WeaponSelectionPage>();
                if (p != null && p.gameObject.scene.IsValid()) return p;
            }
            return null;
        }

        /// <summary>Scale like the game's UI.</summary>
        private static void CopyScaler(CanvasScaler scaler)
        {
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
                return;
            }
        }
    }
}
