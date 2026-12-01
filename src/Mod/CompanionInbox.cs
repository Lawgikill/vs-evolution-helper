using System;
using System.IO;
using EvolutionHelper.Shared;
using MelonLoader;
using UnityEngine;

namespace EvolutionHelper
{
    /// <summary>
    /// Commands from the companion (its Pause / Resume button): a one-line file next to its settings, checked four
    /// times a second and deleted once read (see <see cref="CompanionCommands"/>).
    /// </summary>
    internal static class CompanionInbox
    {
        private static readonly string FilePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VSEvolutionHelper", CompanionCommands.FileName);

        private static float _nextCheck;

        public static void Tick()
        {
            if (Time.unscaledTime < _nextCheck) return;
            _nextCheck = Time.unscaledTime + 0.25f;
            if (!File.Exists(FilePath)) return;

            string text;
            try { text = File.ReadAllText(FilePath); File.Delete(FilePath); }
            catch (IOException) { return; } // the companion is still writing it: next time
            catch (UnauthorizedAccessException) { return; }

            if (!CompanionCommands.TryParse(text, out var command, out var given)) { MelonLogger.Msg("Companion command not understood: " + text.Trim()); return; }
            if (DateTime.UtcNow - given > CompanionCommands.MaxAge) { MelonLogger.Msg($"Companion command '{command}' ignored: too old"); return; }
            if (!command.StartsWith(CompanionCommands.Minimap, StringComparison.Ordinal)) MelonLogger.Msg($"Companion command: {command}"); // (sliders send many)
            if (command == CompanionCommands.Pause) QuickPause.Set(true);
            else if (command == CompanionCommands.Resume) QuickPause.Set(false);
            else if (command.StartsWith(CompanionCommands.Minimap + ":", StringComparison.Ordinal)) Minimap.Apply(CompanionCommands.ParseMinimap(command));
        }
    }
}
