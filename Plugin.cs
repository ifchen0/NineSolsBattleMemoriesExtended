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
        public const string PluginVersion = "0.3.1";

        internal static ManualLogSource Log;
        internal static Plugin Instance;

        private void Awake()
        {
            Log = Logger;
            Instance = this;
            new HarmonyLib.Harmony(PluginGuid).PatchAll(typeof(Plugin).Assembly);
            gameObject.AddComponent<StuckCutsceneFallback>();
            MemoryStateReset.Init();
            // Temporary diagnostics for the elevator black screen; remove before release
            UnityEngine.Debug.unityLogger.logEnabled = true;
            gameObject.AddComponent<DebugStateLogger>();
            if (Config.Bind("Debug", "FlagScan", false,
                "Log every game flag that each loaded scene refers to, with its current value").Value)
            {
                gameObject.AddComponent<FlagScanner>();
            }
            if (Config.Bind("Debug", "FlagTrace", false,
                "Log every change of a saved flag field while playing, and how the memory slot differs from the built-in data").Value)
            {
                gameObject.AddComponent<FlagTracer>();
            }
            if (Config.Bind("Debug", "AutoTest", false,
                "Enter Battle Memories from the title screen and teleport to every point, logging the results").Value)
            {
                AutoTester.Filter = Config.Bind("Debug", "AutoTestFilter", "",
                    "Only test points whose name or scene contains this text (empty: all)").Value;
                AutoTester.Mode = Config.Bind("Debug", "AutoTestMode", "points",
                    "points: teleport to every teleport point; scenes: enter every scene without one through a door; entries: teleport to every scene entry added to the map").Value;
                AutoTester.SourceSlot = Config.Bind("Debug", "AutoTestSourceSlot", -1,
                    "Start Battle Memories from this regular save slot, read-only with every save blocked (-1: built-in data)").Value;
                AutoTester.SourceSlotSuffix = Config.Bind("Debug", "AutoTestSourceSlotSuffix", "",
                    "Appended to the source slot folder name, e.g. _BeforeNoReturnPoint").Value;
                AutoTester.QuitWhenDone = Config.Bind("Debug", "AutoTestQuit", true,
                    "Quit the game when the auto test is done").Value;
                gameObject.AddComponent<AutoTester>();
            }
            Log.LogInfo($"{PluginName} {PluginVersion} loaded");
        }

        private void OnDestroy() => Log.LogWarning("Plugin component destroyed");
    }
}
