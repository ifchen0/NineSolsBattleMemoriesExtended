using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using B = NineSolsMemoryPractice.FakePlayer.Button;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// A jump in with the player's charge held through it. It was answered as any jump: the landing waited for to be
    /// parried, or met in the air with a slash, and the big sword goes through both (play 2026-12-25: 3 of 8 slashes).
    /// </summary>
    internal partial class HubYi
    {
        /// <summary>The slash is let go this long after the landing at most: a charge full by then counts.</summary>
        private const float ChargedLandingSlack = 0.25f;

        /// <summary>From this close the roll under ends behind the player.</summary>
        private const float ChargedUnderMax = 125f;

        /// <summary>Backing away from a full charge with the roll not ready: rolled as soon as it is, until then.</summary>
        private float rollAwayUntil = -99f;

        /// <summary>The player is in the air with a charge that will be full by the time it is down.</summary>
        private bool ChargedJump(Player p)
        {
            if (p == null || p.IsOnGround || !ChargePickFree || testGuard.HasValue || forceMeet || !ChargeShows(p))
            {
                return false;
            }
            PlayerLanding(p, out float at);
            return ChargeFullIn(p) < Mathf.Max(0f, at - Time.time) + ChargedLandingSlack;
        }

        /// <summary>
        /// The way out of a jump in with the charge: a roll back, a roll under it from close, or a run back until the
        /// roll is ready. False when it is no such jump, or there is nowhere to go.
        /// </summary>
        private bool AvoidsChargedJump(float dx)
        {
            if (Airborne || !ChargedJump(Player.i))
            {
                return false;
            }
            float dist = Mathf.Abs(dx);
            bool wall = WallWithin(dx > 0f ? -1 : 1, 80f);
            var ways = new List<string>();
            // From close the slash still reaches past a roll back (test A-56-close: 3 of 6; the roll under: 1 of 8)
            if (RollCooled && !wall && dist >= ChargedUnderMax)
            {
                ways.Add("back");
            }
            if (RollCooled && (dist < ChargedUnderMax || wall))
            {
                ways.Add("through");
            }
            if (!wall)
            {
                ways.Add("clear");
            }
            if (forceBreak != null)
            {
                ways.RemoveAll(w => w != forceBreak);
            }
            if (ways.Count == 0)
            {
                return false;
            }
            string way = ways[YiRandom.Range(0, ways.Count)];
            if (InPattern)
            {
                EndPattern("a jump in with the charge");
            }
            queue.Clear();
            jumpParryWaits = false;
            meetChargeAt = Time.time;
            Think($"{way} from the jump in with the charge at {dist:F0}");
            switch (way)
            {
                case "back":
                    BackOff(dx, "the charged jump", false);
                    break;
                case "through":
                    RollThrough(dx);
                    break;
                default:
                    GetsClear(dist, dx, ChargeSafe);
                    rollAwayUntil = Time.time + 0.8f;
                    break;
            }
            return true;
        }

        /// <summary>From the spacing step: the roll away from the full charge, held up by its cooldown until now.</summary>
        private bool RollsAwayWhenReady(float dist, float dx)
        {
            if (Time.time >= rollAwayUntil || !RollCooled || !InChargeReach(dist) || WallWithin(dx > 0f ? -1 : 1, 80f))
            {
                return false;
            }
            rollAwayUntil = -99f;
            if (dist < ChargedUnderMax && !Player.i.IsOnGround)
            {
                Think($"roll under the charged jump, the roll ready, at {dist:F0}");
                RollThrough(dx);
                return true;
            }
            BackOff(dx, "the full charge, the roll ready", false);
            return true;
        }

        // ---- Cases ----

        private static IEnumerable<Case> ChargedJumpCases()
        {
            // The charge carried in by a jump, let go in the air or up to 0.1 s after the landing; as he picks, and each way
            foreach (var (id, way, gap) in new[] { ("", (string)null, 250f), ("-back", "back", 250f), ("-close", null, 135f), ("-through", "through", 135f), ("-clear", "clear", 250f) })
            {
                yield return new Case { Id = "A-56" + id, Gap = gap, Pick = "meet", Break = way, NoPursue = true, Setup = ChargeHeldOn, Input = JumpsInCharged, Watch = 1.8f, Check = r => Need((r.Has("MARK slash"), "no slash"), (r.Has("from the jump in with the charge"), "taken for a plain jump"), (r.YiClean, "Yi hurt")) };
            }
            // Caught up with by a jump, his roll on its cooldown: as he picks, and each way
            foreach (var (id, way) in new[] { ("", (string)null), ("-alone", "jump:alone"), ("-away", "jump:roll away"), ("-in", "jump:roll back in") })
            {
                yield return new Case { Id = "A-57" + id, Gap = 250f, Pick = "meet", Break = way, NoPursue = true, Setup = ChargeHeldOn, Input = LandsCharged, Watch = 1.6f, Check = r => Need((r.Has("MARK slash"), "no slash"), (r.Has("jump back clear"), "ran"), (r.YiClean, "Yi hurt")) };
            }
        }

        /// <summary>As in play: the player jumps after him with the full charge and lets it go within 0.12 s of the landing.</summary>
        private static IEnumerator LandsCharged(HubYi boss, Player player, CaseRun run)
        {
            float Toward() => boss.transform.position.x > player.transform.position.x ? 1f : -1f;
            standStill = true;
            FakePlayer.Stick(1f);
            yield return new WaitForSeconds(0.25f);
            boss.StartCoroutine(FakePlayer.Press(B.Jump, 0.25f));
            float jumped = Time.time, waitJump = YiRandom.Range(0.3f, 0.75f);
            yield return new WaitForSeconds(0.1f);
            while (Time.time - jumped < waitJump && !player.IsOnGround)
            {
                yield return null;
            }
            // Out of his roll back, which is still cooling down, as the player comes down with the charge
            float d = YiRandom.Range(110f, 156f);
            boss.transform.position = new Vector3(player.transform.position.x + d, boss.groundY, boss.transform.position.z);
            boss.seen = Read.None;
            boss.chargeNoted = true;
            boss.jumpNoted = true;
            boss.lastRetreatAt = Time.time - 0.6f;
            boss.yiRollReadyAt = Time.time + YiRandom.Range(0.15f, 0.4f);
            boss.meetChargeAt = -99f;
            standStill = false;
            boss.ToIdle(0f);
            boss.GetsClear(d, -d, ChargeSafe);
            float t0 = Time.time, letGo = YiRandom.Range(0f, 0.12f), down = -1f;
            while (Time.time - t0 < 0.8f && (down < 0f || Time.time - down < letGo || Time.time - t0 < 0.12f))
            {
                if (down < 0f && player.IsOnGround)
                {
                    down = Time.time;
                }
                FakePlayer.Stick(Mathf.Abs(boss.transform.position.x - player.transform.position.x) > 60f ? Toward() : 0f);
                yield return null;
            }
            Rec($"MARK slash from {d:F0} at {Mathf.Abs(boss.transform.position.x - player.transform.position.x):F0}");
            FakePlayer.Stick(0f);
            FakePlayer.Set(B.Attack, false);
            yield return new WaitForSeconds(0.4f);
        }

        /// <summary>As in play: Yi, just out of a roll back, decides on the jump a reaction time after the take off.</summary>
        private static IEnumerator JumpsInCharged(HubYi boss, Player player, CaseRun run)
        {
            float Toward() => boss.transform.position.x > player.transform.position.x ? 1f : -1f;
            standStill = true;
            FakePlayer.Stick(Toward());
            yield return new WaitForSeconds(0.1f);
            boss.StartCoroutine(FakePlayer.Press(B.Jump, 0.25f));
            yield return new WaitForSeconds(YiRandom.Range(ReactMin, ReactMax));
            standStill = false;
            boss.seen = Read.None;
            boss.chargeNoted = true;
            boss.jumpNoted = true;
            boss.lastRetreatAt = Time.time - 0.6f;
            boss.yiRollReadyAt = forceBreak == "back" || forceBreak == "through" ? 0f : Time.time + YiRandom.Range(0f, 0.6f);
            boss.ToIdle(0f);
            boss.Answer(Read.JumpIn, player.transform.position.x - boss.transform.position.x);
            float t0 = Time.time, letGo = YiRandom.Range(0.2f, 0.6f), landed = -1f;
            while (Time.time - t0 < letGo && (landed < 0f || Time.time - landed < 0.1f))
            {
                if (player.IsOnGround && landed < 0f)
                {
                    landed = Time.time;
                }
                FakePlayer.Stick(Mathf.Abs(boss.transform.position.x - player.transform.position.x) > 60f ? Toward() : 0f);
                yield return null;
            }
            Rec($"MARK slash {(player.IsOnGround ? "landed" : "in the air")} at {Mathf.Abs(boss.transform.position.x - player.transform.position.x):F0}");
            FakePlayer.Stick(0f);
            FakePlayer.Set(B.Attack, false);
            yield return new WaitForSeconds(0.4f);
        }
    }
}
