using System;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace EvolutionHelper
{
    /// <summary>Where UI elements sit relative to each other.</summary>
    internal static class UiGeometry
    {
        private static readonly Il2CppStructArray<Vector3> Corners = new Il2CppStructArray<Vector3>(4);

        /// <summary>An item's rectangle in <paramref name="space"/>'s local coordinates (empty if it has no RectTransform).</summary>
        public static Rect Bounds(RectTransform space, Transform item)
        {
            var rt = item != null ? item.TryCast<RectTransform>() : null;
            if (rt == null || space == null) return Rect.zero;
            rt.GetWorldCorners(Corners);
            float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
            for (int i = 0; i < 4; i++)
            {
                var p = space.InverseTransformPoint(Corners[i]);
                minX = Math.Min(minX, p.x); maxX = Math.Max(maxX, p.x);
                minY = Math.Min(minY, p.y); maxY = Math.Max(maxY, p.y);
            }
            return Rect.MinMaxRect(minX, minY, maxX, maxY);
        }
    }
}
