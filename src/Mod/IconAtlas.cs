using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;
using Il2CppTMPro;
using Il2CppVampireSurvivors.Graphics;
using MelonLoader;
using UnityEngine;
using UnityEngine.TextCore;

namespace EvolutionHelper
{
    /// <summary>
    /// Item icons inside TextMeshPro text. The game draws its icons from texture atlases; for each atlas this builds
    /// a TextMeshPro sprite asset at runtime and adds a glyph per item on demand. The first asset is the
    /// <see cref="Primary"/> one (assign it to a text's spriteAsset); the others hang off it as fallbacks, so a plain
    /// <c>&lt;sprite name="WHIP"&gt;</c> tag finds any icon.
    /// </summary>
    internal static class IconAtlas
    {
        private sealed class Sheet
        {
            public string Name;
            public TMP_SpriteAsset Asset;
        }

        private static readonly Dictionary<IntPtr, Sheet> Sheets = new();   // by texture
        private static readonly Dictionary<string, string> Tags = new();     // item id -> tag ("" = no icon)

        /// <summary>Sprite asset to put on a text that shows icon tags (null until the first icon exists).</summary>
        public static TMP_SpriteAsset Primary { get; private set; }
        private static Shader _shader;
        private static bool _broken;
        private static bool _loggedSetup;
        private static int _missing;

        /// <summary>The tag that draws the item's icon (with a leading space), or "" when there is none.</summary>
        public static string Tag(string id)
        {
            if (_broken || id == null || !Mod.ShowIcons.Value) return "";
            if (Tags.TryGetValue(id, out var tag)) return tag;
            try
            {
                tag = Create(id);
            }
            catch (Exception ex)
            {
                // Something about the TMP/sprite setup doesn't work in this game build: stop trying, keep text-only hints.
                _broken = true;
                MelonLogger.Warning("Item icons disabled: " + ex);
                return "";
            }
            Tags[id] = tag;
            return tag;
        }

        private static string Create(string id)
        {
            var data = CatalogBuilder.DataFor(id);
            if (data == null || string.IsNullOrEmpty(data.frameName) || string.IsNullOrEmpty(data.texture)) return Miss(id, "no sprite info");

            var sprite = SpriteManager.GetSprite(data.frameName, data.texture, true);
            if (sprite == null) return Miss(id, $"sprite '{data.frameName}' not in '{data.texture}'");
            var texture = sprite.texture;
            if (texture == null) return Miss(id, "sprite has no texture");

            var sheet = SheetFor(texture);
            Rect r;
            try { r = sprite.textureRect; } catch { r = sprite.rect; }

            var asset = sheet.Asset;
            uint index = (uint)asset.spriteGlyphTable.Count;
            // Bearing Y = height puts the icon's bottom on the text baseline; TMP scales it to the font's ascent.
            var metrics = new GlyphMetrics { m_Width = r.width, m_Height = r.height, m_HorizontalBearingX = 0f, m_HorizontalBearingY = r.height, m_HorizontalAdvance = r.width };
            var rect = new GlyphRect { m_X = (int)r.x, m_Y = (int)r.y, m_Width = (int)r.width, m_Height = (int)r.height };
            var glyph = new TMP_SpriteGlyph(index, metrics, rect, 1f, 0, sprite);
            var character = new TMP_SpriteCharacter(0xFFFE, asset, glyph) { name = id };
            asset.spriteGlyphTable.Add(glyph);
            asset.spriteCharacterTable.Add(character);
            asset.UpdateLookupTables();
            return $" <sprite name=\"{id}\">";
        }

        private static string Miss(string id, string why)
        {
            if (_missing++ < 5) MelonLogger.Msg($"No icon for {id}: {why}");
            return "";
        }

        private static Sheet SheetFor(Texture texture)
        {
            if (Sheets.TryGetValue(texture.Pointer, out var sheet)) return sheet;

            var name = "EvolutionHelperIcons" + Sheets.Count;
            var asset = ScriptableObject.CreateInstance(Il2CppType.Of<TMP_SpriteAsset>()).Cast<TMP_SpriteAsset>();
            asset.name = name;
            asset.hideFlags = HideFlags.DontUnloadUnusedAsset;
            // A sprite asset without a version gets "upgraded" from the legacy sprite list, which would wipe our tables.
            asset.m_Version = "1.1.0";
            asset.hashCode = TMP_TextUtilities.GetSimpleHashCode(name);
            asset.spriteSheet = texture;

            var material = new Material(SpriteShader()) { name = name + " Material", hideFlags = HideFlags.DontUnloadUnusedAsset };
            material.SetTexture(ShaderUtilities.ID_MainTex, texture);
            asset.material = material;
            asset.materialHashCode = TMP_TextUtilities.GetSimpleHashCode(material.name);

            if (asset.spriteGlyphTable == null) asset.spriteGlyphTable = new Il2CppSystem.Collections.Generic.List<TMP_SpriteGlyph>();
            if (asset.spriteCharacterTable == null) asset.spriteCharacterTable = new Il2CppSystem.Collections.Generic.List<TMP_SpriteCharacter>();

            MaterialReferenceManager.AddSpriteAsset(asset.hashCode, asset);
            if (Primary == null)
            {
                Primary = asset;
                if (asset.fallbackSpriteAssets == null) asset.fallbackSpriteAssets = new Il2CppSystem.Collections.Generic.List<TMP_SpriteAsset>();
            }
            else
            {
                Primary.fallbackSpriteAssets.Add(asset);
            }
            sheet = new Sheet { Name = name, Asset = asset };
            Sheets[texture.Pointer] = sheet;
            MelonLogger.Msg($"Icon sheet {name}: texture '{texture.name}' {texture.width}x{texture.height}, shader '{material.shader?.name}'");
            return sheet;
        }

        /// <summary>The TMP sprite shader if the game ships it, otherwise the plain UI shader.</summary>
        private static Shader SpriteShader()
        {
            if (_shader != null) return _shader;
            try
            {
                var fallback = TMP_Settings.defaultSpriteAsset;
                if (fallback != null && fallback.material != null) _shader = fallback.material.shader;
            }
            catch { }
            if (_shader == null) _shader = Shader.Find("TextMeshPro/Sprite");
            if (_shader == null) _shader = Canvas.GetDefaultCanvasMaterial().shader;
            if (!_loggedSetup) { _loggedSetup = true; MelonLogger.Msg("Icon shader: " + _shader?.name); }
            return _shader;
        }
    }
}
