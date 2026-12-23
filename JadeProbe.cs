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
            Visuals(player);
        }

        /// <summary>What the jade nodes and jade-only moves put on screen: objects, renderers, particles, clips.</summary>
        private static void Visuals(Player player)
        {
            var rig = player.animator.transform;
            foreach (var name in new[] { "背水效果", "Foo Endure Jade", "Lucky Jade AbilityChecker" })
            {
                var t = rig.Find(name);
                if (t != null)
                {
                    Tree(t, "rig/" + name);
                }
            }
            foreach (var c in Resources.FindObjectsOfTypeAll<AbilityActivateChecker>().Where(c => !c.gameObject.scene.IsValid()))
            {
                Tree(c.transform, "prefab/" + c.transform.root.name + "/" + c.name);
            }
            Plugin.Log.LogInfo($"[JadeVis] revive loot={(player.reviveLootSpawnerHealth != null ? Path(player.reviveLootSpawnerHealth.transform) : "-")} crit loot={(player.critHitHealthLoot != null ? Path(player.critHitHealthLoot.transform) : "-")}");
            var potion = player.potion;
            if (potion != null && potion.healBuffPlayer != null)
            {
                Tree(potion.healBuffPlayer.transform, "healBuff");
            }
            var ctrl = player.animator.runtimeAnimatorController;
            foreach (var clip in ctrl.animationClips.Where(c => c != null && new[] { "attack3", "airdown", "counter", "revive", "rage" }.Any(k => c.name.ToLower().Contains(k))).Distinct())
            {
                var evs = string.Join(", ", clip.events.Select(e => $"{e.time:F3}:{e.functionName}({e.intParameter},{e.stringParameter})"));
                Plugin.Log.LogInfo($"[JadeVis] clip {clip.name} len={clip.length:F3} events: {evs}");
            }
            foreach (var s in new[] { "Attack3", "Attack3Charged", "DashRollAirDown", "DashRoll", "ParryCounterDefense", "ParryCounterDeflectAttack" })
            {
                Plugin.Log.LogInfo($"[JadeVis] state {s} exists={player.animator.HasState(0, Animator.StringToHash(s))}");
            }
            foreach (var path in new[] { "HitBoxManager/ChargedAttackFront", "HitBoxManager/Third Attack", "HitBoxManager/Third Attack withFooCharge", "Effect_Attack/C 劍氣玉", "Effect_Attack/C charged", "Effect_Attack/ChargeAttack", "Effect_Attack/ChargePlayer" })
            {
                var t = rig.Find(path);
                if (t != null)
                {
                    Tree(t, "rig/" + path);
                }
            }
            foreach (var ed in rig.Find("HitBoxManager").GetComponentsInChildren<EffectDealer>(true))
            {
                var dd = ed.GetComponent<DamageDealer>();
                Plugin.Log.LogInfo($"[JadeVis] dealer {Path(ed.transform).Replace(Path(rig) + "/", "")} type={ed.type} final={Safe(() => ed.FinalValue.ToString("F1"))} dmg={(dd != null ? dd.DamageAmount.ToString("F1") : "-")}");
            }
            if (player.reviveLootSpawnerHealth != null)
            {
                Tree(player.reviveLootSpawnerHealth.transform, "revive");
                foreach (var f in typeof(LootSpawner).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                {
                    object v = f.GetValue(player.reviveLootSpawnerHealth);
                    string sv = v is Object o ? (o == null ? "null" : o.name) : v is IEnumerable e && !(v is string) ? "[" + string.Join(",", e.Cast<object>().Select(x => x is Object xo ? (xo == null ? "null" : xo.name) : x?.ToString())) + "]" : v?.ToString() ?? "null";
                    Plugin.Log.LogInfo($"[JadeVis] revive LootSpawner.{f.Name}={sv}");
                }
            }
            foreach (var go in Resources.FindObjectsOfTypeAll<GameObject>().Where(g => g.transform.parent == null && g.name.Contains("劍氣玉")))
            {
                Tree(go.transform, $"wave[{(go.scene.IsValid() ? go.scene.name : "prefab")}]");
            }
            HitFx(player);
            foreach (var go in Resources.FindObjectsOfTypeAll<GameObject>().Where(g => g.transform.parent == null && g.name.Contains("氣刃")))
            {
                string tag = $"blade[{(go.scene.IsValid() ? go.scene.name : "prefab")}]";
                Tree(go.transform, tag);
                foreach (var c in go.GetComponentsInChildren<Component>(true))
                {
                    string n = c == null ? "" : c.GetType().Name;
                    if (n.Contains("Dealer") || n.Contains("Projectile") || n.Contains("Shoot") || n.Contains("Bullet") || n.Contains("Hit") || n.Contains("Effect") || n.Contains("Collider") || n.Contains("Explo") || n.Contains("Pool"))
                    {
                        DumpFields(c, tag + " " + c.name);
                    }
                }
            }
            foreach (var path in new[] { "Effect_Attack", "HitBoxManager" })
            {
                var t = rig.Find(path);
                if (t != null)
                {
                    foreach (Transform ch in t)
                    {
                        Plugin.Log.LogInfo($"[JadeVis] {path}/{ch.name} active={ch.gameObject.activeSelf}");
                    }
                }
            }
        }

        private static void Tree(Transform root, string tag)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                var parts = new List<string>();
                foreach (var c in t.GetComponents<Component>())
                {
                    if (c == null || c is Transform)
                    {
                        continue;
                    }
                    string s = c.GetType().Name;
                    if (c is SpriteRenderer sr)
                    {
                        s += $"({(sr.sprite != null ? sr.sprite.name : "-")} {sr.color})";
                    }
                    else if (c is ParticleSystem ps)
                    {
                        s += $"({ps.main.startColor.color} {ps.main.maxParticles})";
                    }
                    else if (c is FxPlayer fx)
                    {
                        s += $"({(fx.EmitPoolObject != null ? fx.EmitPoolObject.name : "-")})";
                    }
                    else if (c is Animator an)
                    {
                        s += $"({(an.runtimeAnimatorController != null ? an.runtimeAnimatorController.name : "-")})";
                    }
                    parts.Add(s);
                }
                string rel = t == root ? "." : t.name;
                for (var p = t.parent; t != root && p != null && p != root; p = p.parent)
                {
                    rel = p.name + "/" + rel;
                }
                Plugin.Log.LogInfo($"[JadeVis] {tag} {rel} active={t.gameObject.activeSelf} [{string.Join(", ", parts)}]");
            }
        }

        /// <summary>
        /// Logs which hit effect each of the player's sword dealers (and the chi blade's) spawns on what it hits,
        /// and the receiver material tags of the player's own receivers.
        /// </summary>
        private static void HitFx(Player player)
        {
            var dealers = player.GetComponentsInChildren<EffectDealer>(true).Select(d => (d, Path(d.transform))).ToList();
            foreach (var go in Resources.FindObjectsOfTypeAll<GameObject>().Where(g => g.transform.parent == null && g.name.Contains("氣刃") && !g.scene.IsValid()))
            {
                dealers.AddRange(go.GetComponentsInChildren<EffectDealer>(true).Select(d => (d, "blade/" + d.name)));
            }
            var seen = new HashSet<FXDealerMaterialTag>();
            foreach (var (d, path) in dealers)
            {
                var tag = d.FxMaterialTag;
                Plugin.Log.LogInfo($"[JadeFx] dealer {path} type={d.type} fxTag={(tag != null ? tag.name : "-")}");
                if (tag != null && seen.Add(tag))
                {
                    string entries = tag.entries == null ? "" : string.Join(", ", tag.entries.Where(e => e != null).Select(e => $"{(e.tag != null ? e.tag.name : "-")}->{(e.resultObj != null ? e.resultObj.name : "-")}"));
                    string extra = tag.extraDefaultFx == null ? "" : string.Join("/", tag.extraDefaultFx.Where(x => x != null).Select(x => x.name));
                    Plugin.Log.LogInfo($"[JadeFx] tag {tag.name}: default={(tag.defaultFx != null ? tag.defaultFx.name : "-")} extra={extra} entries: {entries}");
                }
            }
            foreach (var r in player.GetComponentsInChildren<EffectReceiver>(true))
            {
                Plugin.Log.LogInfo($"[JadeFx] player receiver {Path(r.transform)} type={r.effectType} fxTag={(r.FxMaterialTag != null ? r.FxMaterialTag.name : "-")}");
            }
        }

        /// <summary>Logs the plain, enum, layer mask and object reference fields of one component.</summary>
        private static void DumpFields(Component c, string tag)
        {
            var parts = new List<string>();
            for (var t = c.GetType(); t != null && t != typeof(MonoBehaviour) && t != typeof(Component); t = t.BaseType)
            {
                foreach (var f in t.GetFields(Fields))
                {
                    var ft = f.FieldType;
                    string v = Safe(() =>
                    {
                        object o = f.GetValue(c);
                        if (o == null)
                        {
                            return null;
                        }
                        if (o is Object uo)
                        {
                            return uo != null ? uo.name : null;
                        }
                        if (ft.IsPrimitive || ft.IsEnum || o is string || o is LayerMask || o is Vector2 || o is Vector3)
                        {
                            return o is LayerMask lm ? "mask" + lm.value : o.ToString();
                        }
                        return null;
                    });
                    if (v != null)
                    {
                        parts.Add(f.Name + "=" + v);
                    }
                }
            }
            if (c is Collider2D col)
            {
                parts.Add($"layer={LayerMask.LayerToName(c.gameObject.layer)} trigger={col.isTrigger} enabled={col.enabled}");
            }
            Plugin.Log.LogInfo($"[JadeVis] {tag} {c.GetType().Name}: {string.Join(" ", parts)}");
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
