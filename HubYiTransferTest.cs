using System.Collections;
using UnityEngine;

namespace NineSolsMemoryPractice
{
    internal partial class HubYi
    {
        /// <summary>
        /// Auto test phase "transfer": 奉還玉. Yi takes the counter stance 50 from the player, held 0.3 s into its
        /// prepare, and the player's swing is pressed so that it lands in the counter window. Once without
        /// internal injury, once with 300 of it: the COUNTER line shows what was moved over, and Yi's health and
        /// the player's are logged before and after.
        /// </summary>
        private static IEnumerator TransferTest(HubYi boss, Player player, PlayerParryState parry)
        {
            Plugin.Log.LogInfo("[HubYi] ===== test phase transfer");
            bool oldAuto = parry != null && parry.AutoParry;
            FakePlayer.Attach();
            try
            {
                foreach (var what in new[] { "NoInjury", "Injured" })
                {
                    if (Current != boss)
                    {
                        yield break;
                    }
                    standStill = true;
                    boss.ToIdle(999f);
                    float w = Time.time;
                    while ((boss.mode != Mode.Idle || player.CurrentStateType != PlayerStateType.Normal) && Time.time - w < 4f)
                    {
                        yield return null;
                    }
                    yield return new WaitForSeconds(0.4f);
                    if (parry != null)
                    {
                        parry.AutoParry = false;
                    }
                    player.health.GainFull();
                    boss.hp = MaxHp * 0.6f;
                    boss.internalInjury = 0f;
                    if (what == "Injured")
                    {
                        boss.TakeInternal(300f);
                    }
                    player.Facing = Facings.Right;
                    boss.transform.position = new Vector3(player.transform.position.x + 50f, boss.groundY, boss.transform.position.z);
                    boss.Face(-1f);
                    float yiHp = boss.hp, yiInternal = boss.internalInjury, playerHp = player.health.CurrentHealthValue;
                    Plugin.Log.LogInfo($"[HubYi] transfer case {what} start: yi hp={yiHp:F0} internal={yiInternal:F0} moves={boss.TransferNow:F0} high={boss.InternalHigh} player hp={playerHp:F0}");
                    // Let go into the counter, not left by an attack or a roll
                    testPick = "bluff";
                    boss.StartCounter();
                    boss.counterHoldFor = 0.3f;
                    float t0 = Time.time;
                    while (Current == boss && Time.time - t0 < 0.6f)
                    {
                        yield return null;
                    }
                    FakePlayer.Set(FakePlayer.Button.Attack, true);
                    yield return null;
                    yield return null;
                    FakePlayer.Set(FakePlayer.Button.Attack, false);
                    while (Current == boss && Time.time - t0 < 2.5f)
                    {
                        yield return null;
                    }
                    Plugin.Log.LogInfo($"[HubYi] transfer case {what} end: yi hp {yiHp:F0} -> {boss.hp:F0}, internal {yiInternal:F0} -> {boss.internalInjury:F0}; player hp {playerHp:F0} -> {player.health.CurrentHealthValue:F0} (internal {player.health.CurrentInternalInjuryValue:F0})");
                }
            }
            finally
            {
                FakePlayer.Set(FakePlayer.Button.Attack, false);
                FakePlayer.Detach();
                testPick = null;
                standStill = false;
                if (parry != null)
                {
                    parry.AutoParry = oldAuto;
                }
            }
        }
    }
}
