using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using B = NineSolsMemoryPractice.FakePlayer.Button;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Auto test phase "cases": the exploding arrow's blast, which stays on the ground and hits again every 0.17 s.
    /// In play (2026-12-25) shots kept up on Yi knocked down held him in the hurt from half his health to none.
    /// </summary>
    internal partial class HubYi
    {
        private static IEnumerable<Case> BlastCases()
        {
            // The play's own order: knocked down from afar, then three exploding arrows one after another
            yield return new Case { Id = "D-07", Gap = 300f, Weapon = Bow.Exploding, Setup = KnockedDown, Input = BlastShots(0.6f, 3), Watch = 5f, Check = r => Need((r.Count("MARK shot") == 3, "not three shots"), (r.Count("HURT Explosion") <= BlastHitsMost, $"{r.Count("HURT Explosion")} blast hits")) };
            // The same with Yi free to go after the player once out
            yield return new Case { Id = "D-07-free", Gap = 300f, Weapon = Bow.Exploding, NoPotion = true, Free = true, Setup = KnockedDown, Input = BlastShots(0.6f, 3), Watch = 5f, Check = r => Need((r.Count("MARK shot") == 3, "not three shots"), (r.Count("HURT Explosion") <= BlastHitsMost, $"{r.Count("HURT Explosion")} blast hits")) };
            // One shot at Yi lying down
            yield return new Case { Id = "D-10", Gap = 300f, Weapon = Bow.Exploding, Setup = KnockedDown, Input = BlastShots(0.7f, 1), Watch = 2.5f, Check = r => Need((r.Has("the Arrow lying down") || r.Has("the Arrow getting up"), "no roll from the arrow"), (r.YiClean, "Yi hurt")) };
            yield return new Case { Id = "D-10-pierce", Gap = 300f, Weapon = Bow.Piercing, Setup = KnockedDown, Input = BlastShots(0.7f, 1), Watch = 2.5f, Check = r => Need((r.Has("the Arrow lying down") || r.Has("the Arrow getting up"), "no roll from the arrow"), (r.YiClean, "Yi hurt")) };
            // A dash slash at Yi lying down: the roll waits for its moment
            yield return new Case { Id = "D-11", Gap = 20f, Setup = KnockedDown, Input = AfterFall("DashAttack"), Watch = 2.5f, Check = r => Need((r.Has("lying down") || r.Has("getting up"), "no roll from the slash"), (r.YiClean, "Yi hurt")) };
            // Standing in the blast: away from it, in the open and with the wall behind
            yield return new Case { Id = "D-08", Gap = 300f, Weapon = Bow.Exploding, Setup = InBlast, Watch = 2.5f, Check = r => Need((r.Has("out of the blast"), "no roll out of the blast"), (r.Count("HURT Explosion") <= 2, $"{r.Count("HURT Explosion")} blast hits")) };
            yield return new Case { Id = "D-09", Gap = 300f, Weapon = Bow.Exploding, Setup = InBlastAtWall, Watch = 2.5f, Check = r => Need((r.Has("out of the blast"), "no roll out of the blast"), (r.Count("HURT Explosion") <= 2, $"{r.Count("HURT Explosion")} blast hits")) };
        }

        /// <summary>Three arrows' blasts, one or two hits of each before he is out (without the way out: about 25).</summary>
        private const int BlastHitsMost = 6;

        private static IEnumerator KnockedDown(HubYi boss, Player player, CaseRun run)
        {
            boss.HurtLarge();
            yield return null;
        }

        private static Func<HubYi, Player, CaseRun, IEnumerator> AfterFall(string move)
        {
            return (boss, player, run) => MoveLater(move, 0.7f);
        }

        /// <summary>The player's shots one after another, as fast as the state lets them go.</summary>
        private static Func<HubYi, Player, CaseRun, IEnumerator> BlastShots(float delay, int shots)
        {
            return (boss, player, run) => BlastShotsRun(player, delay, shots);
        }

        private static IEnumerator BlastShotsRun(Player player, float delay, int shots)
        {
            yield return new WaitForSeconds(delay);
            for (int k = 0; k < shots; k++)
            {
                float t0 = Time.time;
                while (player.CurrentStateType != PlayerStateType.Normal && Time.time - t0 < 2f)
                {
                    yield return null;
                }
                player.ammo.GainFull();
                yield return FakePlayer.Press(B.Arrow);
                t0 = Time.time;
                while (player.CurrentStateType != PlayerStateType.ShootArrow && Time.time - t0 < 0.3f)
                {
                    yield return null;
                }
                if (player.CurrentStateType == PlayerStateType.ShootArrow)
                {
                    Rec("MARK shot");
                }
            }
        }

        /// <summary>Yi held still until the exploding arrow has hit him: the case starts in its blast.</summary>
        private static IEnumerator InBlast(HubYi boss, Player player, CaseRun run)
        {
            float hp = boss.hp;
            yield return FakePlayer.Press(B.Arrow);
            float t0 = Time.time;
            while (boss.hp >= hp && Time.time - t0 < 2f)
            {
                yield return null;
            }
            if (boss.hp >= hp)
            {
                run.Events.Add("SETUP the arrow did not hit");
            }
        }

        private static IEnumerator InBlastAtWall(HubYi boss, Player player, CaseRun run)
        {
            yield return WallBehindYi(boss, player, run);
            player.transform.position = new Vector3(boss.transform.position.x - run.Gap, player.transform.position.y, player.transform.position.z);
            yield return InBlast(boss, player, run);
        }
    }
}
