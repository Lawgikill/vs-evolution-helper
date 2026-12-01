using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppVampireSurvivors;
using Il2CppVampireSurvivors.Framework;
using Il2CppVampireSurvivors.UI;
using MelonLoader;
using UnityEngine;
using UnityEngine.UI;

namespace EvolutionHelper
{
    /// <summary>
    /// A small copy of the pause screen's map in the top-right corner while you play (M shows/hides it).
    /// The copy is the game's own map (its MapManager, copied from the pause page), so it looks the same; the game
    /// redraws it a few times a second. It only shows when the game would show you the map in the pause screen.
    /// </summary>
    internal static class Minimap
    {
        private const string HolderName = "EvolutionHelper.Minimap";
        private const float RefreshSeconds = 0.5f;
        private const float Margin = 10f;          // from the screen edge and the HUD items above it, in HUD units
        private const float Opacity = 0.9f;

        private static GameObject _holder;          // ours, under the HUD: fills it, never catches clicks
        private static RectTransform _copyRt;
        private static MapManager _map;             // the copy's MapManager
        private static PausePage _pause;            // where the original map lives (and whether you have the map)
        private static float _nextRefresh, _nextFind, _nextLayout;
        private static bool _failed;
        private static bool _zoomRestored;
        private static Button _zoomIn, _zoomOut;
        private static string _waitingFor;          // why there's no minimap yet (logged once per reason)

        // Timing of the game's redraw, to keep an eye on its cost late in a run.
        private static int _refreshes;
        private static double _totalMs, _worstMs;
        private static float _nextReport;

        /// <summary>Every frame.</summary>
        public static void Tick(bool inRun)
        {
            if (_failed) return;
            try
            {
                var gm = GM.Core;
                var hud = inRun && gm != null ? gm.MainUI : null;
                if (hud == null || !HasMap() || !Mod.ShowMinimap.Value || gm.IsInPauseGameState || gm.HideMapInPause)
                {
                    SetVisible(false);
                    return;
                }
                if (_holder == null || _holder.transform.parent == null || _holder.transform.parent.Pointer != hud.transform.Pointer)
                {
                    Remove();
                    if (!Create(hud)) return;
                }
                SetVisible(true);

                float now = Time.unscaledTime;
                if (now >= _nextLayout) { _nextLayout = now + 2f; Place(hud); }
                if (now >= _nextRefresh) { _nextRefresh = now + RefreshSeconds; Refresh(); }
                if (now >= _nextReport && _refreshes > 0) Report();
            }
            catch (Exception ex)
            {
                _failed = true;
                MelonLogger.Warning("Minimap failed, it's off for this session: " + ex);
                try { Remove(); } catch { }
            }
        }

        /// <summary>The M key (or whatever MinimapKey is set to).</summary>
        public static void Toggle()
        {
            Mod.ShowMinimap.Value = !Mod.ShowMinimap.Value;
            MelonPreferences.Save();
            MelonLogger.Msg("Minimap " + (Mod.ShowMinimap.Value ? "on" : "off"));
            _nextRefresh = 0f;
        }

        private static IntPtr _runPause;        // the pause page _paused is about (each run has its own)
        private static bool _paused;            // it has been shown this run, so its _hasMap is the game's answer

        /// <summary>
        /// Whether the game would show you the map in the pause screen. The game only works that out when the pause
        /// screen opens; until you've paused once in a run, go by the Milky Way Map, which "permanently enables the
        /// map in the pause menu".
        /// </summary>
        private static bool HasMap()
        {
            var pause = PausePageNow();
            if (pause == null) return false;
            if (pause.Pointer != _runPause) { _runPause = pause.Pointer; _paused = false; }
            if (pause.gameObject.activeInHierarchy) _paused = true;
            if (_paused || pause._hasMap) return pause._hasMap;
            var config = pause._playerOptions != null ? pause._playerOptions.Config : null;
            return config != null && config.HasCollectedItem(Il2CppVampireSurvivors.Data.ItemType.RELIC_MAP);
        }

        /// <summary>The run's pause page (it stays in the scene, inactive, while you play).</summary>
        internal static PausePage PausePageNow()
        {
            if (_pause != null && !_pause.WasCollected && _pause.gameObject != null) return _pause;
            _pause = null;
            if (Time.unscaledTime < _nextFind) return null;
            _nextFind = Time.unscaledTime + 2f;
            var all = Resources.FindObjectsOfTypeAll(Il2CppType.Of<PausePage>());
            for (int i = 0; i < all.Length; i++)
            {
                var p = all[i]?.TryCast<PausePage>();
                if (p != null && p.gameObject.scene.IsValid()) { _pause = p; break; }
            }
            if (_pause == null) Waiting("no pause page in the scene");
            return _pause;
        }

