using System.Diagnostics;
using System.Reflection;
using Cysharp.Threading.Tasks;
using HarmonyLib;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// In Battle Memories, leaving a scene on foot or by elevator returns to the hub instead of loading the
    /// next scene. Scenes are then only ever entered through the teleport map (or a boss challenge), which is
    /// what the auto test covers; walking into a neighbouring scene under the memory flags is what got
    /// players stuck (cutscenes and elevators waiting on story state that never comes).
    ///  - Scene changes whose call stack comes from a SceneConnectionPoint (doors, edges, jump exits,
    ///    elevators that change scene) or from GameCore.ElevatorToPoint (the giant elevator) go to the hub.
    ///  - Seamless connections (neighbouring scene loaded additively, no GameCore.ChangeScene) are turned
    ///    into normal ones so the rule above sees them.
    /// Teleport map, boss challenges, death respawn, StuckCutsceneFallback and AutoTester are not affected.
    /// </summary>
    internal static class SceneExitToHub
    {
        private static bool _redirecting;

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
                string exit = FindExitCaller();
                if (exit == null)
                {
                    return true;
                }
                Plugin.Log.LogInfo($"[Exit] {current} -> {changeSceneData.sceneName} via {exit}: returning to the hub");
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
