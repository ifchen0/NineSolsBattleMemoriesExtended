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
