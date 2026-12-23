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
    /// Test only (phase "combos"): the player performs every combo of docs/player-combos.md through the virtual pad
    /// (start height and timing x stick direction x action), and each one is measured: the player's path, its
    /// hit boxes (when, where), the dodge's invincibility, the landing and the time until the player can act
    /// again. Positions are counted from where the player stood at the start, facing right (Yi is on the right).
    /// One summary per combo goes to the log, the frames to BepInEx/combos/combos_*.txt.
    /// </summary>
    internal partial class HubYi
    {
        private sealed class ComboSpec
        {
            internal string Start;   // G, Hr, Ha, Hf, Jr, Ja, Jf, Dr, Da, Df
            internal int Dir;        // +1 toward Yi, 0, -1 away
            internal string Act;
            internal string Id => $"{Start}{(Dir > 0 ? "+" : Dir < 0 ? "-" : "0")}{Act}";
        }

        private sealed class HitSpan
        {
            internal string Name;
            internal float On, Off = -1f;
            internal float MinX = float.MaxValue, MaxX = float.MinValue, MinY = float.MaxValue, MaxY = float.MinValue;
            internal string State;
        }

        private static readonly string[] ComboStarts = { "G", "Hr", "Ha", "Hf", "Jr", "Ja", "Jf", "Dr", "Da", "Df" };

        // 劍氣 (A3c) is left out: the test save has not got the jade, and equipping it from code gives the
        // swing without its hit box (no box at all on the third swing)
        private static readonly string[] GroundActs = { "A1", "A2", "A3", "C", "Cb", "B", "Fp", "FpFx", "R", "P", "Pc", "Hl", "M" };

        private static readonly string[] AirActs = { "A1", "A2", "A3", "C", "Cb", "B", "Fp", "R", "P", "K", "Ff", "N" };

        private static IEnumerable<ComboSpec> ComboList()
        {
            foreach (var start in ComboStarts)
            {
                foreach (var act in start == "G" ? GroundActs : AirActs)
                {
                    foreach (int dir in new[] { 1, 0, -1 })
                    {
                        // The stick does not change these: measured once
                        if (dir != 0 && start == "G" && (act == "P" || act == "Pc" || act == "Hl"))
                        {
                            continue;
                        }
                        if (dir == 0 && act == "M")
                        {
                            continue;
                        }
                        yield return new ComboSpec { Start = start, Dir = dir, Act = act };
                    }
                }
            }
        }

        private static bool LiveDealer(EffectDealer d, Collider2D c)
        {
            return d != null && d.isActiveAndEnabled && c != null && c.enabled && c.gameObject.activeInHierarchy;
        }

        /// <summary>Waits until the player stands on the ground able to act, at most this long.</summary>
        private static IEnumerator ComboSettle(Player player, float max)
        {
            float t0 = Time.time;
            // The roll's cooldown too: a roll pressed during it does nothing
            while (Time.time - t0 < max && (player.CurrentStateType != PlayerStateType.Normal || !player.IsOnGround || player.rollCooldownTimer > 0f))
            {
                yield return null;
            }
        }

        private static IEnumerator PlayerComboTest(HubYi boss, Player player)
        {
            Plugin.Log.LogInfo("[HubYi] ===== test phase combos");
            string item = TestOnly.Split(',').Select(x => x.Trim()).First(x => x.StartsWith("combos"));
            var only = item.Contains("=") ? item.Substring(item.IndexOf('=') + 1).Split('|') : new string[0];
            var main = player.mainAbilities;
            Plugin.Log.LogInfo($"[Combo] abilities: airJump={main.AirJumpAbility.IsActivated} airRoll={main.RollDodgeInAirUpgrade.IsActivated} arrow={main.ArrowAbility.IsActivated}"
                + $" counter={main.ParryCounterAbility.IsActivated} downAttack={main.DownAttack.IsActivated} charged={main.ChargedAttackAbility.IsActivated}"
                + $" 爆劍={main.ChargedAttackChiPowerJade.IsActivated} 劍氣={main.ThirdAttackPowerJade.IsActivated} 蓄力格擋={main.AttackChargedWhenParryJade.IsActivated}"
                + $" 速落={main.DownDashJade.IsActivated} auto={main.FooExplodeAutoStyle.IsActivated} all={main.FooExplodeAllStyle.IsActivated} consecutive={main.FooExplodeConsecutiveStyle.IsActivated}");
            // 劍氣 and 爆劍 acquired and equipped only for their own combos, as they were afterwards
            var wave = main.ThirdAttackPowerJade.AbilityData;
            var big = main.ChargedAttackChiPowerJade.AbilityData;
            var jadesWere = new[] { wave, big }.Select(j => (j, j.acquired.CurrentValue, j.equipped.CurrentValue)).ToList();
            string dir = Path.Combine(BepInEx.Paths.BepInExRootPath, "combos");
            Directory.CreateDirectory(dir);
            var file = new StreamWriter(Path.Combine(dir, $"combos_{DateTime.Now:yyyyMMdd_HHmmss}.txt"), false) { AutoFlush = true };
            file.WriteLine("# frame: id t state x y vx vy ground dodge | dealer minX maxX minY maxY ; ...   (from the start point, facing right)");
            FakePlayer.Attach();
            var start = player.transform.position;
            standStill = true;
            boss.ToIdle(999f);
            try
            {
                foreach (var c in ComboList().Where(c => only.Length == 0 || only.Any(o => c.Id.StartsWith(o))))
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
                    // Yi stands where the talisman can stick for the detonation, far off otherwise
                    boss.ExpirePlayerFoo();
                    boss.hp = MaxHp;
                    boss.transform.position = new Vector3(start.x + (c.Act == "FpFx" ? 70f : 700f), boss.groundY, boss.transform.position.z);
                    boss.Face(-1f);
                    player.transform.position = start;
                    player.Facing = Facings.Right;
                    player.health.GainFull();
                    player.ammo.GainFull();
                    bool chi = c.Act != "C" && c.Act != "A3";
                    if (chi)
                    {
                        player.chiContainer.GainFull();
                    }
                    else
                    {
                        player.chiContainer.Clear();
                    }
                    wave.acquired.CurrentValue = wave.equipped.CurrentValue = c.Act == "A3c";
                    big.acquired.CurrentValue = big.equipped.CurrentValue = c.Act == "Cb";
                    yield return new WaitForSeconds(0.35f);
                    if (c.Act == "A3c" || c.Act == "Cb")
                    {
                        Plugin.Log.LogInfo($"[Combo] {c.Id} 劍氣={main.ThirdAttackPowerJade.IsActivated} 爆劍={main.ChargedAttackChiPowerJade.IsActivated} chi={player.chiContainer.Value}");
                    }
                    yield return MeasureCombo(boss, player, c, start, file);
                }
            }
            finally
            {
                FakePlayer.Stick(0f);
                FakePlayer.Detach();
                file.Close();
                foreach (var (j, acq, eq) in jadesWere)
                {
                    j.acquired.CurrentValue = acq;
                    j.equipped.CurrentValue = eq;
                }
                standStill = false;
                Plugin.Log.LogInfo("[Combo] done");
            }
        }

        private static IEnumerator MeasureCombo(HubYi boss, Player player, ComboSpec c, Vector3 p0, StreamWriter file)
        {
            var root = player.transform;
            var yiDealers = new HashSet<EffectDealer>(boss.GetComponentsInChildren<EffectDealer>(true));
            var before = new HashSet<EffectDealer>(UnityEngine.Object.FindObjectsOfType<EffectDealer>().Where(d => LiveDealer(d, d.GetComponent<Collider2D>() ?? d.GetComponentInChildren<Collider2D>())));
            var spans = new List<HitSpan>();
            var open = new Dictionary<EffectDealer, HitSpan>();
            var states = new List<string>();
            string lastState = "";
            float t0 = Time.time;
            float actAt = -1f, landAt = -1f, dodgeOn = -1f, dodgeOff = -1f, freeAt = -1f;
            float landX = 0f;
            bool wasAir = false, done = false, everAir = false;
            // Hit boxes over so far (the warning boxes not counted): the next swing of a chain is pressed after one
            int swingsOver = 0;
            var sb = new System.Text.StringBuilder();

            // The frames are sampled by this loop while the script below presses the buttons
            IEnumerator Sample()
            {
                while (!done)
                {
                    float t = Time.time - t0;
                    string state = player.CurrentStateType.ToString();
                    if (state != lastState)
                    {
                        states.Add($"{state}@{t:F2}");
                        lastState = state;
                    }
                    bool ground = player.IsOnGround;
                    if (!ground)
                    {
                        everAir = true;
                    }
                    if (wasAir && ground && landAt < 0f && actAt >= 0f)
                    {
                        landAt = t;
                        landX = root.position.x - p0.x;
                    }
                    wasAir = !ground;
                    if (player.IsDodgeAttack && dodgeOn < 0f)
                    {
                        dodgeOn = t;
                    }
                    else if (!player.IsDodgeAttack && dodgeOn >= 0f && dodgeOff < 0f)
                    {
                        dodgeOff = t;
                    }
                    sb.Clear();
                    sb.Append($"{c.Id} {t:F3} {state} {root.position.x - p0.x:F1} {root.position.y - p0.y:F1} {player.Velocity.x:F0} {player.Velocity.y:F0} {(ground ? 1 : 0)} {(player.IsDodgeAttack ? 1 : 0)} |");
                    foreach (var d in UnityEngine.Object.FindObjectsOfType<EffectDealer>().Concat(open.Keys.ToList()).Distinct())
                    {
                        if (d == null || before.Contains(d) || yiDealers.Contains(d))
                        {
                            continue;
                        }
                        // Some dealers keep their box on a child (劍氣's third swing); the stealth noise is no attack
                        var col = d.GetComponent<Collider2D>() ?? d.GetComponentInChildren<Collider2D>();
                        bool live = LiveDealer(d, col) && d.name != "Effect_Noise";
                        open.TryGetValue(d, out var span);
                        if (live)
                        {
                            if (span == null)
                            {
                                span = new HitSpan { Name = AttackAnalyzer.Path(d.transform, d.transform.root), On = t, State = state };
                                open[d] = span;
                                spans.Add(span);
                            }
                            var bd = col.bounds;
                            span.MinX = Mathf.Min(span.MinX, bd.min.x - p0.x);
                            span.MaxX = Mathf.Max(span.MaxX, bd.max.x - p0.x);
                            span.MinY = Mathf.Min(span.MinY, bd.min.y - p0.y);
                            span.MaxY = Mathf.Max(span.MaxY, bd.max.y - p0.y);
                            sb.Append($" {d.name.Replace(' ', '_')} {bd.min.x - p0.x:F0} {bd.max.x - p0.x:F0} {bd.min.y - p0.y:F0} {bd.max.y - p0.y:F0};");
                        }
                        else if (span != null)
                        {
                            span.Off = t;
                            open.Remove(d);
                            if (!span.Name.Contains("[Warning]"))
                            {
                                swingsOver++;
                            }
                        }
                    }
                    file.WriteLine(sb.ToString());
                    yield return null;
                }
            }

            var sampler = boss.StartCoroutine(Sample());
            FakePlayer.Stick(c.Dir);
            // The start: a jump and the moment of it the action goes at
            yield return ComboStart(player, c);
            actAt = Time.time - t0;
            float h = root.position.y - p0.y;
            yield return ComboAct(player, c, () => swingsOver);
            // Until the player stands able to act again and its hit boxes are over (the flight of a shot too)
            float tEnd = Time.time;
            while (Time.time - tEnd < 3f)
            {
                bool idle = player.CurrentStateType == PlayerStateType.Normal && player.IsOnGround && !player.IsCharging;
                if (idle && freeAt < 0f)
                {
                    freeAt = Time.time - t0;
                }
                else if (!idle)
                {
                    freeAt = -1f;
                }
                if (freeAt >= 0f && open.Count == 0 && Time.time - t0 - freeAt > 0.1f)
                {
                    break;
                }
                yield return null;
            }
            FakePlayer.Stick(0f);
            done = true;
            yield return null;
            boss.StopCoroutine(sampler);
            foreach (var s in open.Values)
            {
                s.Off = Time.time - t0;
            }
            Plugin.Log.LogInfo($"[Combo] ===== {c.Id} act@{actAt:F2} h={h:F0} states: {string.Join(" ", states)}");
            foreach (var s in spans)
            {
                Plugin.Log.LogInfo($"[Combo] {c.Id} HIT {s.Name} {s.On:F2}-{s.Off:F2} in {s.State} x=[{s.MinX:F0},{s.MaxX:F0}] y=[{s.MinY:F0},{s.MaxY:F0}]");
            }
            Plugin.Log.LogInfo($"[Combo] {c.Id} end: land={(landAt >= 0f ? $"{landAt:F2}@{landX:F0}" : everAir ? "?" : "-")} free={freeAt:F2} dodge={(dodgeOn >= 0f ? $"{dodgeOn:F2}-{dodgeOff:F2}" : "-")}"
                + $" at=({root.position.x - p0.x:F0},{root.position.y - p0.y:F0}) state={player.CurrentStateType}");
        }

        /// <summary>
        /// Test phase "predict": the boss stands still at each distance while the player performs a move at it;
        /// the log holds the prediction made at the move's start ("predict ... stand still: hit at") and the hit
        /// that came ("HURT by"), to be compared case by case ("predict case").
        /// </summary>
        private static IEnumerator PredictTest(HubYi boss, Player player, bool react)
        {
            string phase = react ? "react" : "predict";
            Plugin.Log.LogInfo($"[HubYi] ===== test phase {phase}");
            string item = TestOnly.Split(',').Select(x => x.Trim()).First(x => x.StartsWith(phase));
            var only = item.Contains("=") ? item.Substring(item.IndexOf('=') + 1).Split('|') : new string[0];
            // "reactlow" / "predictlow": the boss at 40% health (below the trade line)
            float hpShare = item.StartsWith(phase + "low") ? 0.4f : 1f;
            var moves = new[] { "G0A1", "G0A3", "G0RA", "G0Cb", "G0Fp", "G0B", "Hr+A1", "Ja+A1", "Jf+A1", "Da+A1", "Ja+Fp", "Ja+K" };
            var gaps = new[] { 30f, 60f, 90f, 120f, 160f, 200f, 260f };
            FakePlayer.Attach();
            var start = player.transform.position;
            standStill = !react;
            defendOnly = react;
            var parry = player.FindState(PlayerStateType.Parry) as PlayerParryState;
            bool oldAuto = parry != null && parry.AutoParry;
            if (parry != null)
            {
                parry.AutoParry = false;
            }
            try
            {
                foreach (var (id, guardOn) in moves.Where(m => only.Length == 0 || only.Any(o => m.StartsWith(o))).SelectMany(m => react ? new[] { (m, true), (m, false) } : new[] { (m, true) }))
                {
                    var m = System.Text.RegularExpressions.Regex.Match(id, @"^(G|[HJD][raf])([+0-])(.+)$");
                    var c = new ComboSpec { Start = m.Groups[1].Value, Dir = m.Groups[2].Value == "+" ? 1 : m.Groups[2].Value == "-" ? -1 : 0, Act = m.Groups[3].Value };
                    foreach (float gap in gaps)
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
                        boss.EndPattern("test");
                        boss.ToIdle(react ? 0.1f : 999f);
                        guardOff = !guardOn;
                        boss.hp = MaxHp * hpShare;
                        player.transform.position = start;
                        player.Facing = Facings.Right;
                        player.health.GainFull();
                        player.ammo.GainFull();
                        player.chiContainer.GainFull();
                        boss.transform.position = new Vector3(start.x + gap, boss.groundY, boss.transform.position.z);
                        boss.Face(-1f);
                        yield return new WaitForSeconds(0.4f);
                        Plugin.Log.LogInfo($"[HubYi] {Time.time:F2} predict case {id} gap={gap:F0}{(react ? $" guard={(guardOn ? "on" : "off")}" : "")}");
                        FakePlayer.Stick(c.Dir);
                        yield return ComboStart(player, c);
                        // A chain's next swing goes once the last one has hit (about 0.27 s apart)
                        float actFrom = Time.time;
                        yield return ComboAct(player, c, () => (int)((Time.time - actFrom) / 0.27f));
                        float t0 = Time.time;
                        while (Time.time - t0 < 2.5f && (player.CurrentStateType != PlayerStateType.Normal || !player.IsOnGround || player.IsCharging))
                        {
                            yield return null;
                        }
                        FakePlayer.Stick(0f);
                        yield return new WaitForSeconds(0.3f);
                    }
                }
            }
            finally
            {
                FakePlayer.Stick(0f);
                FakePlayer.Detach();
                standStill = false;
                defendOnly = false;
                guardOff = false;
                if (parry != null)
                {
                    parry.AutoParry = oldAuto;
                }
                Plugin.Log.LogInfo($"[HubYi] {phase} test done");
            }
        }

        /// <summary>The combo's start: on the ground nothing, else the jump up to the moment the action goes.</summary>
        private static IEnumerator ComboStart(Player player, ComboSpec c)
        {
            if (c.Start != "G")
            {
                bool hop = c.Start[0] == 'H';
                bool dbl = c.Start[0] == 'D';
                FakePlayer.Set(B.Jump, true);
                float j0 = Time.time;
                yield return null;
                yield return null;
                if (hop)
                {
                    FakePlayer.Set(B.Jump, false);
                }
                if (dbl)
                {
                    // The second jump at the first one's top
                    while (Time.time - j0 < 1f && !(player.Velocity.y <= 0f && !player.IsOnGround))
                    {
                        yield return null;
                    }
                    FakePlayer.Set(B.Jump, false);
                    yield return null;
                    FakePlayer.Set(B.Jump, true);
                    j0 = Time.time;
                    yield return null;
                    yield return null;
                }
                char when = c.Start[1];
                float apexAt = -1f;
                while (Time.time - j0 < 1.2f && !player.IsOnGround || Time.time - j0 < 0.05f)
                {
                    float vy = player.Velocity.y;
                    if (apexAt < 0f && vy <= 0f)
                    {
                        apexAt = Time.time;
                    }
                    if (when == 'r' && vy > 0f && !player.IsOnGround && Time.time - j0 >= (hop ? 0.04f : 0.1f))
                    {
                        break;
                    }
                    if (when == 'a' && apexAt >= 0f)
                    {
                        break;
                    }
                    if (when == 'f' && apexAt >= 0f && (Time.time - apexAt >= 0.15f || vy <= -200f))
                    {
                        break;
                    }
                    yield return null;
                }
                if (!hop)
                {
                    FakePlayer.Set(B.Jump, false);
                }
            }
        }

        /// <summary>The action's presses, from the moment it goes.</summary>
        private static IEnumerator ComboAct(Player player, ComboSpec c, Func<int> swingsOver)
        {
            switch (c.Act)
            {
                case "A1":
                    yield return FakePlayer.Press(B.Attack);
                    break;
                case "A2":
                case "A3":
                case "A3c":
                    int n = c.Act == "A2" ? 2 : 3;
                    for (int i = 0; i < n; i++)
                    {
                        // Each swing pressed once the one before has hit (a press too early is not buffered)
                        float w0 = Time.time;
                        while (swingsOver() < i && Time.time - w0 < 0.6f)
                        {
                            yield return null;
                        }
                        yield return FakePlayer.Press(B.Attack);
                    }
                    break;
                case "C":
                case "Cb":
                    {
                        FakePlayer.Set(B.Attack, true);
                        float t0 = Time.time;
                        while (Time.time - t0 < 2.5f && !(player.AttackChargedTimer >= 999f))
                        {
                            yield return null;
                        }
                        Plugin.Log.LogInfo($"[Combo] {c.Id} charged after {Time.time - t0:F2}s ground={player.IsOnGround}");
                        FakePlayer.Set(B.Attack, false);
                        break;
                    }
                case "B":
                    yield return FakePlayer.Press(B.Arrow);
                    break;
                case "Fp":
                    yield return FakePlayer.Press(B.Foo);
                    break;
                case "FpFx":
                    {
                        // The palm, then the button held for the detonation once the talisman sticks
                        FakePlayer.Set(B.Foo, true);
                        float t0 = Time.time;
                        while (Time.time - t0 < 0.6f && (Current == null || !Current.TalismanOnMe))
                        {
                            yield return null;
                        }
                        FakePlayer.Set(B.Foo, false);
                        yield return null;
                        yield return FakePlayer.Press(B.Foo, 1.2f);
                        break;
                    }
                case "R":
                    yield return FakePlayer.Press(B.Dodge);
                    break;
                case "RA":
                    {
                        // A roll, and a slash as soon as it ends
                        yield return FakePlayer.Press(B.Dodge);
                        float t0 = Time.time;
                        while (Time.time - t0 < 0.5f && player.CurrentStateType == PlayerStateType.Roll)
                        {
                            yield return null;
                        }
                        yield return FakePlayer.Press(B.Attack);
                        break;
                    }
                case "P":
                    yield return FakePlayer.Press(B.Parry);
                    break;
                case "Pc":
                    yield return FakePlayer.Press(B.Parry, 0.8f);
                    break;
                case "Hl":
                    yield return FakePlayer.Press(B.Heal);
                    break;
                case "K":
                    // Straight down with a little of the side: a full diagonal does not read as down
                    FakePlayer.Stick(c.Dir * 0.4f, -1f);
                    yield return null;
                    yield return FakePlayer.Press(B.Attack);
                    yield return new WaitForSeconds(0.3f);
                    FakePlayer.Stick(c.Dir);
                    break;
                case "Ff":
                    // Straight down with a little of the side: a full diagonal does not read as down
                    FakePlayer.Stick(c.Dir * 0.4f, -1f);
                    yield return new WaitForSeconds(0.6f);
                    FakePlayer.Stick(c.Dir);
                    break;
                case "M":
                    yield return new WaitForSeconds(0.5f);
                    FakePlayer.Stick(0f);
                    break;
                case "N":
                    // No action: the jump alone, for its path
                    break;
            }
        }
    }
}
