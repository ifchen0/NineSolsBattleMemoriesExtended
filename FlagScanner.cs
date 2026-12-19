using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Diagnostics: after each scene finishes loading, logs every game flag that objects in that scene
    /// refer to, with its current value and the objects that use it. Used to find which flags decide
    /// a scene's story state. Works in memory mode and in regular saves, so the two can be compared.
    /// </summary>
    internal sealed class FlagScanner : MonoBehaviour
    {
        private const float SettleSeconds = 1.5f;
        private const int MaxPathsPerFlag = 3;

        private string _scannedScene;
        private string _pendingScene;
        private float _pendingSince;

        private static bool _allDumped;

        private static readonly Dictionary<Type, FieldInfo[]> FlagFieldsByType = new Dictionary<Type, FieldInfo[]>();

        private void Update()
        {
            if (!SingletonBehaviour<GameCore>.IsAvailable())
            {
                return;
            }
            var core = SingletonBehaviour<GameCore>.Instance;
            if (core.currentCoreState != GameCore.GameCoreState.Playing || core.gameLevel == null)
            {
                _pendingScene = null;
                return;
            }
            string scene = core.gameLevel.gameObject.scene.name;
            if (scene == _scannedScene)
            {
                return;
            }
            if (scene != _pendingScene)
            {
                _pendingScene = scene;
                _pendingSince = Time.realtimeSinceStartup;
                return;
            }
            if (Time.realtimeSinceStartup - _pendingSince < SettleSeconds)
            {
                return;
            }
            _scannedScene = scene;
            try
            {
                if (!_allDumped)
                {
                    _allDumped = true;
                    DumpAll();
                }
                Scan(scene);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"[Flags] Scan of {scene} failed: {e}");
            }
        }

        /// <summary>
        /// Collects flags from RCG variables (their final data) and from any component field
        /// that holds a flag asset or a list of them, then logs one line per flag.
        /// </summary>
        internal static void Scan(string scene)
        {
            var refs = new Dictionary<GameFlagBase, List<string>>();
            void Add(GameFlagBase flag, Component owner, string via)
            {
                if (flag == null)
                {
                    return;
                }
                if (!refs.TryGetValue(flag, out var list))
                {
                    list = new List<string>();
                    refs[flag] = list;
                }
                list.Add($"{Path(owner.transform)} [{owner.GetType().Name}.{via}]");
            }

            foreach (var mb in Resources.FindObjectsOfTypeAll<MonoBehaviour>())
            {
                if (mb == null || mb.gameObject.scene.name != scene)
                {
                    continue;
                }
                if (mb is AbstractVariable variable)
                {
                    GameFlagBase data = null;
                    try
                    {
                        data = variable.FinalData;
                    }
                    catch
                    {
                        // Unbound variables throw; they hold no flag
                    }
                    Add(data, mb, "FinalData");
                }
                foreach (var f in FlagFields(mb.GetType()))
                {
                    object value = f.GetValue(mb);
                    if (value is GameFlagBase single)
                    {
                        Add(single, mb, f.Name);
                    }
                    else if (value is System.Collections.IEnumerable items)
                    {
                        foreach (var item in items)
                        {
                            Add(item as GameFlagBase, mb, f.Name);
                        }
                    }
                }
            }

            string mode = TeleportTabUnlock.InMemoryMode ? "mem" : "normal";
            Plugin.Log.LogInfo($"[Flags] ===== {scene} mode={mode} flags={refs.Count} =====");
            foreach (var pair in refs.OrderBy(p => p.Key.GetType().Name).ThenBy(p => p.Key.name))
            {
                var flag = pair.Key;
                var paths = pair.Value.Distinct().ToList();
                string sample = string.Join(" | ", paths.Take(MaxPathsPerFlag));
                Plugin.Log.LogInfo($"[Flags] {scene} {flag.GetType().Name} {flag.name} = {ValueOf(flag)} "
                    + $"id={flag.FinalSaveID} refs={paths.Count} note=\"{NoteOf(flag)}\" :: {sample}");
            }
            Plugin.Log.LogInfo($"[Flags] ===== end {scene} =====");
        }

        /// <summary>
        /// Every bool and int flag asset loaded (the flag manager keeps them all), once per session:
        /// flag names start with the scene that owns them, so this finds scenes by story keyword.
        /// </summary>
        private static void DumpAll()
        {
            int count = 0;
            foreach (var flag in Resources.FindObjectsOfTypeAll<GameFlagBase>()
                .Where(f => f is ScriptableDataBool || f is GameFlagInt).OrderBy(f => f.name))
            {
                Plugin.Log.LogInfo($"[AllFlags] {flag.GetType().Name} {flag.name} = {ValueOf(flag)} id={flag.FinalSaveID}");
                count++;
            }
            Plugin.Log.LogInfo($"[AllFlags] {count} flags");
        }

        /// <summary>
        /// Instance fields of a component type that can hold a flag asset or a collection of them.
        /// </summary>
        private static FieldInfo[] FlagFields(Type type)
        {
            if (FlagFieldsByType.TryGetValue(type, out var fields))
            {
                return fields;
            }
            var found = new List<FieldInfo>();
            for (var t = type; t != null && t != typeof(MonoBehaviour); t = t.BaseType)
            {
                foreach (var f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    var ft = f.FieldType;
                    bool isFlag = typeof(GameFlagBase).IsAssignableFrom(ft);
                    bool isList = ft.IsArray ? typeof(GameFlagBase).IsAssignableFrom(ft.GetElementType())
                        : ft.IsGenericType && ft.GetGenericArguments().Length == 1
                          && typeof(GameFlagBase).IsAssignableFrom(ft.GetGenericArguments()[0])
                          && typeof(System.Collections.IEnumerable).IsAssignableFrom(ft);
                    if (isFlag || isList)
                    {
                        found.Add(f);
                    }
                }
            }
            fields = found.ToArray();
            FlagFieldsByType[type] = fields;
            return fields;
        }

        private static string ValueOf(GameFlagBase flag)
        {
            try
            {
                switch (flag)
                {
                    case ScriptableDataBool b:
                        return b.CurrentValue.ToString();
                    case GameFlagInt i:
                        return i.CurrentValue.ToString();
                }
                var prop = flag.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public)
                    .FirstOrDefault(p => p.Name == "CurrentValue" && p.GetIndexParameters().Length == 0);
                return prop != null ? Convert.ToString(prop.GetValue(flag)) : "?";
            }
            catch (Exception e)
            {
                return "err:" + e.GetType().Name;
            }
        }

        private static string NoteOf(GameFlagBase flag)
        {
            var f = flag.GetType().GetField("Note", BindingFlags.Instance | BindingFlags.Public);
            string note = f?.GetValue(flag) as string ?? "";
            return note.Replace('\n', ' ').Replace('\r', ' ');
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
}
