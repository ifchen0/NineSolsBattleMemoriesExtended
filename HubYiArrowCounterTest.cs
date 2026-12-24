using System.Collections;
using System.Linq;
using UnityEngine;

namespace NineSolsMemoryPractice
{
    internal partial class HubYi
    {
        /// <summary>
        /// Auto test phase "arrowcounter": Yi in the counter stance, the player shooting each arrow at him from
        /// 150, 300 and 450. 穿雲箭 should be countered (with no injury for the shooter); 追蹤箭 shows its flight time;
        /// the exploding arrow should be rolled from. Yi senses the player during the shot, so the stance is let go as in play.
        /// </summary>
        private static IEnumerator ArrowCounterTest(HubYi boss, Player player)
        {
            Plugin.Log.LogInfo("[HubYi] ===== test phase arrowcounter");
            var weapons = player.weaponDataCollection;
            var saved = weapons.current;
            var list = weapons.currentAcquiredList.Where(w => w != null).ToList();
            try
            {
                foreach (var weapon in list)
                {
                    string tag = new string(weapon.name.Where(c => char.IsLetterOrDigit(c) && c < 128).ToArray());
                    // 3000 and 4000 mark the early and the late case: from 300, the shot 0.1 s into the stance (before the
                    // window can open) or 1.6 s in (the stance can no longer be let go); both rolled from
                    bool piercing = weapon.name.Contains("穿雲");
                    foreach (float gap in piercing ? new[] { 150f, 300f, 450f, 3000f, 4000f } : new[] { 150f, 300f, 450f })
                    {
                        bool early = gap == 3000f, late = gap == 4000f;
                        float g = early || late ? 300f : gap;
                        if (Current != boss)
                        {
                            yield break;
                        }
                        weapons.SetCurrent(weapon);
                        standStill = true;
                        boss.ToIdle(999f);
                        float w = Time.time;
                        while ((boss.mode != Mode.Idle || player.CurrentStateType != PlayerStateType.Normal) && Time.time - w < 4f)
                        {
                            yield return null;
                        }
                        yield return new WaitForSeconds(0.3f);
                        boss.hp = MaxHp;
                        boss.internalInjury = 0f;
                        player.health.GainFull();
                        player.Facing = Facings.Right;
                        boss.transform.position = new Vector3(player.transform.position.x + g, boss.groundY, boss.transform.position.z);
                        boss.Face(-1f);
                        for (int i = 0; i < 20 && player.ammo.Value < player.ammo.MaxValue; i++)
                        {
                            player.ammo.Gain();
                        }
                        yield return null;
                        Plugin.Log.LogInfo($"[HubYi] arrowcounter {tag}@{g:F0}{(early ? " early" : late ? " late" : "")} start: piercing={PiercingInHand} player hp={player.health.CurrentHealthValue:F0}");
                        boss.StartCounter();
                        boss.counterHoldFor = 99f;
                        yield return new WaitForSeconds(early ? 0.1f : late ? 1.6f : 0.6f);
                        float hp0 = boss.hp;
                        standStill = false;
                        Plugin.Log.LogInfo($"[HubYi] {Time.time:F2} arrowcounter shot");
                        player.ChangeState(PlayerStateType.ShootArrow, true);
                        yield return new WaitForSeconds(0.9f);
                        standStill = true;
                        yield return new WaitForSeconds(1.2f);
                        Plugin.Log.LogInfo($"[HubYi] arrowcounter {tag}@{g:F0}{(early ? " early" : late ? " late" : "")} end: Yi hp {hp0:F0} -> {boss.hp:F0}, player hp={player.health.CurrentHealthValue:F0} internal={player.health.CurrentInternalInjuryValue:F0}");
                    }
                }
            }
            finally
            {
                standStill = false;
                if (saved != null)
                {
                    weapons.SetCurrent(saved);
                }
                boss.hp = MaxHp;
            }
        }
    }
}
