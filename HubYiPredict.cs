using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Where and when the player's move will hit, from the moment it starts. Built on the combo measurements
    /// (docs/player-combos-data.md, PlayerComboMeter): each move's hit box sits at a fixed place on the
    /// player's body, so a hit is the box carried along the body's path, which is the measured root motion
    /// on the ground and the jump physics in the air. Times count from the move's start as the boss sees it
    /// (the state change, or for the swings of a chain the swing's own start).
    /// </summary>
    internal partial class HubYi
    {
        /// <summary>The player's moves the boss predicts.</summary>
        private enum PMove { None, Swing1, Swing2, Swing3, AirSwing, Charged, AirCharged, GroundPalm, AirPalm, Arrow, Kick, AirParry, Roll, AirRoll }

        /// <summary>One stretch of time a hit box is live, in world coordinates.</summary>
        private struct HitWin
        {
            internal float From, To;
            internal float X0, X1, Y0, Y1;
            /// <summary>A follow up that may not come (the slash out of a roll).</summary>
            internal bool Maybe;
            /// <summary>A parry does not stop it (the talisman palm).</summary>
            internal bool Unblockable;
        }

        /// <summary>A player's move, as predicted at its start.</summary>
        private sealed class Threat
        {
            internal PMove Move;
            internal float Start;
            internal float OriginX, OriginY;
            internal int Facing;
            internal readonly List<HitWin> Wins = new List<HitWin>();
            /// <summary>When the player stands able to act again, and where.</summary>
            internal float FreeAt;
            internal float FreeX;
            internal float LastHitAt => Wins.Count == 0 ? Start : MaxTo();

            private float MaxTo()
            {
                float m = Start;
                foreach (var w in Wins)
                {
                    m = Mathf.Max(m, w.To);
                }
                return m;
            }
        }

        // The measured moves, from their start (s) and from the player's feet, the front positive (see
        // docs/player-combos-data.md): x0, x1, y0, y1
        private static readonly float[] SwingBox = { -8f, 68f, 4f, 40f };
        private static readonly float[] ThirdBox = { -9f, 64f, 2f, 75f };
        private const float SwingOn = 0.10f, SwingOff = 0.22f, AirSwingOff = 0.19f;
        // The third swing: measured from the chain (its hit 0.94 s after the first swing's start); from its own
        // start, see the calibration in the predict test
        private const float ThirdOn = 0.22f, ThirdOff = 0.38f;
        // The next swing of a chain starts 0.34-0.35 s after the last (pressed at once): it may come
        private const float ChainGap = 0.345f;
        // A ground swing steps about 6 forward (11 with the stick held), the third about 8
        private const float SwingStep = 8f;
        private const float SwingFree = 0.36f, ThirdFree = 0.64f;
        // 劍氣玉's chi blade off the third swing (Attack3Charged), measured (case M-blade): seen 0.31 s after the
        // swing's start with its box's front 68 ahead, flying 700/s with a box 49 long and 52 high on the
        // ground, gone at 0.55 s with the front at 234
        private const float BladeOn = 0.31f, BladeOff = 0.55f, BladeFront = 68f, BladeSpeed = 700f, BladeLength = 49f, BladeHeight = 52f;
        private const int BladeParts = 6;
        // The charged slash, from the release: reaches 182 with the big sword (any chi), 162 without; the
        // player slides about 50 in
        private const float ChargedOn = 0.18f, ChargedOff = 0.37f, ChargedFree = 0.60f, ChargedStep = 50f;
        private static readonly float[] ChargedBox = { 0f, 182f, 5f, 35f };
        // The ground palm dashes about 100 in 0.35 s, its box swept along from -10 to 121
        private static readonly float[] PalmRoot = { 0f, 24f, 45f, 65f, 78f, 88f, 94f, 98f, 100f };
        private const float PalmOn = 0.01f, PalmOff = 0.34f, PalmFree = 0.36f;
        // The air palm stops 0.2 s in the air, then dashes about 117: box from its start
        private static readonly float[] AirPalmBox = { -3f, 140f, -3f, 35f };
        private const float AirPalmOn = 0.23f, AirPalmOff = 0.39f;
        // The arrow: flies across the room 0.33 s after the draw, at the height of the feet to 38 up
        private static readonly float[] ArrowBox = { 35f, 710f, 0f, 38f };
        private const float ArrowOn = 0.33f, ArrowOff = 0.46f, ArrowFree = 0.77f, ArrowPush = -40f;
        // The kick and the air parry's kick (識破): a small box round the body
        private static readonly float[] KickBox = { -22f, 22f, -17f, 28f };
        private const float KickOn = 0.05f, KickOff = 0.19f;
        private static readonly float[] AirParryBox = { -22f, 22f, -24f, 21f };
        private const float AirParryOn = 0.01f, AirParryOff = 0.14f;
        // The roll: 101 forward in 0.35 s, invincible to 0.33 s; a slash may follow at its end
        private static readonly float[] RollRoot = { 0f, 14f, 34f, 53f, 70f, 82f, 93f, 101f };
        private const float RollFree = 0.28f;

        // The latest swing start the player's attack state made (each swing of a chain enters it again)
        private static string swingClip;
        private static float swingAt = -9f;
        private static int swingSeq;
        private int swingSeen;
        private PlayerStateType watchedState;

        /// <summary>The player's move being predicted, and the last one logged.</summary>
        private Threat threat;

        [HarmonyPatch(typeof(PlayerAttackState), nameof(PlayerAttackState.OnStateEnter))]
        private static class SwingStartPatch
        {
            private static readonly AccessTools.FieldRef<PlayerAttackState, string> Clip = AccessTools.FieldRefAccess<PlayerAttackState, string>("clipToPlay");

            private static void Postfix(PlayerAttackState __instance)
            {
                swingClip = Clip(__instance);
                swingAt = Time.time;
                swingSeq++;
            }
        }

        private static float RootAt(float[] c, float t)
        {
            float i = t / 0.05f;
            if (i <= 0f)
            {
                return c[0];
            }
            int k = Mathf.FloorToInt(i);
            if (k >= c.Length - 1)
            {
                return c[c.Length - 1];
            }
            return Mathf.Lerp(c[k], c[k + 1], i - k);
        }

        /// <summary>A box placed from the player's feet at (x, y), facing f.</summary>
        private static HitWin Win(float from, float to, float x, float y, int f, float[] b, bool maybe = false, bool unblockable = false)
        {
            float a = x + f * b[0], c = x + f * b[1];
            return new HitWin { From = from, To = to, X0 = Mathf.Min(a, c), X1 = Mathf.Max(a, c), Y0 = y + b[2], Y1 = y + b[3], Maybe = maybe, Unblockable = unblockable };
        }

        /// <summary>
        /// A body-carried box along the predicted air path, in three parts, each the union of the box at its two
        /// ends (one union over the whole time reached too low: a falling slash taken to hit a head it cleared).
        /// </summary>
        private void AddAirWins(Threat th, Player p, float from, float to, float[] b, int f)
        {
            var st = Air;
            Vector2 At(float t) => st != null ? PlayerAirAt(p, st, Mathf.Max(0f, t - Time.time)) : (Vector2)p.transform.position;
            // An air move ends on landing
            PlayerLanding(p, out float landAt);
            if (!p.IsOnGround)
            {
                to = Mathf.Min(to, landAt);
            }
            if (to <= from)
            {
                return;
            }
            for (int i = 0; i < 3; i++)
            {
                float a = Mathf.Lerp(from, to, i / 3f), c = Mathf.Lerp(from, to, (i + 1) / 3f);
                var w0 = Win(a, c, At(a).x, At(a).y, f, b);
                var w1 = Win(a, c, At(c).x, At(c).y, f, b);
                w0.X0 = Mathf.Min(w0.X0, w1.X0);
                w0.X1 = Mathf.Max(w0.X1, w1.X1);
                w0.Y0 = Mathf.Min(w0.Y0, w1.Y0);
                w0.Y1 = Mathf.Max(w0.Y1, w1.Y1);
                th.Wins.Add(w0);
            }
        }

        /// <summary>When the player in the air comes down from now (at most 2 s), and where.</summary>
        private Vector2 PlayerLanding(Player p, out float at)
        {
            var st = Air;
            at = Time.time;
            if (st == null || p.IsOnGround)
            {
                return p.transform.position;
            }
            for (float t = 0.05f; t <= 2f; t += 0.05f)
            {
                var pos = PlayerAirAt(p, st, t);
                if (pos.y <= groundY + 0.5f)
                {
                    at = Time.time + t;
                    return pos;
                }
            }
            at = Time.time + 2f;
            return PlayerAirAt(p, st, 2f);
        }

        /// <summary>Predicts a move from its start (now or a moment ago).</summary>
        private Threat Predict(Player p, PMove m, float start)
        {
            int f = p.Facing == Facings.Right ? 1 : -1;
            float x = p.transform.position.x, y = p.transform.position.y;
            var th = new Threat { Move = m, Start = start, OriginX = x, OriginY = y, Facing = f, FreeAt = start, FreeX = x };
            float landAt;
            Vector2 land;
            switch (m)
            {
                case PMove.Swing1:
                case PMove.Swing2:
                    th.Wins.Add(Win(start + SwingOn, start + SwingOff, x + f * SwingStep * 0.5f, groundY, f, SwingBox));
                    // The chain's next swing, a step further on
                    if (m == PMove.Swing1)
                    {
                        th.Wins.Add(Win(start + ChainGap + SwingOn, start + ChainGap + SwingOff, x + f * SwingStep * 1.5f, groundY, f, SwingBox, true));
                    }
                    else
                    {
                        th.Wins.Add(Win(start + ChainGap + ThirdOn, start + ChainGap + ThirdOff, x + f * SwingStep * 2f, groundY, f, ThirdBox, true));
                    }
                    th.FreeAt = start + SwingFree;
                    th.FreeX = x + f * SwingStep;
                    break;
                case PMove.Swing3:
                    th.Wins.Add(Win(start + ThirdOn, start + ThirdOff, x + f * SwingStep, groundY, f, ThirdBox));
                    // The swing with the chi blade sends it on along the ground (test A-35-blade: from 150 the
                    // swing alone was out of reach, and the blade hit)
                    if (swingClip == "Attack3Charged")
                    {
                        for (int i = 0; i < BladeParts; i++)
                        {
                            float a = Mathf.Lerp(BladeOn, BladeOff, i / (float)BladeParts), b = Mathf.Lerp(BladeOn, BladeOff, (i + 1) / (float)BladeParts);
                            float front0 = BladeFront + BladeSpeed * (a - BladeOn), front1 = BladeFront + BladeSpeed * (b - BladeOn);
                            th.Wins.Add(Win(start + a, start + b, x, groundY, f, new[] { front0 - BladeLength, front1, 0f, BladeHeight }));
                        }
                    }
                    th.FreeAt = start + ThirdFree;
                    th.FreeX = x + f * SwingStep;
                    break;
                case PMove.AirSwing:
                    AddAirWins(th, p, start + SwingOn, start + AirSwingOff, SwingBox, f);
                    land = PlayerLanding(p, out landAt);
                    th.FreeAt = Mathf.Max(landAt, start + SwingFree);
                    th.FreeX = land.x;
                    break;
                case PMove.Charged:
                    th.Wins.Add(Win(start + ChargedOn, start + ChargedOff, x, groundY, f, ChargedBox));
                    th.FreeAt = start + ChargedFree;
                    th.FreeX = x + f * ChargedStep;
                    break;
                case PMove.AirCharged:
                    // Not measured: the ground slash's box carried along the air path
                    AddAirWins(th, p, start + ChargedOn, start + ChargedOff, ChargedBox, f);
                    land = PlayerLanding(p, out landAt);
                    th.FreeAt = Mathf.Max(landAt, start + ChargedFree);
                    th.FreeX = land.x;
                    break;
                case PMove.GroundPalm:
                    // Swept along with the dash, in four parts
                    for (int i = 0; i < 4; i++)
                    {
                        float a = Mathf.Lerp(PalmOn, PalmOff, i / 4f), b = Mathf.Lerp(PalmOn, PalmOff, (i + 1) / 4f);
                        float r0 = RootAt(PalmRoot, a), r1 = RootAt(PalmRoot, b);
                        th.Wins.Add(Win(start + a, start + b, x, groundY, f, new[] { Mathf.Max(-10f, r0 - 50f), r1 + 25f, 2f, 27f }, false, true));
                    }
                    th.FreeAt = start + PalmFree;
                    th.FreeX = x + f * 100f;
                    break;
                case PMove.AirPalm:
                    th.Wins.Add(Win(start + AirPalmOn, start + AirPalmOff, x, y, f, AirPalmBox, false, true));
                    // It stops in the air, then dashes on and falls from there
                    th.FreeAt = start + AirPalmOff + Mathf.Sqrt(2f * Mathf.Max(0f, y - groundY) / 830f) + 0.2f;
                    th.FreeX = x + f * 125f;
                    break;
                case PMove.Arrow:
                    th.Wins.Add(Win(start + ArrowOn, start + ArrowOff, x, y, f, ArrowBox, false, !ArrowParriable));
                    land = PlayerLanding(p, out landAt);
                    th.FreeAt = Mathf.Max(start + ArrowFree, landAt);
                    th.FreeX = p.IsOnGround ? x + f * ArrowPush : land.x;
                    break;
                case PMove.Kick:
                    AddAirWins(th, p, start + KickOn, start + KickOff, KickBox, f);
                    land = PlayerLanding(p, out landAt);
                    th.FreeAt = landAt;
                    th.FreeX = land.x;
                    break;
                case PMove.AirParry:
                    AddAirWins(th, p, start + AirParryOn, start + AirParryOff, AirParryBox, f);
                    land = PlayerLanding(p, out landAt);
                    th.FreeAt = landAt;
                    th.FreeX = land.x;
                    break;
                case PMove.Roll:
                case PMove.AirRoll:
                    {
                        // A roll at the boss may end in a slash: a box that may come at the roll's end
                        float end = x + f * RollRoot[RollRoot.Length - 1];
                        float endY = m == PMove.AirRoll ? y : groundY;
                        th.Wins.Add(Win(start + RollFree + SwingOn, start + RollFree + SwingOff, end, endY, f, SwingBox, true));
                        th.FreeAt = start + RollFree;
                        th.FreeX = end;
                        break;
                    }
            }
            return th;
        }

        /// <summary>The move a new player state starts, if it is one the boss predicts.</summary>
        private static PMove MoveOf(Player p, PlayerStateType s)
        {
            switch (s)
            {
                case PlayerStateType.FooAttack:
                    return p.IsOnGround ? PMove.GroundPalm : PMove.AirPalm;
                case PlayerStateType.ShootArrow:
                    return PMove.Arrow;
                case PlayerStateType.JumpKick:
                    return PMove.Kick;
                case PlayerStateType.Parry:
                    return p.IsOnGround ? PMove.None : PMove.AirParry;
                case PlayerStateType.Roll:
                    return p.IsOnGround ? PMove.Roll : PMove.AirRoll;
                default:
                    return PMove.None;
            }
        }

        private static PMove SwingMove(string clip)
        {
            switch (clip)
            {
                case "Attack1":
                    return PMove.Swing1;
                case "Attack2":
                    return PMove.Swing2;
                case "Attack3":
                case "Attack3Charged":
                    return PMove.Swing3;
                case "AttackCharged":
                    return PMove.Charged;
                case "AirChargeAttack":
                    return PMove.AirCharged;
                case "AirAttack":
                case "AirAttack2":
                    return PMove.AirSwing;
                default:
                    return PMove.None;
            }
        }

        /// <summary>Every frame: a move that starts is predicted at once (the boss acts on it later).</summary>
        private void WatchMoves(Player p, PlayerStateType ps, bool stateChanged)
        {
            PMove m = PMove.None;
            float start = Time.time;
            if (swingSeq != swingSeen)
            {
                swingSeen = swingSeq;
                m = SwingMove(swingClip);
                start = swingAt;
                if (!string.IsNullOrEmpty(TestOnly))
                {
                    Plugin.Log.LogInfo($"[HubYi] {Time.time:F2} swing {swingClip}");
                }
            }
            else if (stateChanged)
            {
                m = MoveOf(p, ps);
            }
            if (m == PMove.None)
            {
                return;
            }
            threat = Predict(p, m, start);
            if (!string.IsNullOrEmpty(TestOnly))
            {
                LogThreat(threat);
            }
        }

        private void LogThreat(Threat th)
        {
            var yb = YiBox(transform.position.x, transform.position.y);
            float hit = FirstHit(th, t => new Vector2(transform.position.x, transform.position.y), -1f, -1f, -1f, -1f, false);
            var sb = new System.Text.StringBuilder();
            sb.Append($"[HubYi] {Time.time:F2} predict {th.Move} from x={th.OriginX - transform.position.x:F0},{th.OriginY - groundY:F0}:");
            foreach (var w in th.Wins)
            {
                sb.Append($" {(w.Maybe ? "maybe " : "")}{w.From - th.Start:F2}-{w.To - th.Start:F2} x[{w.X0 - transform.position.x:F0},{w.X1 - transform.position.x:F0}] y[{w.Y0 - groundY:F0},{w.Y1 - groundY:F0}]");
            }
            sb.Append($"; free {th.FreeAt - th.Start:F2} at {th.FreeX - transform.position.x:F0}; stand still: {(hit < 0f ? "safe" : $"hit at +{hit - th.Start:F2}")} (Yi box x[{yb.x - transform.position.x:F0},{yb.y - transform.position.x:F0}])");
            Plugin.Log.LogInfo(sb.ToString());
        }

        /// <summary>The boss's body, x0 x1 y0 y1, standing at (x, y): the hurtbox's size.</summary>
        private Vector4 YiBox(float x, float y)
        {
            float half = 12f, top = 50f, bottom = 0f;
            if (hurtCol != null && hurtCol.enabled && hurtCol.gameObject.activeInHierarchy)
            {
                var b = hurtCol.bounds;
                half = b.extents.x;
                bottom = b.min.y - transform.position.y;
                top = b.max.y - transform.position.y;
            }
            return new Vector4(x - half, x + half, y + bottom, y + top);
        }

        /// <summary>
        /// The first time from now the boss's body on this path is hit: not while invincible (invFrom..invTo),
        /// not by a blockable hit while blocking (blockFrom..blockTo); -1 when nothing hits. The body is taken
        /// this much wider each side (margin), for the decisions: the measured boxes vary by a few units.
        /// </summary>
        private float FirstHit(Threat th, Func<float, Vector2> path, float invFrom, float invTo, float blockFrom, float blockTo, bool withMaybe, float margin = 0f)
        {
            if (th == null)
            {
                return -1f;
            }
            float now = Time.time;
            float end = th.LastHitAt;
            for (float t = now; t <= end + 0.001f; t += 1f / 60f)
            {
                if (t >= invFrom && t <= invTo)
                {
                    continue;
                }
                foreach (var w in th.Wins)
                {
                    if (t < w.From || t > w.To || (w.Maybe && !withMaybe))
                    {
                        continue;
                    }
                    if (!w.Unblockable && t >= blockFrom && t <= blockTo)
                    {
                        continue;
                    }
                    var at = path(t);
                    var b = YiBox(at.x, at.y);
                    if (b.y + margin >= w.X0 && b.x - margin <= w.X1 && b.w >= w.Y0 && b.z <= w.Y1)
                    {
                        return t;
                    }
                }
            }
            return -1f;
        }
    }
}
