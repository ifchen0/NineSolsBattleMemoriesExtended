using System.Collections;
using UnityEngine;
using B = NineSolsMemoryPractice.FakePlayer.Button;

namespace NineSolsMemoryPractice
{
    internal partial class HubYi
    {
        /// <summary>Test phase "pad": each input through the virtual pad, against a boss held still.</summary>
        private static IEnumerator PadSmokeTest(HubYi boss, Player player)
        {
            Plugin.Log.LogInfo("[HubYi] ===== test phase pad");
            standStill = true;
            boss.ToIdle(999f);
            boss.transform.position = new Vector3(player.transform.position.x + 250f, boss.groundY, boss.transform.position.z);
            FakePlayer.Attach();
            var watch = boss.StartCoroutine(WatchPlayer(player));
            try
            {
                yield return new WaitForSeconds(0.3f);
                Plugin.Log.LogInfo("[HubYi] pad: walk right 0.5 s");
                FakePlayer.Stick(1f);
                yield return new WaitForSeconds(0.5f);
                FakePlayer.Stick(0f);
                yield return new WaitForSeconds(0.3f);
                Plugin.Log.LogInfo("[HubYi] pad: three taps of attack");
                for (int i = 0; i < 3; i++)
                {
                    yield return FakePlayer.Press(B.Attack);
                    yield return new WaitForSeconds(0.25f);
                }
                yield return new WaitForSeconds(0.6f);
                Plugin.Log.LogInfo("[HubYi] pad: forward jump, held, slash at 0.25 s");
                FakePlayer.Stick(1f);
                FakePlayer.Set(B.Jump, true);
                yield return new WaitForSeconds(0.25f);
                yield return FakePlayer.Press(B.Attack);
                FakePlayer.Set(B.Jump, false);
                yield return new WaitForSeconds(0.6f);
                FakePlayer.Stick(0f);
                yield return new WaitForSeconds(0.5f);
                Plugin.Log.LogInfo("[HubYi] pad: charge held 1.6 s, then let go");
                yield return FakePlayer.Press(B.Attack, 1.6f);
                yield return new WaitForSeconds(0.8f);
                Plugin.Log.LogInfo("[HubYi] pad: dodge left");
                FakePlayer.Stick(-1f);
                yield return FakePlayer.Press(B.Dodge);
                FakePlayer.Stick(0f);
                yield return new WaitForSeconds(0.6f);
                Plugin.Log.LogInfo("[HubYi] pad: parry");
                yield return FakePlayer.Press(B.Parry);
                yield return new WaitForSeconds(0.6f);
                Plugin.Log.LogInfo("[HubYi] pad: talisman palm");
                player.chiContainer.GainFull();
                yield return FakePlayer.Press(B.Foo);
                yield return new WaitForSeconds(1.2f);
                // The palm onto the boss, then the talisman button held to set it off; the log gives how long
                // the detonation takes from the press
                boss.transform.position = new Vector3(player.transform.position.x + (player.Facing == Facings.Right ? 70f : -70f), boss.groundY, boss.transform.position.z);
                player.chiContainer.GainFull();
                Plugin.Log.LogInfo("[HubYi] pad: palm onto Yi, then talisman held 1.5 s");
                yield return FakePlayer.Press(B.Foo);
                yield return new WaitForSeconds(0.15f);
                yield return FakePlayer.Press(B.Foo, 1.5f);
                yield return new WaitForSeconds(1.5f);
                Plugin.Log.LogInfo("[HubYi] pad: palm onto Yi, then talisman tapped");
                player.chiContainer.GainFull();
                yield return FakePlayer.Press(B.Foo);
                yield return new WaitForSeconds(0.15f);
                yield return FakePlayer.Press(B.Foo);
                yield return new WaitForSeconds(1.5f);
            }
            finally
            {
                boss.StopCoroutine(watch);
                FakePlayer.Detach();
                standStill = false;
            }
        }

