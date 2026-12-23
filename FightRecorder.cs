using System;
using System.IO;
using System.Linq;
using UnityEngine;

namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Debug only: records the user's own boss fights as a reference for the hub Yi's AI. While a boss (or mini
    /// boss) is alive near the player, writes one file per fight to BepInEx/fightrec: a sample every 0.1 s
    /// (distance, height, both states, velocity, health) and a line at once for every state change and every
    /// health loss on either side. Files are flushed line by line, so a fight cut short keeps what was written.
    /// </summary>
    internal sealed class FightRecorder : MonoBehaviour
    {
        internal static bool Enabled;

        private const float SampleEvery = 0.1f;
        private const float FindEvery = 1f;
        private const float EngageRange = 700f;

        private MonsterBase boss;
        private StreamWriter file;
        private float startAt;
        private float nextSample;
        private float nextFind;
        private string bossStateName = "";
        private float bossStateAt;
        private PlayerStateType playerState = PlayerStateType.None;
        private float playerStateAt;
        private float playerHp;
        private float bossHp;
        private string scene = "";

        private float T => Time.time - startAt;

        private void Update()
        {
            var player = Player.i;
            if (player == null || !SingletonBehaviour<GameCore>.IsAvailable() || SingletonBehaviour<GameCore>.Instance.gameLevel == null)
            {
                Stop("no level");
                return;
            }
            string sceneNow = SingletonBehaviour<GameCore>.Instance.gameLevel.gameObject.scene.name;
            if (file != null && sceneNow != scene)
            {
                Stop("scene changed");
            }
            if (boss == null || !boss.gameObject.activeInHierarchy || boss.IsDead())
            {
                if (file != null && boss != null && boss.IsDead())
                {
                    Event($"boss {boss.name} dead");
                }
                boss = null;
                if (Time.time < nextFind)
                {
                    return;
                }
                nextFind = Time.time + FindEvery;
                boss = FindBoss(player);
                if (boss == null)
                {
                    return;
                }
                if (file == null)
                {
                    Begin(sceneNow);
                }
                bossStateName = "";
                bossHp = HpOf(boss);
                Event($"boss {boss.name} level={boss.monsterStat.monsterLevel} hp={bossHp:F0}");
            }
            Watch(player);
        }

        private static MonsterBase FindBoss(Player player)
        {
            return FindObjectsOfType<MonsterBase>()
                .Where(m => m.monsterStat != null && m.monsterStat.monsterLevel >= MonsterLevel.MiniBoss && !m.IsDead()
                    && Mathf.Abs(m.transform.position.x - player.transform.position.x) < EngageRange)
                .OrderBy(m => Mathf.Abs(m.transform.position.x - player.transform.position.x))
                .FirstOrDefault();
        }

        private static float HpOf(MonsterBase m)
        {
            try
            {
                return m.postureSystem != null ? m.postureSystem.CurrentHealthValue : m.health.currentValue;
            }
            catch (Exception)
            {
                return -1f;
            }
        }

        private void Begin(string sceneNow)
        {
            scene = sceneNow;
            string dir = Path.Combine(BepInEx.Paths.BepInExRootPath, "fightrec");
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, $"{DateTime.Now:yyyyMMdd_HHmmss}_{scene}.log");
            file = new StreamWriter(path, false) { AutoFlush = true };
            startAt = Time.time;
            nextSample = 0f;
            playerState = PlayerStateType.None;
            playerHp = Player.i.health.currentValue;
            file.WriteLine($"# fight record {DateTime.Now:yyyy-MM-dd HH:mm:ss} scene={scene}");
            file.WriteLine("# S t dx dy pState(+s) bossState(+s) pVx pVy pFacing pHp bossHp   (dx,dy: boss minus player; pFacing +1 toward the boss)");
            file.WriteLine("# E t event");
            Plugin.Log.LogInfo($"[FightRec] recording to {path}");
        }

        private void Stop(string why)
        {
            if (file == null)
            {
                return;
            }
            Event($"end: {why}");
            file.Dispose();
            file = null;
            boss = null;
            Plugin.Log.LogInfo($"[FightRec] stopped: {why}");
        }

        private void OnDestroy()
        {
            Stop("plugin destroyed");
        }

        private void Watch(Player player)
        {
            float dx = boss.transform.position.x - player.transform.position.x;
            float dy = boss.transform.position.y - player.transform.position.y;
            var ms = boss.currentMonsterState;
            string bs = ms != null ? ms.name : boss.CurrentState.ToString();
            if (bs != bossStateName)
            {
                Event($"boss -> '{bs}' anim={(ms != null ? ms.BindingAnimation : "-")} (prev '{bossStateName}' {T - bossStateAt:F2}s) dx={dx:F0} dy={dy:F0} p={player.CurrentStateType}");
                bossStateName = bs;
                bossStateAt = T;
            }
            var ps = player.CurrentStateType;
            if (ps != playerState)
            {
                Event($"player {playerState} -> {ps} ({T - playerStateAt:F2}s) dx={dx:F0} dy={dy:F0} boss='{bossStateName}' +{T - bossStateAt:F2}s");
                playerState = ps;
                playerStateAt = T;
            }
            float php = player.health.currentValue;
            if (php < playerHp - 0.5f)
            {
                Event($"player hit -{playerHp - php:F0} hp={php:F0} dx={dx:F0} boss='{bossStateName}' +{T - bossStateAt:F2}s p={ps}");
            }
            playerHp = php;
            float bhp = HpOf(boss);
            if (bhp >= 0f && bhp < bossHp - 0.5f)
            {
                Event($"boss hit -{bossHp - bhp:F0} hp={bhp:F0} dx={dx:F0} boss='{bossStateName}' +{T - bossStateAt:F2}s p={ps}");
            }
            bossHp = bhp;
            if (T >= nextSample)
            {
                nextSample = T + SampleEvery;
                var v = player.Velocity;
                int facing = (int)player.Facing * (dx >= 0f ? 1 : -1);
                file.WriteLine($"S {T:F2} {dx:F0} {dy:F0} {ps}(+{T - playerStateAt:F2}) '{bossStateName}'(+{T - bossStateAt:F2}) {v.x:F0} {v.y:F0} {facing} {php:F0} {bhp:F0}");
            }
        }

        private void Event(string what)
        {
            file?.WriteLine($"E {T:F2} {what}");
        }
    }
}
