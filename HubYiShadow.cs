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
        private static readonly AccessTools.FieldRef<SpriteFollower, float> FollowerAnchorZRef =
            AccessTools.FieldRefAccess<SpriteFollower, float>("myAnchorZ");

        /// <summary>
        /// A floor shadow like the player's, where the room draws one: the room's shadow root for the player (under
        /// an object that follows the player, held to the floor's height by a position constraint, with sprites that
        /// copy the player's body frame each frame) copied under Yi, with the copy following Yi's body. Rooms without a player shadow give Yi none either.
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
            // The root's constraint holds only its height, to the room's floor: kept, so the shadow stays on the
            // floor when Yi jumps, as the player's does; its x comes from Yi, its parent.
            var copy = Instantiate(root.gameObject, transform);
            copy.name = "YiShadowRoot";
            int n = 0;
            var originals = root.GetComponentsInChildren<SpriteFollower>(true);
            var copies = copy.GetComponentsInChildren<SpriteFollower>(true);
            foreach (var f in copies)
            {
                var consumer = f.GetComponent<InstanceConsumer>();
                if (consumer != null)
                {
                    Destroy(consumer);
                }
                FollowerConsumerRef(f) = null;
                f.followRenderer = yiBody;
                n++;
            }
            StartCoroutine(AnchorShadow(originals, copies));
            // Drawn from the top: the player's shadow, the player, Yi's shadow, Yi. The room draws shadows on the
            // Effect layer over every body, so Yi's would lie on the player; his go just under the player's body
            // and his body under them.
            yiBody.sortingLayerID = playerBody.sortingLayerID;
            yiBody.sortingOrder = playerBody.sortingOrder - 2;
            foreach (var r in copy.GetComponentsInChildren<SpriteRenderer>(true))
            {
                r.sortingLayerID = playerBody.sortingLayerID;
                r.sortingOrder = playerBody.sortingOrder - 1;
            }
            Plugin.Log.LogInfo($"[HubYi] shadow copied from {root.name} under {root.parent?.name}: {n} sprites");
        }

        /// <summary>
        /// The floor shadow takes its depth from the body's height over the ground, against an anchor the player's
        /// shadow set when the room loaded (the body's height then, and the sprite's depth when it started). The
        /// copy starts a frame later from wherever its sprite was copied: it is given the player's anchors, the
        /// same ground, or it sits in front of the player in the room's perspective.
        /// </summary>
        private System.Collections.IEnumerator AnchorShadow(SpriteFollower[] originals, SpriteFollower[] copies)
        {
            yield return null;
            for (int i = 0; i < copies.Length && i < originals.Length; i++)
            {
                if (copies[i] != null && originals[i] != null)
                {
                    FollowerAnchorYRef(copies[i]) = FollowerAnchorYRef(originals[i]);
                    FollowerAnchorZRef(copies[i]) = FollowerAnchorZRef(originals[i]);
                }
            }
            Plugin.Log.LogInfo($"[HubYi] shadow anchors from the player's: " + string.Join(", ", originals.Select(o => $"{o.name} y={FollowerAnchorYRef(o):F0} z={FollowerAnchorZRef(o):F1}")));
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
