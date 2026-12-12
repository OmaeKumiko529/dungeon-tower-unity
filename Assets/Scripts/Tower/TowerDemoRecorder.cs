// TowerDemoRecorder.cs
// 仅用于 G1 可视化证据录制（演示工具，不参与正式玩法；验证后可删除）。
// 用法：Play 中通过 eval AddComponent 挂到 TowerCombatRoot；自动摆位玩家/假人/侧视机位，
// 自动连按左键打三段连招，按 12fps 连续截帧到 .analysis/shots/engine/demo_frames/，并记录命中时刻。
using System.Collections;
using System.IO;
using UnityEngine;

namespace TowerCombat
{
    public class TowerDemoRecorder : MonoBehaviour
    {
        public static bool AutoStart = true;
        public float duration = 9.8f;
        public int captureFps = 12;

        // 时间表：tSeg=-2 表示「拔剑就绪」，>=0 表示直接启动对应攻击段（SlashA=0/SlashB=1/HeavySlash=2）。
        // 说明：Editor 由 pipeline 驱动时 Game View 无焦点，InputSystem 默认忽略注入键鼠
        // （PointersAndKeyboardsRespectGameViewFocus，且改设置在本机不生效），因此演示录制
        // 直接走 playerController.StartAttackSegment（与真实左键分支同一代码路径）。
        private struct DemoTimedAction
        {
            public float time;
            public int segment;
            public DemoTimedAction(float t, int s) { time = t; segment = s; }
        }

        private static readonly DemoTimedAction[] Actions =
        {
            new DemoTimedAction(1.2f, -2),   // 拔剑就绪
            new DemoTimedAction(2.4f, 0),    // 第一轮 A
            new DemoTimedAction(2.9f, 1),    // B
            new DemoTimedAction(3.4f, 2),    // C
            new DemoTimedAction(5.2f, 0),    // 第二轮 A
            new DemoTimedAction(5.7f, 1),    // B
            new DemoTimedAction(6.2f, 2),    // C
        };

        private string m_FrameDir;
        private float m_StartTime;
        private int m_NextPress;
        private int m_FrameIndex;
        private int m_HitCount;
        private StreamWriter m_HitLog;
        private bool m_VictoryDone;
        private object m_SavedEditorInputBehavior;

        private void Start()
        {
            if (!AutoStart) return;
            StartCoroutine(Run());
        }

        private IEnumerator Run()
        {
            // 关键：pipeline 驱动 Editor 时 Game View 通常没有焦点，Input System 默认会忽略
            // 键鼠输入（PointersAndKeyboardsRespectGameViewFocus）。录制期间临时改为全部设备
            // 始终送入 Game View，结束后恢复原值（改的是运行时设置，不会存盘）。
            var settings = UnityEngine.InputSystem.InputSystem.settings;
            m_SavedEditorInputBehavior = settings.editorInputBehaviorInPlayMode;
            settings.editorInputBehaviorInPlayMode =
                UnityEngine.InputSystem.InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;

            yield return new WaitForSeconds(1.0f);

            playerController pc = FindAnyObjectByType<playerController>();
            if (pc == null)
            {
                Debug.LogWarning("[DemoRec] playerController not found, abort.");
                RestoreInputBehavior();
                yield break;
            }

            // 玩家：原点前方，面朝 +X，侧向机位可看到正面 + 敌人。
            pc.transform.position = new Vector3(0f, 0.05f, -2.0f);
            pc.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
            TowerCombatRuntime.Instance.RestartCombat();
            yield return null;

            // 等 WAVE1 敌人出现，转为静止假人并摆到玩家正前方 1.9m。
            TowerEnemy enemy = null;
            for (float t = 0f; t < 4f && enemy == null; t += Time.deltaTime)
            {
                enemy = FindAnyObjectByType<TowerEnemy>();
                yield return null;
            }
            if (enemy != null)
            {
                enemy.SetDemoDummy(true, 9999);
                // 玩家朝 +X，假人放在前方 1.9m、略偏 -Z，保证在 45° 侧机位画面内且攻击距离内。
                enemy.transform.position = new Vector3(1.9f, 0f, -1.55f);
                enemy.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            }
            else
            {
                Debug.LogWarning("[DemoRec] no TowerEnemy spawned.");
            }

            // 侧向近景机位（45° 侧对玩家，角色约 50% 屏高）。
            TowerKitCameraRig.DemoFraming = true;
            yield return new WaitForSeconds(0.3f);

            m_FrameDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".analysis", "shots", "engine", "demo_frames"));
            Directory.CreateDirectory(m_FrameDir);
            m_HitLog = new StreamWriter(Path.Combine(m_FrameDir, "hits.txt"), false);
            m_HitLog.WriteLine("# frame\ttime\thitCount");

