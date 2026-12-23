using UnityEngine;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Rhythm combos, after the bosses' fixed move chains: hits on an even beat the player defends one after
    /// another, each aimed at where the player will be when it lands (slid back by a parry, or landed from a
    /// roll). Yi follows the player's rules, so an accurate parry knocks Yi back 200; the beat after it closes
    /// that gap with a dash instead of being dropped.
    /// - Press (三拍壓制): three swings on an even beat, as Eigong's double cut (0.67 s apart).
    /// - Delay (延遲一閃): a swing, then the held attack released after a varying charge, then two quick swings,
    ///   as Eigong's delayed thrust breaks a beat the player has caught.
    /// - RollPunish (逼滾落點斬): a talisman stuck and blown up (nothing parries it) makes the player roll; the
    ///   strike goes where the roll lands, as Eigong's down attack is followed by the thrust on the roll's end.
    /// </summary>
    internal partial class HubYi
    {
        private enum Pattern { None, Press, Delay, RollPunish }

        // Hit to hit within a pattern
        private const float BeatEvery = 0.6f;
        // From the start of a move to its hit: a swing (the player's swing hits 0.10 s in), the recorded dash
        // attack (Attack1 at 0.25 s of 0.6), a dash (0.46 s) and the swing after it
        private const float SwingLead = 0.1f;
        private const float DashAttackLead = 0.35f;
        private const float DashAttackDistance = 100.5f;
        private const float DashDistance = 102f;
        // A swing hits from up to SwingReach; a run in stops at SwingStand. The swing itself moves only as its
        // clip does (6-7), as the player's
        private const float SwingStand = ComboRange * 0.7f;
        private const float SwingReach = ComboRange + 5f;
        // The run's start up to full speed, roughly
        private const float RunStartLead = 0.08f;
        // The dash attack (a roll into Attack1, 100 long) is kept near its recorded length: 0.8-1.1 of it, so
        // it is used from 95 to 160; a dash (102) likewise, then the rest is closed again
        private const float DashAttackMin = 95f;
        private const float DashAttackMax = 160f;
        private const float MoveScaleMin = 0.8f;
        private const float MoveScaleMax = 1.1f;
        private const float DashTime = 0.46f;
        // Further than this a queued swing is given up
        private const float CloseInMax = 320f;
        // The player's roll (fight records: the Roll state lasts 0.22-0.28 s; MoveAnalyzer: dash 85-102)
        private const float PlayerRollTime = 0.25f;
        private const float PlayerRollDistance = 95f;
        private const float PatternGapMin = 4f;
        private const float PatternGapMax = 7f;
        // A beat this late (the boss was kept busy) ends the pattern
        private const float BeatLate = 0.8f;

        private Pattern pattern;
        private int beat;
        // When the next beat's hit is to land; below 0: as soon as the boss can move again
        private float beatHitAt;
        private float patternFrom;
        private float patternReadyAt;
        private int chargeTries;
        // Close ins for the swing at the head of the queue, so a player who keeps going away is not chased forever
        private int closeIns;
        // After the delayed charged attack, the two quick swings
        private bool delayFollow;
        private bool patternFooLanded;
        private float playerRollAt = -9f;
        private float playerRollLandX;

        private bool InPattern => pattern != Pattern.None;

        /// <summary>From Decide: now and then, from close enough, a pattern starts instead of a single move.</summary>
        private bool TryStartPattern(float dx)
        {
            float dist = Mathf.Abs(dx);
            if (Time.time < patternReadyAt || dist > 170f || Random.value > 0.4f)
            {
                return false;
            }
            float r = Random.value;
            Pattern p;
            if (CanFoo && dist < 110f && r < 0.25f)
            {
                p = Pattern.RollPunish;
            }
            else
            {
                p = Random.value < 0.6f ? Pattern.Press : Pattern.Delay;
            }
            StartPattern(p);
            return true;
        }

        private void StartPattern(Pattern p)
        {
            pattern = p;
            beat = 0;
            beatHitAt = -1f;
            patternFrom = Time.time;
            chargeTries = 0;
            patternFooLanded = false;
            delayFollow = false;
            Think($"rhythm {p} starts");
            var pl = Player.i;
            if (pl != null)
            {
                PatternTick(pl.transform.position.x - transform.position.x);
            }
        }

        private void EndPattern(string why)
        {
            if (!InPattern)
            {
                return;
            }
            Think($"rhythm {pattern} ends: {why}");
            pattern = Pattern.None;
            patternReadyAt = Time.time + Random.Range(PatternGapMin, PatternGapMax);
        }

        /// <summary>Called by Sense on every new player state: a roll's landing is noted for the predictions.</summary>
        private void NoteRoll(Player p, PlayerStateType ps)
        {
            if (ps != PlayerStateType.Roll)
            {
                return;
            }
            playerRollAt = Time.time;
            float dir = p.Facing == Facings.Right ? 1f : -1f;
            playerRollLandX = ClampToArena(p.transform.position.x + dir * PlayerRollDistance);
        }

        private static float ClampToArena(float x)
        {
            return YiArena.HasBounds ? Mathf.Clamp(x, YiArena.MinX + BodyHalfWidth, YiArena.MaxX - BodyHalfWidth) : x;
        }

        /// <summary>
        /// Where the player will be in lead seconds: the landing of a roll the boss has seen (a reaction time
        /// after it started), else carried on at the present speed (the slide of a parry, a run).
        /// </summary>
        private float PredictPlayerX(float lead)
        {
            var p = Player.i;
            float x = p.transform.position.x;
            float sinceRoll = Time.time - playerRollAt;
            if (sinceRoll >= ReactMin && sinceRoll < PlayerRollTime + 0.15f)
            {
                return playerRollLandX;
            }
            return ClampToArena(x + Mathf.Clamp(p.Velocity.x, -250f, 250f) * Mathf.Min(lead, 0.4f));
        }

        /// <summary>The time from a beat's start to its hit, for a hit that has this far to go (as CloseIn goes).</summary>
        private static float LeadFor(float gap)
        {
            if (gap <= SwingReach)
            {
                return SwingLead;
            }
            if (gap < DashAttackMin)
            {
                return RunStartLead + (gap - SwingStand - 5f) / RunSpeed + SwingLead;
            }
            if (gap <= DashAttackMax)
            {
                return DashAttackLead;
            }
            return DashTime + LeadFor(gap - DashDistance * DashScale(gap));
        }

        private static float DashScale(float gap)
        {
            return Mathf.Clamp((gap - 110f) / DashDistance, MoveScaleMin, MoveScaleMax);
        }

        /// <summary>
        /// Before the swing at the head of the queue: when the player is out of its reach, closes in the way the
        /// player does (a short run, the dash attack, or a dash), the queue going on after it. False: swing now.
        /// </summary>
        private bool CloseIn()
        {
            var p = Player.i;
            if (p == null)
            {
                return false;
            }
            float x = transform.position.x;
            float target = PredictPlayerX(SwingLead);
            float gap = Mathf.Abs(target - x);
            Face(target - x);
            if (gap <= SwingReach || closeIns >= 3)
            {
                return false;
            }
            closeIns++;
            if (gap > CloseInMax)
            {
                Think($"swings dropped: player at {gap:F0}");
                queue.Clear();
                ToIdle(Rhythm());
                return true;
            }
            if (gap < DashAttackMin)
            {
                Think($"run in {gap:F0} for {queue.Peek()}");
                StartApproach(SwingStand + 5f, Then.Queue);
                return true;
            }
            if (gap <= DashAttackMax)
            {
                // The dash attack's own Attack1 takes the place of the swing waiting
                Think($"dash attack in {gap:F0} for {queue.Peek()}");
                queue.Dequeue();
                var rest = queue.ToArray();
                StartMove("DashAttack", Mathf.Clamp((gap - SwingStand) / DashAttackDistance, MoveScaleMin, MoveScaleMax), 0.3f);
                foreach (var c in rest)
                {
                    queue.Enqueue(c);
                }
                return true;
            }
            Think($"dash in {gap:F0} for {queue.Peek()}");
            var all = queue.ToArray();
            StartMove("Dash", DashScale(gap), 0.1f);
            foreach (var c in all)
            {
                queue.Enqueue(c);
            }
            return true;
        }

        /// <summary>
        /// The pattern's turn while the boss stands between beats: waits for the moment that lands the hit on the
        /// beat, then starts the move that reaches where the player will be.
        /// </summary>
        private void PatternTick(float dx)
        {
            var p = Player.i;
            if (p == null)
            {
                EndPattern("no player");
                return;
            }
            Face(dx);
            string clip = BeatClip();
            if (clip == null)
            {
                EndPattern("done");
                ToIdle(Rhythm());
                return;
            }
            float x = transform.position.x;
            float lead = LeadFor(Mathf.Abs(PredictPlayerX(SwingLead) - x));
            float target = PredictPlayerX(lead);
            lead = LeadFor(Mathf.Abs(target - x));
            if (beatHitAt < 0f)
            {
                // First beat, or the first after a knock back: at once, with a breath after the knock back
                beatHitAt = Time.time + lead + (beat > 0 ? 0.1f : 0f);
            }
            if (Time.time > beatHitAt + BeatLate)
            {
                EndPattern($"beat {beat} came {Time.time - beatHitAt:F2}s late");
                ToIdle(Rhythm());
                return;
            }
            if (pattern == Pattern.RollPunish && beat == 1 && playerRollAt > patternFrom)
            {
                // The strike meets the roll's end, when its invincibility is over
                beatHitAt = Mathf.Max(beatHitAt, playerRollAt + PlayerRollTime + 0.05f);
            }
            if (Time.time < beatHitAt - lead)
            {
                return;
            }
            float gap = Mathf.Abs(target - x);
            if (gap > CloseInMax)
            {
                EndPattern($"player out of reach at {gap:F0}");
                Pursue(dx, "out of the pattern");
                return;
            }
            Think($"rhythm {pattern} beat {beat} {clip} target {target - x:F0} (player at {p.transform.position.x - x:F0}) lead {lead:F2}");
            LaunchBeat(clip, target);
            // The talisman takes as long as its charge: the strike after it is timed from its end
            beatHitAt = clip == "Foo" ? -1f : Time.time + lead + BeatEvery;
        }

        /// <summary>The move of the coming beat, or null when the pattern is over.</summary>
        private string BeatClip()
        {
            switch (pattern)
            {
                case Pattern.Press:
                    return beat < 3 ? new[] { "Attack1", "Attack2", "Attack3" }[beat] : null;
                case Pattern.Delay:
                    return beat == 0 ? "Attack1" : beat <= 2 ? "Charge" : null;
                case Pattern.RollPunish:
                    if (beat == 0)
                    {
                        return CanFoo ? "Foo" : null;
                    }
                    return beat == 1 && patternFooLanded ? "Attack1" : null;
            }
            return null;
        }

        private void LaunchBeat(string clip, float target)
        {
            float x = transform.position.x;
            float gap = Mathf.Abs(target - x);
            Face(target - x);
            beat++;
            if (clip == "Foo")
            {
                StartFoo(false, Mathf.Clamp((int)chi, 1, 3));
                return;
            }
            if (clip == "Charge")
            {
                // The held attack does not step in: from too far the beat is a swing that closes in, and the
                // charge comes on the next one
                if (gap > ComboRange + 10f && chargeTries < 1)
                {
                    chargeTries++;
                    beat--;
                    clip = "Attack2";
                }
                else
                {
                    delayFollow = true;
                    StartCharge(false);
                    // A charge held for a different time each round, past the full glow
                    chargeRelease = ChargedAt + Random.Range(0.1f, 0.9f);
                    EndPattern("charging");
                    return;
                }
            }
            bool last = BeatClipAfter() == null;
            queue.Clear();
            queue.Enqueue(clip);
            if (pattern == Pattern.RollPunish)
            {
                // The strike on the landing goes on into the whole combo
                queue.Enqueue("Attack2");
                queue.Enqueue("Attack3");
            }
            closeIns = 0;
            NextAttack();
            if (last)
            {
                EndPattern("last beat");
            }
        }

        /// <summary>The move of the beat after the one being started (beat already counted).</summary>
        private string BeatClipAfter()
        {
            return BeatClip();
        }

        /// <summary>Test hook: starts a pattern by name.</summary>
        internal void DemoPattern(string name)
        {
            patternReadyAt = 0f;
            if (name == "RollPunish")
            {
                chi = Mathf.Max(chi, 2f);
            }
            StartPattern(name == "Press" ? Pattern.Press : name == "Delay" ? Pattern.Delay : Pattern.RollPunish);
        }

        internal string PatternName => pattern.ToString();
    }
}