        private static bool Create(MainGamePage hud)
        {
            var source = _pause?._MapManager;
            if (source == null) return Waiting("the pause page has no map");

            // Built inactive, so the copy only wakes up once it has what the game would normally give it.
            var holder = new GameObject(HolderName);
            holder.SetActive(false);
            var holderRt = holder.AddComponent<RectTransform>();
            holderRt.SetParent(hud.transform, false);
            holderRt.anchorMin = Vector2.zero;
            holderRt.anchorMax = Vector2.one;
            holderRt.offsetMin = holderRt.offsetMax = Vector2.zero;
            holder.AddComponent<LayoutElement>().ignoreLayout = true;
            var group = holder.AddComponent<CanvasGroup>();
            group.alpha = Opacity;
            group.blocksRaycasts = false;
            group.interactable = false;

            var sourceRt = source.GetComponent<RectTransform>();
            var copy = UnityEngine.Object.Instantiate(source.gameObject, holderRt, false);
            copy.name = HolderName + ".Map";
            copy.SetActive(true);
            var map = copy.GetComponent<MapManager>();
            if (map == null) { UnityEngine.Object.Destroy(holder); return Waiting("the map copy has no MapManager"); }
            map.Construct(source._session, source._data, source._gameManager, source._playerOptions);
            int stale = RemoveLeftovers(copy.transform);
            // The zoom buttons, found through the copy's zoom controller (Instantiate points its references at the copy).
            var zoom = copy.GetComponent<MapZoomController>();
            var zoomIn = ButtonOf(zoom?._ZoomInButton, copy.transform, "Zoom In Button");
            var zoomOut = ButtonOf(zoom?._ZoomOutButton, copy.transform, "Zoom Out Button");
            int stripped = Strip(copy);
            WireZoom(zoomIn, true);
            WireZoom(zoomOut, false);
            _zoomIn = zoomIn;
            _zoomOut = zoomOut;
            _zoomRestored = false;

            _copyRt = copy.GetComponent<RectTransform>();
            float w = sourceRt != null ? sourceRt.rect.width : 0f, h = sourceRt != null ? sourceRt.rect.height : 0f;
            if (_copyRt != null && w > 1f && h > 1f)
            {
                _copyRt.anchorMin = _copyRt.anchorMax = Vector2.one;
                _copyRt.pivot = Vector2.one;
                _copyRt.sizeDelta = new Vector2(w, h);
            }
            _holder = holder;
            _map = map;
            _waitingFor = null;
            Place(hud);
            holder.transform.SetAsLastSibling();
            MelonLogger.Msg($"Minimap: made from the pause map ({w:0}x{h:0}, {stale} leftover icons and {stripped} pause-screen parts removed, " +
                            $"zoom buttons {(zoomIn != null ? "+" : "")}{(zoomOut != null ? "-" : "")}), scale {(_copyRt != null ? _copyRt.localScale.x : 0f):0.##}");
            _nextRefresh = 0f;
            return true;
        }

        /// <summary>
        /// The copy may carry icons the pause map had spawned (they're only tracked by the original): remove them, so
        /// the copy's own redraw is all that's shown.
        /// </summary>
        private static int RemoveLeftovers(Transform root)
        {
            int n = 0;
            for (int i = root.childCount - 1; i >= 0; i--)
            {
                var child = root.GetChild(i);
                if (child.name.EndsWith("(Clone)", StringComparison.Ordinal)) { UnityEngine.Object.Destroy(child.gameObject); n++; }
                else n += RemoveLeftovers(child);
            }
            return n;
        }

        // Parts of the pause map that need the pause screen's setup (the zoom controller threw every frame without
        // it), or that would animate, navigate or make sounds on their own. The copy's zoom buttons are wired by us.
        private static readonly HashSet<string> PauseScreenParts = new()
        {
            "MapZoomController", "YScaleOnEnable", "SelectableUI", "AdvancedUIButtonEvents", "UIButtonAudio",
        };

        private static int Strip(GameObject root)
        {
            int n = 0;
            var all = root.GetComponentsInChildren<Component>(true);
            for (int i = 0; i < all.Length; i++)
            {
                var c = all[i];
                if (c == null || !PauseScreenParts.Contains(c.GetIl2CppType().Name)) continue;
                UnityEngine.Object.DestroyImmediate(c); // now: the copy wakes up this frame
                n++;
            }
            return n;
        }

        private static Button ButtonOf(Component known, Transform root, string name)
        {
            if (known != null) { var b = known.GetComponent<Button>(); if (b != null) return b; }
            var t = root.Find(name);
            return t != null ? t.GetComponent<Button>() : null;
        }

