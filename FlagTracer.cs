using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Diagnostics:
    ///  - once a second, compares every saved flag field with its value a second ago and logs the changes
    ///    with the scene they happened in, to see what a story sequence changes;
    ///  - once per Battle Memories start, logs how the memory slot (saveslot4) differs from the built-in
    ///    data that was loaded, to find where Yi's loadout (jades, talismans, arrows) is kept;
    ///  - every vote on showing the player HUD (UIManager.VotePlayerUIShow), with the voter, to find what hides
    ///    the HUD in a story sequence.
    /// </summary>
    internal sealed class FlagTracer : MonoBehaviour
    {
        private const float IntervalSeconds = 1f;
        private const int MaxLinesPerPoll = 300;

        private readonly Dictionary<string, object> _last = new Dictionary<string, object>();
        private float _nextPoll;
        private bool _slotDiffDone;
        private bool _wasMemory;
        private string _doorsLogged;

        private static bool _enabled;

        private void Awake() => _enabled = true;

        private void OnDestroy() => _enabled = false;

        [HarmonyLib.HarmonyPatch(typeof(UIManager), nameof(UIManager.VotePlayerUIShow))]
        private static class HudVotePatch
        {
            private static void Prefix(bool show, UnityEngine.Object m)
            {
                if (!_enabled || m == null)
                {
                    return;
                }
                string where = m is Component c ? Path(c.transform) : m.name;
                string scene = SingletonBehaviour<GameCore>.IsAvailable() && SingletonBehaviour<GameCore>.Instance.gameLevel != null
                    ? SingletonBehaviour<GameCore>.Instance.gameLevel.gameObject.scene.name : "-";
                Plugin.Log.LogInfo($"[Hud] {scene} show={show} by {m.GetType().Name} {where}");
            }

            private static string Path(Transform t)
            {
                string path = t.name;
                for (var p = t.parent; p != null; p = p.parent)
                {
                    path = p.name + "/" + path;
                }
                return path;
            }
        }

        private void Update()
        {
            if (Time.realtimeSinceStartup < _nextPoll)
            {
                return;
            }
            _nextPoll = Time.realtimeSinceStartup + IntervalSeconds;
            var flags = SaveFileReader.AllFlags;
            if (flags == null || !SingletonBehaviour<GameCore>.IsAvailable())
            {
                return;
            }
            var core = SingletonBehaviour<GameCore>.Instance;
            string scene = core.gameLevel != null ? core.gameLevel.gameObject.scene.name : "-";
            if (scene != _doorsLogged && core.currentCoreState == GameCore.GameCoreState.Playing)
            {
                _doorsLogged = scene;
                LogDoors(scene);
            }
            bool memory = TeleportTabUnlock.InMemoryMode;
            if (memory != _wasMemory)
            {
                _wasMemory = memory;
                _slotDiffDone = false;
                Plugin.Log.LogInfo($"[Trace] mode={(memory ? "mem" : "normal")} scene={scene}: new baseline");
                _last.Clear();
            }
            try
            {
                Poll(flags, scene);
                if (memory && !_slotDiffDone && core.currentCoreState == GameCore.GameCoreState.Playing)
                {
                    _slotDiffDone = true;
                    LogSlotDiff(flags, "saveslot4");
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"[Trace] failed: {e}");
            }
        }

        /// <summary>
        /// The scene's connection points with the data a scene change into them needs.
        /// </summary>
        private static void LogDoors(string scene)
        {
            foreach (var door in FindObjectsOfType<SceneConnectionPoint>(includeInactive: true)
                .Where(d => d.gameObject.scene.name == scene).OrderBy(d => d.name))
            {
                string target;
                try
                {
                    target = door.scene.SceneName;
                }
                catch (Exception)
                {
                    target = "?";
                }
                Plugin.Log.LogInfo($"[Doors] {scene} {door.name} id={door.connectionID} find={door.findMode} "
                    + $"mode={door.changeSceneMode} active={door.gameObject.activeInHierarchy} -> {target} at {door.transform.position}");
            }
        }

        private void Poll(Dictionary<string, GameFlagBase> flags, string scene)
        {
            bool baseline = _last.Count == 0;
            var lines = new List<string>();
            int changes = 0;
            foreach (var pair in flags)
            {
                var flag = pair.Value;
                // Map log (player position) and save time change every second: noise
                if (flag == null || flag is GameLevelMapLog || flag.name.Contains("最後存檔時間點"))
                {
                    continue;
                }
                foreach (var field in flag.fieldCaches)
                {
                    string key = pair.Key + "." + field.Key;
                    object value = SaveFileReader.ValueOf(field.Value);
                    if (_last.TryGetValue(key, out var old) && !SaveFileReader.SameValue(old, value))
                    {
                        changes++;
                        if (lines.Count < MaxLinesPerPoll)
                        {
                            lines.Add($"[Trace] {scene} {flag.GetType().Name} {flag.name}.{field.Key}: {old} -> {value}");
                        }
                    }
                    _last[key] = value;
                }
            }
            if (baseline)
            {
                Plugin.Log.LogInfo($"[Trace] baseline of {_last.Count} flag fields in {scene}");
                return;
            }
            if (changes == 0)
            {
                return;
            }
            Plugin.Log.LogInfo($"[Trace] t={Time.realtimeSinceStartup:F1} {scene}: {changes} changes");
            foreach (var line in lines)
            {
                Plugin.Log.LogInfo(line);
            }
            if (changes > lines.Count)
            {
                Plugin.Log.LogInfo($"[Trace] ... {changes - lines.Count} more not shown");
            }
        }

        private static void LogSlotDiff(Dictionary<string, GameFlagBase> flags, string folder)
        {
            var saved = SaveFileReader.ReadFlags(folder);
            if (saved == null)
            {
                return;
            }
            var byType = new Dictionary<string, int>();
            var lines = new List<string>();
            foreach (var pair in flags)
            {
                if (pair.Value == null || !saved.TryGetValue(pair.Key, out var fields))
                {
                    continue;
                }
                foreach (var field in pair.Value.fieldCaches)
                {
                    if (!fields.TryGetValue(field.Key, out var savedValue))
                    {
                        continue;
                    }
                    object current = SaveFileReader.ValueOf(field.Value);
                    if (SaveFileReader.SameValue(current, savedValue))
                    {
                        continue;
                    }
                    string type = pair.Value.GetType().Name;
                    byType[type] = byType.TryGetValue(type, out var n) ? n + 1 : 1;
                    lines.Add($"[SlotDiff] {type} {pair.Value.name}.{field.Key}: built-in={current} {folder}={savedValue} id={pair.Key}");
                }
            }
            Plugin.Log.LogInfo($"[SlotDiff] {folder} differs from the loaded data in {lines.Count} fields: "
                + string.Join(", ", byType.OrderByDescending(p => p.Value).Select(p => $"{p.Key}={p.Value}")));
            foreach (var line in lines.OrderBy(l => l))
            {
                Plugin.Log.LogInfo(line);
            }
            foreach (var flag in flags.Values.Where(f => f is PlayerAbilityData || f is PlayerWeaponDataCollection).OrderBy(f => f.name))
            {
                Plugin.Log.LogInfo($"[Abilities] {flag.GetType().Name} {flag.name}: "
                    + string.Join(" ", flag.fieldCaches.Select(p => $"{p.Key}={SaveFileReader.ValueOf(p.Value)}")));
            }
        }
    }
}
