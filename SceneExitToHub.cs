using System.Diagnostics;
using System.Reflection;
using Cysharp.Threading.Tasks;
using HarmonyLib;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// In Battle Memories, walking (or riding an elevator) into a scene known to break under the memory flags
    /// returns to the hub instead. Other exits work as in the game: many save points sit in small rooms of
    /// their own, so the area itself is only reached through a door.
    ///  - Scene changes whose call stack comes from a SceneConnectionPoint (doors, edges, jump exits,
    ///    elevators that change scene) or from GameCore.ElevatorToPoint (the giant elevator) are checked
    ///    against ProblemScenes, found with the auto test.
    ///  - Seamless connections (neighbouring scene loaded additively, no GameCore.ChangeScene) are turned
    ///    into normal ones so the rule above sees them.
    /// Anything else that gets stuck is left to StuckCutsceneFallback.
    /// Teleport map, boss challenges, death respawn, StuckCutsceneFallback and AutoTester are not affected.
    /// </summary>
    internal static class SceneExitToHub
    {
        private static bool _redirecting;

        /// <summary>
        /// Scenes that cannot be played under the memory flags, with the reason found by the auto test.
        /// </summary>
        private static readonly System.Collections.Generic.Dictionary<string, string> ProblemScenes =
            new System.Collections.Generic.Dictionary<string, string>
            {
                // The giant elevator cutscene waits on the mini boss fight FSM, which keeps the elevator inactive
                ["A1_S2_ConnectionToElevator_Final"] = "giant elevator cutscene never ends",
                // Story memories: stuck in a cutscene or dialogue, or leave on their own right away
                ["A2_SG4_MemoryGondola_Final"] = "story scene, stuck in dialogue",
                ["A2_SG5_LaserRoom"] = "story scene, leaves on its own",
                ["A4_SG3_MemoryCrate New"] = "story scene, stuck in cutscene",
                ["A4_SG5"] = "story scene, leaves on its own",
                ["A5_AC2_Jie&Jee"] = "story scene, leaves on its own",
            };

        [HarmonyPatch]
        private static class ChangeScenePatch
        {
            private static MethodBase TargetMethod() => AccessTools.Method(typeof(GameCore), nameof(GameCore.ChangeScene),
                new[] { typeof(SceneConnectionPoint.ChangeSceneData), typeof(bool), typeof(bool), typeof(float) });

            private static bool Prefix(SceneConnectionPoint.ChangeSceneData changeSceneData, ref UniTask __result)
            {
                if (_redirecting || !TeleportTabUnlock.InMemoryMode)
                {
                    return true;
                }
                var hub = ScriptableObjectSingleton<GameConfig>.Instance.memoryChallengeStartPoint;
                var core = SingletonBehaviour<GameCore>.Instance;
                string current = core.gameLevel != null ? core.gameLevel.gameObject.scene.name : "";
                if (hub == null || current == hub.sceneName)
                {
                    return true;
                }
                if (changeSceneData.sceneName == null || !ProblemScenes.TryGetValue(changeSceneData.sceneName, out string reason))
                {
                    return true;
                }
                string exit = FindExitCaller();
                if (exit == null)
                {
                    return true;
                }
                Plugin.Log.LogInfo($"[Exit] {current} -> {changeSceneData.sceneName} via {exit} ({reason}): returning to the hub");
                _redirecting = true;
                try
                {
                    core.TeleportToSavePoint(hub);
                }
                finally
                {
                    _redirecting = false;
                }
                __result = UniTask.CompletedTask;
                return false;
            }
        }

        /// <summary>
        /// Name of the exit on the call stack, or null for any other scene change.
        /// Harmony-patched methods show up as dynamic methods whose names still contain the original.
        /// </summary>
        private static string FindExitCaller()
        {
            foreach (var frame in new StackTrace(2, false).GetFrames() ?? new StackFrame[0])
            {
                var method = frame.GetMethod();
                if (method == null)
                {
                    continue;
                }
                string type = method.DeclaringType != null ? method.DeclaringType.Name : "";
                string name = method.Name;
                if (type == nameof(SceneConnectionPoint) || name.Contains("SceneConnectionPoint::"))
                {
                    return $"SceneConnectionPoint.{name}";
                }
                if (name.Contains(nameof(GameCore.ElevatorToPoint)))
                {
                    return "GameCore.ElevatorToPoint";
                }
            }
            return null;
        }

        [HarmonyPatch(typeof(SceneConnectionPoint), "IsSeamLessMode", MethodType.Getter)]
        private static class SeamlessPatch
        {
            private static void Postfix(ref bool __result)
            {
                if (__result && TeleportTabUnlock.InMemoryMode)
                {
                    __result = false;
                }
            }
        }

        [HarmonyPatch(typeof(GameCore), nameof(GameCore.AddScene))]
        private static class AddScenePatch
        {
            // Should no longer happen in memory mode; logged to confirm
            private static void Prefix(SceneConnectionPoint connectionPoint)
            {
                if (TeleportTabUnlock.InMemoryMode)
                {
                    Plugin.Log.LogWarning($"[Exit] Seamless load still requested: {connectionPoint.scene.SceneName}");
                }
            }
        }
    }
}
