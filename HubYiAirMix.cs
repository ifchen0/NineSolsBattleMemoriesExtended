using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Yi's jumps carry his moves, as the player's do: a jump that only moves him (forward, over the player,
    /// back) now and then ends in an air move fitting where it goes; a player jumping in may be met by a jump
    /// slash; and a full charge is held for the landing of a player who jumps in.
    /// </summary>
    internal partial class HubYi
    {
        /// <summary>Share of the moving jumps that carry a move.</summary>
        private const float FollowUpRate = 0.5f;

        /// <summary>Share of the back jumps that turn into a palm back in (with the chi): a retreat stays mostly a retreat.</summary>
        private const float BackFollowUpRate = 0.35f;

        /// <summary>Share of the answers to a jump in (past the retreats) that jump to meet it with the air slashes.</summary>
        private const float MeetJumpRate = 0.3f;

        /// <summary>
        /// The air slashes and the air palm only go once Yi is about level with the player: from higher up they
        /// pass over its head (the first runs missed from the top of each jump).
        /// </summary>
        private const float FollowUpMaxDy = 40f;

        /// <summary>How close a jump in has to be for a full charge to be held for its landing.</summary>
        private const float AirChargeMeetRange = 200f;

        /// <summary>Longest a full charge is held past its release for a player in the air.</summary>
        private const float LandingHoldMax = 1f;

        /// <summary>Test runs: the follow up to take (a key of <see cref="FollowUps"/>), or null for a random one.</summary>
        private static string forceFollow;

        /// <summary>Test runs: answer a jump in by meeting it.</summary>
        private static bool forceMeet;

        /// <summary>
        /// Auto test phase "air": each moving jump with each move it can end in, against a player standing
        /// still; then the player jumps in at Yi standing, and at Yi holding a full charge. The log tells what Yi
        /// did and what hit.
        /// </summary>
        private static IEnumerator AirMixTest(HubYi boss, Player player, PlayerParryState parry)
        {
            Plugin.Log.LogInfo("[HubYi] ===== test phase air");
            bool oldAuto = parry != null && parry.AutoParry;
            if (parry != null)
            {
                parry.AutoParry = false;
            }
            var cases = new (string what, string demo, string follow, float gap)[]
            {
                ("ForwardAttack", "JumpForward", "attack", 240f),
                ("ForwardDash", "JumpForward", "dash", 240f),
                ("OverAttack", "JumpOver", "attack", 60f), ("OverPalm", "JumpOver", "palm", 60f),
                ("BackPalm", "JumpBack", "palm", 60f), ("MeetJump", null, null, 150f), ("ChargeAtJump", "Charge", null, 150f),
            };
            try
            {
                foreach (var c in cases)
                {
                    if (Current != boss)
                    {
                        break;
                    }
                    standStill = true;
                    boss.ToIdle(999f);
                    float w = Time.time;
                    while ((player.CurrentStateType != PlayerStateType.Normal || !player.IsOnGround || boss.FooPending || boss.mode != Mode.Idle) && Time.time - w < 4f)
                    {
                        yield return null;
                    }
                    yield return new WaitForSeconds(0.3f);
                    player.health.GainFull();
                    boss.hp = MaxHp;
                    boss.chi = boss.ChiMax;
                    player.Facing = Facings.Right;
                    boss.transform.position = new Vector3(player.transform.position.x + c.gap, boss.groundY, boss.transform.position.z);
                    yield return null;
                    float hp0 = player.health.currentValue;
                    Plugin.Log.LogInfo($"[HubYi] air test {c.what} start: gap {c.gap:F0}");
                    forceFollow = c.follow;
                    forceMeet = c.what == "MeetJump";
                    standStill = c.what == "ChargeAtJump";
                    if (c.demo != null)
                    {
                        boss.Demo(c.demo);
                    }
                    forceFollow = null;
                    float t0 = Time.time;
                    if (c.what == "ChargeAtJump")
                    {
                        // Full charge first, then the jump in
                        while (Current == boss && boss.mode == Mode.ChargeUp && boss.chargeStage < 3 && Time.time - t0 < 3f)
                        {
                            yield return null;
                        }
                        standStill = false;
                        Plugin.Log.LogInfo($"[HubYi] air test: charge stage {boss.chargeStage}, the player jumps in");
                    }
                    if (c.demo == null || c.what == "ChargeAtJump")
                    {
                        // A full jump at Yi, jump held for the variable jump time
                        player.GroundJump();
                        float j0 = Time.time;
                        float jumpSpeed = player.statData.JumpSpeedStat.Value;
                        float next = 0f;
                        while (Time.time - j0 < 0.9f && Current == boss)
                        {
                            if (Time.time - j0 < 0.35f)
                            {
                                player.VelX = 200f;
                            }
                            if (Time.time - j0 < player.statData.VariableJumpTime)
                            {
                                player.VelY = jumpSpeed;
                            }
                            if (Time.time >= next)
                            {
                                next = Time.time + 0.1f;
                                Plugin.Log.LogInfo($"[HubYi] air test {Time.time - j0:F2} player at ({player.transform.position.x:F0},{player.transform.position.y:F0}) Yi at ({boss.transform.position.x:F0},{boss.transform.position.y:F0}) {boss.ModeName}");
                            }
                            yield return null;
                        }
                    }
                    bool shot = false;
                    bool acted = false;
                    while (Current == boss && Time.time - t0 < 4f)
                    {
                        if (boss.mode != Mode.Idle)
                        {
                            acted = true;
                            if (!shot && boss.mode == Mode.Air && Time.time - t0 > 0.4f)
                            {
                                shot = true;
                                boss.StartCoroutine(ShotLater($"hubyi_air_{c.what}", 0f));
                            }
                        }
                        else if (acted)
                        {
                            break;
                        }
                        yield return null;
                    }
                    forceMeet = false;
                    standStill = true;
                    Plugin.Log.LogInfo($"[HubYi] air test {c.what} end: player hp {hp0:F0} -> {player.health.currentValue:F0}, chi={boss.chi}");
                }
            }
            finally
            {
                standStill = false;
                forceFollow = null;
                forceMeet = false;
                if (parry != null)
                {
                    parry.AutoParry = oldAuto;
                }
                boss.hp = MaxHp;
                player.health.GainFull();
            }
        }

        /// <summary>Gives a jump that only moves an air move at the end of it; a jump with a move of its own is kept as it is.</summary>
        private void AddFollowUp(AirPlan p)
        {
            if (p.Act != AirAct.None)
            {
                return;
            }
            var picks = FollowUps(p.Name);
            if (picks.Count == 0)
            {
                return;
            }
            float rate = p.Name == "JumpBack" ? BackFollowUpRate : FollowUpRate;
            string pick = forceFollow;
            if (pick == null)
            {
                if (YiRandom.Value >= rate)
                {
                    return;
                }
                pick = picks[YiRandom.Range(0, picks.Count)];
            }
            else if (!picks.Contains(pick))
            {
                return;
            }
            switch (pick)
            {
                case "attack":
                    // The slashes once close and level with the player: forward, or on the way down past it, turned back
                    p.Act = AirAct.Attack;
                    p.ActAt = ActInRange;
                    p.ActRange = 70f;
                    p.ActMaxDy = FollowUpMaxDy;
                    p.After = Mathf.Max(p.After, 0.5f);
                    break;
                case "dash":
                    // The air roll at the top, on at the player
                    p.Act = AirAct.Dash;
                    p.ActAt = ActAtApex;
                    break;
                case "palm":
                    p.Act = AirAct.Foo;
                    p.ActAt = ActInRange;
                    p.ActRange = 110f;
                    p.ActMaxDy = FollowUpMaxDy;
                    break;
            }
            p.Name += "+" + pick;
            Think($"{p.Name}");
        }

        /// <summary>The moves a moving jump can end in, by where it goes; the palm only with the chi for it.</summary>
        private List<string> FollowUps(string jump)
        {
            var picks = new List<string>();
            switch (jump)
            {
                case "JumpForward":
                    // No kick: a forward jump lands short of the player, out of the kick's 18; no palm: from that
                    // far the air palm went past the player
                    picks.Add("attack");
                    picks.Add("dash");
                    return picks;
                case "JumpOver":
                    picks.Add("attack");
                    break;
                case "JumpBack":
                    break;
                default:
                    return picks;
            }
            if (CanFoo)
            {
                picks.Add("palm");
            }
            return picks;
        }

        /// <summary>The jump in met in the air: a jump at the player that slashes once close, high, where it is.</summary>
        private void MeetJump(float dx)
        {
            Think("meet the jump in the air");
            Face(dx);
            StartAir(new AirPlan { Name = "JumpMeet", Steer = Steer.Toward, Act = AirAct.Attack, ActAt = ActInRange, ActRange = 80f, ActMaxDy = FollowUpMaxDy, After = 0.4f });
        }

        /// <summary>
        /// A full charge held as the player jumps in: kept, not dropped for a parry or a roll, to be let go as
        /// the player comes down (a release in the air missed: Yi rises too late to meet the jump's height, and
        /// the swing reaches 51 to 116 ahead, past a player coming down on him).
        /// </summary>
        private bool KeepChargeAtJump(float dx)
        {
            if (mode != Mode.ChargeUp || chargeStage < 3 || chargeAir || Mathf.Abs(dx) > AirChargeMeetRange)
            {
                return false;
            }
            Think($"hold the charge for the landing from {Mathf.Abs(dx):F0}");
            return true;
        }

        /// <summary>At the release: the player up in the air close by keeps the charge held, up to <see cref="LandingHoldMax"/> more.</summary>
        private bool HoldsChargeForLanding(Player player, float dx)
        {
            return player != null && !player.IsOnGround && Mathf.Abs(dx) < AirChargeMeetRange && modeTime < chargeRelease + LandingHoldMax;
        }

    }
}
