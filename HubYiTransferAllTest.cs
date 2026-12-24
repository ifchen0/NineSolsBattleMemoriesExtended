using System.Collections;
using System.Linq;
using UnityEngine;

namespace NineSolsMemoryPractice
{
    internal partial class HubYi
    {
        /// <summary>
        /// Auto test phase "transferall": the player's counter with 奉還玉 against each of Yi's parriable attacks.
        /// The player carries some internal injury and is put in the counter stance (ParryCounterDefense) as one
        /// of Yi's dealers comes live near him; the log tells, per attack, whether the counter laid internal
        /// injury on Yi and what 奉還玉 moved.
        /// </summary>
        private static IEnumerator TransferAllTest(HubYi boss, Player player, PlayerParryState parry)
        {
            Plugin.Log.LogInfo("[HubYi] ===== test phase transferall");
            var transfer = player.mainAbilities.CounterTransferInternalDamageJade.AbilityData;
            var saved = (transfer.acquired.CurrentValue, transfer.equipped.CurrentValue);
            bool oldAuto = parry != null && parry.AutoParry;
            standStill = true;
            try
            {
                transfer.acquired.CurrentValue = transfer.equipped.CurrentValue = true;
                if (parry != null)
                {
                    parry.AutoParry = false;
                }
                foreach (var (what, gap) in TransferAllMoves())
                {
                    if (Current != boss)
                    {
                        break;
                    }
                    boss.ToIdle(999f);
                    float w = Time.time;
                    while (player.CurrentStateType != PlayerStateType.Normal && Time.time - w < 3f)
                    {
                        yield return null;
                    }
                    yield return new WaitForSeconds(0.5f);
                    player.health.GainFull();
                    player.health.ReceiveRecoverableDamage(60f);
                    boss.hp = MaxHp;
                    boss.internalInjury = 0f;
                    boss.chi = what.StartsWith("Wave") || what == "BigSword" ? boss.ChiMax : 0;
                    forceJades = what.StartsWith("Wave") || what == "BigSword";
                    player.Facing = Facings.Right;
                    boss.transform.position = new Vector3(player.transform.position.x + gap, boss.groundY, boss.transform.position.z);
                    yield return null;
                    float internal0 = player.health.CurrentInternalInjuryValue;
                    Plugin.Log.LogInfo($"[HubYi] transferall {what} start: gap {gap:F0} transfer={player.mainAbilities.CounterTransferInternalDamageJade.IsActivated} player internal={internal0}");
                    boss.Demo(what == "Wave" || what == "WaveFar" ? "Third" : what == "BigSword" ? "Charge" : what);
                    boss.idleFor = 999f;
                    float t0 = Time.time;
                    bool stance = false;
                    string at = "-";
                    while (Current == boss && Time.time - t0 < 3.5f)
                    {
                        // The charged attacks start with a plain swing: only their own dealer counts
                        string only = what == "Charge" ? "Posture Decrease" : what == "BigSword" ? "符爆" : null;
                        if (!stance && TransferAllDealerNear(boss, player, only, out at))
                        {
                            stance = true;
                            player.ChangeState(PlayerStateType.ParryCounterDefense, true);
                            Plugin.Log.LogInfo($"[HubYi] transferall {what}: counter stance for {at} at {boss.ModeName} {boss.modeTime:F2}");
                        }
                        yield return null;
                    }
                    forceJades = false;
                    Plugin.Log.LogInfo($"[HubYi] transferall {what} end: stance={stance} ({at}) Yi internal={boss.internalInjury:F0} hp={boss.hp:F0}, player internal {internal0} -> {player.health.CurrentInternalInjuryValue}, hp={player.health.currentValue:F0}");
                }
            }
            finally
            {
                standStill = false;
                forceJades = false;
                transfer.acquired.CurrentValue = saved.Item1;
                transfer.equipped.CurrentValue = saved.Item2;
                if (parry != null)
                {
                    parry.AutoParry = oldAuto;
                }
            }
        }

        private static (string, float)[] TransferAllMoves()
        {
            var only = TestOnly.Split(',').Select(x => x.Trim()).FirstOrDefault(x => x.StartsWith("moves="));
            var all = new[] { ("Combo", 50f), ("Third", 50f), ("Wave", 50f), ("WaveFar", 160f), ("Charge", 120f), ("BigSword", 120f), ("Kick", 90f) };
            return only == null ? all : all.Where(m => only.Substring(6).Split('|').Contains(m.Item1)).ToArray();
        }

        /// <summary>A live dealer of Yi's (rig hit box or chi blade) within reach of the player's counter.</summary>
        private static bool TransferAllDealerNear(HubYi boss, Player player, string only, out string which)
        {
            foreach (var dd in Object.FindObjectsOfType<DamageDealer>().Where(YiDealer))
            {
                if (!dd.isActiveAndEnabled)
                {
                    continue;
                }
                var col = dd.GetComponent<Collider2D>();
                if (col == null || !col.enabled || (only != null && (dd.transform.parent == null || !dd.transform.parent.name.Contains(only))))
                {
                    continue;
                }
                float d = Mathf.Abs(col.bounds.center.x - player.transform.position.x) - col.bounds.extents.x;
                if (d < 40f)
                {
                    which = $"{dd.name} on {dd.transform.parent?.name}";
                    return true;
                }
            }
            which = "-";
            return false;
        }
    }
}
