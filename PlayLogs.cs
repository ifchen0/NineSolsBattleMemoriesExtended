using System;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Logging;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// A log of its own for each time the game is played: BepInEx starts LogOutput.log over at every launch.
    /// Written along with it, so a crash or a test run after it loses nothing.
    /// </summary>
    internal static class PlayLogs
    {
        private const string Folder = "playlogs", Prefix = "play_";

        /// <summary>The newest ones kept; older ones of the same name pattern are deleted.</summary>
        private const int Keep = 30;

        internal static void Start()
        {
            try
            {
                string dir = Path.Combine(Paths.BepInExRootPath, Folder);
                Directory.CreateDirectory(dir);
                foreach (var old in Directory.GetFiles(dir, Prefix + "*.log").OrderByDescending(f => f, StringComparer.Ordinal).Skip(Keep - 1))
                {
                    File.Delete(old);
                }
                string name = $"{Prefix}{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.log";
                Logger.Listeners.Add(new DiskLogListener(Path.Combine(Folder, name), LogLevel.Fatal | LogLevel.Error | LogLevel.Warning | LogLevel.Message | LogLevel.Info));
                Plugin.Log.LogInfo($"[PlayLogs] {Plugin.PluginVersion} built {File.GetLastWriteTime(typeof(Plugin).Assembly.Location):yyyy-MM-dd HH:mm}, also written to {Folder}/{name}");
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"[PlayLogs] no log kept: {e.Message}");
            }
        }
    }
}
