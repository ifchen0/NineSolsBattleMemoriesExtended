using UnityEngine;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Running on the ground as the player does (Player.HorizontalMoveCheck and PlayerNormalState.UpdateAnimation):
    /// the speed rises with RunAccel, turns with RunReduce and stops with OffInputRunReduce; RunStart plays from a
    /// stand, TurnAround on a turn, Run once going, RunBreak while sliding to a stop.
    /// </summary>
    internal partial class HubYi
    {
        private float runVel;
        private string runClip = "";

        private bool Running => Mathf.Abs(runVel) > 0.01f;

        /// <summary>One frame of running with the direction held (0: none).</summary>
        private void RunTick(int input, float dt)
        {
            var p = Player.i;
            if (p == null)
            {
                return;
            }
            var s = p.statData;
            float maxRun = s.MaxRunStat.Value;
            if (input == 0)
            {
                runVel = Approach(runVel, 0f, s.OffInputRunReduce * dt);
                if (Running)
                {
                    RunClip("RunBreak");
                }
                else if (runClip != "Idle" && (runClip != "RunBreak" || puppet.StateDone("RunBreak")))
                {
                    RunClip("Idle");
                }
            }
            else
            {
                bool wasRunning = Running;
                bool turning = wasRunning && Mathf.Sign(runVel) != input;
                float rate = turning ? s.RunReduce.Value : s.RunAccel.Value;
                runVel = Approach(runVel, maxRun * input, rate * dt);
                if (puppet.Facing != input)
                {
                    puppet.Facing = input;
                    RunClip(turning ? "TurnAround" : "RunStart");
                }
                else if (runClip == "TurnAround" || runClip == "RunStart")
                {
                    if (puppet.StateDone(runClip))
                    {
                        RunClip("Run");
                    }
                }
                else if (runClip != "Run")
                {
                    RunClip(wasRunning && runClip != "Idle" && runClip != "" ? "Run" : "RunStart");
                }
            }
            transform.position += new Vector3(runVel * dt, 0f, 0f);
        }

        private void RunClip(string clip)
        {
            if (runClip == clip)
            {
                return;
            }
            runClip = clip;
            puppet.MoveScale = 0f;
            puppet.Play(clip);
        }

        /// <summary>A new action that is not running: the run's speed is gone.</summary>
        private void StopRun()
        {
            runVel = 0f;
            runClip = "";
        }
    }
}