        /// <summary>Test phase "detonate": palm onto a low boss and the detonation held, with and without 無懼玉.</summary>
        private static IEnumerator PadDetonateTest(HubYi boss, Player player)
        {
            Plugin.Log.LogInfo("[HubYi] ===== test phase detonate");
            var endure = player.mainAbilities.EndureFooExplodeJade;
            bool endureWas = endure.equipped.CurrentValue;
            FakePlayer.Attach();
            var watch = boss.StartCoroutine(WatchPlayer(player));
            try
            {
                foreach (bool withEndure in new[] { false, false, false, true, true, true })
                {
                    standStill = true;
                    boss.ToIdle(999f);
                    yield return new WaitForSeconds(0.8f);
                    endure.equipped.CurrentValue = withEndure;
                    boss.hp = MaxHp * 0.3f;
                    boss.potions = 3;
                    player.health.GainFull();
                    player.chiContainer.GainFull();
                    int face = player.Facing == Facings.Right ? 1 : -1;
                    boss.transform.position = new Vector3(player.transform.position.x + face * 70f, boss.groundY, boss.transform.position.z);
                    yield return null;
                    float hp0 = boss.hp;
                    float hurt0 = player.health.currentValue;
                    Plugin.Log.LogInfo($"[HubYi] detonate case 無懼玉={endure.IsActivated}");
                    FakePlayer.Set(B.Foo, true);
                    yield return null;
                    var acts = player.playerInput.gameplayActions;
                    Plugin.Log.LogInfo($"[HubYi] pad foo pressed={acts.FooAttack.IsPressed} enabled={acts.FooAttack.Enabled} setEnabled={acts.Enabled} device={(acts.Device != null ? acts.Device.Name : "none")} state={player.CurrentStateType} chi={player.chiContainer.Value} input={player.playerInput.CurrentActions?.GetType().Name}");
                    // Held still until the palm sticks (else he often reads the palm and rolls through it)
                    FakePlayer.Set(B.Foo, true);
                    float tp = Time.time;
                    while (!boss.TalismanOnMe && Time.time - tp < 0.6f)
                    {
                        yield return null;
                    }
                    FakePlayer.Set(B.Foo, false);
                    standStill = false;
                    boss.idleFor = 0f;
                    yield return new WaitForSeconds(0.1f);
                    yield return FakePlayer.Press(B.Foo, 1.2f);
                    yield return new WaitForSeconds(1f);
                    Plugin.Log.LogInfo($"[HubYi] detonate case end: yi hp {hp0:F0} -> {boss.hp:F0} ({(boss.hp < hp0 - 200f ? "BLASTED" : "clear")}), player hp {hurt0:F0} -> {player.health.currentValue:F0}");
                    boss.ExpirePlayerFoo();
                }
            }
            finally
            {
                endure.equipped.CurrentValue = endureWas;
                boss.StopCoroutine(watch);
                FakePlayer.Detach();
                standStill = false;
                boss.hp = MaxHp;
            }
        }

        /// <summary>
        /// Test phase "yiblast": Yi's palm sticks on the player, held still, and he detonates it at level 1; the
        /// player stands, or rolls so its invincibility covers the blast. The blast lands either way.
        /// </summary>
        private static IEnumerator PadYiBlastTest(HubYi boss, Player player)
        {
            Plugin.Log.LogInfo("[HubYi] ===== test phase yiblast");
            FakePlayer.Attach();
            var watch = boss.StartCoroutine(WatchPlayer(player));
            try
            {
                foreach (bool roll in new[] { false, true, true })
                {
                    standStill = true;
                    boss.ToIdle(999f);
                    yield return new WaitForSeconds(0.8f);
                    player.health.GainFull();
                    boss.chi = 3f;
                    int face = player.Facing == Facings.Right ? 1 : -1;
                    boss.transform.position = new Vector3(player.transform.position.x + face * 70f, boss.groundY, boss.transform.position.z);
                    boss.Face(-face);
                    yield return null;
                    float hp0 = player.health.currentValue;
                    Plugin.Log.LogInfo($"[HubYi] yiblast case roll={roll}");
                    boss.StartFoo(false, 1);
                    float t0 = Time.time;
                    while (!(boss.mode == Mode.Foo && boss.fooPhase == FooPhase.Charge) && Time.time - t0 < 1.5f)
                    {
                        yield return null;
                    }
                    if (boss.mode != Mode.Foo)
                    {
                        Plugin.Log.LogInfo($"[HubYi] yiblast case: no charge ({boss.ModeName})");
                        continue;
                    }
                    if (roll)
                    {
                        // The first level commits 0.25 s into the charge and the blast follows 0.067 s later:
                        // the roll pressed 0.15 s in is in its invincibility then
                        yield return new WaitForSeconds(0.15f);
                        Plugin.Log.LogInfo($"[HubYi] yiblast player rolls at charge {Time.time - t0:F2}");
                        yield return FakePlayer.Press(B.Dodge);
                    }
                    yield return new WaitForSeconds(1.2f);
                    Plugin.Log.LogInfo($"[HubYi] yiblast case end: roll={roll} player hp {hp0:F0} -> {player.health.currentValue:F0} ({(player.health.currentValue < hp0 - 1f ? "BLASTED" : "clear")})");
                }
            }
            finally
            {
                boss.StopCoroutine(watch);
                FakePlayer.Detach();
                standStill = false;
            }
        }