        /// <summary>
        /// One zoom step per click. Only the buttons take clicks (the rest of the map lets them through to the game),
        /// and keyboard/gamepad navigation never lands on them (so it can't wander off the level-up cards to here).
        /// </summary>
        private static void WireZoom(Button button, bool zoomIn)
        {
            if (button == null) return;
            var group = button.gameObject.AddComponent<CanvasGroup>();
            group.ignoreParentGroups = true;
            group.blocksRaycasts = true;
            group.interactable = true;
            group.alpha = Opacity;
            var nav = button.navigation;
            nav.mode = Navigation.Mode.None;
            button.navigation = nav;
            Action onClick = zoomIn ? new Action(ZoomInClicked) : new Action(ZoomOutClicked);
            button.onClick.AddListener((UnityEngine.Events.UnityAction)onClick);
        }

        private static void ZoomInClicked() => Zoom(true);
        private static void ZoomOutClicked() => Zoom(false);

        private static void Zoom(bool zoomIn)
        {
            if (_map == null || _map.WasCollected) return;
            if (zoomIn) _map.ZoomIn(); else _map.ZoomOut();
            Mod.MinimapZoom.Value = _map._manualZoomFactor;
            MelonPreferences.Save();
            Refresh();
            // A click selects the button; let go of it so Enter/Space don't keep zooming.
            var es = UnityEngine.EventSystems.EventSystem.current;
            if (es != null && es.currentSelectedGameObject != null && _holder != null && es.currentSelectedGameObject.transform.IsChildOf(_holder.transform))
                es.SetSelectedGameObject(null);
            MelonLogger.Msg($"Minimap zoom {(zoomIn ? "in" : "out")}: {_map._manualZoomFactor:0.###}");
        }

        /// <summary>
        /// Top-right: just below the kill and gold counters, and left of the pause button (and fast-forward, when the
        /// game shows it), at the set width.
        /// </summary>
        private static void Place(MainGamePage hud)
        {
            if (_copyRt == null || _holder == null) return;
            var holderRt = _holder.GetComponent<RectTransform>();
            var area = holderRt.rect;

            float width = _copyRt.sizeDelta.x, height = _copyRt.sizeDelta.y;
            float scale = width > 1f ? Mathf.Clamp(Mod.MinimapWidth.Value, 80f, area.width * 0.5f) / width : 0.25f;
            _copyRt.localScale = new Vector3(scale, scale, 1f);

            float top = area.yMax; // the lowest bottom edge of the counters in the top-right corner
            Counter(holderRt, area, hud._EnemiesText != null ? hud._EnemiesText.transform.parent : null, ref top);
            Counter(holderRt, area, hud._CoinsText != null ? hud._CoinsText.transform.parent : null, ref top);
            top -= Margin;
            float bottom = top - height * scale;

            // The pause button keeps its place even while the game hides it (it only shows with mouse/touch), so
            // the map doesn't jump around when you touch the mouse.
            float right = area.xMax;
            Beside(holderRt, area, hud._PauseButton != null ? hud._PauseButton.transform : null, top, bottom, ref right);
            if (hud._FastForwardButton != null && hud._FastForwardButton.gameObject.activeSelf)
                Beside(holderRt, area, hud._FastForwardButton.transform, top, bottom, ref right);

            _copyRt.anchoredPosition = new Vector2(-(area.xMax - right) - Margin, -(area.yMax - top));
        }

        private static readonly Il2CppStructArray<Vector3> Corners = new Il2CppStructArray<Vector3>(4);

        /// <summary>An item's rectangle in the holder's coordinates.</summary>
        private static Rect Bounds(RectTransform holder, Transform item)
        {
            var rt = item.TryCast<RectTransform>();
            if (rt == null) return Rect.zero;
            rt.GetWorldCorners(Corners);
            float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
            for (int i = 0; i < 4; i++)
            {
                var p = holder.InverseTransformPoint(Corners[i]);
                minX = Math.Min(minX, p.x); maxX = Math.Max(maxX, p.x);
                minY = Math.Min(minY, p.y); maxY = Math.Max(maxY, p.y);
            }
            return Rect.MinMaxRect(minX, minY, maxX, maxY);
        }

        private static bool InTopRight(Rect area, Rect r) => r.xMax > area.center.x && r.yMax > area.yMax - area.height * 0.25f;

        private static void Counter(RectTransform holder, Rect area, Transform item, ref float top)
        {
            if (item == null || !item.gameObject.activeInHierarchy) return;
            var r = Bounds(holder, item);
            if (r.width > 0f && InTopRight(area, r)) top = Math.Min(top, r.yMin);
        }

