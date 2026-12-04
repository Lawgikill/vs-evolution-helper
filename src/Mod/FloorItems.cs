using System;
using System.Collections.Generic;
using EvolutionHelper.Shared;
using Il2CppVampireSurvivors.Framework;
using Il2CppVampireSurvivors.Objects.Items;
using MelonLoader;
using UnityEngine;
using CharacterController = Il2CppVampireSurvivors.Objects.Characters.CharacterController;

namespace EvolutionHelper
{
    /// <summary>
    /// Weapons and passives lying on the stage (the game's stage pickups that are a PickupWeapon), with which way and
    /// how far they are from you, measured in screens of the camera's view.
    /// </summary>
    internal static class FloorItems
    {
        private static readonly string[] Arrows = { "→", "↗", "↑", "↖", "←", "↙", "↓", "↘" };
        private static bool _logged;

        /// <summary>The ids lying on the stage as of the last read (four times a second during a run).</summary>
        public static HashSet<string> CurrentIds { get; private set; } = new HashSet<string>();

        private static Dictionary<string, int> _copies = new Dictionary<string, int>();

        /// <summary>How many of <paramref name="id"/> are lying on the stage, as of the last read.</summary>
        public static int Copies(string id) => id != null && _copies.TryGetValue(id, out var n) ? n : 0;

        public static List<FloorItem> Read(GameManager gm, CharacterController player)
        {
            var items = new List<FloorItem>();
            var pickups = gm?.StagePickups;
            if (pickups == null || player == null) { CurrentIds = new HashSet<string>(); _copies = new Dictionary<string, int>(); return items; }

            var cam = Camera.main;
            float halfH = cam != null && cam.orthographic ? cam.orthographicSize : 0f;
            float halfW = cam != null ? halfH * cam.aspect : 0f;
            var me = player.transform.position;
            for (int i = 0; i < pickups.Count; i++)
            {
                var p = pickups[i];
                if (p == null || !p.gameObject.activeInHierarchy) continue; // picked up
                var weapon = p.TryCast<PickupWeapon>();
                if (weapon == null) continue; // gold, food, relics...
                var pos = p.transform.position;
                float dx = pos.x - me.x, dy = pos.y - me.y;
                var item = new FloorItem { Id = weapon.WeaponType.ToString(), Direction = Arrow(dx, dy) };
                if (halfH > 0f)
                {
                    item.OnScreen = Math.Abs(dx) <= halfW && Math.Abs(dy) <= halfH;
                    float screens = Math.Max(Math.Abs(dx) / (2f * halfW), Math.Abs(dy) / (2f * halfH));
                    item.Screens = (float)(Math.Round(screens * 2) / 2);
                }
                items.Add(item);
            }
            var ids = new HashSet<string>();
            var copies = new Dictionary<string, int>();
            foreach (var f in items)
            {
                ids.Add(f.Id);
                copies[f.Id] = copies.TryGetValue(f.Id, out var n) ? n + 1 : 1;
            }
            CurrentIds = ids;
            _copies = copies;
            if (!_logged && items.Count > 0)
            {
                _logged = true;
                MelonLogger.Msg($"[floor] {items.Count} weapons/passives on the stage (of {pickups.Count} stage pickups), view {halfW * 2:0.#}x{halfH * 2:0.#}: " +
                                string.Join(", ", items.ConvertAll(Describe)));
            }
            return items;
        }

        private static string Describe(FloorItem f) => $"{f.Id} {f.Direction} {f.Screens} screens{(f.OnScreen ? " (on screen)" : "")}";

        /// <summary>One of eight arrows; world y points up the screen.</summary>
        private static string Arrow(float dx, float dy)
        {
            if (Math.Abs(dx) < 0.01f && Math.Abs(dy) < 0.01f) return "•";
            int sector = (int)Math.Round(Math.Atan2(dy, dx) / (Math.PI / 4));
            return Arrows[((sector % 8) + 8) % 8];
        }
    }
}
