using UnityEngine;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// A charge kept through parries, as the player holds attack while parrying: once the charge glows, an
    /// attack at Yi is parried and the charge stays; after the parry it is full again and waits for its moment
    /// (the player in reach, or open after a parry or a whiff), at most HeldChargeMax past full.
    /// </summary>
    internal partial class HubYi
    {
        /// <summary>Longest a full charge waits for its moment, past the time it is full.</summary>
        private const float HeldChargeMax = 1.5f;

        /// <summary>A parry is made with the charge kept: once it is over, the charge goes on.</summary>
        private bool chargeKept;

        /// <summary>Whether a read is parried with the charge kept (a glowing charge, an attack that a parry stops).</summary>
        private bool ParryKeepingCharge(Read s, float dx)
        {
            if (mode != Mode.ChargeUp || chargeStage < 2 || chargeAir)
            {
                return false;
            }
            bool parriable = s == Read.Swing || s == Read.AirSwing || s == Read.DashIn || s == Read.Other || s == Read.ChargeRelease;
            if (!(parriable && Mathf.Abs(dx) < 130f) && !(s == Read.Arrow && ArrowParriable))
            {
                return false;
            }
            Think($"parry the {s} keeping the charge");
            chargeKept = true;
            StartParry(dx);
            return true;
        }

        /// <summary>The parry with the charge kept is over: full again, waiting for its moment.</summary>
        private bool ResumeKeptCharge()
        {
            if (!chargeKept)
            {
                return false;
            }
            chargeKept = false;
            SetMode(Mode.ChargeUp);
            modeTime = ChargedAt;
            chargeStage = 3;
            chargeAir = false;
            chargeRelease = ChargedAt;
            puppet.MoveScale = 0f;
            puppet.Play("Idle");
            ChargeFx(false, true);
            Think("charge kept after the parry");
            return true;
        }

        /// <summary>The reach of the charged attack Yi would let go now: the big sword's with the chi for it.</summary>
        private float HeldChargeReach => chi >= BigSwordChi ? BigChargeReach : PlainChargeReach;

        /// <summary>
        /// A full charge at its release time, any charge on the ground and not only one kept through a parry:
        /// let go now when the player is in reach and not parrying, or it has waited long enough; else held on
        /// (out of reach the swing would miss, open or not).
        /// </summary>
        private bool HeldChargeGoes(Player player, float dx)
        {
            if (modeTime >= ChargedAt + HeldChargeMax || player == null)
            {
                return true;
            }
            return Mathf.Abs(dx) <= HeldChargeReach && player.CurrentStateType != PlayerStateType.Parry;
        }
    }
}
