using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Debug only: lists every jade, what it changes (stat modifiers, OnActivate listeners) and every loaded
    /// object or asset that reads it, to judge which jade effects could be given to the Yi boss.
    /// </summary>
    internal static class JadeProbe
    {
        internal static bool Enabled;

        private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        internal static void Run()
        {
            var player = Player.i;
            if (player == null)
            {
                return;
            }
            var ab = player.mainAbilities;
            var jades = new List<PlayerAbilityData>();
            foreach (var col in new[] { ab.jadeDataColleciton, ab.jadeDataColleciton_Achievement })
            {
                if (col != null)
                {
                    jades.AddRange(col.gameFlagDataList.Where(j => j != null));
                }
            }
            jades = jades.Distinct().ToList();
            var set = new HashSet<PlayerAbilityData>(jades);

            // Named fields of the main ability collection, so code references (grep on the field name) can be matched
            var named = new Dictionary<PlayerAbilityData, List<string>>();
            foreach (var f in typeof(PlayerMainAbilityCollection).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                foreach (var a in Abilities(f.GetValue(ab)))
                {
                    if (!named.TryGetValue(a, out var l))
                    {
                        named[a] = l = new List<string>();
                    }
                    l.Add(f.Name);
                }
            }

            foreach (var j in jades)
            {
                var jd = j as JadeData;
                string fieldNames = named.TryGetValue(j, out var n) ? string.Join("/", n) : "-";
                Plugin.Log.LogInfo($"[JadeCat] {j.name} title={Safe(() => j.Title)} cost={(jd != null ? jd.Cost : 0)} acquired={j.IsAcquired} equipped={j.IsEquipped} activated={j.IsActivated} field={fieldNames} canUseNeeded={j.IsCanUseNeeded}");
                Plugin.Log.LogInfo($"[JadeCat]   summary={Clean(Safe(() => j.Summary))}");
                Plugin.Log.LogInfo($"[JadeCat]   desc={Clean(Safe(() => j.Description))}");
                foreach (var m in j.effectModifiers ?? new List<StatModifierEntry>())
                {
                    string src = m.ValueSource != null ? $" source={m.ValueSource.name}({m.ValueSource.Value})" : "";
                    string stat = m.statData != null ? $"{m.statData.name} now={m.statData.Value}" : "null";
                    Plugin.Log.LogInfo($"[JadeCat]   mod {m.modType} {m.value}{src} -> {stat} dur={m.DurationType} note={Clean(m.note)}");
                }
                foreach (var c in j.conditions ?? new List<ConditionData>())
                {
                    Plugin.Log.LogInfo($"[JadeCat]   condition {(c != null ? c.GetType().Name + ":" + c.name : "null")}");
                }
                var ev = j.OnActivate;
                for (int i = 0; ev != null && i < ev.GetPersistentEventCount(); i++)
                {
                    var t = ev.GetPersistentTarget(i);
                    Plugin.Log.LogInfo($"[JadeCat]   OnActivate -> {(t != null ? t.GetType().Name + ":" + t.name : "null")}.{ev.GetPersistentMethodName(i)}");
                }
            }

            // Who reads a jade: components (scene objects and prefabs) and assets
            var typeFields = new Dictionary<System.Type, List<FieldInfo>>();
            var seen = new HashSet<string>();
            int count = 0;
            foreach (var o in Resources.FindObjectsOfTypeAll<MonoBehaviour>().Cast<Object>().Concat(Resources.FindObjectsOfTypeAll<ScriptableObject>()))
            {
                if (o == null || o is PlayerAbilityData || o is JadeDataCollection || o is PlayerMainAbilityCollection)
                {
                    continue;
                }
                foreach (var f in FieldsOf(o.GetType(), typeFields))
                {
                    object v;
                    try
                    {
                        v = f.GetValue(o);
                    }
                    catch
                    {
                        continue;
                    }
                    foreach (var a in Abilities(v).Where(set.Contains))
                    {
                        string where = o is Component c ? $"{(c.gameObject.scene.IsValid() ? c.gameObject.scene.name : "prefab")}:{Path(c.transform)}" : "asset:" + o.name;
                        string key = $"{a.name}|{o.GetType().Name}.{f.Name}|{where}";
                        if (seen.Add(key))
                        {
                            count++;
                            Plugin.Log.LogInfo($"[JadeRef] {a.name} <- {o.GetType().Name}.{f.Name} at {where}");
                        }
                    }
                }
            }
            Plugin.Log.LogInfo($"[JadeCat] {jades.Count} jades, {count} references");
        }

        private static List<FieldInfo> FieldsOf(System.Type type, Dictionary<System.Type, List<FieldInfo>> cache)
        {
            if (cache.TryGetValue(type, out var list))
            {
                return list;
            }
            list = new List<FieldInfo>();
            for (var t = type; t != null && t != typeof(MonoBehaviour) && t != typeof(ScriptableObject); t = t.BaseType)
            {
                foreach (var f in t.GetFields(Fields))
                {
                    var ft = f.FieldType;
                    if (Holds(ft) || (ft.IsArray && Holds(ft.GetElementType())) || (ft.IsGenericType && ft.GetGenericArguments().Any(Holds)))
                    {
                        list.Add(f);
                    }
                }
            }
            cache[type] = list;
            return list;
        }

        private static bool Holds(System.Type t)
        {
            return typeof(PlayerAbilityData).IsAssignableFrom(t) || t == typeof(AbilityWrapper);
        }

        private static IEnumerable<PlayerAbilityData> Abilities(object v)
        {
            if (v is PlayerAbilityData a)
            {
                if (a != null)
                {
                    yield return a;
                }
            }
            else if (v is AbilityWrapper w)
            {
                if (w.AbilityData != null)
                {
                    yield return w.AbilityData;
                }
            }
            else if (v is IEnumerable e && !(v is string))
            {
                foreach (var x in e)
                {
                    foreach (var y in Abilities(x))
                    {
                        yield return y;
                    }
                }
            }
        }

        private static string Safe(System.Func<string> f)
        {
            try
            {
                return f();
            }
            catch (System.Exception e)
            {
                return "<" + e.GetType().Name + ">";
            }
        }

        private static string Clean(string s)
        {
            if (string.IsNullOrEmpty(s))
            {
                return "";
            }
            s = System.Text.RegularExpressions.Regex.Replace(s, "<[^>]*>", "");
            return s.Replace("\r", " ").Replace("\n", " ").Trim();
        }

        private static string Path(Transform t)
        {
            var names = new List<string>();
            for (; t != null; t = t.parent)
            {
                names.Insert(0, t.name);
            }
            return string.Join("/", names);
        }
    }
}
