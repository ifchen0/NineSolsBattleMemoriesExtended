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
                    boss.hp = MaxHp * 0.45f;
                    player.transform.position = home;
                    boss.transform.position = new Vector3(home.x + 250f, boss.groundY, boss.transform.position.z);
                    yield return new WaitForSeconds(0.5f);
                    Plugin.Log.LogInfo($"[Bot] ===== style {style} for {seconds:F0}s");
                    float t0 = Time.time;
                    var keeper = boss.StartCoroutine(BotKeeper(boss, player, () => Time.time - t0 < seconds));
                    var st = new BotState();
                    int acts = 0;
                    while (Current == boss && Time.time - t0 < seconds)
                    {
                        BotRead(boss, player, st);
                        var (name, run) = BotPick(player, st, style);
                        acts++;
                        Plugin.Log.LogInfo($"[Bot] {Time.time:F2} act {name} p={player.CurrentStateType}{(st.Ground ? "" : " air")} dx={st.Dx:F0} dy={st.Dy:F0}{(st.Holding ? (st.Full ? " hold=full" : $" hold={player.AttackChargedTimer:F2}") : "")} chi={st.Chi:F0} yi={boss.ModeName}");
                        st.Last = name;
                        yield return run;
                        float gap = style == "skilled" ? YiRandom.Range(0f, 0.25f) : YiRandom.Range(0f, 0.4f);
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
                if (parry != null)
                {
                    parry.AutoParry = oldAuto;
                }
                Plugin.Log.LogInfo("[Bot] done");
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
        private static IEnumerator BotKeeper(HubYi boss, Player player, Func<bool> on)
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
                boss.hp = Mathf.Max(boss.hp, MaxHp * 0.35f);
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
            bool skilled = style == "skilled";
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