            TowerPlayerCombat tpc = TowerPlayerCombat.Instance;
            if (tpc != null) tpc.OnAttackHitFrame += OnHit;

            m_StartTime = Time.time;
            float nextCapture = 0f;
            float frameInterval = 1f / Mathf.Max(4, captureFps);
            while (Time.time - m_StartTime < duration)
            {
                float elapsed = Time.time - m_StartTime;
                if (m_NextPress < Actions.Length && elapsed >= Actions[m_NextPress].time)
                {
                    ApplyAction(pc, Actions[m_NextPress].segment);
                    m_NextPress++;
                }
                // 结尾：击杀假人 + 宣告通关，让视频以 VICTORY 收尾。
                if (!m_VictoryDone && elapsed >= 7.8f)
                {
                    m_VictoryDone = true;
                    if (enemy != null) enemy.TakeDamage(99999, Vector3.forward);
                    if (TowerCombatRuntime.Instance != null) TowerCombatRuntime.Instance.NotifyAllWavesCleared();
                }
                if (elapsed >= nextCapture)
                {
                    string path = Path.Combine(m_FrameDir, string.Format("frame_{0:D4}.png", m_FrameIndex));
                    ScreenCapture.CaptureScreenshot(path);
                    m_FrameIndex++;
                    nextCapture += frameInterval;
                }
                yield return null;
            }

            if (tpc != null) tpc.OnAttackHitFrame -= OnHit;
            if (m_HitLog != null)
            {
                m_HitLog.Flush();
                m_HitLog.Dispose();
                m_HitLog = null;
            }
            File.WriteAllText(Path.Combine(m_FrameDir, "DONE.txt"),
                string.Format("frames={0} hits={1} start={2:F2} dur={3:F2}", m_FrameIndex, m_HitCount, m_StartTime, duration));
            Debug.Log(string.Format("[DemoRec] DONE frames={0} hits={1} dir={2}", m_FrameIndex, m_HitCount, m_FrameDir));
            RestoreInputBehavior();
        }

        private void RestoreInputBehavior()
        {
            try
            {
                var settings = UnityEngine.InputSystem.InputSystem.settings;
                if (m_SavedEditorInputBehavior != null)
                {
                    settings.editorInputBehaviorInPlayMode =
                        (UnityEngine.InputSystem.InputSettings.EditorInputBehaviorInPlayMode)m_SavedEditorInputBehavior;
                }
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[DemoRec] restore input behavior failed: " + e.Message);
            }
        }

        private void ApplyAction(playerController pc, int segment)
        {
            if (segment == -2)
            {
                // 拔剑就绪：置 swordArmed 并显示剑（等效按一次左键播放 Draw 之后的稳定状态）。
                var t = pc.GetType();
                var armed = t.GetField("swordArmed", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                if (armed != null) armed.SetValue(pc, true);
                var show = t.GetMethod("SetSwordVisible", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                if (show != null) show.Invoke(pc, new object[] { true });
                Debug.Log("[DemoRec] armed sword ready");
                return;
            }

            var start = pc.GetType().GetMethod("StartAttackSegment",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (start == null)
            {
                Debug.LogWarning("[DemoRec] StartAttackSegment not found");
                return;
            }
            start.Invoke(pc, new object[] { segment });
            Debug.Log("[DemoRec] attack segment=" + segment + " t=" + (Time.time - m_StartTime).ToString("F2"));
        }

        private void OnHit(int damage)
        {
            m_HitCount++;
            float elapsed = Time.time - m_StartTime;
            Debug.Log(string.Format("[DemoRec] HIT damage={0} frame={1} t={2:F2}", damage, m_FrameIndex, elapsed));
            if (m_HitLog != null) m_HitLog.WriteLine(string.Format("{0}\t{1:F3}\t{2}", m_FrameIndex, elapsed, m_HitCount));
            m_HitLog?.Flush();
        }
    }
}
