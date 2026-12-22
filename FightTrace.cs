using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Debug only: during the auto test, stays in a boss fight for a while and logs the boss's state changes,
    /// every hit on the player and every parry, with the time since the boss entered its current state, so attack
    /// timing can be read without playing. The player is healed when low so the run is not cut short; with
    /// AutoParry the game's own developer auto parry flag parries every parriable hit.
    /// </summary>
    internal static class FightTrace
    {
        internal static bool Enabled;
        internal static float Seconds = 60f;
        internal static bool AutoParry;

        private static bool active;
        internal static bool Active => active;
        private static float startTime;
        private static MonsterBase boss;
        private static MonsterBase.States bossState;
        private static float bossStateTime;
        private static string bossStateName = "";

        private sealed class StateStats
        {
            internal int Entered;
            internal int Hits;
            internal int Parried;
            internal int Accurate;
            internal float Damage;
        }

        private static readonly Dictionary<string, StateStats> stats = new Dictionary<string, StateStats>();

        private static float T => Time.time - startTime;

        private static StateStats Stats(string state)
        {
            if (!stats.TryGetValue(state, out var s))
            {
                s = new StateStats();
                stats[state] = s;
            }
            return s;
        }

        /// <summary>
        /// Moves the player next to the boss and records the fight for <see cref="Seconds"/>.
        /// </summary>
        /// <param name="invincibleVoter">The auto tester, which keeps the player invincible; its vote is lifted
        /// during the fight so hits really land, and put back afterwards.</param>
        internal static IEnumerator Run(MonsterBase target, Object invincibleVoter)
        {
            var player = Player.i;
            if (target == null || player == null)
            {
                yield break;
            }
            boss = target;
            stats.Clear();
            var parryState = player.FindState(PlayerStateType.Parry) as PlayerParryState;
            bool oldAutoParry = parryState != null && parryState.AutoParry;
            if (parryState != null)
            {
                parryState.AutoParry = AutoParry;
            }
            player.transform.position = boss.transform.position + new Vector3(-150f, 0f, 0f);
            startTime = Time.time;
            bossState = MonsterBase.States.Undefined;
            bossStateName = "";
            bossStateTime = 0f;
            active = true;
            Plugin.Log.LogInfo($"[Fight] start {boss.name} autoParry={AutoParry} for {Seconds}s "
                + $"bossHP={boss.health.currentValue:F0}/{boss.health.maxHealth.Value:F0} playerHP={player.health.currentValue:F0}/{player.health.maxHealth.Value:F0}");
            player.health.RemoveInvincible(invincibleVoter);
            Plugin.Log.LogInfo($"[Fight] player invincible={player.health.IsInvincible} votes: {DescribeVote(player.health.isInvincibleVote)}");
            var playerState = player.CurrentStateType;
            float bossHp = boss.health.currentValue;
            float realEnd = Time.realtimeSinceStartup + Seconds;
            while (Time.realtimeSinceStartup < realEnd && boss != null && !boss.IsDead())
            {
                var s = boss.CurrentState;
                var ms = boss.currentMonsterState;
                string name = YiBoss.Boss == boss && YiBoss.CurrentMove.Length > 0 ? "Yi:" + YiBoss.CurrentMove : ms != null ? ms.name : s.ToString();
                if (s != bossState || name != bossStateName)
                {
                    Plugin.Log.LogInfo($"[Fight] {T:F2} boss {s} '{name}' anim={(ms != null ? ms.BindingAnimation : "-")} "
                        + $"(prev '{bossStateName}' {T - bossStateTime:F2}s) dx={boss.transform.position.x - player.transform.position.x:F0} "
                        + $"dy={boss.transform.position.y - player.transform.position.y:F0}");
                    bossState = s;
                    bossStateName = name;
                    bossStateTime = T;
                    Stats(name).Entered++;
                }
                if (player.CurrentStateType != playerState)
                {
                    Plugin.Log.LogInfo($"[Fight] {T:F2} player {playerState} -> {player.CurrentStateType}");
                    playerState = player.CurrentStateType;
                }
                if (Mathf.Abs(boss.health.currentValue - bossHp) >= 1f)
                {
                    Plugin.Log.LogInfo($"[Fight] {T:F2} bossHP {bossHp:F0} -> {boss.health.currentValue:F0}");
                    bossHp = boss.health.currentValue;
                }
                if (AutoParry && player.CurrentStateType == PlayerStateType.Normal)
                {
                    // A real player faces the boss; the parry check needs it
                    var want = boss.transform.position.x >= player.transform.position.x ? Facings.Right : Facings.Left;
                    if (player.Facing != want)
                    {
                        player.Facing = want;
                    }
                }
                if (player.health.currentValue < player.health.maxHealth.Value * 0.5f)
                {
                    player.health.GainFull();
                    Plugin.Log.LogInfo($"[Fight] {T:F2} healed player");
                }
                yield return null;
            }
            active = false;
            player.health.BecomeInvincible(invincibleVoter);
            if (parryState != null)
            {
                parryState.AutoParry = oldAutoParry;
            }
            Plugin.Log.LogInfo($"[Fight] end at {T:F1}s bossDead={(boss != null && boss.IsDead())}; per state (entered/hits/damage/parried/accurate):");
            foreach (var kv in stats.OrderBy(kv => kv.Key))
            {
                var v = kv.Value;
                Plugin.Log.LogInfo($"[Fight]   '{kv.Key}' {v.Entered}/{v.Hits}/{v.Damage:F0}/{v.Parried}/{v.Accurate}");
            }
            boss = null;
        }

        /// <summary>
        /// Lists the collections inside a vote object (who voted), by reflection as the vote type is not ours.
        /// </summary>
        private static string DescribeVote(object vote)
        {
            if (vote == null)
            {
                return "null";
            }
            var parts = new List<string>();
            foreach (var f in vote.GetType().GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic))
            {
                var v = f.GetValue(vote);
                if (v is IEnumerable e && !(v is string))
                {
                    var items = new List<string>();
                    foreach (var item in e)
                    {
                        items.Add(item is Object o && o != null ? $"{o.GetType().Name}:{o.name}" : item?.ToString() ?? "null");
                    }
                    parts.Add($"{f.Name}=[{string.Join(", ", items)}]");
                }
                else
                {
                    parts.Add($"{f.Name}={v}");
                }
            }
            return string.Join(" ", parts);
        }

        private static string Rel(Transform t)
        {
            if (t == null)
            {
                return "-";
            }
            var parts = new List<string>();
            for (var c = t; c != null; c = c.parent)
            {
                if (boss != null && c == boss.transform)
                {
                    break;
                }
                parts.Add(c.name);
            }
            parts.Reverse();
            return string.Join("/", parts);
        }

        [HarmonyPatch(typeof(PlayerHealth), nameof(PlayerHealth.ReceiveDamage))]
        private static class ReceiveDamagePatch
        {
            private static void Prefix(PlayerHealth __instance, DamageDealer damageDealer, out float __state)
            {
                __state = __instance.currentValue;
            }

            private static void Postfix(PlayerHealth __instance, DamageDealer damageDealer, bool __result, float __state)
            {
                if (!active || damageDealer == null)
                {
                    return;
                }
                float lost = __state - __instance.currentValue;
                Plugin.Log.LogInfo($"[Fight] {T:F2} HIT by {Rel(damageDealer.transform)} dmg={lost:F0} (dealer {damageDealer.DamageAmount:F0}) "
                    + $"parriable={damageDealer.parriable} taken={__result} in '{bossStateName}' +{T - bossStateTime:F2}s "
                    + $"dir={damageDealer.GlobalAttackDir} rule={damageDealer.facingDetectionRule} playerFacing={Player.i.Facing} attackerSide={Mathf.Sign(damageDealer.transform.position.x - Player.i.transform.position.x)} pstate={Player.i.CurrentStateType}");
                var st = Stats(bossStateName);
                st.Hits++;
                st.Damage += lost;
            }
        }

        [HarmonyPatch(typeof(ParriableAttackEffect), nameof(ParriableAttackEffect.ParryCheckForEvent))]
        private static class ParryCheckPatch
        {
            private static void Prefix(ParriableAttackEffect __instance, EffectHitData data)
            {
                if (!active || data == null || data.dealer == null)
                {
                    return;
                }
                var dd = data.dealer.GetComponent<DamageDealer>();
                float x = Mathf.Sign(data.dealer.transform.position.x - data.receiver.transform.position.x);
                Plugin.Log.LogInfo($"[Fight] {T:F2} parryCheck {__instance.name} dealer={data.dealer.name} parried={__instance.parried} bindDamage={(__instance.bindDamage != null ? __instance.bindDamage.name : "-")} "
                    + $"pstate={Player.i.CurrentStateType} playerFacing={Player.i.Facing} side={x} rule={(dd != null ? dd.facingDetectionRule.ToString() : "-")}");
            }
        }

        [HarmonyPatch(typeof(ParriableAttackEffect), nameof(ParriableAttackEffect.PlayerParriedCheck))]
        private static class ParriedCheckPatch
        {
            private static void Postfix(ParriableAttackEffect __instance, bool __result)
            {
                if (active)
                {
                    Plugin.Log.LogInfo($"[Fight] {T:F2} parriedCheck {__instance.name} -> {__result}");
                }
            }
        }

        [HarmonyPatch(typeof(ParriableAttackEffect), nameof(ParriableAttackEffect.EffectParried))]
        private static class EffectParriedPatch
        {
            private static void Postfix(ParryResultData data)
            {
                if (!active)
                {
                    return;
                }
                var dealer = data.hitData != null ? data.hitData.dealer : null;
                Plugin.Log.LogInfo($"[Fight] {T:F2} PARRY {(dealer != null ? Rel(dealer.transform) : "-")} accurate={data.isAccurate} "
                    + $"countered={data.isCountered} danger={data.isDangerAttack} in '{bossStateName}' +{T - bossStateTime:F2}s");
                var st = Stats(bossStateName);
                st.Parried++;
                if (data.isAccurate)
                {
                    st.Accurate++;
                }
            }
        }
    }
}
