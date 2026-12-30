using System.Collections;
using System.Linq;
using UnityEngine;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Auto test phase "shield" (explicit only): Yi raises the shield by himself from afar, a hit stops the
    /// raising, the plain and the hologram look, every other hit clinks off it with no damage, and the game's
    /// shield breakers (charged attack, 穿雲箭, the counter's strike) break it and hurt as they would.
    /// </summary>
    internal partial class HubYi
    {
        private static IEnumerator ShieldTest(HubYi boss, Player player, PlayerParryState parry)
        {
            Plugin.Log.LogInfo("[HubYi] ===== test phase shield");
            NoShield = false;
            bool oldAuto = parry != null && parry.AutoParry;
            if (parry != null)
            {
                parry.AutoParry = false;
            }
            var weapons = player.weaponDataCollection;
            var savedWeapon = weapons.current;
            var results = new System.Collections.Generic.List<string>();
            // With chi Yi's hits push the player along, up to the wall, where the gaps no longer fit
            Vector3 home = player.transform.position;

            // 1. Raised by the AI with room to drink and no need to
            yield return ShieldReset(boss, player, 220f);
            boss.chi = 3f;
            standStill = false;
            boss.ToIdle(0.2f);
            float t0 = Time.time;
            while (boss.mode != Mode.Shield && Time.time - t0 < 3f)
            {
                yield return null;
            }
            bool aiRaise = boss.mode == Mode.Shield;
            Plugin.Log.LogInfo($"[HubYi] shield test ai raise: started={aiRaise} after {Time.time - t0:F2}s");
            // Frame by frame through the raise and a little past its end, to see it turn back and settle
            int shot = 0;
            float chiBefore = boss.chi;
            float chiAtUp = -1f;
            float s0 = Time.time;
            while (Time.time - s0 < 1.45f)
            {
                if (boss.shieldUp && chiAtUp < 0f)
                {
                    chiAtUp = boss.chi;
                }
                if (Time.time - s0 >= shot * 0.12f)
                {
                    var info = boss.puppet.Animator.GetCurrentAnimatorStateInfo(0);
                    var body = boss.puppet.Animator.transform.Find("PlayerSprite")?.GetComponent<SpriteRenderer>();
                    Plugin.Log.LogInfo($"[HubYi] shield raise frame {shot} t={Time.time - s0:F2} mode={boss.ModeName} clip={(info.IsName(ShieldClip) ? ShieldClip : "other")}@{info.normalizedTime * info.length:F2}s body={(body != null && body.sprite != null ? body.sprite.name : "-")} up={boss.shieldUp}");
                    AttackAnalyzer.Shot($"yishield_raise_{shot:D2}");
                    shot++;
                }
                yield return null;
            }
            results.Add($"ai raise: {(aiRaise && boss.shieldUp ? "PASS" : "FAIL")} up={boss.shieldUp}");
            results.Add($"chi spent as it comes up: {(chiBefore == 3f && chiAtUp == 0f ? "PASS" : "FAIL")} chi {chiBefore:F0}->{chiAtUp:F0}");

            // 2. The look held still: the plain sphere, then with the hologram rings (Jiequan's)
            foreach (var holo in new[] { false, true })
            {
                yield return ShieldReset(boss, player, 220f);
                boss.DropShield(false);
                ShieldHolo = holo;
                boss.RaiseShield();
                float up = Time.time;
                foreach (var at in new[] { 0.1f, 0.3f, 1f, 2f, 2.9f })
                {
                    yield return new WaitForSeconds(up + at - Time.time);
                    AttackAnalyzer.Shot($"yishield_{(holo ? "holo" : "plain")}_{at:F1}");
                }
                if (!holo)
                {
                    bool seen = ShieldSeen(boss, out string why);
                    results.Add($"seen fresh: {(seen ? "PASS" : "FAIL")} {why}");
                }
                boss.DropShield(false);
            }
            ShieldHolo = false;

            // 3. A hit while raising stops it, and the chi is kept
            yield return ShieldReset(boss, player, 45f);
            boss.chi = 3f;
            boss.StartShield();
            yield return new WaitForSeconds(0.5f);
            player.ChangeState(PlayerStateType.Attack, true);
            float i0 = Time.time;
            while (boss.mode == Mode.Shield && Time.time - i0 < 2.2f)
            {
                yield return null;
            }
            // Read as he is stopped: he may spend it on his answer right after
            float chiStopped = boss.chi;
            yield return new WaitForSeconds(Mathf.Max(0f, i0 + 2.2f - Time.time));
            results.Add($"interrupt: {(!boss.shieldUp ? "PASS" : "FAIL")} up={boss.shieldUp} mode={boss.ModeName}");
            results.Add($"chi kept when stopped: {(chiStopped == 3f && !boss.shieldUp ? "PASS" : "FAIL")} chi={chiStopped:F0}");

            // 4. Every other hit clinks with no damage
            foreach (var (name, gap, move, bow) in new[] { ("swing", 45f, "Attack1", Bow.None), ("combo", 45f, "Combo3", Bow.None), ("palm", 45f, "FooTap", Bow.None), ("exploding arrow", 200f, "Arrow", Bow.Exploding), ("homing arrow", 200f, "Arrow", Bow.Homing), ("jump attack", 45f, "JumpAttack", Bow.None) })
            {
                if (Current != boss)
                {
                    break;
                }
                yield return ShieldReset(boss, player, gap);
                if (!SetBow(weapons, bow))
                {
                    results.Add($"block {name}: SKIP no bow");
                    continue;
                }
                yield return ShieldRaiseNow(boss);
                float hp0 = boss.hp;
                Plugin.Log.LogInfo($"[HubYi] shield test block {name} start");
                if (name == "swing")
                {
                    boss.StartCoroutine(ShotLater("yishield_block_swing", 0.12f));
                }
                yield return PlayerMoveMeter.Perform(move);
                yield return new WaitForSeconds(bow != Bow.None ? 1.2f : 0.4f);
                bool ok = boss.shieldUp && Mathf.Approximately(boss.hp, hp0) && boss.internalInjury <= 0f;
                results.Add($"block {name}: {(ok ? "PASS" : "FAIL")} hp {hp0:F0}->{boss.hp:F0} internal={boss.internalInjury:F0} up={boss.shieldUp}");
                // Still drawn after the block, and nothing of the player's stuck through it
                yield return new WaitForSeconds(0.5f);
                bool seen = ShieldSeen(boss, out string why);
                results.Add($"seen after {name}: {(seen ? "PASS" : "FAIL")} {why}");
                results.Add($"no talisman after {name}: {(!boss.TalismanOnMe ? "PASS" : "FAIL")}");
            }

            // 5. The game's breakers break it and hurt
            foreach (var (name, gap, bow) in new[] { ("charged", 60f, Bow.None), ("piercing arrow", 200f, Bow.Piercing), ("counter", 45f, Bow.None) })
            {
                if (Current != boss)
                {
                    break;
                }
                yield return ShieldReset(boss, player, gap);
                if (!SetBow(weapons, bow))
                {
                    results.Add($"break {name}: SKIP no bow");
                    continue;
                }
                yield return ShieldRaiseNow(boss);
                float hp0 = boss.hp;
                Plugin.Log.LogInfo($"[HubYi] shield test break {name} start");
                var watch = boss.StartCoroutine(ShotOnBreak(boss, $"yishield_break_{name.Replace(' ', '_')}"));
                if (name == "counter")
                {
                    // The counter stance as Yi's swing comes near (as the transferall test does)
                    boss.Demo("Combo");
                    boss.idleFor = 999f;
                    float c0 = Time.time;
                    bool stance = false;
                    while (Time.time - c0 < 2.5f)
                    {
                        if (!stance && TransferAllDealerNear(boss, player, null, out var at))
                        {
                            stance = true;
                            player.ChangeState(PlayerStateType.ParryCounterDefense, true);
                            Plugin.Log.LogInfo($"[HubYi] shield test counter stance for {at}");
                        }
                        yield return null;
                    }
                }
                else
                {
                    yield return PlayerMoveMeter.Perform(name == "charged" ? "Charge" : "Arrow");
                    yield return new WaitForSeconds(1f);
                }
                boss.StopCoroutine(watch);
                bool ok = !boss.shieldUp && boss.hp < hp0;
                results.Add($"break {name}: {(ok ? "PASS" : "FAIL")} hp {hp0:F0}->{boss.hp:F0} up={boss.shieldUp}");
            }

            // 5b. Yi's own guard comes first: his counter stance takes a breaking attack, the shield stays
            foreach (var (name, gap, bow) in new[] { ("counter piercing arrow", 300f, Bow.Piercing), ("counter charged", 60f, Bow.None) })
            {
                if (Current != boss)
                {
                    break;
                }
                yield return ShieldReset(boss, player, gap);
                if (!SetBow(weapons, bow))
                {
                    results.Add($"guard {name}: SKIP no bow");
                    continue;
                }
                yield return ShieldRaiseNow(boss);
                float hp0 = boss.hp;
                Plugin.Log.LogInfo($"[HubYi] shield test guard {name} start");
                // The stance lets go into its window on reading the attack: reads on here
                standStill = false;
                if (bow != Bow.None)
                {
                    boss.StartCounter();
                    boss.counterHoldFor = 99f;
                    yield return new WaitForSeconds(0.6f);
                    yield return PlayerMoveMeter.Perform("Arrow");
                    yield return new WaitForSeconds(1f);
                }
                else
                {
                    // As ChargeIntoStance: the charge held out of reach, then put close as Yi takes the stance
                    boss.transform.position = new Vector3(player.transform.position.x + 160f, boss.groundY, boss.transform.position.z);
                    boss.StartCoroutine(PlayerMoveMeter.Perform("Charge"));
                    yield return new WaitForSeconds(0.9f);
                    boss.transform.position = new Vector3(player.transform.position.x + gap, boss.groundY, boss.transform.position.z);
                    boss.StartCounter();
                    boss.counterHoldFor = 99f;
                    // Held still again once the stance is over: a chase after it (快攻玉's swing costs health
                    // as internal injury) is not what is measured
                    float g0 = Time.time;
                    while (boss.mode == Mode.Counter && Time.time - g0 < 1.6f)
                    {
                        yield return null;
                    }
                    standStill = true;
                    boss.idleFor = 999f;
                    yield return new WaitForSeconds(0.5f);
                }
                standStill = true;
                bool ok = boss.shieldUp && boss.hp >= hp0;
                results.Add($"guard {name}: {(ok ? "PASS" : "FAIL")} hp {hp0:F0}->{boss.hp:F0} up={boss.shieldUp}");
            }

            // 5c/5d. A charge the player holds: not raised against it near, raised against it out of reach
            // (past ShieldChargeNear). Yi decides only once the hold has begun: the charge starts with a swing,
            // and a decision in that swing is held back for the swing (player in Attack), not for the charge.
            foreach (var (gap, want) in new[] { (275f, false), (400f, true) })
            {
                if (Current != boss)
                {
                    break;
                }
                player.transform.position = home;
                yield return ShieldReset(boss, player, gap);
                boss.DropShield(false);
                boss.chi = 1f;
                boss.StartCoroutine(PlayerMoveMeter.Perform("Charge"));
                float h0 = Time.time;
                while (!(player.IsCharging && player.CurrentStateType == PlayerStateType.Normal) && Time.time - h0 < 1.2f)
                {
                    yield return null;
                }
                float holdAt = Time.time - h0;
                standStill = false;
                boss.ToIdle(0f);
                float w0 = Time.time;
                bool raised = false;
                while (Time.time - w0 < 1f)
                {
                    raised |= boss.mode == Mode.Shield || boss.shieldUp;
                    yield return null;
                }
                standStill = true;
                bool ok = raised == want;
                results.Add($"{(want ? "raise at a far held charge" : "no raise at a held charge")} {gap:F0}: {(ok ? "PASS" : "FAIL")} raised={raised} hold seen at {holdAt:F2}s");
                yield return new WaitForSeconds(1.5f);
            }

            // 6. Raised again after the breaks, it still shows
            if (Current == boss)
            {
                yield return ShieldReset(boss, player, 220f);
                boss.DropShield(false);
                boss.RaiseShield();
                yield return new WaitForSeconds(1f);
                bool seen = ShieldSeen(boss, out string why);
                AttackAnalyzer.Shot("yishield_after_break");
                results.Add($"seen after breaks: {(seen ? "PASS" : "FAIL")} {why}");
            }

            // 7. At ease (full health): not raised while potions are left, raised once they are all drunk, but
            // not without chi
            foreach (var (left, startChi, want) in new[] { (Potions, 1f, false), (0, 1f, true), (0, 0f, false) })
            {
                if (Current != boss)
                {
                    break;
                }
                player.transform.position = home;
                yield return ShieldReset(boss, player, 220f);
                boss.DropShield(false);
                testEase = true;
                boss.potions = left;
                boss.chi = startChi;
                standStill = false;
                boss.ToIdle(0.2f);
                float e0 = Time.time;
                bool raised = false;
                while (Time.time - e0 < 1.5f && !raised)
                {
                    raised |= boss.mode == Mode.Shield || boss.shieldUp;
                    yield return null;
                }
                standStill = true;
                bool ok = raised == want;
                results.Add($"at ease with {left} potions, chi {startChi:F0}: {(ok ? "PASS" : "FAIL")} raised={raised} ease={boss.Ease:F2}");
                testEase = false;
                boss.potions = Potions;
                yield return new WaitForSeconds(1f);
            }

            if (savedWeapon != null)
            {
                weapons.SetCurrent(savedWeapon);
            }
            if (parry != null)
            {
                parry.AutoParry = oldAuto;
            }
            boss.DropShield(false);
            standStill = false;
            NoShield = true;
            boss.hp = MaxHp;
            Plugin.Log.LogInfo("[HubYi] shield test results:");
            foreach (var r in results)
            {
                Plugin.Log.LogInfo("[HubYi]   shield " + r);
            }
        }

        /// <summary>What of the shield draws, frame by frame (it went missing once the hack end clip was over).</summary>
        private static IEnumerator ShieldTrace(HubYi boss, float secs)
        {
            float t0 = Time.time;
            string last = "";
            while (Time.time - t0 < secs && boss.shieldRoot != null)
            {
                var root = boss.shieldRoot.transform;
                var rs = root.GetComponentsInChildren<SpriteRenderer>(true).Where(r => r.sprite != null).Select(r => $"{r.name}:{(r.gameObject.activeInHierarchy ? "on" : "off")}/{(r.enabled ? "e" : "d")}/a{r.color.a:F2}/{(r.sharedMaterial != null ? r.sharedMaterial.name : "nomat")}/{r.sortingLayerName}{r.sortingOrder}");
                var st = boss.shieldAnim != null && boss.shieldAnim.isActiveAndEnabled ? boss.shieldAnim.GetCurrentAnimatorStateInfo(0) : default;
                var yi = boss.puppet.Animator.GetCurrentAnimatorStateInfo(0);
                string line = $"root={boss.shieldRoot.activeInHierarchy} scale={root.localScale.x:F2} lossy={root.lossyScale.x:F2} pos={root.position} anim={st.shortNameHash}@{st.normalizedTime:F2} yi={(yi.IsName(ShieldClip) ? ShieldClip : yi.shortNameHash.ToString())} [{string.Join(" ", rs)}]";
                if (line.Split('@')[0] != last.Split('@')[0] || Time.frameCount % 15 == 0)
                {
                    Plugin.Log.LogInfo($"[HubYi] shield trace {Time.time - t0:F2} {line}");
                }
                last = line;
                yield return null;
            }
        }

        private static IEnumerator ShieldReset(HubYi boss, Player player, float gap)
        {
            // Held still: no reads, no answers (a roll, a parry, a quick swing's cost) to blur the numbers
            standStill = true;
            boss.ToIdle(999f);
            float w = Time.time;
            while (player.CurrentStateType != PlayerStateType.Normal && Time.time - w < 3f)
            {
                yield return null;
            }
            yield return new WaitForSeconds(0.3f);
            boss.ToIdle(999f);
            player.health.GainFull();
            player.chiContainer.GainFull();
            player.ammo.GainFull();
            boss.hp = MaxHp;
            boss.internalInjury = 0f;
            player.Facing = Facings.Right;
            boss.transform.position = new Vector3(player.transform.position.x + gap, boss.groundY, boss.transform.position.z);
            yield return null;
        }

        /// <summary>
        /// The raising clip on Yi and on the player side by side, frame by frame: shots, the sound players the
        /// clip switches on, and every sprite the player's rig shows that Yi's copy shows differently.
        /// </summary>
        private static IEnumerator HackCompare(HubYi boss, Player player)
        {
            Plugin.Log.LogInfo("[HubYi] ===== test phase hackcmp");
            yield return ShieldReset(boss, player, 90f);
            var pRig = player.animator.transform;
            var yRig = boss.puppet.Animator.transform;
            foreach (var (label, root) in new[] { ("player", pRig), ("yi", yRig) })
            {
                foreach (var sp in root.GetComponentsInChildren<SoundPlayer>(true).Where(x => x.SoundName != null && x.SoundName.ToLower().Contains("hack")))
                {
                    Plugin.Log.LogInfo($"[HackCmp] {label} sound {RelPath(sp.transform, root)} = {sp.SoundName} onEnable={sp.playOnEnable}");
                }
            }
            for (int round = 0; round < 2; round++)
            {
                SoundLog.On = true;
                player.animator.Play(ShieldClip, 0, 0f);
                boss.ToIdle(999f, ShieldClip);
                float t0 = Time.time;
                int shot = 0;
                while (Time.time - t0 < 2.1f)
                {
                    float t = Time.time - t0;
                    if (t >= shot * 0.12f)
                    {
                        var ps = player.animator.GetCurrentAnimatorStateInfo(0);
                        var ys = boss.puppet.Animator.GetCurrentAnimatorStateInfo(0);
                        Plugin.Log.LogInfo($"[HackCmp] r{round} t={t:F2} player {(ps.IsName(ShieldClip) ? "on" : "OFF")} {ps.normalizedTime:F2} yi {(ys.IsName(ShieldClip) ? "on" : "OFF")} {ys.normalizedTime:F2}");
                        if (round == 1)
                        {
                            foreach (var r in pRig.GetComponentsInChildren<SpriteRenderer>(false))
                            {
                                string path = RelPath(r.transform, pRig);
                                bool pOn = r.enabled && r.sprite != null && r.color.a > 0.01f;
                                var yt = path == null ? null : yRig.Find(path);
                                var y = yt != null ? yt.GetComponent<SpriteRenderer>() : null;
                                bool yOn = y != null && y.gameObject.activeInHierarchy && y.enabled && y.sprite != null && y.color.a > 0.01f;
                                if (pOn != yOn || pOn && (y.sprite.name != r.sprite.name || y.sharedMaterial == null))
                                {
                                    Plugin.Log.LogInfo($"[HackCmp] t={t:F2} diff {path}: player {(pOn ? r.sprite.name + " a=" + r.color.a.ToString("F2") : "off")} yi {(y == null ? "missing" : yOn ? y.sprite.name + " a=" + y.color.a.ToString("F2") + " mat=" + (y.sharedMaterial != null ? y.sharedMaterial.name : "null") : $"off(active={y.gameObject.activeInHierarchy} en={y.enabled} sprite={(y.sprite != null ? y.sprite.name : "null")} a={y.color.a:F2})")}");
                                }
                            }
                            AttackAnalyzer.Shot($"hackcmp_{shot:D2}");
                        }
                        shot++;
                    }
                    yield return null;
                }
                SoundLog.On = false;
                boss.ToIdle(999f);
                yield return new WaitForSeconds(0.5f);
            }
            // The raw clip: sampled straight onto Yi's rig with its animator stopped
            var ctrl = player.animator.runtimeAnimatorController;
            var clip = ctrl.animationClips.FirstOrDefault(c => c != null && c.name == ShieldClip);
            Plugin.Log.LogInfo($"[HackCmp] layers player={player.animator.layerCount} yi={boss.puppet.Animator.layerCount} yi controller={boss.puppet.Animator.runtimeAnimatorController.name} clip={(clip != null ? clip.length.ToString("F2") + " events=" + clip.events.Length : "none")}");
            foreach (var c in ctrl.animationClips.Where(c => c != null && (c.name.Contains("Hack") || c.name.Contains("TurnFront"))).Distinct())
            {
                Plugin.Log.LogInfo($"[HackCmp] clip {c.name} len={c.length:F2} loop={c.isLooping}");
            }
            if (clip != null)
            {
                foreach (var e in clip.events)
                {
                    Plugin.Log.LogInfo($"[HackCmp] event {e.time:F2} {e.functionName}({e.stringParameter})");
                }
                var body = yRig.Find("PlayerSprite")?.GetComponent<SpriteRenderer>();
                boss.puppet.Animator.enabled = false;
                string last = null;
                for (float t = 0f; t <= clip.length + 0.001f; t += 1f / 60f)
                {
                    clip.SampleAnimation(yRig.gameObject, t);
                    string name = body != null && body.sprite != null ? body.sprite.name : "null";
                    if (name != last)
                    {
                        Plugin.Log.LogInfo($"[HackCmp] raw {t:F2} ({t / clip.length:F2}) body={name}");
                        last = name;
                    }
                }
                boss.puppet.Animator.enabled = true;
                boss.ToIdle(999f);
            }
        }

        /// <summary>The sphere draws: every node above it on, its renderer on, not faded out; why not, node by node.</summary>
        private static bool ShieldSeen(HubYi boss, out string why)
        {
            var sph = boss.shieldSphere;
            if (sph == null)
            {
                why = "no sphere";
                return false;
            }
            var chain = new System.Collections.Generic.List<string>();
            for (var t = sph.transform; t != null && t != boss.shieldRoot.transform.parent; t = t.parent)
            {
                chain.Add($"{t.name}={(t.gameObject.activeSelf ? "on" : "OFF")}");
            }
            chain.Reverse();
            var anim = boss.shieldAnim;
            string state = "-";
            if (anim != null && anim.isActiveAndEnabled)
            {
                var st = anim.GetCurrentAnimatorStateInfo(0);
                state = new[] { "ShieldStart", "ShieldLoop", "ShieldHitted", "ShieldDestroy" }.FirstOrDefault(n => st.IsName(n)) ?? st.shortNameHash.ToString();
            }
            // The copy only draws: none of its colliders may be on, whatever its clips key
            int cols = boss.shieldRoot.GetComponentsInChildren<Collider2D>(true).Count(c => c.enabled);
            why = $"[{string.Join(" / ", chain)}] renderer={sph.enabled} a={sph.color.a:F2} scale={boss.shieldRoot.transform.localScale.x:F2} state={state} colliders on={cols}";
            return sph.gameObject.activeInHierarchy && sph.enabled && sph.color.a >= 0.5f && sph.sprite != null && state != "ShieldDestroy" && cols == 0;
        }

        private static IEnumerator ShieldRaiseNow(HubYi boss)
        {
            boss.ToIdle(999f);
            if (!boss.shieldUp)
            {
                boss.RaiseShield();
            }
            yield return new WaitForSeconds(0.4f);
        }

        private static IEnumerator ShotOnBreak(HubYi boss, string name)
        {
            while (boss.shieldUp)
            {
                yield return null;
            }
            AttackAnalyzer.Shot(name + "_0");
            yield return new WaitForSeconds(0.1f);
            AttackAnalyzer.Shot(name + "_1");
            yield return new WaitForSeconds(0.2f);
            AttackAnalyzer.Shot(name + "_2");
        }

        private static bool SetBow(PlayerWeaponDataCollection weapons, Bow bow)
        {
            if (bow == Bow.None)
            {
                return true;
            }
            var b = weapons.currentAcquiredList.FirstOrDefault(x => x != null && BowOf(x.name) == bow);
            if (b == null)
            {
                return false;
            }
            weapons.SetCurrent(b);
            Plugin.Log.LogInfo($"[HubYi] shield test bow {b.name}");
            return true;
        }
    }
}
