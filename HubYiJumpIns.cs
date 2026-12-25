using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using B = NineSolsMemoryPractice.FakePlayer.Button;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Jump ins, the player's and his own. A parry put up at the player's take off is over (0.52 s) before the
    /// slash comes (0.39 to 0.85 s): in two plays (2026-12-25) it met something 2 times of 30 and he was hit out of
    /// it 9 times. And a player standing ready waits for his own jump in and hits him out of it: 17 of 39, where
    /// the run in was hit 16 of 67.
    /// </summary>
    internal partial class HubYi
    {
        // ---- The player's jump in, not met in the air ----

        /// <summary>The answers' shares with the roll ready: under, back; the rest waits for the landing and parries.</summary>
        private const float JumpInUnderRate = 0.5f, JumpInBackRate = 0.2f;

        /// <summary>The parry goes up this long before the player is down, somewhere in between: it holds about 0.35 s, and the
        /// slash comes as he lands or a little later (one before that is read and answered by itself).</summary>
        private const float JumpParryLeadMin = 0f, JumpParryLeadMax = 0.1f;

        /// <summary>A jump lasting longer than this (a second jump, a hover) is waited for no more.</summary>
        private const float JumpParryWait = 1.3f;

        private float jumpParryFrom = -99f;
        private float jumpParryLead;
        private bool jumpParryWaits;

        /// <summary>A jump in on its way: rolled under, rolled back from, or parried as it lands.</summary>
        private void AnswersJumpIn(float dx)
        {
            int back = dx > 0f ? -1 : 1;
            float r = YiRandom.Value;
            if (testGuard.HasValue)
            {
                r = testGuard == Guard.Parry ? 1f : 0f;
            }
            else if (JumpInPicked)
            {
                r = testPick == "jumpin:under" ? 0f : testPick == "jumpin:back" ? JumpInUnderRate : 1f;
            }
            bool rolls = RollCooled || testGuard.HasValue;
            if (rolls && r >= JumpInUnderRate && r < JumpInUnderRate + JumpInBackRate && !RetreatedRecently && !WallWithin(back, 80f))
            {
                Think($"roll back from the jump in at {Mathf.Abs(dx):F0}");
                lastRetreatAt = Time.time;
                puppet.Facing = back;
                StartMove("Dash", 1f, 0.15f, true);
            }
            else if (rolls && r < JumpInUnderRate + JumpInBackRate)
            {
                Think("roll under the jump in");
                RollThrough(dx);
            }
            else if (!rolls && r < 0.5f && !WallWithin(back, 80f))
            {
                StartSpace(dx, "back from the jump in");
                Step(back, StepMax);
            }
            else
            {
                jumpParryFrom = Time.time;
                jumpParryLead = YiRandom.Range(JumpParryLeadMin, JumpParryLeadMax);
                PlayerLanding(Player.i, out float at);
                Think($"waits for the jump in to land, in {at - Time.time:F2}s");
                // A pattern's next beat would go off from the wait
                EndPattern("a jump in");
                ToIdle(JumpParryWait);
                // After ToIdle, as any change of mode ends the wait
                jumpParryWaits = true;
            }
        }

        /// <summary>
        /// Standing for a jump in to land: the landing is predicted again each frame, as the player may steer it or
        /// jump again. What the player does meanwhile is read and answered as ever. True while he waits.
        /// </summary>
        private bool WaitsForJumpIn(Player p, float dx)
        {
            if (!jumpParryWaits)
            {
                return false;
            }
            // The charge comes up during the wait
            if (AvoidsChargedJump(dx))
            {
                return true;
            }
            if (Time.time - jumpParryFrom > JumpParryWait)
            {
                jumpParryWaits = false;
                return false;
            }
            PlayerLanding(p, out float at);
            if (at - Time.time > jumpParryLead)
            {
                return true;
            }
            jumpParryWaits = false;
            if (Mathf.Abs(dx) > SwingReach + 60f)
            {
                // Came down too far off to hit him
                idleFor = 0f;
                return false;
            }
            Think($"parry the jump in as it lands at {Mathf.Abs(dx):F0}");
            StartParry(dx);
            return true;
        }

        /// <summary>Tests: the answer to a jump in is given, neither a retreat nor a meeting jump first.</summary>
        private static bool JumpInPicked => testPick != null && testPick.StartsWith("jumpin:");

        // ---- His own jump in ----

        /// <summary>How often he jumps in all the same at a player standing ready.</summary>
        private const float JumpAtReadyRate = 0.3f;

        /// <summary>Of the jump ins held back, the share that waits a moment instead of going in on the ground.</summary>
        private const float HoldJumpRate = 0.35f;

        /// <summary>On the ground with nothing under way: free to wait for a jump in and slash it.</summary>
        private static bool PlayerReady(Player p)
        {
            return p != null && p.IsOnGround && p.CurrentStateType == PlayerStateType.Normal && !ChargeShows(p);
        }

        /// <summary>
        /// Opens with a jump in, or, at a player ready for it, mostly on the ground: a run in, a dash attack or a
        /// moment's wait first.
        /// </summary>
        private void JumpsIn(AirPlan plan, float dx)
        {
            float dist = Mathf.Abs(dx);
            float r = YiRandom.Value;
            if (!PlayerReady(Player.i) || (testPick != "opener" && r < JumpAtReadyRate))
            {
                StartAir(plan);
                return;
            }
            r = YiRandom.Value;
            if (r < HoldJumpRate)
            {
                StartSpace(dx, "instead of jumping in");
                spaceFor = YiRandom.Range(0.3f, 0.8f);
            }
            else if (r < HoldJumpRate + 0.3f && dist >= DashAttackMin && dist <= DashAttackMax)
            {
                Think($"dash attack instead of jumping in at {dist:F0}");
                DashAttack(dist);
            }
            else
            {
                Think($"run in instead of jumping in at {dist:F0}");
                StartApproach(YiRandom.Range(60f, 80f), Then.Combo);
            }
        }

        // ---- Cases ----

        private static IEnumerable<Case> JumpInCases()
        {
            // A jump in that holds its slash until it has landed. Rolled under, he swings at the landing: a trade is fine
            foreach (var (id, way, says) in new[] { ("parry", "jumpin:parry", "parry the jump in as it lands"), ("under", "jumpin:under", "roll under the jump in"), ("back", "jumpin:back", "roll back from the jump in") })
            {
                yield return new Case { Id = "A-45-" + id, Gap = 130f, Pick = way, Input = JumpInLate, Watch = 2f, Check = r => Need((r.Has("MARK slash"), "no slash"), (r.Has(says), $"no {id}"), (id != "parry" || r.Has("PARRY"), "the parry met nothing"), (r.YiClean || (id == "under" && r.PlayerHit), "Yi hurt")) };
            }
            // Between two beats of a rhythm pattern: the pattern ends, and the parry goes up all the same
            yield return new Case { Id = "A-50", Gap = 130f, Pick = "jumpin:parry", Input = JumpInAtPattern, Watch = 2f, Check = r => Need((r.Has("MARK slash"), "no slash"), (r.Has("waits for the jump in"), "no wait for the landing"), (!r.Has("rhythm Press beat"), "the pattern went on"), (r.Has("parry the jump in as it lands"), "no parry"), (r.YiClean, "Yi hurt")) };
            // His own jump in at a player standing ready: held back, on the ground instead
            yield return new Case { Id = "E-12", Gap = 140f, Free = true, Pick = "opener", Input = OpensWithJump, Watch = 0.4f, Check = r => Need((r.Has("instead of jumping in"), "not held back"), (!r.Has("-> Air"), "jumped in")) };
        }

        /// <summary>The player jumps at Yi and slashes 0 to 0.15 s after landing.</summary>
        private static IEnumerator JumpInLate(HubYi boss, Player player, CaseRun run)
        {
            float Toward() => boss.transform.position.x > player.transform.position.x ? 1f : -1f;
            FakePlayer.Stick(Toward());
            yield return new WaitForSeconds(0.1f);
            yield return FakePlayer.Press(B.Jump, 0.2f);
            float t0 = Time.time;
            while (!player.IsOnGround && Time.time - t0 < 1.5f)
            {
                // Lands in reach, not past him (a parry covers his front only)
                FakePlayer.Stick(Mathf.Abs(boss.transform.position.x - player.transform.position.x) > 85f ? Toward() : 0f);
                yield return null;
            }
            yield return new WaitForSeconds(YiRandom.Range(0f, 0.15f));
            Rec($"MARK slash at {Mathf.Abs(boss.transform.position.x - player.transform.position.x):F0}");
            FakePlayer.Stick(0f);
            yield return FakePlayer.Press(B.Attack);
            yield return new WaitForSeconds(0.3f);
        }

        /// <summary>The same jump in, Yi standing between two beats with the next one due before the landing.</summary>
        private static IEnumerator JumpInAtPattern(HubYi boss, Player player, CaseRun run)
        {
            boss.ToIdle(0f);
            boss.pattern = Pattern.Press;
            boss.patternFrom = Time.time;
            boss.beat = 1;
            boss.beatHitAt = Time.time + 0.75f;
            yield return JumpInLate(boss, player, run);
        }

        private static IEnumerator OpensWithJump(HubYi boss, Player player, CaseRun run)
        {
            float dx = player.transform.position.x - boss.transform.position.x;
            boss.Face(dx);
            boss.JumpsIn(KickPlan(Mathf.Abs(dx)), dx);
            yield return null;
        }
    }
}
