using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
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
            // The bow changed once the arrow is off, Yi only able to answer after that: the arrow is what counts, lying
            // down (the exploding one rolled from, the homing one not) and in the air
            yield return new Case { Id = "D-23-exploding", Gap = 300f, Weapon = Bow.Exploding, Setup = KnockedDown, Input = ShotThenSwap(0.7f, Bow.Homing, true), Watch = 2f, Check = r => Need((r.Has("MARK swapped"), "bow not changed"), (r.Has("the Arrow lying down") || r.Has("the Arrow getting up"), "no roll from the arrow")) };
            yield return new Case { Id = "D-23-homing", Gap = 300f, Weapon = Bow.Homing, Setup = KnockedDown, Input = ShotThenSwap(0.7f, Bow.Piercing, true), Watch = 2f, Check = r => Need((r.Has("MARK swapped"), "bow not changed"), (!r.Has("the Arrow lying down") && !r.Has("the Arrow getting up"), "rolled from a homing arrow")) };
            yield return new Case { Id = "C-10", Gap = 250f, Weapon = Bow.Exploding, YiChi = 2, Input = AirShotThenSwap, Watch = 2f, Check = r => Need((r.Has("MARK swapped"), "bow not changed"), (r.Has("air palm through the Arrow"), "no air palm")) };
            // A dash slash at Yi lying down: the roll waits for its moment
            yield return new Case { Id = "D-11", Gap = 20f, Setup = KnockedDown, Input = AfterFall("DashAttack"), Watch = 2.5f, Check = r => Need((r.Has("lying down") || r.Has("getting up"), "no roll from the slash"), (r.YiClean, "Yi hurt")) };
            // Standing in the blast: away from it, in the open and with the wall behind
            yield return new Case { Id = "D-08", Gap = 300f, Weapon = Bow.Exploding, Setup = InBlast, Watch = 2.5f, Check = r => Need((r.Has("out of the blast"), "no roll out of the blast"), (r.Count("HURT Explosion") <= 2, $"{r.Count("HURT Explosion")} blast hits")) };
            yield return new Case { Id = "D-09", Gap = 300f, Weapon = Bow.Exploding, Setup = InBlastAtWall, Watch = 2.5f, Check = r => Need((r.Has("out of the blast"), "no roll out of the blast"), (r.Count("HURT Explosion") <= 2, $"{r.Count("HURT Explosion")} blast hits")) };
            // Hit by the blast in the air: rolled out of there, not lifted by each hit until it ends
            yield return new Case { Id = "D-12", Gap = 300f, Weapon = Bow.Exploding, Setup = InBlast, Input = HopInBlast, Watch = 2.5f, Check = r => Need((r.Has("MARK hop"), "no hop"), (r.Has("air roll left out of the blast") || r.Has("air roll right out of the blast"), "no air roll out of the blast"), (r.Count("HURT Explosion") <= 4, $"{r.Count("HURT Explosion")} blast hits")) };
            // In the blast with the roll on its cooldown: out with the palm
            yield return new Case { Id = "D-13", Gap = 300f, Weapon = Bow.Exploding, YiChi = 2, Setup = InBlastNoRoll, Watch = 2f, Check = r => Need((r.Has("out of the blast on"), "no palm out of the blast"), (r.Count("HURT Explosion") <= 3, $"{r.Count("HURT Explosion")} blast hits")) };
            // An arrow no parry stops, in the air with no roll: the palm through it, not knocked out of
            yield return new Case { Id = "C-08", Gap = 250f, Weapon = Bow.Exploding, YiChi = 2, Input = NoRollThenArrow, Watch = 2f, Check = r => Need((r.Has("air palm through the Arrow"), "no air palm"), (!r.Between("air palm through", "no such event", "-> Hurt"), "knocked out of the palm")) };
            // No roll and no chi: nothing the player could not do
            yield return new Case { Id = "C-09", Gap = 250f, Weapon = Bow.Exploding, YiChi = 0, Input = NoRollThenArrow, Watch = 2f, Check = r => Need((r.Has("no air roll left"), "not read"), (!r.Has("air roll away"), "rolled on the cooldown")) };
        }

        private static IEnumerator InBlastNoRoll(HubYi boss, Player player, CaseRun run)
        {
            yield return InBlast(boss, player, run);
            boss.yiRollReadyAt = Time.time + 1.5f;
        }

        /// <summary>An arrow, and another bow in hand as soon as it has left; Yi's roll ready only then, or as it is.</summary>
        private static Func<HubYi, Player, CaseRun, IEnumerator> ShotThenSwap(float delay, Bow to, bool rollLate)
        {
            return (boss, player, run) => ShotThenSwapRun(boss, player, delay, to, rollLate);
        }

        private static IEnumerator ShotThenSwapRun(HubYi boss, Player player, float delay, Bow to, bool rollLate)
        {
            yield return new WaitForSeconds(delay);
            boss.StartCoroutine(PlayerMoveMeter.Perform("Arrow"));
            float t0 = Time.time;
            while (player.CurrentStateType != PlayerStateType.ShootArrow && Time.time - t0 < 0.5f)
            {
                yield return null;
            }
            float shot = Time.time;
            if (rollLate)
            {
                boss.yiRollReadyAt = shot + ArrowLeavesAt + 0.05f;
            }
            while (Time.time - shot < ArrowLeavesAt + 0.02f)
            {
                yield return null;
            }
            var weapons = player.weaponDataCollection;
            var other = weapons.currentAcquiredList.FirstOrDefault(x => x != null && BowOf(x.name) == to);
            if (other != null)
            {
                weapons.SetCurrent(other);
                Rec("MARK swapped");
            }
        }

        /// <summary>Yi in the air with no roll, the arrow answered only once the bow is changed.</summary>
        private static IEnumerator AirShotThenSwap(HubYi boss, Player player, CaseRun run)
        {
            boss.yiRollReadyAt = Time.time + 3f;
            boss.YiJumpsUp();
            boss.StartCoroutine(ShotThenSwapRun(boss, player, 0.05f, Bow.Homing, false));
            float t0 = Time.time;
            while (!run.Has("MARK swapped") && Time.time - t0 < 1f)
            {
                boss.seen = Read.None;
                yield return null;
            }
            boss.AirReact(Read.Arrow, player.transform.position.x - boss.transform.position.x);
            yield return new WaitForSeconds(1.5f);
        }

        private static IEnumerator NoRollThenArrow(HubYi boss, Player player, CaseRun run)
        {
            boss.yiRollReadyAt = Time.time + 3f;
            yield return JumpThen("Arrow", 0.05f)(boss, player, run);
        }

        /// <summary>Yi put just off the ground in the blast, where its next hit finds him in the air.</summary>
        private static IEnumerator HopInBlast(HubYi boss, Player player, CaseRun run)
        {
            Rec("MARK hop");
            boss.transform.position += new Vector3(0f, 15f, 0f);
            boss.KnockBack(0f, 100f, "HurtInAirKnockBack");
            yield return null;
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
