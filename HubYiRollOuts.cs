using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Three habits a player waited for (play 2026-12-25, 15 fights): the attack out of every roll through (54 times:
    /// 12 hits, 21 parried or blocked, 8 of 18 stuck talismans right after it), the run in after a blocked swing with
    /// the player pushed out of reach (27 times: 1 hit), and the run in for a swing at a charge that is full first.
    /// </summary>
    internal partial class HubYi
    {
        // What follows a roll through, by weight. The attack is about half; the palm, which no parry stops, only with
        // the chi for it; the parry stops no palm, so it is seldom held up at a player who can throw one
        private const float OutAttackWeight = 5f, OutPalmWeight = 2f, OutParryWeight = 2f, OutParryPalmWeight = 0.5f, OutJumpWeight = 1f, OutOverWeight = 1f, OutSpaceWeight = 1.5f;

        /// <summary>From further than this the roll ended clear of the player, and there is nothing to get away from.</summary>
        private const float RollOutRange = 130f;

        /// <summary>How often he goes on after a player pushed out of reach by a swing it blocked or parried.</summary>
        private const float ChaseBlockedRate = 0.25f;

        private static string PickWeighted(List<(string way, float w)> ways)
        {
            float r = YiRandom.Value * ways.Sum(x => x.w);
            foreach (var (way, w) in ways)
            {
                if (r < w)
                {
                    return way;
                }
                r -= w;
            }
            return ways[0].way;
        }

        /// <summary>What to do out of a roll through; "attack" goes on as before.</summary>
        private string PickRollOut(float dist, float dx)
        {
            int back = dx > 0f ? -1 : 1;
            var ways = new List<(string way, float w)> { ("attack", OutAttackWeight) };
            if (CanFoo && dist > 30f && dist < PalmFrom)
            {
                ways.Add(("palm", OutPalmWeight));
            }
            // A charge still held: hit from behind now. Waiting beside it, or a parry, is what the slash is held for (test A-37)
            if (ChargeShows(Player.i))
            {
                return PickWeighted(ways);
            }
            ways.Add(("parry", PalmPossible(dist) ? OutParryPalmWeight : OutParryWeight));
            if (dist < 100f)
            {
                ways.Add(("jump over", OutOverWeight));
            }
            if (!WallWithin(back, 80f))
            {
                ways.Add(("space", OutSpaceWeight));
                if (!RetreatedRecently)
                {
                    ways.Add(("jump back", OutJumpWeight));
                }
            }
            return PickWeighted(ways);
        }

        /// <summary>
        /// At the end of a roll through: something else than the attack, about half the time. False: the attack.
        /// </summary>
        private bool RollsOutOtherwise(float dx)
        {
            float dist = Mathf.Abs(dx);
            // Tests: "rollout:way" that way
            bool forced = testPick != null && testPick.StartsWith("rollout:");
            if (Airborne || dist >= RollOutRange || PlayerDown(Player.i) || ArrowsChasing || healAfterEscape || testGuard.HasValue || (testPick != null && !forced))
            {
                return false;
            }
            string way = forced ? testPick.Substring(8) : PickRollOut(dist, dx);
            if (way == "attack")
            {
                return false;
            }
            Think($"{way} out of the roll at {dist:F0}");
            Face(dx);
            Leaves(way, dx);
            return true;
        }

        private void Leaves(string way, float dx)
        {
            switch (way)
            {
                case "palm":
                    StartFoo(false, PickFooLevel());
                    break;
                case "parry":
                    StartParry(dx);
                    break;
                case "jump over":
                    StartAir(new AirPlan { Name = "JumpOver", Steer = Steer.Over, AirJumpAt = 0.35f, FaceBack = true, After = 0.15f });
                    break;
                case "jump back":
                    lastRetreatAt = Time.time;
                    StartAir(new AirPlan { Name = "JumpBack", Steer = Steer.Away, AirJumpAt = 0.3f, FaceBack = true, After = 0.15f });
                    break;
                default:
                    StartSpace(dx, "for the player's move");
                    break;
            }
        }

        /// <summary>
        /// The last swing blocked or parried, and the player pushed out of the next one's reach: mostly not run after,
        /// as the player stands ready for it. A rhythm pattern keeps its beats.
        /// </summary>
        private bool LetsBlockedGo(float dx)
        {
            float dist = Mathf.Abs(dx);
            bool forced = testPick == "letgo";
            if (InPattern || Airborne || testGuard.HasValue || (testPick != null && !forced)
                || (Time.time - lastBlockedAt >= ComboBlockedFor && Time.time - lastParriedAt >= ParriedSwingFor)
                || (!forced && YiRandom.Value < ChaseBlockedRate))
            {
                return false;
            }
            var ways = new List<(string way, float w)> { ("space", 3f), ("parry", PalmPossible(dist) ? 0.5f : 2f) };
            if (!RetreatedRecently && !WallWithin(dx > 0f ? -1 : 1, 80f))
            {
                ways.Add(("jump back", 1f));
            }
            string way = PickWeighted(ways);
            queue.Clear();
            Think($"lets the player go after the blocked swing at {dist:F0}: {way}");
            Leaves(way, dx);
            return true;
        }

        /// <summary>
        /// A run in for a hit from the goal comes too late for the charge glowing: a player running away with it makes
        /// the run longer than the gap tells.
        /// </summary>
        private bool ChargeBeatsRun(float dist, float dx, float goal)
        {
            var p = Player.i;
            if (p == null || !ChargePickFree || HoldFull || dist >= ChargeSafe || !ChargeShows(p))
            {
                return false;
            }
            float away = Mathf.Max(0f, Mathf.Sign(dx) * p.Velocity.x);
            float run = dist > goal ? (dist - goal) / Mathf.Max(40f, RunSpeed - away) + LeadFor(goal) : LeadFor(dist);
            return run > ChargeFullIn(p) + ChargeRace;
        }

        /// <summary>The swings waiting dropped for a charge that will be full before they land, and the charge answered.</summary>
        private void StopsSwings(float dist, float dx)
        {
            queue.Clear();
            if (InPattern)
            {
                EndPattern("the charge is full first");
            }
            Think($"stops at {dist:F0} for the full charge, a swing on its way");
            string way = PickFull(dist, dx);
            if (way == "swing")
            {
                // Nothing else open, and a swing out of reach only runs in again
                way = WallWithin(dx > 0f ? -1 : 1, 80f) ? "over" : "clear";
            }
            BreakCharge(dist, dx, way);
        }

        // ---- Cases ----

        private static IEnumerable<Case> RollOutCases()
        {
            yield return new Case { Id = "A-53", Gap = 60f, YiChi = 2, NoPursue = true, Pick = "draws", Input = DrawsRollOut, Watch = 0.5f, Check = r => Need((r.Has("MARK attack share"), "not drawn"), (!r.Has("MARK attack share off"), "the attack too often or too seldom"), (!r.Has("MARK never"), "a way never taken")) };
            foreach (var (id, way, chi) in new[] { ("palm", "palm", 1), ("parry", "parry", 0), ("back", "jump back", 0), ("over", "jump over", 0), ("space", "space", 0) })
            {
                yield return new Case { Id = "A-53-" + id, Gap = 50f, YiChi = chi, NoPursue = true, Endure = true, Pick = "rollout:" + way, Input = RollsThrough, Watch = 0.9f, Check = r => Need((r.Has(way + " out of the roll"), "not done"), (!r.Has("attack from behind") && !r.Has("attack ahead"), "attacked all the same")) };
            }
            yield return new Case { Id = "A-54", Gap = 60f, NoPursue = true, Pick = "letgo", Input = PushedOut, Watch = 1f, Check = r => Need((r.Has("MARK pushed"), "no swing"), (r.Has("lets the player go"), "not let go"), (!r.Between("-> Attack", "MARK pushed", "run in"), "ran in")) };
            // The charge full with the player just out of a swing's reach; coming up during the run in
            yield return new Case { Id = "A-55", Gap = 88f, NoPursue = true, Setup = ChargeHeld, Input = SwingsAtCharge, Watch = 2.2f, Check = r => Need((r.Has("for the full charge, a swing"), "did not stop"), (!r.Between("stops at", "MARK slash", "run in"), "ran in"), (r.YiClean, "Yi hurt")) };
            yield return new Case { Id = "A-55-run", Gap = 145f, NoPursue = true, Setup = ChargeHeld, Input = RunsInForSwing, Watch = 2.2f, Check = r => Need((r.Has("for the full charge, a swing"), "did not stop"), (r.YiClean, "Yi hurt")) };
        }

        /// <summary>What he picks out of a roll, many times over.</summary>
        private static IEnumerator DrawsRollOut(HubYi boss, Player player, CaseRun run)
        {
            foreach (int chi in new[] { 0, 2 })
            {
                boss.chi = chi;
                var counts = new Dictionary<string, int>();
                const int draws = 1000;
                for (int i = 0; i < draws; i++)
                {
                    string way = boss.PickRollOut(60f, player.transform.position.x - boss.transform.position.x);
                    counts[way] = counts.TryGetValue(way, out int n) ? n + 1 : 1;
                }
                float share = (counts.TryGetValue("attack", out int a) ? a : 0) / (float)draws;
                Rec($"MARK attack share {(share > 0.6f || share < 0.35f ? "off" : "fits")} with chi {chi}: " + string.Join(", ", counts.Select(x => $"{x.Key} {x.Value / (float)draws:P0}")));
                foreach (string way in new[] { "parry", "jump back", "jump over", "space" }.Where(w => !counts.ContainsKey(w)).Concat(chi > 0 && !counts.ContainsKey("palm") ? new[] { "palm" } : new string[0]))
                {
                    Rec($"MARK never {way}");
                }
            }
            yield return null;
        }

        private static IEnumerator RollsThrough(HubYi boss, Player player, CaseRun run)
        {
            boss.RollThrough(player.transform.position.x - boss.transform.position.x);
            yield return new WaitForSeconds(0.6f);
        }

        /// <summary>Yi's combo, its first swing noted as blocked and the player pushed out of the next one's reach.</summary>
        private static IEnumerator PushedOut(HubYi boss, Player player, CaseRun run)
        {
            boss.Face(player.transform.position.x - boss.transform.position.x);
            boss.Combo(1f);
            int left = boss.queue.Count;
            for (float t0 = Time.time; boss.mode == Mode.Attack && boss.queue.Count == left && Time.time - t0 < 1.2f; )
            {
                boss.landedAt = -99f;
                boss.lastBlockedAt = Time.time;
                boss.transform.position = new Vector3(player.transform.position.x + 88f, boss.groundY, boss.transform.position.z);
                yield return null;
            }
            Rec("MARK pushed");
            yield return new WaitForSeconds(0.3f);
        }

        /// <summary>A run in for the swings waiting, begun inside the distance the older stop looks at.</summary>
        private static IEnumerator RunsInForSwing(HubYi boss, Player player, CaseRun run)
        {
            boss.queue.Clear();
            boss.queue.Enqueue("Attack1");
            boss.queue.Enqueue("Attack2");
            boss.StartApproach(SwingStand + 5f, Then.Queue);
            yield return SlashMark(boss, player, run);
        }
    }
}
