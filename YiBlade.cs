using System.Collections.Generic;
using UnityEngine;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// A pooled object of the player's that Yi has borrowed: a hit effect, or the chi blade his sword wave
    /// shoots. Its own dealers (attacks on monsters) are switched off while Yi has it, and put back as it goes
    /// back to the pool, so the player's next use of the same object is untouched. On the chi blade it also owns
    /// Yi's dealer that hits the player once: as the player's blade on a monster, a hit explodes on the target
    /// and the blade flies on through until its life (about 0.26 s) runs out.
    /// </summary>
    internal class YiBlade : MonoBehaviour, IParriableOwner
    {
        private readonly List<(EffectDealer dealer, EffectType type, bool on)> saved = new List<(EffectDealer, EffectType, bool)>();
        private HubYi boss;
        private GameObject damage;
        private GameObject hitFx;
        private ParriableAttackEffect parry;
        private bool done;

        internal int Muted => saved.Count;

        public ParriableAttackEffect GetParriable => parry;
        public MonsterBase BindMonster => null;

        internal static YiBlade Borrow(GameObject go, HubYi boss)
        {
            var b = go.AddComponent<YiBlade>();
            b.boss = boss;
            foreach (var d in go.GetComponentsInChildren<EffectDealer>(true))
            {
                b.saved.Add((d, d.type, d.enabled));
                d.type = (EffectType)0;
                d.enabled = false;
            }
            return b;
        }

        internal void Arm(GameObject damage, GameObject hitFx, ParriableAttackEffect parry)
        {
            this.damage = damage;
            this.hitFx = hitFx;
            this.parry = parry;
        }

        public void ParriedByPlayer(ParryResultData parryResult)
        {
            Spend("parried");
        }

        /// <summary>
        /// The blade's one hit is spent: on a hit the target explodes (its hit effect), and the blade flies on
        /// without hurting again; the player's blade does not stop on a monster either (its HitTargeDone
        /// transition is off).
        /// </summary>
        internal void Spend(string why)
        {
            if (done || damage == null)
            {
                return;
            }
            done = true;
            var col = damage.GetComponent<Collider2D>();
            if (why == "hit" && boss != null)
            {
                boss.PlayHitFx(hitFx, col, "chi blade");
            }
            damage.SetActive(false);
            Plugin.Log.LogInfo($"[HubYi] {Time.time:F2} chi blade spent ({why}) at {transform.position}");
        }

        private void OnDisable()
        {
            foreach (var (dealer, type, on) in saved)
            {
                if (dealer != null)
                {
                    dealer.type = type;
                    dealer.enabled = on;
                }
            }
            saved.Clear();
            if (damage != null)
            {
                Destroy(damage);
            }
            if (boss != null)
            {
                Plugin.Log.LogInfo($"[HubYi] {Time.time:F2} borrowed {name} back to the pool");
            }
            Destroy(this);
        }
    }
}
