using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Animations;

namespace NineSolsMemoryPractice
{
    internal partial class HubYi
    {
        private static readonly AccessTools.FieldRef<SpriteFollower, InstanceConsumer> FollowerConsumerRef =
            AccessTools.FieldRefAccess<SpriteFollower, InstanceConsumer>("targetConsumer");
        private static readonly AccessTools.FieldRef<SpriteFollower, float> FollowerAnchorYRef =
            AccessTools.FieldRefAccess<SpriteFollower, float>("anchorY");

        /// <summary>
        /// A floor shadow like the player's, where the room draws one: the room's shadow root for the player (a
        /// position constraint on the player, and sprites that copy the player's body frame each frame) copied,
        /// with the copy following Yi's body. Rooms without a player shadow give Yi none either.
        /// </summary>
        private void BuildShadow(Transform rig)
        {
            var player = Player.i;
            var playerBody = player != null ? player.animator.transform.Find("PlayerSprite")?.GetComponent<SpriteRenderer>() : null;
            var yiBody = rig.Find("PlayerSprite")?.GetComponent<SpriteRenderer>();
            if (playerBody == null || yiBody == null)
            {
                return;
            }
            var followers = Object.FindObjectsOfType<SpriteFollower>()
                .Where(f => f.gameObject.scene == SingletonBehaviour<GameCore>.Instance.gameLevel.gameObject.scene && FollowsRenderer(f, playerBody))
                .ToList();
            var root = followers.Select(f => f.transform.parent).FirstOrDefault(p => p != null && p.GetComponent<PositionConstraint>() != null);
            if (root == null)
            {
                Plugin.Log.LogInfo($"[HubYi] no player shadow in this room ({followers.Count} followers of the player's body)");
                return;
            }
            var copy = Instantiate(root.gameObject, transform);
            copy.name = "YiShadowRoot";
            var constraint = copy.GetComponent<PositionConstraint>();
            if (constraint != null && constraint.sourceCount > 0)
            {
                var src = constraint.GetSource(0);
                src.sourceTransform = transform;
                constraint.SetSource(0, src);
            }
            int n = 0;
            foreach (var f in copy.GetComponentsInChildren<SpriteFollower>(true))
            {
                var consumer = f.GetComponent<InstanceConsumer>();
                if (consumer != null)
                {
                    Destroy(consumer);
                }
                FollowerConsumerRef(f) = null;
                f.followRenderer = yiBody;
                FollowerAnchorYRef(f) = yiBody.transform.position.y;
                n++;
            }
            Plugin.Log.LogInfo($"[HubYi] shadow copied from {root.name} under {root.parent?.name}: {n} sprites");
        }

        private static bool FollowsRenderer(SpriteFollower f, SpriteRenderer target)
        {
            try
            {
                return f.FollowRenderer == target;
            }
            catch
            {
                // A follower whose instance reference is not set up in this room
                return false;
            }
        }
    }
}
