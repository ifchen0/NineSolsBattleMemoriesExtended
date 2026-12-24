using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using B = NineSolsMemoryPractice.FakePlayer.Button;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Test only (phase "bot", or "bot=skilled" / "bot=random", "botsec=N" for the seconds of each style): the
    /// player is played by a bot through the virtual pad against Yi's full AI, to cover by numbers the action
    /// chains no prediction or recording reaches. After each action the bot picks the next one among those the
    /// player's rules allow at that moment (roll cooldown, one air jump and one air roll a jump, a held charge
    /// rules out swings), at a random delay, so chains like roll + palm at 0.22 s come up as well as clumsy ones.
    /// - skilled: weighted toward how good players play (a charge held early and let go in reach, rolls and hops
    ///   to close in, a lot of time in the air with air jumps, air rolls and drifting, swings only up close).
    /// - random: every legal action alike, to find what Yi has no answer for.
    /// - tank: as skilled, with Yi's health kept high (he trades hits on 無懼玉 there).
    /// - kite: as skilled, keeping away from Yi (the charge and the arrow from range), for the sniping.
    /// "piercing" in the test items puts 穿雲箭 in hand for the run.
    /// Logs "[Bot] act" per action and "[Bot] STUCK" when Yi stays in one mode too long; health is topped up on
    /// both sides so the play goes on (Yi kept at full strength, never killed).
    /// </summary>
    internal partial class HubYi
    {
        private sealed class BotState
        {
            internal bool Ground, Holding, Full, CanRoll, CanAirJump;
            internal float Dx, Dy, Dist, Chi;
            internal int Toward;
            internal string Last = "";
        }

        private static IEnumerator PlayerBotTest(HubYi boss, Player player, PlayerParryState parry)
        {
            Plugin.Log.LogInfo("[HubYi] ===== test phase bot");
            var items = TestOnly.Split(',').Select(x => x.Trim()).ToList();
            string item = items.First(x => x.StartsWith("bot") && !x.StartsWith("botsec"));
            var styles = item.Contains("=") ? item.Substring(item.IndexOf('=') + 1).Split('|') : new[] { "skilled", "random" };
            float seconds = 90f;
            var sec = items.FirstOrDefault(x => x.StartsWith("botsec="));
            if (sec != null && float.TryParse(sec.Substring(7), out float s))
            {
                seconds = s;
            }
            bool oldAuto = parry != null && parry.AutoParry;
            if (parry != null)
            {
                parry.AutoParry = false;
            }
            FakePlayer.Attach();
            var home = player.transform.position;
            // "piercing": 穿雲箭 in hand for the whole run (the counter stance Yi takes for it)
            var weapons = player.weaponDataCollection;
            var savedWeapon = weapons != null ? weapons.current : null;
            if (items.Contains("piercing") && weapons != null)
            {
                var piercing = weapons.currentAcquiredList.FirstOrDefault(w => w != null && w.name.Contains("穿雲"));
                if (piercing != null)
                {
                    weapons.SetCurrent(piercing);
                }
            }
            try
            {
                foreach (var style in styles)
                {
                    if (Current != boss)
                    {
                        yield break;
                    }
                    ReleaseAll();
                    boss.EndPattern("bot reset");
                    boss.ToIdle(0.3f);
                    player.health.GainFull();
                    player.chiContainer.GainFull();
                    // "tank": played as skilled with Yi's health high, where he trades on 無懼玉
                    float hpFloor = style == "tank" ? 0.75f : 0.35f;
                    boss.hp = MaxHp * (style == "tank" ? 0.8f : 0.45f);
                    player.transform.position = home;
                    boss.transform.position = new Vector3(home.x + 250f, boss.groundY, boss.transform.position.z);
                    yield return new WaitForSeconds(0.5f);
                    Plugin.Log.LogInfo($"[Bot] ===== style {style} for {seconds:F0}s");
                    float t0 = Time.time;
                    var keeper = boss.StartCoroutine(BotKeeper(boss, player, () => Time.time - t0 < seconds, hpFloor));
                    var st = new BotState();
                    int acts = 0;
                    while (Current == boss && Time.time - t0 < seconds)
                    {
                        BotRead(boss, player, st);
                        var chains = style == "kite" ? KiteChains : BotChains;
                        float chainRate = style == "kite" ? ChainRateKite : style != "random" ? ChainRateSkilled : ChainRateRandom;
                        string tpl = YiRandom.Value < chainRate ? chains[YiRandom.Range(0, chains.Length)] : null;
                        // A chain whose first step the rules rule out now (no roll yet, a charge already held) is
                        // not started
                        if (tpl != null && BotAction(boss, player, st, tpl.Split(' ')[0].Split('@')[0]) == null)
                        {
                            tpl = null;
                        }
                        if (tpl != null)
                        {
                            int[] count = { 0 };
                            yield return BotChain(boss, player, st, tpl, count);
                            acts += count[0];
                        }
                        else if (st.Chi >= 1f && boss.TalismanOnMe && YiRandom.Value < 0.5f)
                        {
                            // The talisman on Yi: set off now and then, at a random level
                            yield return BotStep(boss, player, st, "detonate", "");
                            acts++;
                        }
                        else
                        {
                            BotRead(boss, player, st);
                            var (name, run) = BotPick(player, st, style);
                            acts++;
                            LogAct(boss, player, st, name, "");
                            st.Last = name;
                            yield return run;
                        }
                        float gap = style != "random" ? YiRandom.Range(0f, 0.25f) : YiRandom.Range(0f, 0.4f);
                        float g0 = Time.time;
                        while (Time.time - g0 < gap)
                        {
                            yield return null;
                        }
                    }
                    boss.StopCoroutine(keeper);
                    ReleaseAll();
                    Plugin.Log.LogInfo($"[Bot] ===== style {style} done: {acts} actions");
                }
            }
            finally
            {
                ReleaseAll();
                FakePlayer.Detach();
                if (savedWeapon != null)
                {
                    weapons.SetCurrent(savedWeapon);
                }
                if (parry != null)
                {
                    parry.AutoParry = oldAuto;
                }
                Plugin.Log.LogInfo("[Bot] done");
            }
        }

        // Share of the picks that are a whole chain from BotChains instead of one action
        private const float ChainRateSkilled = 0.35f, ChainRateRandom = 0.2f, ChainRateKite = 0.2f;

        /// <summary>The kite style's chains: away from Yi, the charge or the arrow from range.</summary>
        private static readonly string[] KiteChains =
        {
            "hold roll- waitfull release",
            "hold walk-@0.2 waitfull release",
            "arrow roll-@0.1",
            "roll- hop-@0.27 roll-@0.05",
            "hold roll- hop-@0.27 waitfull release",
        };

        /// <summary>
        /// Chains good players use, written out step by step: each step is an action (as in BotAction) and the
        /// wait before it ("@0.2", jittered by a quarter either way; a few frames when none). "+" and "-" are
        /// toward and away from Yi when the step comes, so a step after passing over Yi turns back at him. A
        /// step the rules do not allow at its moment (no roll yet, not on the ground) ends the chain there.
        /// </summary>
        private static readonly string[] BotChains =
        {
            // Charge first, closed in with roll, hop, roll, let go in reach
            "hold roll+ hop+@0.27 roll+@0.05 waitfull release",
            "hold roll+ waitfull release",
            "hold roll+ hop+@0.27 jump+@0.3 waitfull release",
            // The talisman palm as the last step of a fast approach
            "roll+ palm@0.2",
            "roll+ hop+@0.27 roll+@0.05 palm@0.2",
            "roll- hop+@0.27 roll+@0.05 palm@0.2",
            // Over Yi in the air, turn, the air palm or a slash at his back
            "jump+ airroll+@0.2 drift+@0.05 airpalm@0.05",
            "jump+ airjump+@0.25 airroll+@0.1 swing@0.05",
            "jump+ airroll+@0.2 kick@0.1",
            // A long stay in the air, drifting both ways
            "jump0 airjump+@0.3 drift- drift+ airroll+ fall",
            "jump- airjump+@0.25 drift+ airroll+@0.1 airpalm@0.1",
            "hold jump+ airjump+@0.25 drift- land waitfull release",
            // Parry with the charge held, roll through, let go turned
            "hold parry@0.4 roll+@0.15 release@0.05",
            "hold parry@0.3 parry@0.35 waitfull release",
            "hold walk-@0.2 roll+ waitfull release",
            // Palm, wait for it to stick, set it off
            "palm waitstick detonate@0.1",
            "roll+ palm@0.2 waitstick detonate@0.05",
            // Up close
            "swing swing@0.32 swing@0.32",
            "roll+ swing@0.2",
            "parry@0.0 swing@0.15 swing@0.32",
            // From far
            "arrow roll-@0.1",
            "arrow roll+@0.15 palm@0.2",
        };

        /// <summary>Runs one chain from BotChains, ending it at the first step the rules do not allow.</summary>
        private static IEnumerator BotChain(HubYi boss, Player player, BotState st, string tpl, int[] count)
        {
            Plugin.Log.LogInfo($"[Bot] {Time.time:F2} chain {tpl}");
            var steps = tpl.Split(' ');
            for (int i = 0; i < steps.Length; i++)
            {
                string step = steps[i];
                float gap = 0.03f;
                int at = step.IndexOf('@');
                if (at >= 0)
                {
                    float.TryParse(step.Substring(at + 1), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out gap);
                    step = step.Substring(0, at);
                }
                float wait = gap * YiRandom.Range(0.75f, 1.25f);
                float w0 = Time.time;
                while (Time.time - w0 < wait)
                {
                    yield return null;
                }
                BotRead(boss, player, st);
                var run = BotAction(boss, player, st, step);
                if (run == null)
                {
                    Plugin.Log.LogInfo($"[Bot] {Time.time:F2} chain ends at {step} ({i + 1}/{steps.Length}): not allowed now");
                    yield break;
                }
                count[0]++;
                LogAct(boss, player, st, step, $" step={i + 1}/{steps.Length}");
                st.Last = step;
                yield return run;
            }
        }

        private static IEnumerator BotStep(HubYi boss, Player player, BotState st, string step, string tag)
        {
            BotRead(boss, player, st);
            var run = BotAction(boss, player, st, step);
            if (run == null)
            {
                yield break;
            }
            LogAct(boss, player, st, step, tag);
            st.Last = step;
            yield return run;
        }

        private static void LogAct(HubYi boss, Player player, BotState st, string name, string tag)
        {
            Plugin.Log.LogInfo($"[Bot] {Time.time:F2} act {name} p={player.CurrentStateType}{(st.Ground ? "" : " air")} dx={st.Dx:F0} dy={st.Dy:F0}{(st.Holding ? (st.Full ? " hold=full" : $" hold={player.AttackChargedTimer:F2}") : "")} chi={st.Chi:F0} yi={boss.ModeName}{tag}");
        }

        /// <summary>One named action when the player's rules allow it now, else null.</summary>
        private static IEnumerator BotAction(HubYi boss, Player player, BotState st, string name)
        {
            int t = st.Toward;
            int dir = name.EndsWith("+") ? t : name.EndsWith("-") ? -t : 0;
            string bare = name.TrimEnd('+', '-', '0');
            bool g = st.Ground;
            switch (bare)
            {
                case "walk":
                    return g ? BotWalk(dir, YiRandom.Range(0.15f, 0.4f)) : null;
                case "drift":
                    return !g ? BotWalk(dir, YiRandom.Range(0.1f, 0.3f)) : null;
                case "roll":
                    return g && st.CanRoll ? BotRoll(dir) : null;
                case "airroll":
                    return !g && st.CanRoll ? BotRoll(dir) : null;
                case "hop":
                    return g ? BotJump(dir, 0f) : null;
                case "jump":
                    return g ? BotJump(dir, YiRandom.Range(0.15f, 0.35f)) : null;
                case "airjump":
                    return st.CanAirJump ? BotAirJump(dir) : null;
                case "fall":
                    return !g ? BotFall() : null;
                case "land":
                    return BotUntil(() => player.IsOnGround, 1.2f);
                case "parry":
                case "airparry":
                    return BotTap(B.Parry, 0, 0.05f);
                case "palm":
                case "airpalm":
                    return st.Chi >= 1f ? BotTap(B.Foo, t, 0.05f) : null;
                case "waitstick":
                    return BotUntil(() => boss.TalismanOnMe, 0.5f);
                case "detonate":
                    return st.Chi >= 1f && boss.TalismanOnMe ? BotTap(B.Foo, 0, YiRandom.Range(0.3f, 1.3f)) : null;
                case "hold":
                    return !st.Holding ? BotHold() : null;
                case "waitfull":
                    return st.Holding ? BotUntil(() => player.AttackChargedTimer >= 999f, 1.6f) : null;
                case "release":
                    return st.Holding ? BotRelease(t) : null;
                case "swing":
                    return !st.Holding ? BotTap(B.Attack, dir != 0 ? dir : t, 0.05f) : null;
                case "kick":
                    return !g && !st.Holding && player.mainAbilities.DownAttack.IsActivated ? BotKick() : null;
                case "arrow":
                    return g ? BotTap(B.Arrow, t, 0.05f) : null;
                case "wait":
                    return BotWait(YiRandom.Range(0.1f, 0.4f));
            }
            return null;
        }

        private static IEnumerator BotUntil(Func<bool> done, float max)
        {
            float t0 = Time.time;
            while (!done() && Time.time - t0 < max)
            {
                yield return null;
            }
        }

        private static void ReleaseAll()
        {
            FakePlayer.Stick(0f);
            foreach (B b in Enum.GetValues(typeof(B)))
            {
                FakePlayer.Set(b, false);
            }
        }

        /// <summary>Health on both sides kept up, the player's chi too now and then; Yi stuck in one mode is logged.</summary>
        private static IEnumerator BotKeeper(HubYi boss, Player player, Func<bool> on, float hpFloor)
        {
            string lastMode = "";
            float modeFrom = Time.time;
            bool stuckLogged = false;
            float chiAt = Time.time;
            while (on() && Current == boss)
            {
                if (player.health.currentValue < player.health.maxHealth.Value * 0.4f)
                {
                    player.health.GainFull();
                }
                // Full strength and never killed (one hit is far less than this)
                boss.hp = Mathf.Max(boss.hp, MaxHp * hpFloor);
                if (Time.time - chiAt > 6f)
                {
                    chiAt = Time.time;
                    player.chiContainer.GainFull();
                }
                string m = boss.ModeName;
                // The air plan's name and the attack clip are part of ModeName: stuck means the same mode name
                if (m != lastMode)
                {
                    lastMode = m;
                    modeFrom = Time.time;
                    stuckLogged = false;
                }
                else if (!stuckLogged && Time.time - modeFrom > 4f)
                {
                    stuckLogged = true;
                    Plugin.Log.LogWarning($"[Bot] {Time.time:F2} STUCK yi in {m} for 4s at dx={player.transform.position.x - boss.transform.position.x:F0} {boss.BlitzState}");
                }
                yield return null;
            }
        }

        private static void BotRead(HubYi boss, Player player, BotState st)
        {
            st.Ground = player.IsOnGround;
            st.Holding = FakePlayer.IsDown(B.Attack);
            st.Full = player.AttackChargedTimer >= 999f;
            st.Dx = boss.transform.position.x - player.transform.position.x;
            st.Dy = player.transform.position.y - boss.groundY;
            st.Dist = Mathf.Abs(st.Dx);
            st.Toward = st.Dx >= 0f ? 1 : -1;
            st.Chi = player.chiContainer.Value;
            st.CanRoll = player.rollCooldownTimer <= 0f && (st.Ground || player.airDodgeCount == 0);
            st.CanAirJump = !st.Ground && player.airJumpCount == 0 && player.mainAbilities.AirJumpAbility.IsActivated;
        }

        /// <summary>The next action among those the player's rules allow now, weighted by style.</summary>
        private static (string name, IEnumerator run) BotPick(Player player, BotState st, string style)
        {
            bool skilled = style != "random";
            var opts = new List<(string name, float w, Func<IEnumerator> run)>();
            int t = st.Toward;
            void Add(string name, float skilledW, Func<IEnumerator> run)
            {
                float w = skilled ? skilledW : 1f;
                if (w > 0f)
                {
                    opts.Add((name, w, run));
                }
            }
            bool far = st.Dist > 180f, close = st.Dist < 80f;
            if (st.Ground)
            {
                Add("walk+", far ? 2f : 1f, () => BotWalk(t, YiRandom.Range(0.15f, 0.6f)));
                Add("walk-", close ? 1.5f : 0.6f, () => BotWalk(-t, YiRandom.Range(0.15f, 0.5f)));
                if (st.CanRoll)
                {
                    Add("roll+", far ? 3f : 1.5f, () => BotRoll(t));
                    Add("roll-", close ? 1.5f : 0.5f, () => BotRoll(-t));
                }
                // A hop right after a roll clears the cooldown for the next one
                bool afterRoll = st.Last.StartsWith("roll") || st.Last.StartsWith("airroll");
                Add("hop+", afterRoll ? 4f : 1f, () => BotJump(t, 0f));
                Add("hop-", 0.4f, () => BotJump(-t, 0f));
                Add("jump+", 2f, () => BotJump(t, YiRandom.Range(0.15f, 0.35f)));
                Add("jump0", 1f, () => BotJump(0, YiRandom.Range(0.15f, 0.35f)));
                Add("jump-", 1f, () => BotJump(-t, YiRandom.Range(0.15f, 0.35f)));
                Add("parry", close ? 2f : 0.5f, () => BotTap(B.Parry, 0, 0.05f));
                Add("wait", 0.8f, () => BotWait(YiRandom.Range(0.1f, 0.4f)));
                Add("arrow", 0.3f, () => BotTap(B.Arrow, t, 0.05f));
                if (st.Chi >= 1f)
                {
                    Add("palm", st.Dist < 140f ? (afterRoll ? 4f : 2f) : 0.3f, () => BotTap(B.Foo, t, 0.05f));
                }
            }
            else
            {
                Add("drift+", 1.5f, () => BotWalk(t, YiRandom.Range(0.1f, 0.3f)));
                Add("drift-", 1.2f, () => BotWalk(-t, YiRandom.Range(0.1f, 0.3f)));
                Add("fall", 0.8f, () => BotFall());
                if (st.CanAirJump)
                {
                    Add("airjump+", 2.5f, () => BotAirJump(t));
                    Add("airjump-", 1.5f, () => BotAirJump(-t));
                }
                if (st.CanRoll)
                {
                    Add("airroll+", 2.5f, () => BotRoll(t));
                    Add("airroll-", 1.5f, () => BotRoll(-t));
                }
                if (st.Chi >= 1f)
                {
                    Add("airpalm", st.Dist < 140f ? 2f : 0.3f, () => BotTap(B.Foo, t, 0.05f));
                }
                Add("airparry", 0.5f, () => BotTap(B.Parry, 0, 0.05f));
            }
            if (!st.Holding)
            {
                // A charge held early is the good player's habit; swings only close
                Add("hold", !close ? 3f : 1f, () => BotHold());
                Add("swing", close ? 3f : 0.3f, () => BotTap(B.Attack, t, 0.05f));
                if (!st.Ground && player.mainAbilities.DownAttack.IsActivated)
                {
                    Add("kick", st.Dist < 60f ? 2f : 0.3f, () => BotKick());
                }
            }
            else
            {
                float reach = 180f;
                Add("release", st.Full && st.Dist < reach ? 6f : st.Full ? 0.3f : 0.1f, () => BotRelease(t));
            }
            if (style == "kite")
            {
                // Keeps away: away from Yi when close, the charge and the arrow from range
                for (int i = 0; i < opts.Count; i++)
                {
                    var o = opts[i];
                    opts[i] = (o.name, o.w * KiteWeight(o.name, st), o.run);
                }
            }
            float total = opts.Sum(o => o.w);
            float r = YiRandom.Value * total;
            foreach (var o in opts)
            {
                r -= o.w;
                if (r <= 0f)
                {
                    return (o.name, o.run());
                }
            }
            var last = opts[opts.Count - 1];
            return (last.name, last.run());
        }

        private static float KiteWeight(string name, BotState st)
        {
            if (st.Dist < 170f)
            {
                if (name.EndsWith("-"))
                {
                    return 4f;
                }
                if (name.EndsWith("+"))
                {
                    return 0.3f;
                }
                return name == "swing" || name == "palm" ? 0.5f : 1f;
            }
            switch (name)
            {
                case "hold":
                case "wait":
                    return 2f;
                case "release":
                    return st.Dist < 190f ? 2f : 0.5f;
                case "arrow":
                    return 4f;
            }
            return name.EndsWith("+") && st.Dist < 260f ? 0.3f : 1f;
        }

        private static IEnumerator BotWalk(int dir, float seconds)
        {
            FakePlayer.Stick(dir);
            float t0 = Time.time;
            while (Time.time - t0 < seconds)
            {
                yield return null;
            }
            FakePlayer.Stick(0f);
        }

        private static IEnumerator BotRoll(int dir)
        {
            FakePlayer.Stick(dir);
            yield return FakePlayer.Press(B.Dodge);
            FakePlayer.Stick(0f);
        }

        /// <summary>A jump held this long (0 = a hop), steering the given way.</summary>
        private static IEnumerator BotJump(int dir, float hold)
        {
            FakePlayer.Stick(dir);
            FakePlayer.Set(B.Jump, true);
            float t0 = Time.time;
            yield return null;
            yield return null;
            while (Time.time - t0 < hold)
            {
                yield return null;
            }
            FakePlayer.Set(B.Jump, false);
            yield return null;
        }

        private static IEnumerator BotAirJump(int dir)
        {
            FakePlayer.Stick(dir);
            yield return FakePlayer.Press(B.Jump, YiRandom.Range(0.05f, 0.3f));
        }

        private static IEnumerator BotTap(B b, int dir, float seconds)
        {
            if (dir != 0)
            {
                FakePlayer.Stick(dir);
            }
            yield return FakePlayer.Press(b, seconds);
        }

        private static IEnumerator BotHold()
        {
            // Attack stays down until a "release"
            FakePlayer.Set(B.Attack, true);
            yield return null;
            yield return null;
        }

        private static IEnumerator BotRelease(int dir)
        {
            FakePlayer.Stick(dir);
            FakePlayer.Set(B.Attack, false);
            yield return null;
            yield return null;
            FakePlayer.Stick(0f);
        }

        private static IEnumerator BotKick()
        {
            FakePlayer.Stick(0f, -1f);
            yield return null;
            yield return FakePlayer.Press(B.Attack);
            FakePlayer.Stick(0f);
        }

        private static IEnumerator BotWait(float seconds)
        {
            FakePlayer.Stick(0f);
            float t0 = Time.time;
            while (Time.time - t0 < seconds)
            {
                yield return null;
            }
        }

        private static IEnumerator BotFall()
        {
            FakePlayer.Stick(0f);
            float t0 = Time.time;
            var p = Player.i;
            while (Time.time - t0 < 0.4f && p != null && !p.IsOnGround)
            {
                yield return null;
            }
        }
    }
}
