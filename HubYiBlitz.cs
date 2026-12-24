using UnityEngine;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Yi at full strength (Ease 0) plays as a skilled player does, measured on the real player (test phase
    /// "chains", 2026-12-24):
    /// - A held charge: attack is pressed early (Attack1, often into nothing) and the charge is kept while Yi
    ///   stands, walks, rolls, jumps, parries or palms, then let go the moment it fits. The three normal swings
    ///   are left to close, sustained fighting. A roll charges twice as fast (PlayerRollState calls
    ///   AttackChargingCheck twice a frame): a held attack, roll, hop and roll is full after about 1.03 s.
    /// - Blitz (疾行連段): roll, hop / jump / double jump, roll, then the finisher (the charged attack, the palm,
    ///   the palm and then the charged attack, or the swings when it ends up close without a charge). Every step
    ///   turns toward the player again, so a roll through the player turns the chain round; the first roll may
    ///   go away. Player numbers: roll 0.25 s over 85, a jump only once the roll is over, palm and charged attack
    ///   cut the roll at 0.22-0.23 s; a hop lands after 0.35 s about 60 on; landing clears the roll cooldown
    ///   (1 s, Player.ResetJumpAndDash), so the next roll goes on the landing frame; one air roll a jump, only
    ///   once the cooldown is over (about 1 s after the first roll, past the jump's top).
    /// - Rolls follow the player's cooldown instead of the 3 s spacing of rolls to get about.
    /// </summary>
    internal partial class HubYi
    {
        // ---- the held charge ----

        /// <summary>Seconds of charge held while Yi does other things (-1: attack not held). Full at ChargedAt.</summary>
        private float holdT = -1f;
        private int holdFx;
        /// <summary>The ChargeUp mode was entered from the held charge (to let it go): not turned back into it.</summary>
        private bool chargeFromHold;
        // The ChargeUp mode's wait for its moment is logged once per release
        private bool chargeWaitLogged;

        private bool Holding => holdT >= 0f;
        private bool HoldFull => holdT >= ChargedAt;

        // Chance at full strength that a decision from beyond close range is to start a charge
        private const float HoldStartRate = 0.55f;

        // ---- the roll cooldown ----

        private float yiRollReadyAt;
        private bool wasInRoll;
        private float rollCooldown = -1f;

        private float RollCooldown
        {
            get
            {
                if (rollCooldown < 0f && Player.i != null)
                {
                    var rs = Player.i.FindState(PlayerStateType.Roll) as PlayerRollState;
                    rollCooldown = rs != null && rs.rollStat != null ? rs.rollStat.Value : 1f;
                    Plugin.Log.LogInfo($"[HubYi] roll cooldown {rollCooldown:F2}");
                }
                return rollCooldown < 0f ? 1f : rollCooldown;
            }
        }

        private bool RollCooled => Time.time >= yiRollReadyAt;

        // ---- the blitz ----

        private bool blitzOn;
        private bool blitzLaunching;
        // Movement steps done (rolls and jumps); at most BlitzMoves before the finisher
        private int blitzMoves;
        // 'R' after a roll, 'J' after a jump, '\0' before the first step
        private char blitzLast;
        private char blitzJump;
        private bool blitzAway;
        private bool blitzCutChecked;
        private float blitzReadyAt;
        private const int BlitzMoves = 3;
        // Roll cut: the finisher from 0.22 s (palm / charged attack), the jump once the roll is over
        private const float BlitzFinishCut = 0.22f;
        private const float BlitzJumpCut = 0.26f;
        // The speed a jump out of the roll's end carries (measured about 210 falling to 180)
        private const float BlitzJumpVx = 210f;
        // Range a blitz is started from
        private const float BlitzMin = 150f;
        private const float BlitzMax = 480f;
        // How far past its reach the charged attack still goes as the chain's last move
        private const float BlitzLungeExtra = 40f;

        private bool BlitzReady => Ease <= 0f && !blitzOn && Time.time >= blitzReadyAt && RollCooled;

        internal string BlitzState => blitzOn ? $"blitz {blitzMoves}{blitzLast}" : Holding ? $"hold {holdT:F2}" : "";

        /// <summary>Every frame: the held charge grows (twice in a roll), its glow follows; the roll cooldown starts at each roll.</summary>
        private void BlitzUpdate(float dt)
        {
            bool inRoll = (mode == Mode.Move || mode == Mode.Air) && puppet.Animator.GetCurrentAnimatorStateInfo(0).IsName("DashRoll");
            if (inRoll && !wasInRoll)
            {
                yiRollReadyAt = Time.time + RollCooldown;
            }
            wasInRoll = inRoll;
            if (!Holding)
            {
                return;
            }
            holdT += dt * (inRoll ? 2f : 1f);
            HoldFx();
        }

        private void HoldFx()
        {
            int want = holdT >= ChargedAt ? 2 : holdT >= ChargeGlowAt ? 1 : 0;
            if (want != holdFx)
            {
                holdFx = want;
                ChargeFx(want == 1, want == 2);
            }
        }

        /// <summary>The charge started by StartCharge goes on held while Yi does other things.</summary>
        private void TakeHold()
        {
            holdT = modeTime;
            holdFx = -1;
            HoldFx();
            Think($"keeps the charge held ({holdT:F2}s)");
            ToIdle(0f);
        }

        private void DropHold(string why)
        {
            if (!Holding)
            {
                return;
            }
            Think($"charge dropped ({why}) at {holdT:F2}s");
            holdT = -1f;
            holdFx = 0;
            ChargeFx(false, false);
        }

        /// <summary>The held charge goes back to the ChargeUp mode, which lets it go when the player is in reach.</summary>
        private void ReleaseHold(string why, bool force = false)
        {
            float t = holdT;
            holdT = -1f;
            holdFx = 0;
            var p = Player.i;
            float dist = p != null ? Mathf.Abs(p.transform.position.x - transform.position.x) : 0f;
            if (t >= ChargedAt)
            {
                // The big sword when it is needed for the reach, or with the chi for it at the end of a chain
                if (!ChargeFits(dist) && chi >= BigSwordChi)
                {
                    bigSwordForReach = true;
                }
                if (blitzOn && chi >= BigSwordChi)
                {
                    bigSwordForReach = true;
                }
            }
            Think($"lets the held charge go ({why}) at {t:F2}s from {dist:F0}");
            // Swings queued behind it (a dash attack's follow ups) would go first and lose the charge
            queue.Clear();
            chargeWaitLogged = false;
            if (p != null)
            {
                Face(p.transform.position.x - transform.position.x);
            }
            chargeFromHold = true;
            SetMode(Mode.ChargeUp);
            chargeAir = false;
            // Forced: past the longest wait, so HeldChargeGoes lets it go out of reach too
            modeTime = force && t >= ChargedAt ? ChargedAt + HeldChargeMax : Mathf.Min(t, ChargedAt);
            chargeStage = t >= ChargedAt ? 3 : t >= ChargeGlowAt ? 2 : 1;
            chargeRelease = ChargedAt;
            puppet.MoveScale = 0f;
            puppet.Play("Idle");
            ChargeFx(chargeStage == 2, chargeStage == 3);
        }

        /// <summary>
        /// From SetMode: what breaks the held charge (hurt, death, drinking, the counter stance, a swing) and
        /// what ends a blitz (anything the blitz did not start itself).
        /// </summary>
        private void BlitzModeChange(Mode m)
        {
            if (Holding && (m == Mode.Hurt || m == Mode.Dead || m == Mode.Heal || m == Mode.Counter || m == Mode.Attack))
            {
                DropHold(m.ToString());
            }
            if (blitzOn && !blitzLaunching)
            {
                EndBlitz($"left for {m}");
            }
        }

        /// <summary>From NextAttack: a swing while attack is held is the charged attack when full, else the charge goes.</summary>
        private bool SwingWhileHolding()
        {
            if (!Holding)
            {
                return false;
            }
            if (HoldFull)
            {
                queue.Clear();
                ReleaseHold("instead of a swing");
                return true;
            }
            DropHold("for a swing");
            return false;
        }

        /// <summary>From StartCharge: a charge already held is not started again.</summary>
        private bool ChargeAlreadyHeld()
        {
            if (!Holding)
            {
                return false;
            }
            ReleaseHold("charge asked for");
            return true;
        }

        /// <summary>From the ChargeUp mode once Attack1 is over: at full strength the charge is held on the move.</summary>
        private bool MayTakeHold()
        {
            if (Ease > 0f || chargeAir || chargeFromHold || standStill || Held || delayFollow)
            {
                return false;
            }
            TakeHold();
            return true;
        }

        /// <summary>From StartMove: the dash attack with attack held is the roll and the charged attack out of it.</summary>
        private string DashAttackWhileHolding(string name)
        {
            if (name != "DashAttack" || !Holding)
            {
                return name;
            }
            if (!HoldFull)
            {
                DropHold("for the dash attack");
                return name;
            }
            return "Dash";
        }

        private void AfterDashForHold(string asked)
        {
            if (asked == "DashAttack" && Holding)
            {
                // A one roll chain whose finisher is the charged attack
                blitzOn = true;
                blitzMoves = BlitzMoves;
                blitzLast = 'R';
                blitzCutChecked = false;
                Think("dash attack with the charge held: roll, then the charged attack");
            }
        }

        /// <summary>Decide with attack held: let it go in reach, else close in (a blitz or a walk) or keep it waiting.</summary>
        private bool HoldDecide(float dx)
        {
            if (!Holding)
            {
                return false;
            }
            var p = Player.i;
            float dist = Mathf.Abs(dx);
            Face(dx);
            float reach = chi >= BigSwordChi ? BigChargeReach : PlainChargeReach;
            if (HoldFull && p != null && !p.IsOnGround && dist < AirChargeMeetRange)
            {
                // The player up in the air: the release waits for the landing
                ToIdle(0.1f);
                return true;
            }
            if (HoldFull && dist <= reach && p != null && p.CurrentStateType != PlayerStateType.Parry)
            {
                ReleaseHold("in reach");
                return true;
            }
            if (BlitzReady && dist >= BlitzMin && dist <= BlitzMax && YiRandom.Value < 0.55f)
            {
                StartBlitz();
                return true;
            }
            if (dist > reach)
            {
                if (YiRandom.Value < 0.6f)
                {
                    StartApproach(reach - 15f, Then.Decide);
                }
                else
                {
                    StartSpace(dx, "holding the charge");
                }
                return true;
            }
            // In reach but not full yet (or the player parrying): wait it out, or keep moving in the band
            if (YiRandom.Value < 0.5f)
            {
                StartSpace(dx, "charge not full");
            }
            else
            {
                ToIdle(0.15f);
            }
            return true;
        }

        /// <summary>Decide at full strength without a charge: start one from beyond close range, or blitz in from far.</summary>
        private bool FullStrengthDecide(float dx)
        {
            if (Ease > 0f)
            {
                return false;
            }
            float dist = Mathf.Abs(dx);
            if (dist > ComboRange + 25f && YiRandom.Value < HoldStartRate)
            {
                Face(dx);
                Think($"presses attack to hold a charge from {dist:F0}");
                StartCharge(false);
                return true;
            }
            if (BlitzReady && dist >= BlitzMin && dist <= BlitzMax && YiRandom.Value < 0.35f)
            {
                StartBlitz();
                return true;
            }
            return false;
        }

        private void StartBlitz(char jump = '\0', int away = -1)
        {
            var p = Player.i;
            if (p == null)
            {
                return;
            }
            float dx = p.transform.position.x - transform.position.x;
            float r = YiRandom.Value;
            blitzJump = jump != '\0' ? jump : r < 0.6f ? 'h' : r < 0.85f ? 'j' : 'd';
            int back = dx > 0f ? -1 : 1;
            blitzAway = away >= 0 ? away == 1 : Mathf.Abs(dx) < 260f && YiRandom.Value < 0.2f && !WallWithin(back, 120f);
            blitzOn = true;
            blitzMoves = 0;
            blitzLast = '\0';
            Think($"blitz starts from {Mathf.Abs(dx):F0}: jump {blitzJump}{(blitzAway ? ", first roll away" : "")}{(Holding ? $", charge held {holdT:F2}s" : "")}, chi {chi:F0}");
            BlitzNext();
        }

        private void EndBlitz(string why)
        {
            if (!blitzOn)
            {
                return;
            }
            blitzOn = false;
            blitzReadyAt = Time.time + YiRandom.Range(1.2f, 2.5f);
            Think($"blitz ends: {why}");
        }

        /// <summary>From StepMove each frame of a roll in a blitz: the finisher or the jump at the roll's cuts.</summary>
        private bool BlitzRollTick(float t)
        {
            if (!blitzOn || move != "Dash")
            {
                return false;
            }
            if (t >= BlitzFinishCut && !blitzCutChecked)
            {
                blitzCutChecked = true;
                if (BlitzFinish(false))
                {
                    return true;
                }
            }
            if (t >= BlitzJumpCut)
            {
                if (blitzMoves >= BlitzMoves)
                {
                    // The roll is over: the finisher once more from where it ended
                    if (BlitzFinish(false))
                    {
                        return true;
                    }
                    EndBlitz("no steps left");
                    return false;
                }
                BlitzNext();
                return true;
            }
            return false;
        }

        /// <summary>From Land: the next roll goes on the landing frame (the landing cleared the cooldown).</summary>
        private bool BlitzLanded()
        {
            if (!blitzOn)
            {
                return false;
            }
            BlitzNext();
            return mode != Mode.Idle || blitzOn;
        }

        /// <summary>The blitz's next step from where it stands.</summary>
        private void BlitzNext()
        {
            var p = Player.i;
            if (p == null)
            {
                EndBlitz("no player");
                ToIdle(0.2f);
                return;
            }
            float dx = p.transform.position.x - transform.position.x;
            float dist = Mathf.Abs(dx);
            int toward = dx > 0f ? 1 : -1;
            blitzLaunching = true;
            try
            {
                if (blitzLast == '\0')
                {
                    BlitzRoll(blitzAway ? -toward : toward);
                    return;
                }
                if (blitzLast == 'J')
                {
                    // Landed: close enough that a roll would carry past, the finisher from here
                    if (dist < 80f && BlitzFinish(true))
                    {
                        return;
                    }
                    if (blitzMoves >= BlitzMoves)
                    {
                        EndBlitz("landed, no steps left");
                        ToIdle(0.1f);
                        return;
                    }
                    BlitzRoll(toward);
                    return;
                }
                // Out of a roll
                if (blitzMoves >= BlitzMoves)
                {
                    EndBlitz("no steps left");
                    return;
                }
                BlitzJumpStep(toward);
            }
            finally
            {
                blitzLaunching = false;
            }
        }

        private void BlitzRoll(int dir)
        {
            puppet.Facing = dir;
            blitzMoves++;
            blitzLast = 'R';
            blitzCutChecked = false;
            MoveRolled();
            Think($"blitz roll {blitzMoves} {(dir > 0 ? "right" : "left")}");
            StartMove("Dash", 1f, 0.1f);
        }

        private void BlitzJumpStep(int dir)
        {
            puppet.Facing = dir;
            blitzMoves++;
            blitzLast = 'J';
            var plan = new AirPlan { Name = "Blitz" + blitzJump, Steer = Steer.Forward, MoveFor = 99f, After = 0.1f };
            if (blitzJump == 'h')
            {
                plan.Hold = 0f;
            }
            else
            {
                plan.Hold = 1f;
                if (blitzJump == 'd')
                {
                    plan.AirJumpAt = 0.3f;
                }
                // The air roll once the cooldown is over (it is not, at the take off)
                plan.Act = AirAct.Dash;
                plan.ActAt = Mathf.Max(0.25f, yiRollReadyAt - Time.time);
            }
            Think($"blitz {(blitzJump == 'h' ? "hop" : blitzJump == 'j' ? "jump" : "double jump")} {(dir > 0 ? "right" : "left")}{(plan.Act == AirAct.Dash ? $", air roll at {plan.ActAt:F2}s" : "")}");
            StartAir(plan);
            vel.x = dir * BlitzJumpVx;
        }

        /// <summary>
        /// The chain's end from here, if one fits: the charged attack (full and in reach; its wide first hit is
        /// what the charge is held for), the palm (maybe
        /// before the charged attack, which is kept through it), or the swings once close without a charge.
        /// </summary>
        private bool BlitzFinish(bool landed)
        {
            // With no steps left the charged attack is the last move in: its lunge and the big sword's reach
            // are let go a little out of reach too
            bool last = blitzMoves >= BlitzMoves;
            var p = Player.i;
            if (p == null)
            {
                return false;
            }
            float dx = p.transform.position.x - transform.position.x;
            float dist = Mathf.Abs(dx);
            float reach = chi >= BigSwordChi ? BigChargeReach : PlainChargeReach;
            bool palmFits = CanFoo && dist <= PalmFrom;
            bool chargeFits = HoldFull && dist <= reach + (last ? BlitzLungeExtra : 0f);
            string what = null;
            if (chargeFits && palmFits && chi >= BigSwordChi + 1f && YiRandom.Value < 0.4f)
            {
                what = "palm, then the charged attack";
            }
            else if (chargeFits)
            {
                what = "charged attack";
            }
            else if (palmFits && YiRandom.Value < (Holding ? 0.5f : 0.7f))
            {
                what = "palm";
            }
            else if (!Holding && dist <= ComboRange + 25f)
            {
                what = "swings";
            }
            if (what == null)
            {
                return false;
            }
            Face(dx);
            Think($"blitz finisher {what} from {dist:F0}{(landed ? " on the landing" : " out of the roll")}");
            blitzLaunching = true;
            try
            {
                if (what == "charged attack")
                {
                    ReleaseHold("blitz finisher", dist > reach);
                }
                else if (what == "swings")
                {
                    Combo(YiRandom.Value);
                }
                else
                {
                    // The palm; a charge held is kept through it and let go after it (Decide with attack held)
                    StartFoo(false, what == "palm" ? PickFooLevel() : 0);
                }
            }
            finally
            {
                blitzLaunching = false;
            }
            EndBlitz(what);
            return true;
        }

        /// <summary>Test hook: a blitz by jump kind, first roll away or not, with a full charge held or not.</summary>
        internal void DemoBlitz(char jump, bool away, bool charge)
        {
            EndBlitz("test reset");
            DropHold("test reset");
            if (charge)
            {
                holdT = ChargedAt;
                holdFx = -1;
                HoldFx();
                chi = Mathf.Max(chi, 2f);
            }
            blitzReadyAt = 0f;
            yiRollReadyAt = 0f;
            ToIdle(0f);
            StartBlitz(jump, away ? 1 : 0);
        }

        /// <summary>
        /// Test phase "blitz" (explicit only): each blitz against a player standing still (no auto parry, so the
        /// hits show), then Yi's own play at full strength for a while against an auto parrying player.
        /// </summary>
        private static System.Collections.IEnumerator BlitzTest(HubYi boss, Player player, PlayerParryState parry)
        {
            Plugin.Log.LogInfo("[HubYi] ===== test phase blitz");
            bool oldAuto = parry != null && parry.AutoParry;
            var home = player.transform.position;
            var cases = new (string id, char jump, bool away, bool charge, float gap)[]
            {
                ("hop", 'h', false, false, 300f),
                ("hop charge", 'h', false, true, 300f),
                ("jump charge", 'j', false, true, 400f),
                ("double charge", 'd', false, true, 380f),
                ("away charge", 'h', true, true, 180f),
                ("far charge", 'h', false, true, 470f),
                ("near", 'h', false, false, 160f),
            };
            try
            {
                foreach (var c in cases)
                {
                    if (Current != boss)
                    {
                        yield break;
                    }
                    boss.EndPattern("test reset");
                    boss.ToIdle(999f);
                    boss.ExpirePlayerFoo();
                    float w = Time.time;
                    while ((player.CurrentStateType != PlayerStateType.Normal || boss.FooPending) && Time.time - w < 3f)
                    {
                        yield return null;
                    }
                    yield return new WaitForSeconds(0.3f);
                    if (parry != null)
                    {
                        parry.AutoParry = false;
                    }
                    player.health.GainFull();
                    boss.hp = MaxHp * 0.4f;
                    boss.chi = 2f;
                    player.transform.position = home;
                    player.Facing = Facings.Right;
                    boss.transform.position = new Vector3(home.x + c.gap, boss.groundY, boss.transform.position.z);
                    boss.Face(-1f);
                    yield return null;
                    float hp0 = player.health.currentValue;
                    Plugin.Log.LogInfo($"[HubYi] blitz test {c.id} start gap={c.gap:F0}");
                    standStill = true;
                    boss.DemoBlitz(c.jump, c.away, c.charge);
                    float t0 = Time.time;
                    bool shot = false;
                    while (Current == boss && Time.time - t0 < 5f)
                    {
                        if (!shot && c.id == "hop charge" && Time.time - t0 >= 0.12f)
                        {
                            shot = true;
                            AttackAnalyzer.Shot("hubyi_blitz_charged_roll");
                        }
                        // Over once the chain and what it let go are done
                        if (Time.time - t0 > 0.5f && !boss.BlitzBusy && boss.mode == Mode.Idle && !boss.FooPending && !boss.HoldingCharge)
                        {
                            break;
                        }
                        yield return null;
                    }
                    Plugin.Log.LogInfo($"[HubYi] blitz test {c.id} end after {Time.time - t0:F2}s: yi moved {Mathf.Abs(boss.transform.position.x - (home.x + c.gap)):F0}, player hp {hp0:F0} -> {player.health.currentValue:F0}, mode {boss.mode}, {boss.BlitzState}");
                    standStill = false;
                    boss.DropHold("test end");
                }
                // Yi's own play at full strength
                if (Current == boss)
                {
                    if (parry != null)
                    {
                        parry.AutoParry = true;
                    }
                    player.health.GainFull();
                    boss.hp = MaxHp * 0.4f;
                    boss.chi = 2f;
                    player.transform.position = home;
                    boss.transform.position = new Vector3(home.x + 300f, boss.groundY, boss.transform.position.z);
                    Plugin.Log.LogInfo("[HubYi] blitz test free play start");
                    boss.ToIdle(0.2f);
                    float t0 = Time.time;
                    while (Current == boss && Time.time - t0 < 25f)
                    {
                        if (player.health.currentValue < player.health.maxHealth.Value * 0.5f)
                        {
                            player.health.GainFull();
                        }
                        boss.hp = Mathf.Max(boss.hp, MaxHp * 0.4f);
                        if (player.CurrentStateType == PlayerStateType.Normal)
                        {
                            player.Facing = boss.transform.position.x >= player.transform.position.x ? Facings.Right : Facings.Left;
                        }
                        yield return null;
                    }
                    Plugin.Log.LogInfo("[HubYi] blitz test free play end");
                }
            }
            finally
            {
                standStill = false;
                if (parry != null)
                {
                    parry.AutoParry = oldAuto;
                }
            }
        }

        internal bool BlitzBusy => blitzOn;
        internal bool HoldingCharge => Holding;
    }
}
