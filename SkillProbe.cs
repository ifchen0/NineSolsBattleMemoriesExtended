using System.Linq;
using UnityEngine;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Debug only: logs what the boss needs to copy the player's talisman: the clips' animation events, the hit box,
    /// the talisman and explosion prefabs, the explosion damage and the chi limits.
    /// </summary>
    internal static class SkillProbe
    {
        internal static void Log()
        {
            var player = Player.i;
            if (player == null)
            {
                return;
            }
            var ctrl = player.animator.runtimeAnimatorController;
            foreach (var clip in ctrl.animationClips.Where(c => c != null && new[] { "foo", "kick", "counter", "heal", "shieldbreak", "downattack" }.Any(k => c.name.ToLower().Contains(k))).Distinct())
            {
                var evs = string.Join(", ", clip.events.Select(e => $"{e.time:F3}:{e.functionName}({e.intParameter},{e.stringParameter},{(e.objectReferenceParameter != null ? e.objectReferenceParameter.name : "")})"));
                Plugin.Log.LogInfo($"[Skill] clip {clip.name} len={clip.length:F3} loop={clip.isLooping} events: {evs}");
            }
            var foo = player.animator.transform.Find("HitBoxManager/Foo");
            if (foo != null)
            {
                var col = foo.GetComponent<Collider2D>();
                Plugin.Log.LogInfo($"[Skill] Foo hit box active={foo.gameObject.activeSelf} local={foo.localPosition} col={col?.GetType().Name} bounds={col?.bounds}");
            }
            var st = player.fooAttackState;
            Plugin.Log.LogInfo($"[Skill] fooAttackState AttackEffect={(st.AttackEffect != null ? st.AttackEffect.name : "-")} dashSpeed={st.DashSpeed.Value}");
            var ex = player.FindState(PlayerStateType.FooExplode) as PlayerFooExplodeState;
            if (ex != null)
            {
                Plugin.Log.LogInfo($"[Skill] explode balls: {string.Join(", ", ex.ExplosionBalls.Select(b => b.name + "@" + Rel(b.transform, player.transform)))} chargeSFX={(ex.fooChargeSFX != null ? ex.fooChargeSFX.SoundName : "-")}");
            }
            var fm = SingletonBehaviour<FooManager>.Instance;
            if (fm != null)
            {
                Plugin.Log.LogInfo($"[Skill] explode dmg all lv1={fm.fooExplodeDamage_AllVerLv1.ValueWithBaseRatio} lv2={fm.fooExplodeDamage_AllVerLv2.ValueWithBaseRatio} lv3={fm.fooExplodeDamage_AllVerLv3.ValueWithBaseRatio}");
            }
            var ab = player.mainAbilities;
            Plugin.Log.LogInfo($"[Skill] abilities DownAttack={ab.DownAttack.IsActivated} ParryCounter={ab.ParryCounterAbility.IsActivated} potions={player.potion.DrinkTimesLeft}/{player.potion.maxValue} heal={player.potion.healAmountData.Value} maxHp={player.health.maxHealth.Value}");
            foreach (var n in new[] { "ShieldBreakAttackStart", "ShieldBreakAttack_DropLoop", "JumpSpinKick", "JumpSpinKickNormalHitted", "ParryCounterPrepare", "ParryCounterDefense", "ParryCounterDeflectAttack", "Heal" })
            {
                Plugin.Log.LogInfo($"[Skill] state {n} exists={player.animator.HasState(0, Animator.StringToHash(n))}");
            }
            Plugin.Log.LogInfo($"[Skill] chi max={player.chiContainer.MaxValueInt} value={player.chiContainer.Value}");
            foreach (var d in Resources.FindObjectsOfTypeAll<FooDeposit>())
            {
                Plugin.Log.LogInfo($"[Skill] FooDeposit {d.name} scene={d.gameObject.scene.name} explodeFx={(d.explodeEffectPlayer != null && d.explodeEffectPlayer.EmitPoolObject != null ? d.explodeEffectPlayer.EmitPoolObject.name : "-")}");
            }
            foreach (var a in Resources.FindObjectsOfTypeAll<FooAttachable>().Take(5))
            {
                Plugin.Log.LogInfo($"[Skill] FooAttachable {a.name} scene={a.gameObject.scene.name} emit={(a.fooFXPlayer != null && a.fooFXPlayer.EmitPoolObject != null ? a.fooFXPlayer.EmitPoolObject.name : "-")}");
            }
        }

        /// <summary>
        /// The ability (jade) conditions on the player's sprite rig, who reads them, and what the boss's copy has
        /// in their place: the copy strips the conditions.
        /// </summary>
        internal static void Jades(Transform yiRig)
        {
            var player = Player.i;
            if (player == null)
            {
                return;
            }
            var rig = player.animator.transform;
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            var conds = rig.GetComponentsInChildren<AbstractConditionComp>(true);
            foreach (var c in conds)
            {
                string ab = c is AbilityActivatedCondition ac && ac.ability.AbilityData != null ? ac.ability.AbilityData.name : "-";
                Plugin.Log.LogInfo($"[Jade] condition {c.GetType().Name} at {Path(c.transform, rig)} ability={ab} result={c.FinalResult} inverted={c.FinalResultInverted}");
            }
            foreach (var mb in rig.GetComponentsInChildren<MonoBehaviour>(true))
            {
                for (var ty = mb.GetType(); ty != null && ty != typeof(MonoBehaviour); ty = ty.BaseType)
                {
                    foreach (var f in ty.GetFields(flags | System.Reflection.BindingFlags.DeclaredOnly))
                    {
                        object v = f.GetValue(mb);
                        var hits = new System.Collections.Generic.List<string>();
                        if (v is AbstractConditionComp one && conds.Contains(one))
                        {
                            hits.Add(Path(one.transform, rig));
                        }
                        else if (v is System.Collections.IEnumerable list && !(v is string) && !(v is Transform))
                        {
                            foreach (var item in list)
                            {
                                if (item is AbstractConditionComp ci && conds.Contains(ci))
                                {
                                    hits.Add(Path(ci.transform, rig));
                                }
                            }
                        }
                        if (hits.Count > 0)
                        {
                            string path = Path(mb.transform, rig);
                            var twin = yiRig != null ? yiRig.Find(path) : null;
                            string yi = twin == null ? "no twin" : $"yi active={twin.gameObject.activeSelf} has {mb.GetType().Name}={twin.GetComponent(mb.GetType()) != null}";
                            Plugin.Log.LogInfo($"[Jade] {mb.GetType().Name}.{f.Name} at {path} (active={mb.gameObject.activeSelf}) reads {string.Join(", ", hits)} | {yi}");
                        }
                    }
                }
            }
        }

        /// <summary>The charged attack's two jade branches, on the player and on the boss's copy.</summary>
        internal static void ChargeBranches(Transform yiRig)
        {
            var player = Player.i;
            if (player == null)
            {
                return;
            }
            var rig = player.animator.transform;
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            var front = rig.Find("HitBoxManager/ChargedAttackFront");
            if (front == null)
            {
                return;
            }
            foreach (var mb in front.GetComponentsInChildren<MonoBehaviour>(true).Where(m => m.GetType().Name.Contains("Condition") && !(m is AbstractConditionComp)))
            {
                var parts = new System.Collections.Generic.List<string>();
                for (var ty = mb.GetType(); ty != null && ty != typeof(MonoBehaviour); ty = ty.BaseType)
                {
                    foreach (var f in ty.GetFields(flags | System.Reflection.BindingFlags.DeclaredOnly))
                    {
                        object v = f.GetValue(mb);
                        string sv = v is Object o ? (o == null ? "null" : o.GetType().Name + ":" + o.name) : v is System.Collections.IEnumerable e && !(v is string) ? "[" + string.Join(",", e.Cast<object>().Select(x => x is Object xo ? (xo == null ? "null" : xo.GetType().Name + ":" + xo.name) : x?.ToString())) + "]" : v?.ToString() ?? "null";
                        parts.Add($"{f.Name}={sv}");
                    }
                }
                Plugin.Log.LogInfo($"[Jade] {mb.GetType().FullName} at {Path(mb.transform, rig)}: {string.Join(" ", parts)}");
            }
            foreach (var t in front.GetComponentsInChildren<Transform>(true))
            {
                string path = Path(t, rig);
                var twin = yiRig != null ? yiRig.Find(path) : null;
                Plugin.Log.LogInfo($"[Jade] tree {path} player active={t.gameObject.activeSelf} [{string.Join(",", t.GetComponents<Component>().Select(c => c == null ? "null" : c.GetType().Name))}] | yi {(twin == null ? "none" : $"active={twin.gameObject.activeSelf} [{string.Join(",", twin.GetComponents<Component>().Select(c => c == null ? "null" : c.GetType().Name))}]")}");
            }
        }

        /// <summary>Every object under a root: active, components, and the fields of condition-like scripts.</summary>
        internal static void DumpTree(Transform root, string tag)
        {
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly;
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                var comps = t.GetComponents<Component>();
                Plugin.Log.LogInfo($"[Jade] {tag} {Path(t, root)} active={t.gameObject.activeSelf}/{t.gameObject.activeInHierarchy} [{string.Join(",", comps.Select(c => c == null ? "null" : c.GetType().Name))}]");
                foreach (var mb in t.GetComponents<MonoBehaviour>().Where(m => m != null && (m.GetType().Name.Contains("Condition") || m.GetType().Name.Contains("Ability") || m.GetType().Name.Contains("Jade") || m.GetType().Name.Contains("Energy"))))
                {
                    var parts = new System.Collections.Generic.List<string>();
                    for (var ty = mb.GetType(); ty != null && ty != typeof(MonoBehaviour); ty = ty.BaseType)
                    {
                        foreach (var f in ty.GetFields(flags))
                        {
                            object v = f.GetValue(mb);
                            string sv = v is Object o ? (o == null ? "null" : o.name) : v is System.Collections.IEnumerable e && !(v is string) ? "[" + string.Join(",", e.Cast<object>().Select(x => x is Object xo ? (xo == null ? "null" : xo.name) : x?.ToString())) + "]" : v?.ToString() ?? "null";
                            parts.Add($"{f.Name}={sv}");
                        }
                    }
                    string extra = mb is AbilityActivatedCondition ac && ac.ability.AbilityData != null ? $" ability={ac.ability.AbilityData.name}" : "";
                    string res = mb is AbstractConditionComp cc ? $" result={cc.FinalResult}" : "";
                    Plugin.Log.LogInfo($"[Jade] {tag}   {mb.GetType().Name}{extra}{res}: {string.Join(" ", parts)}");
                }
            }
        }

        private static string Path(Transform t, Transform root)
        {
            var names = new System.Collections.Generic.List<string>();
            for (; t != null && t != root; t = t.parent)
            {
                names.Insert(0, t.name);
            }
            return string.Join("/", names);
        }

        /// <summary>What decides the hit sound of an enemy struck by the player's sword.</summary>
        internal static void HitSound()
        {
            var player = Player.i;
            foreach (var ed in player.animator.GetComponentsInChildren<EffectDealer>(true).Where(e => e.name.Contains("Attack")).Take(4))
            {
                Plugin.Log.LogInfo($"[Skill] sword dealer {ed.name} soundTag={(ed.SoundMaterialTag != null ? ed.SoundMaterialTag.name + "/" + ed.SoundMaterialTag.SoundTagName + "/" + ed.SoundMaterialTag.FallbackSoundName : "-")}");
            }
            foreach (var t in Resources.FindObjectsOfTypeAll<SoundReceiverMaterialTag>())
            {
                Plugin.Log.LogInfo($"[Skill] receiver tag {t.name} tag={t.SoundTagName} fallback={t.FallbackSoundName}");
            }
            foreach (var t in Resources.FindObjectsOfTypeAll<SoundTable>())
            {
                Plugin.Log.LogInfo($"[Skill] sound table {t.name} tag={t.SoundTagName} fallback={t.FallbackSoundName} extra=[{string.Join(",", t.addtionSound ?? new string[0])}] only={t.onlyAddtionSound}");
            }
        }

        private static string Rel(Transform t, Transform root)
        {
            string s = t.name;
            for (var p = t.parent; p != null && p != root; p = p.parent)
            {
                s = p.name + "/" + s;
            }
            return s;
        }
    }
}
