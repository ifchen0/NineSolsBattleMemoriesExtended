using BepInEx;
using BepInEx.Logging;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Battle Memories practice: opens the regular teleport map in the save point menu during
    /// Battle Memories with the boss challenge points merged into it.
    /// Story cutscenes and dialogues are left to the game; players skip them with the game's own skip.
    /// Everything only applies in the game's own memory mode, which uses its own save slot,
    /// so the regular save slots are never touched.
    /// </summary>
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public class Plugin : BaseUnityPlugin
    {
        public const string PluginGuid = "ninesols.memorypractice";
        public const string PluginName = "Memory Practice";
        public const string PluginVersion = "0.2.0";

        internal static ManualLogSource Log;
        internal static Plugin Instance;

        private void Awake()
        {
            Log = Logger;
            Instance = this;
            new HarmonyLib.Harmony(PluginGuid).PatchAll(typeof(Plugin).Assembly);
            Log.LogInfo($"{PluginName} {PluginVersion} loaded");
        }

        private void OnDestroy() => Log.LogWarning("Plugin component destroyed");
    }
}
