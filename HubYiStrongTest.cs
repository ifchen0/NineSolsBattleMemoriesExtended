using System.Collections;
using UnityEngine;

namespace NineSolsMemoryPractice
{
    internal partial class HubYi
    {
        /// <summary>
        /// Auto test phase "strong": the big sword as a strong attack. Each case lets Yi's charged attack reach a
        /// player standing 120 away and logs what the player went through: the big sword not parried (knocked
        /// away and down), parried (as before), the plain charged attack not parried (no knock down), the air big
        /// sword not parried. After a knock down Yi is let free for 3 s: any hit on the player while it is down
        /// is logged as a failure. Then the player's own charged attack on Yi held still: the big sword knocks him
        /// down, the plain one is a normal hit.
        /// </summary>
        private static IEnumerator StrongHitTest(HubYi boss, Player player, PlayerParryState parry)
        {
            Plugin.Log.LogInfo("[HubYi] ===== test phase strong");
            bool oldAuto = parry != null && parry.AutoParry;
            forceJades = true;
            try
            {
                foreach (var what in new[] { "BigNoParry", "BigParry", "PlainNoParry", "AirBigNoParry" })
                {
                    if (Current != boss)
                    {
                        yield break;
                    }
                    standStill = true;
                    boss.ToIdle(999f);
                    float w = Time.time;
                    while (player.CurrentStateType != PlayerStateType.Normal && Time.time - w < 4f)
                    {
                        yield return null;
                    }
                    yield return new WaitForSeconds(0.4f);
                    player.health.GainFull();
                    boss.hp = MaxHp * 0.4f;
                    boss.chi = what.StartsWith("Plain") ? 0 : boss.ChiMax;
                    if (parry != null)
                    {
                        parry.AutoParry = what == "BigParry";
                    }
                    player.Facing = Facings.Right;
                    // The air charged attack comes down from its jump: close by
                    float gap = what.StartsWith("Air") ? 50f : 120f;
                    boss.transform.position = new Vector3(player.transform.position.x + gap, boss.groundY, boss.transform.position.z);
                    yield return null;
                    float x0 = player.transform.position.x;
                    Plugin.Log.LogInfo($"[HubYi] strong case {what} start chi={boss.chi}");
                    boss.Demo(what.StartsWith("Air") ? "AirCharge" : "Charge");
                    float t0 = Time.time;
                    var states = new System.Collections.Generic.List<string>();
                    string last = "";
                    bool down = false, freed = false;
                    float downAt = -1f, maxPush = 0f;
                    int hitsWhileDown = 0;
                    float hp0 = player.health.currentValue;
                    while (Current == boss && Time.time - t0 < 7f)
                    {
                        yield return null;
                        string s = player.CurrentStateType + (player.IsHurtLieDown ? "(lie)" : "");
                        if (s != last)
                        {
                            last = s;
                            states.Add($"{Time.time - t0:F2}:{s}");
                        }
                        maxPush = Mathf.Max(maxPush, Mathf.Abs(player.transform.position.x - x0));
                        if (!down && PlayerDown(player))
                        {
                            down = true;
                            downAt = Time.time;
                        }
                        // Once the swing is over, Yi decides freely: he must not hit the player on the ground
                        if (!freed && boss.mode != Mode.ChargeUp && boss.mode != Mode.Attack && boss.mode != Mode.Air && Time.time - t0 > 0.5f)
                        {
                            freed = true;
                            standStill = false;
                            boss.idleFor = 0f;
                            if (parry != null)
                            {
                                parry.AutoParry = false;
                            }
                        }
                        if (PlayerDown(player) && player.health.currentValue < hp0 - 1f && Time.time - downAt > 0.5f)
                        {
                            hitsWhileDown++;
                            hp0 = player.health.currentValue;
                        }
                        if (down && !PlayerDown(player) && Time.time - downAt > 0.3f && Time.time - t0 > 3f)
                        {
                            break;
                        }
                        if (!down && freed && Time.time - t0 > 2.5f)
                        {
                            break;
                        }
                    }
                    Plugin.Log.LogInfo($"[HubYi] strong case {what} end: down={down} push={maxPush:F0} hitsWhileDown={hitsWhileDown} states {string.Join(" ", states)}");
                    standStill = true;
                    boss.ToIdle(999f);
                }
                // The player's charged attack on Yi held still: the big sword knocks him down, the plain one not
                FakePlayer.Attach();
                foreach (var what in new[] { "PlayerBig", "PlayerPlain" })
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
                    if (what == "PlayerBig")
                    {
                        player.chiContainer.GainFull();
                    }
                    else
                    {
                        player.chiContainer.Clear();
                    }
                    player.Facing = Facings.Right;
                    boss.transform.position = new Vector3(player.transform.position.x + 110f, boss.groundY, boss.transform.position.z);
                    boss.Face(-1f);
                    Plugin.Log.LogInfo($"[HubYi] strong case {what} start chi={player.chiContainer.Value}");
                    FakePlayer.Stick(1f);
                    FakePlayer.Set(FakePlayer.Button.Attack, true);
                    yield return null;
                    FakePlayer.Stick(0f);
                    float t0 = Time.time;
                    while (player.AttackChargedTimer < 999f && Time.time - t0 < 2.5f)
                    {
                        yield return null;
                    }
                    FakePlayer.Stick(1f);
                    FakePlayer.Set(FakePlayer.Button.Attack, false);
                    yield return null;
                    FakePlayer.Stick(0f);
                    float t1 = Time.time;
                    bool down = false;
                    string last = "";
                    var modes = new System.Collections.Generic.List<string>();
                    while (Current == boss && Time.time - t1 < 2.5f)
                    {
                        yield return null;
                        string m = $"{boss.ModeName} lie={boss.lie}";
                        if (m != last)
                        {
                            last = m;
                            modes.Add($"{Time.time - t1:F2}:{m}");
                        }
                        down |= boss.lie != Lie.None;
                    }
                    Plugin.Log.LogInfo($"[HubYi] strong case {what} end: yi down={down} {string.Join(" ", modes)}");
                }
                FakePlayer.Detach();
            }
            finally
            {
                standStill = false;
                forceJades = false;
                if (parry != null)
                {
                    parry.AutoParry = oldAuto;
                }
                boss.idleFor = 0f;
            }
        }
    }
}