        /// <summary>Test phase "knockdown": Yi knocked down near the player and far from it; the clips it goes through.</summary>
        private static IEnumerator KnockDownTest(HubYi boss, Player player)
        {
            Plugin.Log.LogInfo("[HubYi] ===== test phase knockdown");
            var ctl = boss.puppet.Animator.runtimeAnimatorController;
            foreach (var c in ctl.animationClips)
            {
                if (c.name.Contains("HurtLarge") || c.name.Contains("LieDown") || c.name.Contains("GetUp") || c.name.Contains("FallToGround"))
                {
                    Plugin.Log.LogInfo($"[HubYi] clip {c.name} {c.length:F2}s loop={c.isLooping} events: " + string.Join(", ", System.Linq.Enumerable.Select(c.events, e => $"{e.time:F2} {e.functionName}({e.intParameter},{e.stringParameter},{(e.objectReferenceParameter != null ? e.objectReferenceParameter.name : "")})")));
                }
            }
            try
            {
                int n = 0;
                foreach (float gap in new[] { 90f, 90f, 90f, 400f, 400f, 400f, -400f })
                {
                    // The last case (-400): Yi stays down far away, then the player is put close to him
                    bool approach = gap < 0f;
                    forceStayDown = approach;
                    bool moved = false;
                    standStill = true;
                    boss.ToIdle(999f);
                    yield return new WaitForSeconds(0.8f);
                    player.health.GainFull();
                    int face = player.Facing == Facings.Right ? 1 : -1;
                    boss.transform.position = new Vector3(player.transform.position.x + face * Mathf.Abs(gap), boss.groundY, boss.transform.position.z);
                    boss.Face(-face);
                    yield return null;
                    standStill = false;
                    Plugin.Log.LogInfo($"[HubYi] knockdown case gap={gap}");
                    boss.HurtLarge();
                    float t0 = Time.time;
                    string last = "";
                    n++;
                    while (Time.time - t0 < 4f && (boss.mode == Mode.Hurt || Time.time - t0 < 0.1f))
                    {
                        var info = boss.puppet.Animator.GetCurrentAnimatorStateInfo(0);
                        string now = $"{boss.ModeName} lie={boss.lie} clip={boss.hurtAnim} playing={boss.puppet.IsPlaying(boss.hurtAnim)} air={boss.Airborne}";
                        if (now != last)
                        {
                            Plugin.Log.LogInfo($"[HubYi] knockdown {Time.time - t0:F2} {now} t={info.normalizedTime:F2} y={boss.transform.position.y - boss.groundY:F0}");
                            last = now;
                        }
                        if (approach && !moved && boss.lie == Lie.Down && boss.lieChosen && boss.modeTime - boss.hurtAnimAt > 0.3f)
                        {
                            moved = true;
                            float side = player.transform.position.x < boss.transform.position.x ? -1f : 1f;
                            player.transform.position = new Vector3(boss.transform.position.x + side * 100f, player.transform.position.y, player.transform.position.z);
                            Plugin.Log.LogInfo($"[HubYi] knockdown {Time.time - t0:F2} player put 100 from Yi lying down");
                        }
                        yield return null;
                    }
                    Plugin.Log.LogInfo($"[HubYi] knockdown case end {Time.time - t0:F2}s in {boss.ModeName}");
                    if (n == 1)
                    {
                        yield return new WaitForSeconds(0.1f);
                    }
                }
            }
            finally
            {
                standStill = false;
                forceStayDown = false;
            }
        }

