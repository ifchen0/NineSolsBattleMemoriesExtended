using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using B = NineSolsMemoryPractice.FakePlayer.Button;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Test only (phase "chains"): the player performs movement chains through the virtual pad as fast as the
    /// game lets it (each button mashed until its state comes): roll, hop / jump / double jump, roll again, then
    /// the palm or a charged attack held from the start. Per frame: state, position, roll cooldown, air roll
    /// count and charge timer, to BepInEx/combos/chains_*.txt; one summary of state changes per chain to the log.
    /// Steps: "+"/"-"/"0" set the stick (right / left / none) for what follows; R roll, h hop, j full jump,
    /// d double jump, w wait for the landing, H attack pressed and held (the charge), C attack let go, F palm,
    /// A attack mashed until the next swing starts; Q anywhere: the chain is done with 快攻玉 on.
    /// </summary>
    internal partial class HubYi
    {
        private static readonly string[] ChainList =
        {
            "+R+R",
            "+R+h",
            "+R+h+R",
            "+R+hw+R",
            "+R+j+R",
            "+R+jw+R",
            "+R+d+R",
            "+R+h+R+h+R",
            "+R-h+R",
            "+R+h-R",
            "+R-R",
            "+R+h+R+F",
            "+R+j+R+F",
            "+H+R+h+RwC",
            "+H+R+h+R+F",
            "+H+R+j+RwC",
            "0AAA",
            "Q0AAA",
        };

        private static IEnumerator PlayerChainTest(HubYi boss, Player player)
        {
            Plugin.Log.LogInfo("[HubYi] ===== test phase chains");
            string item = TestOnly.Split(',').Select(x => x.Trim()).First(x => x.StartsWith("chains"));
            var only = item.Contains("=") ? item.Substring(item.IndexOf('=') + 1).Split('|') : new string[0];
            var main = player.mainAbilities;
            var rollState = player.FindState(PlayerStateType.Roll) as PlayerRollState;
            Plugin.Log.LogInfo($"[Chain] abilities: airJump={main.AirJumpAbility.IsActivated} airRoll={main.RollDodgeInAirUpgrade.IsActivated} charged={main.ChargedAttackAbility.IsActivated}"
                + $" 爆劍={main.ChargedAttackChiPowerJade.IsActivated} 速落={main.DownDashJade.IsActivated} rollCooldown={(rollState != null && rollState.rollStat != null ? rollState.rollStat.Value : -1f):F3}"
                + $" dashBuffer={player.statData.DashBufferTime:F3}");
            // 爆劍 on for the charged chains, as it was afterwards
            var big = main.ChargedAttackChiPowerJade.AbilityData;
            bool bigAcq = big.acquired.CurrentValue, bigEq = big.equipped.CurrentValue;
            // 快攻玉 only for the chains marked Q
            var quick = main.QuickAttack.AbilityData;
            bool quickAcq = quick.acquired.CurrentValue, quickEq = quick.equipped.CurrentValue;
            var atk = player.GetComponentsInChildren<PlayerAttackState>(true).FirstOrDefault();
            Plugin.Log.LogInfo($"[Chain] 快攻玉 was {quickEq}, hit recovery={(atk != null && atk.AttackChipDamageRecovery != null ? atk.AttackChipDamageRecovery.Value : -1f):F1} player max hp={player.health.maxHealth.Value:F0}");
            string dir = Path.Combine(BepInEx.Paths.BepInExRootPath, "combos");
            Directory.CreateDirectory(dir);
            var file = new StreamWriter(Path.Combine(dir, $"chains_{DateTime.Now:yyyyMMdd_HHmmss}.txt"), false) { AutoFlush = true };
            file.WriteLine("# frame: chain step t state anim x y vx vy ground rollCd airRolls charge   (from the start point)");
            FakePlayer.Attach();
            var start = player.transform.position;
            standStill = true;
            boss.ToIdle(999f);
            try
            {
                foreach (var chain in ChainList.Where(c => only.Length == 0 || only.Contains(c)))
                {
                    if (Current != boss)
                    {
                        yield break;
                    }
                    FakePlayer.Stick(0f);
                    foreach (B b in Enum.GetValues(typeof(B)))
                    {
                        FakePlayer.Set(b, false);
                    }
                    yield return ComboSettle(player, 3f);
                    boss.ExpirePlayerFoo();
                    boss.hp = MaxHp;
                    // Yi out of the way, behind the start
                    boss.transform.position = new Vector3(start.x - 600f, boss.groundY, boss.transform.position.z);
                    player.transform.position = start;
                    player.Facing = Facings.Right;
                    player.health.GainFull();
                    player.chiContainer.GainFull();
                    big.acquired.CurrentValue = big.equipped.CurrentValue = chain.Contains("H");
                    quick.acquired.CurrentValue = quick.equipped.CurrentValue = chain.Contains("Q");
                    yield return new WaitForSeconds(0.4f);
                    yield return MeasureChain(boss, player, chain, start, file);
                }
            }
            finally
            {
                FakePlayer.Stick(0f);
                FakePlayer.Detach();
                file.Close();
                big.acquired.CurrentValue = bigAcq;
                big.equipped.CurrentValue = bigEq;
                quick.acquired.CurrentValue = quickAcq;
                quick.equipped.CurrentValue = quickEq;
                standStill = false;
                Plugin.Log.LogInfo("[Chain] done");
            }
        }

        private static IEnumerator MeasureChain(HubYi boss, Player player, string chain, Vector3 p0, StreamWriter file)
        {
            var root = player.transform;
            float t0 = Time.time;
            bool done = false;
            string step = "";
            var events = new List<string>();
            string lastKey = "";
            bool wasGround = true;
            int lastAirRolls = 0;
            float maxCharge = 0f;

            string Anim()
            {
                var a = player.animator;
                if (a == null)
                {
                    return "?";
                }
                foreach (var n in new[] { "DashRoll", "Jump", "AirJump", "Fall", "FallLoop", "FallToGround", "FallToGround_Forward", "Attack1", "Attack2", "Attack3", "AttackCharged", "AirAttackCharged", "FooInitDash", "FooAttack", "FooAttackHit", "RunStart", "Run", "Idle" })
                {
                    if (a.GetCurrentAnimatorStateInfo(0).IsName(n))
                    {
                        return n;
                    }
                }
                return a.GetCurrentAnimatorStateInfo(0).shortNameHash.ToString();
            }

            IEnumerator Sample()
            {
                while (!done)
                {
                    float t = Time.time - t0;
                    string state = player.CurrentStateType.ToString();
                    string anim = Anim();
                    bool ground = player.IsOnGround;
                    float charge = player.AttackChargedTimer;
                    if (charge < 999f)
                    {
                        maxCharge = Mathf.Max(maxCharge, charge);
                    }
                    string key = state + "/" + anim;
                    if (key != lastKey)
                    {
                        events.Add($"{key}@{t:F2}x{root.position.x - p0.x:F0}y{root.position.y - p0.y:F0}");
                        lastKey = key;
                    }
                    if (ground != wasGround)
                    {
                        events.Add($"{(ground ? "LAND" : "AIR")}@{t:F2}x{root.position.x - p0.x:F0}");
                        wasGround = ground;
                    }
                    if (player.airDodgeCount != lastAirRolls)
                    {
                        events.Add($"airRolls={player.airDodgeCount}@{t:F2}");
                        lastAirRolls = player.airDodgeCount;
                    }
                    file.WriteLine($"{chain} {step} {t:F3} {state} {anim} {root.position.x - p0.x:F1} {root.position.y - p0.y:F1} {player.Velocity.x:F0} {player.Velocity.y:F0} {(ground ? 1 : 0)} {player.rollCooldownTimer:F3} {player.airDodgeCount} {(charge >= 999f ? "FULL" : charge.ToString("F2"))}");
                    yield return null;
                }
            }

            var sampler = boss.StartCoroutine(Sample());
            for (int i = 0; i < chain.Length; i++)
            {
                char s = chain[i];
                switch (s)
                {
                    case '+':
                        FakePlayer.Stick(1f);
                        continue;
                    case '-':
                        FakePlayer.Stick(-1f);
                        continue;
                    case '0':
                        FakePlayer.Stick(0f);
                        continue;
                    case 'Q':
                        continue;
                }
                step = s.ToString();
                float s0 = Time.time;
                bool ok = true;
                switch (s)
                {
                    case 'R':
                        {
                            // Mashed until a new roll starts (one already rolling must be left first)
                            bool wasRoll = player.CurrentStateType == PlayerStateType.Roll;
                            ok = false;
                            while (Time.time - s0 < 1.5f)
                            {
                                bool roll = player.CurrentStateType == PlayerStateType.Roll;
                                if (roll && !wasRoll)
                                {
                                    ok = true;
                                    break;
                                }
                                wasRoll = roll;
                                FakePlayer.Set(B.Dodge, !FakePlayer.IsDown(B.Dodge));
                                yield return null;
                            }
                            FakePlayer.Set(B.Dodge, false);
                            break;
                        }
                    case 'h':
                    case 'j':
                    case 'd':
                        {
                            // Jump mashed until the player leaves the ground going up
                            ok = false;
                            while (Time.time - s0 < 1.5f)
                            {
                                if (!player.IsOnGround && player.Velocity.y > 0f)
                                {
                                    ok = true;
                                    break;
                                }
                                FakePlayer.Set(B.Jump, !FakePlayer.IsDown(B.Jump));
                                yield return null;
                            }
                            if (s == 'h')
                            {
                                FakePlayer.Set(B.Jump, false);
                                break;
                            }
                            // Held to the top
                            FakePlayer.Set(B.Jump, true);
                            float j0 = Time.time;
                            while (Time.time - j0 < 1f && !player.IsOnGround && player.Velocity.y > 0f)
                            {
                                yield return null;
                            }
                            FakePlayer.Set(B.Jump, false);
                            if (s == 'd')
                            {
                                yield return null;
                                FakePlayer.Set(B.Jump, true);
                                yield return null;
                                yield return null;
                                j0 = Time.time;
                                while (Time.time - j0 < 1f && !player.IsOnGround && player.Velocity.y > 0f)
                                {
                                    yield return null;
                                }
                                FakePlayer.Set(B.Jump, false);
                            }
                            break;
                        }
                    case 'w':
                        while (Time.time - s0 < 2f && !player.IsOnGround)
                        {
                            yield return null;
                        }
                        ok = player.IsOnGround;
                        break;
                    case 'H':
                        FakePlayer.Set(B.Attack, true);
                        yield return null;
                        yield return null;
                        break;
                    case 'C':
                        {
                            // Let go once full (or after a while)
                            while (Time.time - s0 < 2f && !(player.AttackChargedTimer >= 999f))
                            {
                                yield return null;
                            }
                            events.Add($"release charge={(player.AttackChargedTimer >= 999f ? "FULL" : player.AttackChargedTimer.ToString("F2"))}@{Time.time - t0:F2}");
                            FakePlayer.Set(B.Attack, false);
                            yield return null;
                            break;
                        }
                    case 'A':
                        {
                            // Mashed until the next swing starts (PlayerAttackState.OnStateEnter)
                            int seq = swingSeq;
                            ok = false;
                            while (Time.time - s0 < 1.5f)
                            {
                                if (swingSeq != seq)
                                {
                                    ok = true;
                                    events.Add($"swing {swingClip}@{swingAt - t0:F2}");
                                    break;
                                }
                                FakePlayer.Set(B.Attack, !FakePlayer.IsDown(B.Attack));
                                yield return null;
                            }
                            FakePlayer.Set(B.Attack, false);
                            break;
                        }
                    case 'F':
                        {
                            ok = false;
                            while (Time.time - s0 < 1.5f)
                            {
                                if (player.CurrentStateType == PlayerStateType.FooAttack)
                                {
                                    ok = true;
                                    break;
                                }
                                FakePlayer.Set(B.Foo, !FakePlayer.IsDown(B.Foo));
                                yield return null;
                            }
                            FakePlayer.Set(B.Foo, false);
                            break;
                        }
                }
                events.Add($"[{s}{(ok ? "" : " FAILED")} {Time.time - s0:F2}s]@{Time.time - t0:F2}");
            }
            // Until the player stands able to act again
            float tEnd = Time.time;
            while (Time.time - tEnd < 3f && !(player.CurrentStateType == PlayerStateType.Normal && player.IsOnGround && !player.IsCharging))
            {
                yield return null;
            }
            FakePlayer.Set(B.Attack, false);
            FakePlayer.Stick(0f);
            yield return new WaitForSeconds(0.1f);
            done = true;
            yield return null;
            boss.StopCoroutine(sampler);
            Plugin.Log.LogInfo($"[Chain] ===== {chain} end x={root.position.x - p0.x:F0} t={Time.time - t0:F2} maxCharge={maxCharge:F2}");
            Plugin.Log.LogInfo($"[Chain] {chain} {string.Join(" ", events)}");
        }
    }
}
