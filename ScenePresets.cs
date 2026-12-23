using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// In Battle Memories, some scenes are entered with flag values taken from a real playthrough instead of
    /// the built-in data, which leaves most story flags unset (the Council base would always be empty).
    ///  - A scene preset (<see cref="Presets"/>) is applied when a scene change targets that scene and put back
    ///    when a later one targets any other scene.
    ///  - A scene variant entry on the map (see <see cref="VariantSpawn"/>) applies its own values instead, which
    ///    stay while the player moves between the variant's scenes (also on death), and are put back on a
    ///    teleport from the map or a scene change to any other scene.
    /// So the values never leak into the rest of Battle Memories; saves are blocked in memory mode
    /// (MemorySaveBlock), so nothing is written to disk either way.
    /// An entry is { FinalSaveID, value } for a bool / int flag, or { FinalSaveID or "name:" + flag name, value,
    /// field } for another saved field of a flag (e.g. a teleport point's "disabled").
    /// </summary>
    internal static class ScenePresets
    {
        private static readonly Dictionary<string, string[][]> Presets = new Dictionary<string, string[][]>
        {
            ["AG_S2_YiBase"] = YiBasePreset.Values,
            // The Central Hall's "Tree intro" radio cutscene (about 130 s) marked as played; it played on every
            // visit, as returning to the hub resets the flag (2026-12-20)
            ["AG_S1_SenateHall"] = new[]
            {
                new[] { "8ca2b447-1e28-4e0c-9bd8-e7a1a00fc11e_09c649f3025c44ffe85c0861f2963914ScriptableDataBool", "True" },
            },
            // Cortex Center: skip the looping corridor and its jump scare (Phase1_鬼打牆), which the built-in data
            // replays on every visit; the room starts in the state after it (Phase2, flower entrance)
            ["A7_S1_BrainRoom_Remake"] = new[]
            {
                new[] { "name:A7_S1_BrainRoom_(Variable) 已經鬼打牆過了", "True" },
                new[] { "name:A7_S1_BrainRoom_(Variable) VariableBool_異常訊號標記", "True" },
            },
        };

        private sealed class SavedValue
        {
            public GameFlagBase Flag;
            public string Field;
            public object Value;
        }

        private static readonly List<SavedValue> Saved = new List<SavedValue>();
        private static string _activeKey;
        private static VariantSpawn _activeVariant;

        /// <summary>Key of the preset or variant in force ("Scene (Name)" for a variant), null when none.</summary>
        internal static string ActiveKey => _activeKey;
        private static bool _mapTeleport;

        [HarmonyPatch(typeof(GameCore), nameof(GameCore.TeleportToSavePoint))]
        private static class TeleportPatch
        {
            private static void Prefix() => _mapTeleport = true;

            private static void Finalizer() => _mapTeleport = false;
        }

        [HarmonyPatch]
        private static class ChangeScenePatch
        {
            private static MethodBase TargetMethod() => AccessTools.Method(typeof(GameCore), nameof(GameCore.ChangeScene),
                new[] { typeof(SceneConnectionPoint.ChangeSceneData), typeof(bool), typeof(bool), typeof(float) });

            // Runs before SceneExitToHub, so a redirected exit is seen with its original target first and
            // then again with the hub as target; both end with the values restored
            [HarmonyPriority(Priority.First)]
            private static void Prefix(SceneConnectionPoint.ChangeSceneData changeSceneData)
            {
                string target = changeSceneData.sceneName;
                // Also off while the auto test reads a real save, so the dump shows that save's own values
                if (!TeleportTabUnlock.InMemoryMode || MemorySaveBlock.AllowSlot >= 0)
                {
                    Restore();
                    return;
                }
                string key = null;
                string[][] values = null;
                var variant = changeSceneData.playerSpawnPosition?.Target as VariantSpawn;
                if (variant != null)
                {
                    key = variant.Key;
                    values = variant.Values;
                }
                else if (_activeVariant != null && !_mapTeleport && _activeVariant.Scenes.Contains(target))
                {
                    // Walking on between the variant's scenes, or respawning in one of them
                    return;
                }
                else if (target != null && Presets.TryGetValue(target, out values))
                {
                    key = target;
                }
                if (key == _activeKey)
                {
                    return;
                }
                Restore();
                if (values != null)
                {
                    Apply(key, values);
                    _activeVariant = variant;
                }
            }
        }

        /// <summary>
        /// Spawn position of a scene variant entry (SceneEntryButtons): wraps the spawn position the entry would
        /// have anyway, and marks the scene change as entering the variant. The mark travels with the
        /// ChangeSceneData, so the game's respawn data, a copy of it, keeps the variant on death.
        /// </summary>
        internal sealed class VariantSpawn
        {
            internal readonly string Key;
            internal readonly string[][] Values;
            internal readonly string[] Scenes;
            private readonly SceneConnectionPoint.SpawnPositionDelegate _inner;

            internal VariantSpawn(string key, string[][] values, string[] scenes, SceneConnectionPoint.SpawnPositionDelegate inner)
            {
                Key = key;
                Values = values;
                Scenes = scenes;
                _inner = inner;
            }

            internal Vector3 Position() => _inner();
        }

        private static GameFlagBase Find(Dictionary<string, GameFlagBase> flags, string key)
        {
            if (key.StartsWith("name:"))
            {
                string name = key.Substring(5);
                return flags.Values.FirstOrDefault(f => f != null && f.name == name);
            }
            return flags.TryGetValue(key, out var flag) ? flag : null;
        }

        private static void Apply(string key, string[][] values)
        {
            var flags = SaveFileReader.AllFlags;
            if (flags == null)
            {
                return;
            }
            int applied = 0;
            var missing = new List<string>();
            foreach (var entry in values)
            {
                var flag = Find(flags, entry[0]);
                string field = entry.Length > 2 ? entry[2] : null;
                switch (flag)
                {
                    case null:
                        missing.Add(entry[0]);
                        continue;
                    case ScriptableDataBool b when field == null:
                        Saved.Add(new SavedValue { Flag = b, Value = b.CurrentValue });
                        b.CurrentValue = entry[1] == "True";
                        break;
                    case GameFlagInt i when field == null:
                        Saved.Add(new SavedValue { Flag = i, Value = i.CurrentValue });
                        i.CurrentValue = int.Parse(entry[1]);
                        break;
                    default:
                        if (field == null || !flag.fieldCaches.TryGetValue(field, out var flagField))
                        {
                            missing.Add($"{entry[0]}.{field} ({flag.GetType().Name})");
                            continue;
                        }
                        Saved.Add(new SavedValue { Flag = flag, Field = field, Value = SaveFileReader.ValueOf(flagField) });
                        SaveFileReader.SetValue(flagField, entry[1]);
                        break;
                }
                applied++;
            }
            _activeKey = key;
            Plugin.Log.LogInfo($"[Preset] {key}: applied {applied} flag values"
                + (missing.Count > 0 ? $", not found: {string.Join(", ", missing)}" : ""));
        }

        private static void Restore()
        {
            if (_activeKey == null)
            {
                return;
            }
            // Reverse order, so a flag listed twice ends at its first saved value
            for (int n = Saved.Count - 1; n >= 0; n--)
            {
                var saved = Saved[n];
                if (saved.Field == null && saved.Flag is ScriptableDataBool b)
                {
                    b.CurrentValue = (bool)saved.Value;
                }
                else if (saved.Field == null && saved.Flag is GameFlagInt i)
                {
                    i.CurrentValue = (int)saved.Value;
                }
                else if (saved.Field != null && saved.Flag.fieldCaches.TryGetValue(saved.Field, out var field))
                {
                    SaveFileReader.SetValue(field, saved.Value);
                }
            }
            Plugin.Log.LogInfo($"[Preset] {_activeKey}: restored {Saved.Count} flag values");
            Saved.Clear();
            _activeKey = null;
            _activeVariant = null;
        }
    }
}
