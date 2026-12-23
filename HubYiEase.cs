using UnityEngine;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// How much health Yi still has in all, his own, his potions' and his revive's, sets how loose he plays:
    /// with all of it he reacts later, lets some moves come, rests after his attacks and does not chase every
    /// opening; as it runs out he tightens up to his full strength. Once he has been killed (the revive used),
    /// he plays at full strength for the rest of the fight: he seldom gets the time to drink, so the potions
    /// left would keep him loose after it.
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

        /// <summary>1 at full health with all three potions and the revive, 0 with nothing left.</summary>
        private float Ease
        {
            get
            {
                // Killed once, he is at full strength from then on; tests measure him at full strength, unless they
                // ask for the ease
                if (reviveUsed || (!string.IsNullOrEmpty(TestOnly) && !TestOnly.Contains("ease")))
                {
                    return 0f;
                }
                // The revive brings him back to a quarter of his health
                float revive = MaxHp * 0.25f;
                return (hp + potions * HealAmount + revive) / (MaxHp + Potions * HealAmount + revive);
            }
        }

        /// <summary>A roll against the given chance at full ease; logged when it lets the thing go.</summary>
        private bool EaseSkips(float rate, string what)
        {
            float ease = Ease;
            if (ease <= 0f || YiRandom.Value >= rate * ease)
            {
                return false;
            }
            Think($"at ease {ease:F2}: {what}");
            return true;
        }
    }
}
