using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using EvolutionHelper.Shared;
using VSEvolutionHelper.Core;

namespace VSEvolutionHelper.UI
{
    /// <summary>
    /// The game's item icons, as exported by the mod to %LOCALAPPDATA%\VSEvolutionHelper\icons (see IconIndex).
    /// Kept after the game closes, so the Grimoire has icons offline too.
    /// </summary>
    internal static class IconStore
    {
        private static readonly Dictionary<string, ImageSource> Icons = new Dictionary<string, ImageSource>();

        public static string Version { get; private set; }

        private static string Dir => Path.Combine(Paths.DataDir, "icons");

        /// <summary>(Re)loads the export if it changed. Returns true when the icons changed.</summary>
        public static bool Load()
        {
            try
            {
                var indexPath = Path.Combine(Dir, "icons.json");
                if (!File.Exists(indexPath)) return false;
                var index = Json.Parse<IconIndex>(File.ReadAllText(indexPath));
                if (index == null || index.Version == Version) return false;

                var sheets = index.Sheets.Select(s => LoadSheet(Path.Combine(Dir, s.File))).ToList();
                Icons.Clear();
                foreach (var icon in index.Icons)
                {
                    if (icon.Sheet < 0 || icon.Sheet >= sheets.Count || icon.W <= 0 || icon.H <= 0) continue;
                    var sheet = sheets[icon.Sheet];
                    if (sheet == null || icon.X < 0 || icon.Y < 0 || icon.X + icon.W > sheet.PixelWidth || icon.Y + icon.H > sheet.PixelHeight) continue;
                    var cropped = new CroppedBitmap(sheet, new Int32Rect(icon.X, icon.Y, icon.W, icon.H));
                    cropped.Freeze();
                    Icons[icon.Id] = cropped;
                }
                Version = index.Version;
                Log.Info($"Loaded {Icons.Count} item icons");
                return true;
            }
            catch (Exception ex)
            {
                Log.Warn("Couldn't load item icons: " + ex.Message);
                return false;
            }
        }

        public static ImageSource For(string id) => id != null && Icons.TryGetValue(id, out var icon) ? icon : null;

        /// <summary>Raw RGBA (rows top to bottom) after an 8-byte width/height header.</summary>
        private static BitmapSource LoadSheet(string path)
        {
            if (!File.Exists(path)) return null;
            var raw = File.ReadAllBytes(path);
            int w = BitConverter.ToInt32(raw, 0), h = BitConverter.ToInt32(raw, 4);
            if (w <= 0 || h <= 0 || raw.Length < 8 + w * h * 4) return null;
            var bgra = new byte[w * h * 4];
            for (int i = 0, o = 8; i < bgra.Length; i += 4, o += 4)
            {
                bgra[i] = raw[o + 2];
                bgra[i + 1] = raw[o + 1];
                bgra[i + 2] = raw[o];
                bgra[i + 3] = raw[o + 3];
            }
            var bitmap = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, bgra, w * 4);
            bitmap.Freeze();
            return bitmap;
        }
    }
}
