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
