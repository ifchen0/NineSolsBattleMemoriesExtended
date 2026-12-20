using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine.SceneManagement;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Keep every Battle Memories visit starting from the same state:
    ///  - the built-in data gets the key items (<see cref="KeyItems"/>), so no door stays shut;
    ///  - the lifts the story unlocks from the far side are unlocked (<see cref="LiftUnlockFlags"/>);
    ///  - every database entry is unlocked and read (the database only shows text);
    ///  - it also gets the talisman kill on Tianhuo monsters ("1_符爆殺死天禍"), which the story grants
    ///    before the Tiandao Research Institute; without it the flesh walls and monsters there cannot be cleared;
    ///  - the flag state is recorded when the hub is left for the first time in a session, and put back every
    ///    time the player returns to the hub, so story sequences played elsewhere (the final phase hides the
    ///    HUD, changes the save point list, ...) do not carry over to the next visit.
    /// Yi's loadout (<see cref="MemoryLoadout"/>) and the map / teleport unlocks are left as they are.
    /// </summary>
    internal static class MemoryStateReset
    {
        private const string HubScene = "VR_Challenge_Hub";
        private const string TalismanKillAbility = "(Ability) 1_符爆殺死天禍";

        /// <summary>
        /// The key items of the important objects (auto test item dump 2026-12-20), not held by the built-in
        /// data: the sky elevator pass and the Abandoned Mines pass. Without them some doors stay shut.
        /// </summary>
        private static readonly string[] KeyItems = { "(重要道具)13_電梯卡", "(重要道具)16_礦坑鑰匙" };

        /// <summary>
        /// Unlock flags of the lifts ("[Mech]PodLift FSM") that the story unlocks from the far side; without them
        /// the lifts stay in their Locked state. Door probe 2026-12-19: only the lifts themselves read these flags.
        /// The A11_S1 lifts (市內電梯IsHacked, Finished2) are left out: other FSMs read those flags too.
        /// </summary>
        private static readonly string[] LiftUnlockFlags =
        {
            "A5_S1_Local_PodLift_Unlock", "A5_S1_To_A6_S1_PodLift_UnLock", "A5_S1_To_A5_S4_Left_PodLift_Unlock",
            "A5_S1_To_A5_S4_Right_PodLift_Unlock", "A5_S2_To_A5_S3_PodLift_Unlock", "A5_S4_To_A5_S5_PodLift_Unlock",
        };

        /// <summary>
        /// Flag types that are not story state: map and teleport unlocks, map logs, tips, achievements, and
        /// floats (position, save time, ammo, money).
        /// </summary>
        private static readonly HashSet<string> SkippedTypes = new HashSet<string>
        {
            "TeleportPointData", "TeleportPointCollection", "GameLevelMapData", "GameLevelMapLog", "InterestPointData",
            "EncyclopediaItem", "LoadingScreenTipData", "AchievementData", "GameFlagString", "ScriptableDataFloat",
        };

        private static Dictionary<string, object> _snapshot;
        private static bool _restorePending;

        internal static void Init()
        {
            SceneManager.sceneUnloaded += OnSceneUnloaded;
        }

        [HarmonyPatch(typeof(GameFlagManager), nameof(GameFlagManager.LoadFlagsFromBinarySave))]
        private static class LoadPatch
        {
            private static void Postfix(GameFlagCollection allFlags)
            {
                if (!StartMenuLogic.LoadingMemory || MemorySaveBlock.AllowSlot >= 0)
                {
                    return;
                }
                _snapshot = null;
                _restorePending = false;
                var ability = allFlags.FlagDict.Values.OfType<PlayerAbilityData>().FirstOrDefault(a => a.name == TalismanKillAbility);
                if (ability == null)
                {
                    Plugin.Log.LogWarning($"[Reset] {TalismanKillAbility} not found");
                }
                else
                {
                    // Before the game's flag init, which equips acquired abilities (AutoEquipCheck)
                    ability.acquired.CurrentValue = true;
                    ability.unlocked.CurrentValue = true;
                    ability.equipped.CurrentValue = true;
                    Plugin.Log.LogInfo($"[Reset] Granted {TalismanKillAbility}");
                }
                // The whole database, read: it only shows text, and every entry would otherwise be new to the player
                int entries = 0;
                foreach (var entry in allFlags.FlagDict.Values.OfType<EncyclopediaItem>())
                {
                    entry.unlocked.CurrentValue = true;
                    entry.acquired.CurrentValue = true;
                    entry.viewed.CurrentValue = true;
                    entry.promptViewed.CurrentValue = true;
                    entries++;
                }
                Plugin.Log.LogInfo($"[Reset] Unlocked {entries} database entries");
                foreach (string name in KeyItems)
                {
                    var item = allFlags.FlagDict.Values.OfType<ItemData>().FirstOrDefault(i => i.name == name);
                    if (item == null)
                    {
                        Plugin.Log.LogWarning($"[Reset] {name} not found");
                        continue;
                    }
                    // ItemData.FlagInitStart sets acquired and unlocked from the count
                    item.ownNum.CurrentValue = 1;
                    Plugin.Log.LogInfo($"[Reset] Granted {name}");
                }
                foreach (string name in LiftUnlockFlags)
                {
                    var flag = allFlags.FlagDict.Values.OfType<ScriptableDataBool>().FirstOrDefault(f => f.name == name);
                    if (flag == null)
                    {
                        Plugin.Log.LogWarning($"[Reset] {name} not found");
                        continue;
                    }
                    flag.CurrentValue = true;
                }
                Plugin.Log.LogInfo($"[Reset] Unlocked {LiftUnlockFlags.Length} lifts");
                // Turret one-way doors ("砲台 單向門"): the turret is shut down for good once the player presses
                // the button on its back, which sets its flag. From the front its button FSM stays inactive, so a
                // player arriving there is trapped (AG_SG1 into AG_S1, 2026-12-20); they start shut down instead
                int turrets = 0;
                foreach (var flag in allFlags.FlagDict.Values.OfType<ScriptableDataBool>().Where(f => f.name.Contains("砲台 單向門")))
                {
                    flag.CurrentValue = true;
                    turrets++;
                }
                Plugin.Log.LogInfo($"[Reset] Shut down {turrets} turret one-way doors");
            }
        }

        [HarmonyPatch]
        private static class ChangeScenePatch
        {
            private static MethodBase TargetMethod() => AccessTools.Method(typeof(GameCore), nameof(GameCore.ChangeScene),
                new[] { typeof(SceneConnectionPoint.ChangeSceneData), typeof(bool), typeof(bool), typeof(float) });

            // Before ScenePresets (Priority.First), so the hub state is recorded before a preset is applied
            [HarmonyPriority(Priority.First + 1)]
            private static void Prefix(SceneConnectionPoint.ChangeSceneData changeSceneData)
            {
                if (!TeleportTabUnlock.InMemoryMode)
                {
                    _snapshot = null;
                    _restorePending = false;
                    return;
                }
                string current = SingletonBehaviour<GameCore>.IsAvailable() && SingletonBehaviour<GameCore>.Instance.gameLevel != null
                    ? SingletonBehaviour<GameCore>.Instance.gameLevel.gameObject.scene.name : null;
                if (_snapshot == null && current == HubScene && changeSceneData.sceneName != HubScene)
                {
                    TakeSnapshot();
                }
                else if (_snapshot != null && changeSceneData.sceneName == HubScene && current != HubScene)
                {
                    // Wait until the scene being left is gone, so its objects do not react to the restored flags
                    _restorePending = true;
                }
            }
        }

        private static void OnSceneUnloaded(Scene scene)
        {
            if (!_restorePending || scene.name == HubScene)
            {
                return;
            }
            _restorePending = false;
            if (TeleportTabUnlock.InMemoryMode)
            {
                Restore(scene.name);
            }
        }

        // A teleport point's "disabled" is story state: the final phase disables two elevator points
        private static bool IsTracked(GameFlagBase flag, string field) =>
            (flag is TeleportPointData ? field == "disabled" : !SkippedTypes.Contains(flag.GetType().Name))
            && !MemoryLoadout.IsLoadoutField(flag, field);

        private static void TakeSnapshot()
        {
            var flags = SaveFileReader.AllFlags;
            if (flags == null)
            {
                return;
            }
            _snapshot = new Dictionary<string, object>();
            foreach (var pair in flags)
            {
                if (pair.Value == null)
                {
                    continue;
                }
                foreach (var field in pair.Value.fieldCaches)
                {
                    if (IsTracked(pair.Value, field.Key))
                    {
                        _snapshot[pair.Key + "\n" + field.Key] = SaveFileReader.ValueOf(field.Value);
                    }
                }
            }
            Plugin.Log.LogInfo($"[Reset] Recorded {_snapshot.Count} flag fields when leaving the hub");
        }

        private static void Restore(string leftScene)
        {
            var flags = SaveFileReader.AllFlags;
            if (flags == null || _snapshot == null)
            {
                return;
            }
            var byType = new Dictionary<string, int>();
            var equipChanges = new List<KeyValuePair<PlayerAbilityData, bool>>();
            int restored = 0;
            try
            {
                foreach (var pair in flags)
                {
                    var flag = pair.Value;
                    if (flag == null)
                    {
                        continue;
                    }
                    foreach (var field in flag.fieldCaches)
                    {
                        if (!_snapshot.TryGetValue(pair.Key + "\n" + field.Key, out var value))
                        {
                            continue;
                        }
                        if (SaveFileReader.SameValue(SaveFileReader.ValueOf(field.Value), value))
                        {
                            continue;
                        }
                        if (flag is PlayerAbilityData ability && field.Key == "equipped")
                        {
                            // Through the equip methods, so the ability's stat effects follow
                            equipChanges.Add(new KeyValuePair<PlayerAbilityData, bool>(ability, (bool)value));
                        }
                        else
                        {
                            SaveFileReader.SetValue(field.Value, value);
                        }
                        restored++;
                        string type = flag.GetType().Name;
                        byType[type] = byType.TryGetValue(type, out var n) ? n + 1 : 1;
                    }
                }
                foreach (var change in equipChanges)
                {
                    if (change.Value)
                    {
                        change.Key.EquipCheck(force: true);
                    }
                    else
                    {
                        change.Key.UnEquipCheck();
                    }
                    Plugin.Log.LogInfo($"[Reset] {change.Key.name}: {(change.Value ? "equipped" : "unequipped")}");
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"[Reset] Restore failed: {e}");
            }
            Plugin.Log.LogInfo($"[Reset] Back to the hub from {leftScene}: restored {restored} flag fields"
                + (byType.Count > 0 ? " (" + string.Join(", ", byType.OrderByDescending(p => p.Value).Select(p => $"{p.Key}={p.Value}")) + ")" : ""));
        }
    }
}
