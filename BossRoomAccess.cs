using System.Collections.Generic;
using UnityEngine;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Let boss rooms be entered on foot in Battle Memories, however the player arrived (save point, next
    /// area or boss challenge point).
    /// Each boss room has a "MemoryChallengeVR FSM" that, in memory mode, closes the boss doors and, after
    /// the kill, teleports the player back. The FSM is left untouched so the fight still ends the same way
    /// as a "交戰" challenge; only its doors (LogicRoot/BossDoor*, colliders and images) are turned off.
    /// The boss's own doors (e.g. Goumang's "[Mech]BossDoorx6" and "Door6x") are left to the game, which
    /// closes them when the fight starts; where it does not in memory mode (<see cref="FightDoors"/>), the
    /// doors next to the arena are turned on once the boss is active, so the fight still locks the player in.
    /// Disabling the FSM instead was tried and left the player locked in the room after the kill:
    /// in memory mode the normal post-fight story (which unlocks the room) does not run.
    /// </summary>
    internal class BossRoomAccess : MonoBehaviour
    {
        private const string ChallengeFsmPrefix = "MemoryChallengeVR FSM";
        private const string DoorColliderName = "DoorCollider";

        /// <summary>
        /// Boss rooms whose fight doors stay open in memory mode (play test 2026-12-20: the player could walk
        /// out of the Yingzhao fight), with the boss logic object that holds those doors ("Door6x*", next to
        /// the arena, inactive until turned on).
        /// </summary>
        private static readonly Dictionary<string, string> FightDoors = new Dictionary<string, string>
        {
            { "A2_S5_BossHorseman_Final", "Boss_SpearHorse_Logic" },
        };

        private const string FightDoorPrefix = "Door6x";

        private readonly List<GameObject> _fightDoors = new List<GameObject>();
        private readonly List<MonsterBase> _bosses = new List<MonsterBase>();
        private bool _fightDoorsClosed;

        private readonly List<Collider2D> _doorColliders = new List<Collider2D>();
        private readonly List<Renderer> _doorRenderers = new List<Renderer>();
        private GameLevel _cachedLevel;

        /// <summary>
        /// Runs after animators, so the doors stay off even if a door animation turns them back on.
        /// </summary>
        private void LateUpdate()
        {
            if (!SingletonBehaviour<GameCore>.IsAvailable()
                || PlayerGamePlayData.Instance == null
                || !PlayerGamePlayData.Instance.memoryMode.CurrentValue)
            {
                return;
            }
            var level = SingletonBehaviour<GameCore>.Instance.gameLevel;
            if (level == null)
            {
                return;
            }
            if (level != _cachedLevel)
            {
                _cachedLevel = level;
                FindDoors(level);
                FindFightDoors(level);
            }
            if (!_fightDoorsClosed && _fightDoors.Count > 0 && _bosses.Exists(b => b != null && b.gameObject.activeInHierarchy && !b.IsDead()))
            {
                _fightDoorsClosed = true;
                foreach (var door in _fightDoors)
                {
                    if (door != null)
                    {
                        door.SetActive(true);
                    }
                }
                Plugin.Log.LogInfo($"[BossRoom] Boss fight started in {level.SceneName}: closed {_fightDoors.Count} fight door(s)");
            }
            foreach (var collider in _doorColliders)
            {
                if (collider != null && collider.enabled)
                {
                    collider.enabled = false;
                }
            }
            foreach (var renderer in _doorRenderers)
            {
                if (renderer != null && renderer.enabled)
                {
                    renderer.enabled = false;
                }
            }
        }

        private void FindFightDoors(GameLevel level)
        {
            _fightDoors.Clear();
            _bosses.Clear();
            _fightDoorsClosed = false;
            if (!FightDoors.TryGetValue(level.SceneName, out var logicName))
            {
                return;
            }
            foreach (var root in level.gameObject.scene.GetRootGameObjects())
            {
                foreach (var t in root.GetComponentsInChildren<Transform>(includeInactive: true))
                {
                    if (t.name.StartsWith(FightDoorPrefix) && t.parent != null && t.parent.name == logicName)
                    {
                        _fightDoors.Add(t.gameObject);
                    }
                }
                _bosses.AddRange(System.Linq.Enumerable.Where(root.GetComponentsInChildren<MonsterBase>(includeInactive: true),
                    m => m.monsterStat != null && m.monsterStat.monsterLevel == MonsterLevel.Boss && m.monsterStat.Title.Trim().Length > 0));
            }
            Plugin.Log.LogInfo($"[BossRoom] {level.SceneName}: {_fightDoors.Count} fight door(s) under {logicName}, {_bosses.Count} boss(es) watched");
        }

        private void FindDoors(GameLevel level)
        {
            _doorColliders.Clear();
            _doorRenderers.Clear();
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
                        if (collider.name != DoorColliderName)
                        {
                            continue;
                        }
                        _doorColliders.Add(collider);
                        // The door's own images (BossDoor*), which would otherwise still show a closed door
                        if (collider.transform.parent != null)
                        {
                            _doorRenderers.AddRange(collider.transform.parent.GetComponentsInChildren<Renderer>(includeInactive: true));
                        }
                    }
                }
            }
            if (_doorColliders.Count == 0)
            {
                return;
            }
            Plugin.Log.LogInfo($"[BossRoom] Opening {_doorColliders.Count} boss door(s) ({_doorRenderers.Count} renderers) in {level.SceneName}");
        }
    }
}
