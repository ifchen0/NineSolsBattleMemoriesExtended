using UnityEngine;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// How the boss reads the fight: what the player does is seen after a human reaction time, openings are
    /// punished at once, and a run of hits taken makes it break away instead of standing in the combo.
    /// </summary>
    internal partial class HubYi
    {
        private enum Seen { None, Threat, Open, Whiff }

        // Seconds from a player action to the boss acting on it
        private const float ReactMin = 0.15f;
        private const float ReactMax = 0.25f;
        // Share of the boss's parries that land in the accurate window
        private const float AccurateRate = 0.5f;
        // A player's first swing is too fast to react to: this share of them is read in advance and parried
        private const float GuessParryRate = 0.3f;
        private const float GuessParryRange = 90f;
        // Openings this far away are chased
        private const float PursueRange = 260f;
        // Hits taken within this many seconds of each other count as one combo
        private const float StreakGap = 1.2f;
        // The earliest a hurt boss can parry or break away
        private const float HurtCancelAt = 0.2f;
        private const float WallCheck = 140f;

        private Seen seen;
        private float seenAt;
        private PlayerStateType seenState;
        private float playerAttackFrom = -1f;
        private int hitStreak;
        private float lastHurtAt = -9f;
        // Set when the boss's parry was pressed by the AI: whether it lands accurate, else the timing decides
        private bool? parryRoll;
        // Hits are dodged until then (a roll)
        private float dodgeUntil = -1f;

        private static bool IsThreat(PlayerStateType s)
        {
            switch (s)
            {
                case PlayerStateType.Attack:
                case PlayerStateType.ChargedAttack:
                case PlayerStateType.JumpKick:
                case PlayerStateType.DownAttack:
                case PlayerStateType.StunAttack:
                case PlayerStateType.SpecialCharged:
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>The player cannot act for a while: hurt, knocked down, drinking, aiming or bounced off a parry.</summary>
        private static bool IsOpen(PlayerStateType s)
        {
            switch (s)
            {
                case PlayerStateType.Hurt:
                case PlayerStateType.HurtFlying:
                case PlayerStateType.HurtGrabbed:
                case PlayerStateType.Knockback:
                case PlayerStateType.LieDown:
                case PlayerStateType.DrinkPotion:
                case PlayerStateType.ShootArrow:
                case PlayerStateType.Concentrate:
                case PlayerStateType.AttackParried:
                case PlayerStateType.Parried:
                case PlayerStateType.ParryBreak:
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>Called every frame with the player's state: notes changes and acts on them a reaction time later.</summary>
        private void Sense(Player player, float dx)
        {
            var ps = player.CurrentStateType;
            if (ps != lastPlayerState)
            {
                var was = lastPlayerState;
                lastPlayerState = ps;
                if (IsThreat(ps) && !IsThreat(was))
                {
                    playerAttackFrom = Time.time;
                    // A counter stance releases on the attack itself, a read parry needs no reaction
                    if (mode == Mode.Counter && Mathf.Abs(dx) < 110f)
                    {
                        CounterSeesAttack();
                    }
                    else if ((mode == Mode.Idle || mode == Mode.Approach || mode == Mode.Space) && Mathf.Abs(dx) < GuessParryRange && Random.value < GuessParryRate)
                    {
                        Think("read the swing");
                        StartParry(dx);
                    }
                }
                Seen s = IsThreat(ps) ? Seen.Threat : IsOpen(ps) ? Seen.Open
                    // An attack that ended without touching the boss leaves the player in its recovery
                    : IsThreat(was) && playerAttackFrom >= 0f && lastHurtAt < playerAttackFrom ? Seen.Whiff : Seen.None;
                if (s != Seen.None)
                {
                    seen = s;
                    seenState = ps;
                    seenAt = Time.time + Random.Range(ReactMin, ReactMax);
                }
            }
            if (seen != Seen.None && Time.time >= seenAt)
            {
                var s = seen;
                seen = Seen.None;
                // Gone by the time the boss saw it
                if (s != Seen.Whiff && player.CurrentStateType != seenState)
                {
                    return;
                }
                OnSeen(s, dx);
            }
        }

        private void OnSeen(Seen s, float dx)
        {
            bool free = mode == Mode.Idle || mode == Mode.Approach || mode == Mode.Space;
            switch (s)
            {
                case Seen.Threat:
                    if (free)
                    {
                        React(dx);
                    }
                    else if (mode == Mode.Air && Mathf.Abs(dx) < 130f)
                    {
                        AirReact(dx);
                    }
                    else if (mode == Mode.Hurt && counterNext)
                    {
                        // Bounced back by its own parry: the counter coming next goes first
                    }
                    else if (mode == Mode.Hurt && modeTime < HurtCancelAt)
                    {
                        // Seen while still reeling: acts on it as soon as the hurt can be cut
                        seen = s;
                        seenAt = Time.time + HurtCancelAt - modeTime;
                    }
                    else if (mode == Mode.Hurt && !Airborne && Mathf.Abs(dx) < 110f)
                    {
                        // Still in the combo: parry the next hit or break away
                        if (Random.value < 0.5f)
                        {
                            Think("parry out of the hurt");
                            StartParry(dx);
                        }
                        else
                        {
                            Escape(dx, "out of the hurt");
                        }
                    }
                    break;
                case Seen.Open:
                case Seen.Whiff:
                    if (free)
                    {
                        Pursue(dx, s == Seen.Whiff ? "whiff" : seenState.ToString());
                    }
                    break;
            }
        }

        /// <summary>The player has been attacking close by for longer than a reaction time.</summary>
        private bool UnderAttack(PlayerStateType ps, float dist)
        {
            return IsThreat(ps) && dist < 110f && Time.time - playerAttackFrom >= ReactMin;
        }

        /// <summary>An attack seen in the air: roll away or parry, unless an air action is already playing.</summary>
        private void AirReact(float dx)
        {
            if (segment != null || airAction != null)
            {
                return;
            }
            float r = Random.value;
            acted = true;
            if (r < 0.45f)
            {
                Think("air roll away");
                puppet.Facing = dx > 0f ? -1 : 1;
                StartSegment("AirDash");
            }
            else if (r < 0.8f)
            {
                Think("air parry");
                Face(dx);
                StartSegment("AirParry");
            }
            else
            {
                acted = false;
            }
        }

        /// <summary>Goes for an opening at once, with the move that reaches from this far.</summary>
        private bool Pursue(float dx, string why)
        {
            float dist = Mathf.Abs(dx);
            if (dist > PursueRange)
            {
                return false;
            }
            Face(dx);
            Think($"pursue {why} at {dist:F0}");
            if (dist < ComboRange + 10f)
            {
                Combo(0.3f + Random.value * 0.7f);
            }
            else if (dist < DashAttackReach + 30f)
            {
                DashAttack(dist);
            }
            else if (dist < 200f)
            {
                StartAir(Random.value < 0.5f ? JumpAttackPlan(dist) : KickPlan(dist));
            }
            else
            {
                StartApproach(DashAttackReach, Then.DashAttack);
            }
            return true;
        }

        /// <summary>Breaks away from the player: back off, or over the player when a wall is behind.</summary>
        private void Escape(float dx, string why)
        {
            hitStreak = 0;
            int back = dx > 0f ? -1 : 1;
            float r = Random.value;
            if (WallWithin(back, WallCheck) || r >= 0.8f)
            {
                Think($"escape over {why}");
                StartAir(new AirPlan { Name = "JumpOver", Steer = Steer.Over, AirJumpAt = 0.35f, FaceBack = true, After = 0.15f });
            }
            else if (r < 0.45f)
            {
                Think($"escape jump back {why}");
                StartAir(new AirPlan { Name = "JumpBack", Steer = Steer.Away, AirJumpAt = 0.3f, FaceBack = true, After = 0.15f });
            }
            else
            {
                Think($"escape dash back {why}");
                puppet.Facing = back;
                StartMove("Dash", 1f, 0.15f, true);
            }
        }

        private void StartParry(float dx)
        {
            Face(dx);
            SetMode(Mode.Parry);
            puppet.MoveScale = 0f;
            puppet.Play("Parry_1");
            parryStart = Time.time;
            parryRoll = Random.value < AccurateRate;
        }

        /// <summary>Counts a hit taken into the current combo.</summary>
        private void CountHit()
        {
            if (Time.time - lastHurtAt > StreakGap)
            {
                hitStreak = 0;
            }
            hitStreak++;
            lastHurtAt = Time.time;
        }

        /// <summary>When a hurt ends: a long combo taken makes the boss break away, a short one sometimes.</summary>
        private bool EscapeAfterHurt(float dx)
        {
            float chance = hitStreak >= 2 ? 0.75f : 0.2f;
            if (Mathf.Abs(dx) > 150f || Random.value >= chance)
            {
                return false;
            }
            Escape(dx, $"after {hitStreak} hits");
            return true;
        }

        /// <summary>A gap after the boss's own move: short and never the same twice.</summary>
        private static float Rhythm()
        {
            return Random.Range(0.15f, 0.45f);
        }

        private bool WallWithin(int dir, float dist)
        {
            var p = Player.i;
            if (p == null)
            {
                return false;
            }
            var hit = Physics2D.Raycast(new Vector2(transform.position.x, groundY + 24f), new Vector2(dir, 0f), dist, p.solid_layer);
            return hit.collider != null;
        }

        private void Think(string what)
        {
            Plugin.Log.LogInfo($"[HubYi] {Time.time:F2} think: {what}");
        }
    }
}
