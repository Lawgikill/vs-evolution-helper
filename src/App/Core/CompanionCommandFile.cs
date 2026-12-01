using System;
using System.IO;
using EvolutionHelper.Shared;

namespace VSEvolutionHelper.Core
{
    /// <summary>
    /// Sends a command to the mod in the game: the one-line file it reads four times a second (see CompanionCommands;
    /// the pipe only carries the mod's messages). Written whole, so the mod never reads half a line.
    /// </summary>
    internal static class CompanionCommandFile
    {
        public static bool Send(string command)
        {
            try
            {
                Paths.Ensure();
                var target = Path.Combine(Paths.DataDir, CompanionCommands.FileName);
                var temp = target + ".tmp";
                File.WriteAllText(temp, CompanionCommands.Format(command, DateTime.UtcNow));
                if (File.Exists(target)) File.Delete(target);
                File.Move(temp, target);
                return true;
            }
            catch (Exception ex)
            {
                Log.Warn("Couldn't send '" + command + "' to the game: " + ex.Message);
                return false;
            }
        }
    }
}
