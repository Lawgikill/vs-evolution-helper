using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using EvolutionHelper.Shared;
using Il2CppVampireSurvivors.Graphics;
using MelonLoader;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace EvolutionHelper
{
    /// <summary>
    /// Copies the game's item icons to %LOCALAPPDATA%\VSEvolutionHelper\icons for the companion app: the icon
    /// texture(s) as raw RGBA plus icons.json saying where each item's icon is (see <see cref="IconIndex"/>).
    /// Runs once per game version; the app reloads when the catalog announces a new IconsVersion.
    /// </summary>
    internal static class IconExporter
    {
        private const int FormatVersion = 1;

        private static string Dir => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VSEvolutionHelper", "icons");

        /// <summary>Exports if needed; returns the export's version, or null if it failed.</summary>
        public static string Export(Catalog catalog)
        {
            try
            {
                var version = $"{catalog.GameVersion}-{catalog.Items.Count}-{FormatVersion}";
                var indexPath = Path.Combine(Dir, "icons.json");
                if (File.Exists(indexPath))
                {
                    var existing = JsonSerializer.Deserialize<IconIndex>(File.ReadAllText(indexPath));
                    if (existing?.Version == version && existing.Sheets.TrueForAll(s => File.Exists(Path.Combine(Dir, s.File))))
                        return version;
                }

                var index = new IconIndex { Version = version };
                var sheetOf = new Dictionary<IntPtr, int>();
                var textures = new List<Texture2D>();
                foreach (var item in catalog.Items)
                {
                    var data = CatalogBuilder.DataFor(item.Id);
                    if (data == null || string.IsNullOrEmpty(data.frameName) || string.IsNullOrEmpty(data.texture)) continue;
                    Sprite sprite = null;
                    try { sprite = SpriteManager.GetSprite(data.frameName, data.texture, true); } catch { }
                    var texture = sprite?.texture;
                    if (texture == null) continue;

                    if (!sheetOf.TryGetValue(texture.Pointer, out var sheet))
                    {
                        sheet = textures.Count;
                        sheetOf[texture.Pointer] = sheet;
                        textures.Add(texture);
                    }
                    Rect r;
                    try { r = sprite.textureRect; } catch { r = sprite.rect; }
                    index.Icons.Add(new IconRect
                    {
                        Id = item.Id,
                        Sheet = sheet,
                        X = (int)r.x,
                        Y = texture.height - (int)(r.y + r.height), // Unity counts rows from the bottom
                        W = (int)r.width,
                        H = (int)r.height,
                    });
                }

                Directory.CreateDirectory(Dir);
                for (int i = 0; i < textures.Count; i++)
                {
                    var file = $"sheet{i}.rgba";
                    WriteSheet(textures[i], Path.Combine(Dir, file));
                    index.Sheets.Add(new IconSheet { File = file, Width = textures[i].width, Height = textures[i].height });
                }
                File.WriteAllText(indexPath, JsonSerializer.Serialize(index));
                MelonLogger.Msg($"Exported {index.Icons.Count} item icons ({textures.Count} texture(s)) for the companion app");
                return version;
            }
            catch (Exception ex)
            {
                MelonLogger.Warning("Couldn't export icons for the companion app: " + ex.Message);
                return null;
            }
        }

        /// <summary>
        /// The texture usually isn't CPU-readable, so it's drawn into a temporary render texture and read back from there.
        /// </summary>
        private static void WriteSheet(Texture2D texture, string path)
        {
            int w = texture.width, h = texture.height;
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB, 1);
            var previous = RenderTexture.active;
            Texture2D copy = null;
            try
            {
                Graphics.Blit(texture, rt);
                RenderTexture.active = rt;
                copy = new Texture2D(w, h, DefaultFormat.LDR, TextureCreationFlags.None);
                copy.ReadPixelsImpl(new Rect(0, 0, w, h), 0, 0, false);
                var pixels = copy.GetPixels32(); // bottom row first

                var bytes = new byte[8 + w * h * 4];
                BitConverter.GetBytes(w).CopyTo(bytes, 0);
                BitConverter.GetBytes(h).CopyTo(bytes, 4);
                int o = 8;
                for (int y = h - 1; y >= 0; y--) // write top row first
                {
                    for (int x = 0; x < w; x++)
                    {
                        var c = pixels[y * w + x];
                        bytes[o++] = c.r;
                        bytes[o++] = c.g;
                        bytes[o++] = c.b;
                        bytes[o++] = c.a;
                    }
                }
                File.WriteAllBytes(path, bytes);
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(rt);
                if (copy != null) UnityEngine.Object.Destroy(copy);
            }
        }
    }
}
