using System.Collections;
using HarmonyLib;
using UnityEngine;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// What the player's accurate parry does to the attacker, done for Yi. PlayerParryState.AccurateParry hands
    /// it to the parried dealer's ParriableOwner.BindMonster, which Yi has not (he is no MonsterBase):
    /// a counter from the counter stance (isCountered) lays chargeParryDealer's value as internal injury, x 0.75
    /// for an attack that could be parried, plus what CounterTransferInternalDamageJade moves over from the
    /// player's own internal injury; any other accurate parry with ReflectJade lays parryReflectDealer's value.
    /// A monster takes it on its posture; Yi takes it as internal injury. The game leaves out attacks marked
    /// Ranged; Yi's chi blade is not: the counter answers every direct attack of his, near or far, as his own
    /// counter answers the player's (only the talisman and blasts go past it, being unblockable).
    /// </summary>
    internal partial class HubYi
    {
        /// <summary>
        /// Auto test phase "parries": Yi swings at a player who parries it (auto parry) with and without
        /// ReflectJade, then at one in the counter stance, without and with CounterTransferInternalDamageJade
        /// (the player carrying some internal injury). The log tells what each laid on Yi.
        /// </summary>
        private static IEnumerator ParryTest(HubYi boss, Player player, PlayerParryState parry)
        {
            Plugin.Log.LogInfo("[HubYi] ===== test phase parries");
            var reflect = player.mainAbilities.ReflectJade;
            var transfer = player.mainAbilities.CounterTransferInternalDamageJade.AbilityData;
            var saved = new[] { (reflect.acquired.CurrentValue, reflect.equipped.CurrentValue), (transfer.acquired.CurrentValue, transfer.equipped.CurrentValue) };
            bool oldAuto = parry != null && parry.AutoParry;
            standStill = true;
            try
            {
                foreach (var what in new[] { "Reflect", "ParryPlain", "Counter", "CounterTransfer" })
                {
                    if (Current != boss)
                    {
                        break;
                    }
                    bool counter = what.StartsWith("Counter");
                    reflect.acquired.CurrentValue = reflect.equipped.CurrentValue = what == "Reflect";
                    transfer.acquired.CurrentValue = transfer.equipped.CurrentValue = what == "CounterTransfer";
                    if (parry != null)
                    {
                        parry.AutoParry = !counter;
                    }
                    boss.ToIdle(999f);
                    float w = Time.time;
                    while (player.CurrentStateType != PlayerStateType.Normal && Time.time - w < 3f)
                    {
                        yield return null;
                    }
                    yield return new WaitForSeconds(0.3f);
                    player.health.GainFull();
                    if (what == "CounterTransfer")
                    {
                        player.health.ReceiveRecoverableDamage(60f);
                    }
                    boss.hp = MaxHp;
                    boss.internalInjury = 0f;
                    player.Facing = Facings.Right;
                    boss.transform.position = new Vector3(player.transform.position.x + 50f, boss.groundY, boss.transform.position.z);
                    yield return null;
                    Plugin.Log.LogInfo($"[HubYi] parry test {what} start: reflect={reflect.IsActivated} transfer={player.mainAbilities.CounterTransferInternalDamageJade.IsActivated} player internal={player.health.CurrentInternalInjuryValue}");
                    boss.Demo("Combo");
                    boss.idleFor = 999f;
                    float t0 = Time.time;
                    bool stance = false;
                    while (Current == boss && Time.time - t0 < 2f)
                    {
                        if (counter && !stance && boss.mode == Mode.Attack)
                        {
                            stance = true;
                            player.ChangeState(PlayerStateType.ParryCounterDefense, true);
                            Plugin.Log.LogInfo($"[HubYi] parry test: player in the counter stance at {boss.ModeName} {boss.modeTime:F2}");
                        }
                        yield return null;
                    }
                    Plugin.Log.LogInfo($"[HubYi] parry test {what} end: Yi hp={boss.hp:F0} internal={boss.internalInjury:F0}, player hp={player.health.currentValue:F0} internal={player.health.CurrentInternalInjuryValue}");
                }
            }
            finally
            {
                standStill = false;
                reflect.acquired.CurrentValue = saved[0].Item1;
                reflect.equipped.CurrentValue = saved[0].Item2;
                transfer.acquired.CurrentValue = saved[1].Item1;
                transfer.equipped.CurrentValue = saved[1].Item2;
                if (parry != null)
                {
                    parry.AutoParry = oldAuto;
                }
                boss.hp = MaxHp;
                boss.internalInjury = 0f;
                player.health.GainFull();
            }
        }

        [HarmonyPatch(typeof(PlayerParryState), nameof(PlayerParryState.AccurateParry))]
        private static class AccurateParryPatch
        {
            private static void Postfix(PlayerParryState __instance, ParryResultData parryResultData, DamageDealer bindDamage)
            {
                var yi = Current;
                var player = Player.i;
                if (yi == null || player == null || yi.mode == Mode.Dead || bindDamage == null || !YiDealer(bindDamage))
                {
                    return;
                }
                if (parryResultData.isCountered)
                {
                    var dealer = player.chargeParryDealer;
                    if (dealer == null)
                    {
                        return;
                    }
                    float moved = 0f;
                    if (player.mainAbilities.CounterTransferInternalDamageJade.IsActivated)
                    {
                        float cap = player.statData.JadeTransferChipDamage.Value;
                        moved = player.health.CurrentInternalInjuryValue < cap ? player.health.CurrentInternalInjuryValue : cap;
                    }
                    float scale = parryResultData.isDangerAttack ? 1f : 0.75f;
                    int value = (int)(dealer.FinalValue * scale + moved);
                    // The counter's strike is one of the game's shield breakers (CounterAttack/ShieldBreak Dealer)
                    yi.CounterBreaksShield();
                    yi.TakeInternal(value);
                    player.health.RecoverInternalInjury(moved);
                    Plugin.Log.LogInfo($"[HubYi] {Time.time:F2} COUNTERED by the player: internal {value} (x{scale:F2}, moved {moved:F0}) hp={yi.hp:F0} internal={yi.internalInjury:F0}");
                }
                else if (player.mainAbilities.ReflectJade.IsActivated && player.parryReflectDealer != null && !yi.shieldUp)
                {
                    int value = (int)player.parryReflectDealer.FinalValue;
                    yi.TakeInternal(value);
                    Plugin.Log.LogInfo($"[HubYi] {Time.time:F2} REFLECTED by the player's parry: internal {value} hp={yi.hp:F0} internal={yi.internalInjury:F0}");
                }
            }
        }
    }
}