        /// <summary>Test phase "heldcharge": Yi holds a full charge, the player swings at him through the pad.</summary>
        private static IEnumerator PadHeldChargeTest(HubYi boss, Player player, PlayerParryState parry)
        {
            Plugin.Log.LogInfo("[HubYi] ===== test phase heldcharge");
            bool oldAuto = parry != null && parry.AutoParry;
            if (parry != null)
            {
                parry.AutoParry = false;
            }
            FakePlayer.Attach();
            var watch = boss.StartCoroutine(WatchPlayer(player));
            try
            {
                foreach (var (chiAt, gap, full) in new[] { (3, 150f, false), (0, 150f, false), (3, 200f, true) })
                {
                    standStill = true;
                    boss.ToIdle(999f);
                    yield return new WaitForSeconds(0.8f);
                    boss.hp = MaxHp;
                    boss.chi = chiAt;
                    player.health.GainFull();
                    int face = player.Facing == Facings.Right ? 1 : -1;
                    boss.transform.position = new Vector3(player.transform.position.x + face * gap, boss.groundY, boss.transform.position.z);
                    boss.Face(-face);
                    boss.StartCharge(false);
                    standStill = false;
                    Plugin.Log.LogInfo($"[HubYi] heldcharge case chi={chiAt} gap={gap} full={full}");
                    float t0 = Time.time;
                    // Full: out of the big sword's reach (184) he holds it. Glowing: the attack is parried, the charge kept
                    int stage = full ? 3 : 2;
                    while (boss.mode == Mode.ChargeUp && boss.chargeStage < stage && Time.time - t0 < 2.5f)
                    {
                        yield return null;
                    }
                    if (full)
                    {
                        yield return new WaitForSeconds(0.4f);
                    }
                    Plugin.Log.LogInfo($"[HubYi] heldcharge held {Time.time - t0:F2}s ({boss.ModeName}), the player rolls in and slashes");
                    FakePlayer.Stick(face);
                    yield return FakePlayer.Press(B.Dodge);
                    yield return new WaitForSeconds(0.08f);
                    yield return FakePlayer.Press(B.Attack);
                    FakePlayer.Stick(0f);
                    yield return new WaitForSeconds(0.4f);
                    yield return FakePlayer.Press(B.Attack);
                    yield return new WaitForSeconds(2.2f);
                    Plugin.Log.LogInfo($"[HubYi] heldcharge case end: player hp {player.health.currentValue:F0}, chi={boss.chi}");
                }
            }
            finally
            {
                boss.StopCoroutine(watch);
                FakePlayer.Detach();
                standStill = false;
                if (parry != null)
                {
                    parry.AutoParry = oldAuto;
                }
            }
        }

        /// <summary>Logs the player's state changes with position and speed while a pad test runs.</summary>
        private static IEnumerator WatchPlayer(Player player)
        {
            var last = (PlayerStateType)(-1);
            bool ground = true;
            while (true)
            {
                if (player.CurrentStateType != last || player.IsOnGround != ground)
                {
                    last = player.CurrentStateType;
                    ground = player.IsOnGround;
                    Plugin.Log.LogInfo($"[HubYi] pad {Time.time:F2} player {last} ground={ground} x={player.transform.position.x:F0} y={player.transform.position.y:F0} v=({player.Velocity.x:F0},{player.Velocity.y:F0}) charge={player.AttackChargedTimer:F2}");
                }
                yield return null;
            }
        }
    }
}
