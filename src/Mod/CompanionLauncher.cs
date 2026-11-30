using System;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using MelonLoader;

namespace EvolutionHelper
{
    /// <summary>
    /// Opens the companion app when the game starts (however the game was launched, e.g. from Steam).
    /// The app records where it lives and whether it wants this in its own settings file.
    /// </summary>
    internal static class CompanionLauncher
    {
        private static string SettingsFile => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VSEvolutionHelper", "settings.json");

        public static void TryStart()
        {
            try
            {
                if (!File.Exists(SettingsFile)) return; // the app has never run on this PC
                using var doc = JsonDocument.Parse(File.ReadAllText(SettingsFile));
                var root = doc.RootElement;
                if (root.TryGetProperty("LaunchWithGame", out var launch) && launch.ValueKind == JsonValueKind.False) return;
                if (!root.TryGetProperty("ExePath", out var pathElement) || pathElement.ValueKind != JsonValueKind.String) return;

                var exe = pathElement.GetString();
                if (string.IsNullOrEmpty(exe) || !File.Exists(exe)) return;
                if (Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe)).Length > 0) return; // already open

                // Through Explorer, so the app isn't a child of the game: Steam tracks the game's child processes and
                // would otherwise show the game as running for as long as the app stays open.
                Process.Start(new ProcessStartInfo("explorer.exe", "\"" + exe + "\"") { UseShellExecute = false });
                MelonLogger.Msg("Opened the companion app: " + exe);
            }
            catch (Exception ex)
            {
                MelonLogger.Warning("Couldn't open the companion app: " + ex.Message);
            }
        }
    }
}
