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