        private static void Beside(RectTransform holder, Rect area, Transform item, float top, float bottom, ref float right)
        {
            if (item == null) return;
            var r = Bounds(holder, item);
            if (r.width > 0f && InTopRight(area, r) && r.yMin < top && r.yMax > bottom) right = Math.Min(right, r.xMin);
        }

        private static void Refresh()
        {
            if (_map == null || _map.WasCollected) return;
            if (!_zoomRestored) { _zoomRestored = true; RestoreZoom(); }
            var sw = Stopwatch.StartNew();
            _map.Populate();
            sw.Stop();
            double ms = sw.Elapsed.TotalMilliseconds;
            _refreshes++;
            _totalMs += ms;
            if (ms > _worstMs) _worstMs = ms;
            if (_refreshes <= 3) MelonLogger.Msg($"Minimap: redraw {_refreshes} took {ms:0.0} ms, {_map._spawned?.Count ?? 0} icons");
        }

        /// <summary>The zoom you last chose (the game resets it for each new map).</summary>
        private static void RestoreZoom()
        {
            float f = Mod.MinimapZoom.Value;
            if (f > 0.01f && f < 100f) _map._manualZoomFactor = f;
        }

        /// <summary>Dev: "in"/"out" press a zoom button the way a click does; "hit" checks that a click on each
        /// button would reach it (what's on top at its centre).</summary>
        internal static void DevCommand(string what)
        {
            if (what == "in" || what == "out")
            {
                var b = what == "in" ? _zoomIn : _zoomOut;
                if (b == null) { MelonLogger.Msg("[dev] minimap: no zoom button"); return; }
                b.onClick.Invoke();
                return;
            }
            var es = UnityEngine.EventSystems.EventSystem.current;
            if (es == null) { MelonLogger.Msg("[dev] minimap: no event system"); return; }
            foreach (var b in new[] { _zoomIn, _zoomOut })
            {
                if (b == null) continue;
                var rt = b.GetComponent<RectTransform>();
                var cam = b.image != null && b.image.canvas != null ? b.image.canvas.rootCanvas.worldCamera : null;
                var screen = RectTransformUtility.WorldToScreenPoint(cam, rt.TransformPoint(rt.rect.center));
                var data = new UnityEngine.EventSystems.PointerEventData(es) { position = screen };
                var hits = new Il2CppSystem.Collections.Generic.List<UnityEngine.EventSystems.RaycastResult>();
                es.RaycastAll(data, hits);
                var top = hits.Count > 0 ? hits[0].gameObject : null;
                MelonLogger.Msg($"[dev] minimap: click at {b.name} ({screen.x:0},{screen.y:0}) lands on '{(top != null ? top.name : "nothing")}'" +
                                $" (under it: {(hits.Count > 1 ? hits[1].gameObject.name : "-")}), interactable {b.IsInteractable()}, nav {b.navigation.mode}");
            }
        }

        private static void Report()
        {
            _nextReport = Time.unscaledTime + 60f;
            MelonLogger.Msg($"Minimap: {_refreshes} redraws, average {_totalMs / _refreshes:0.0} ms, worst {_worstMs:0.0} ms, " +
                            $"{_map?._spawned?.Count ?? 0} icons now");
            _refreshes = 0; _totalMs = _worstMs = 0;
        }

        private static void SetVisible(bool on)
        {
            if (_holder == null) return;
            if (_holder.activeSelf == on) return;
            _holder.SetActive(on);
            if (on) _nextRefresh = 0f;
        }

        private static void Remove()
        {
            if (_holder != null) UnityEngine.Object.Destroy(_holder);
            _holder = null;
            _copyRt = null;
            _map = null;
        }

        private static bool Waiting(string why)
        {
            if (_waitingFor != why) { _waitingFor = why; MelonLogger.Msg("Minimap: waiting, " + why); }
            return false;
        }

        /// <summary>For the dev dump.</summary>
        internal static void Describe(StringBuilder sb)
        {
            sb.AppendLine($"  minimap: on {Mod.ShowMinimap.Value} failed {_failed} holder {(_holder != null ? (_holder.activeSelf ? "shown" : "hidden") : "none")} " +
                          $"waiting '{_waitingFor}' copy {(_copyRt != null ? $"pos {_copyRt.anchoredPosition} size {_copyRt.sizeDelta} scale {_copyRt.localScale.x:0.##}" : "none")}" +
                          $" zoom {(_map != null && !_map.WasCollected ? $"{_map._manualZoomFactor:0.###} (caps {_map._manualZoomOutCap}..{_map._manualZoomInCap}, step {_map._manualZoomStep})" : "-")}");
        }
    }
}
