using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Let boss rooms be entered on foot when arriving through the regular teleport map ("神遊").
    /// Each boss room has a "MemoryChallengeVR FSM" that, in memory mode, closes the boss doors and, after
    /// the kill, teleports the player back. The FSM is left untouched so the fight still ends the same way
    /// as a "交戰" challenge; only the colliders of its doors (LogicRoot/BossDoor*/DoorCollider) are turned
    /// off, and only when the last teleport was not a Battle Memories boss point ("VR_Challenge_*").
    /// Disabling the FSM instead was tried and left the player locked in the room after the kill:
    /// in memory mode the normal post-fight story (which unlocks the room) does not run.
    /// </summary>
    internal class BossRoomAccess : MonoBehaviour
    {
        private const string ChallengeFsmPrefix = "MemoryChallengeVR FSM";
        private const string DoorColliderName = "DoorCollider";
        private const string BossChallengePointPrefix = "VR_Challenge_";

        // Name of the teleport point used last; walking to nearby rooms keeps the same mode
        private static string _lastTeleportPoint;

        private readonly List<Collider2D> _doorColliders = new List<Collider2D>();
        private string _cachedScene;

        private static bool LastTeleportWasBossChallenge =>
            _lastTeleportPoint != null && _lastTeleportPoint.StartsWith(BossChallengePointPrefix);

        [HarmonyPatch(typeof(GameCore), nameof(GameCore.TeleportToSavePoint))]
        private static class TeleportPatch
        {
            private static void Prefix(TeleportPointData point)
            {
                if (point != null)
                {
                    _lastTeleportPoint = point.name;
                }
            }
        }

        /// <summary>
        /// Runs after animators, so the colliders stay off even if a door animation re-enables them.
        /// </summary>
        private void LateUpdate()
        {
            if (!SingletonBehaviour<GameCore>.IsAvailable()
                || PlayerGamePlayData.Instance == null
                || !PlayerGamePlayData.Instance.memoryMode.CurrentValue
                || LastTeleportWasBossChallenge)
            {
                return;
            }
            var level = SingletonBehaviour<GameCore>.Instance.gameLevel;
            if (level == null)
            {
                return;
            }
            if (level.SceneName != _cachedScene)
            {
                _cachedScene = level.SceneName;
                FindDoorColliders(level);
            }
            foreach (var collider in _doorColliders)
            {
                if (collider != null && collider.enabled)
                {
                    collider.enabled = false;
                }
            }
        }

        private void FindDoorColliders(GameLevel level)
        {
            _doorColliders.Clear();
            foreach (var root in level.gameObject.scene.GetRootGameObjects())
            {
                foreach (var t in root.GetComponentsInChildren<Transform>(includeInactive: true))
                {
                    if (!t.name.StartsWith(ChallengeFsmPrefix))
                    {
                        continue;
                    }
                    foreach (var collider in t.GetComponentsInChildren<Collider2D>(includeInactive: true))
                    {
                        if (collider.name == DoorColliderName)
                        {
                            _doorColliders.Add(collider);
                        }
                    }
                }
            }
            if (_doorColliders.Count > 0)
            {
                Plugin.Log.LogInfo($"[BossRoom] Opening {_doorColliders.Count} boss door collider(s) in {level.SceneName} (last teleport: {_lastTeleportPoint ?? "none"})");
            }
        }
    }
}
