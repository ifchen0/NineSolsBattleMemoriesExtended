using UnityEngine;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Yi's health sets how loose he plays: at full health he reacts later, lets some moves come, rests after
    /// his attacks and does not chase every opening; as it runs down he tightens up, to his full strength at
    /// half health and under.
    /// The potions he still has do not count (he seldom gets the time to drink them). Once he has been killed
    /// (the revive used) or has drunk all his potions, he plays at full strength for the rest of the fight.
    /// </summary>
    internal partial class HubYi
    {
        /// <summary>Added to the reaction time at full ease.</summary>
        private const float EaseReact = 0.1f;

        /// <summary>Chance at full ease that a move he would defend against is let come.</summary>
        private const float EaseSkipGuard = 0.35f;

        /// <summary>Added to the rest after his own combo or dash attack at full ease.</summary>
        private const float EaseRecover = 0.25f;

        /// <summary>Chance at full ease that an opening of the player's is not chased.</summary>
        private const float EaseSkipPursue = 0.5f;

        /// <summary>Health share under which he is at full strength.</summary>
        private const float EaseFloorHp = 0.5f;

        /// <summary>1 at full health down to 0 at EaseFloorHp and under; 0 once the revive is used or the potions are gone.</summary>
        private float Ease
        {
            get
            {
                // Killed once or out of potions, he is at full strength from then on; tests measure him at full
                // strength, unless they ask for the ease
                if (reviveUsed || potions <= 0 || (!string.IsNullOrEmpty(TestOnly) && !TestOnly.Contains("ease") && !testEase))
                {
                    return 0f;
                }
                return Mathf.Clamp01((hp / MaxHp - EaseFloorHp) / (1f - EaseFloorHp));
            }
        }

        /// <summary>A roll against the given chance at full ease; logged when it lets the thing go.</summary>
        private bool EaseSkips(float rate, string what)
        {
            float ease = Ease;
            // Test cases: every answer is given
            if (ease <= 0f || caseEvents != null || YiRandom.Value >= rate * ease)
            {
                return false;
            }
            Think($"at ease {ease:F2}: {what}");
            return true;
        }
    }
}
