// TowerWaveManager.cs
// 《Dungeon Tower》3D 塔层战斗垂直切片 —— 波次管理器（engine-6）
//
// ★ 类名/命名空间：必须留在全局命名空间且类名为 TowerWaveManager。
//   TowerCombatRuntime.BindWaveManager() 用 Type.GetType("TowerWaveManager") 反射查找本类；
//   找到时接管波次（找不到才走 runtimes 内置 Fallback 3 波）。不要加 namespace。
//
// 依赖（engine-lead 的 TowerCombatRuntime.cs，接口以其文件为准）：
//   TowerCombat.TowerCombatRuntime.Instance / SpawnPoint / PlayerTransform / PlayerDead / Restarting
//   Instance.SpawnEnemy(bool isElite) → 胶囊 GameObject（材质/碰撞/位置已设）
//   Instance.NotifyWaveStart(int waveIndex) / NotifyAllWavesCleared()
//
// 波次：W1 = 1 普通 → W2 = 2 普通 → W3 = 1 精英（780 HP / 1.1× / 4 伤）
// 时序：开局 2s → NotifyWaveStart(1) → 1s 预警 → 刷怪；
//       本波全清 → 2s → NotifyWaveStart(下一波) → 1s → 刷怪（波与波之间合计 3s）；
//       最后一波全清 → 立即 NotifyAllWavesCleared()。
// 生成：Instance.SpawnPoint 水平半径 8m 圆盘内随机（避开玩家 2.5m 内），
//       Instance.SpawnEnemy(isElite) → AddComponent<TowerEnemy>() → Initialize(isElite)。
// 玩家死亡 / 运行时重启：协程立刻退出（重启时运行时销毁本对象并重新 Bind）。
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using TowerCombat;

[DisallowMultipleComponent]
public class TowerWaveManager : MonoBehaviour
{
    // ---- 波次表（与 TowerCombatRuntime.TotalWaves=3 一致）----
    public const int WaveCount = 3;
    private static readonly int[] s_WaveCounts = { 1, 2, 1 };          // 每波敌人数
    private static readonly bool[] s_WaveElite = { false, false, true }; // 每波是否精英

    // ---- 时序 ----
    public const float FirstWaveDelay = 2f;          // 开局 → 第一波提示
    public const float WaveIntroDelay = 1f;          // 提示 → 实际刷怪
    public const float ClearedToNextWaveDelay = 2f;  // 本波全清 → 下一波提示（任务书：全部死亡后 2s 进下一波）
    // 波间合计 = ClearedToNextWaveDelay + WaveIntroDelay = 3s（任务书：波间 3s）

    // ---- 生成 ----
    public const float SpawnRadius = 8f;                  // 距 SpawnPoint 半径
    public const float MinSpawnDistanceFromPlayer = 2.5f; // 不贴脸刷怪
    public const int SpawnPositionAttempts = 12;

    // ---- 对外状态（便于调试/验收读取）----
    public int CurrentWaveNumber { get; private set; }   // 1-based，0 = 尚未开始
    public int AliveEnemyCount => m_Alive.Count;
    public bool AllWavesCleared { get; private set; }

    private readonly List<TowerEnemy> m_Alive = new List<TowerEnemy>();
    private TowerCombatRuntime m_Runtime;

    // ================================================================
    // 生命周期
    // ================================================================

    private void Awake()
    {
        m_Runtime = TowerCombatRuntime.Instance;
    }

    private void Start()
    {
        if (m_Runtime == null) m_Runtime = TowerCombatRuntime.Instance;
        if (m_Runtime == null)
        {
            Debug.LogError("[TowerWave] 找不到 TowerCombatRuntime，波次管理器停用（不会刷怪）。");
            enabled = false;
            return;
        }
        Debug.Log("[TowerWave] 波次管理器接管：W1=1 普通 → W2=2 普通 → W3=1 精英。");
        StartCoroutine(RunAllWaves());
    }

    // ================================================================
    // 波次主流程
    // ================================================================

    private IEnumerator RunAllWaves()
    {
        yield return new WaitForSeconds(FirstWaveDelay);

        for (int wave = 0; wave < WaveCount; wave++)
        {
            if (!CanContinue()) yield break;

            CurrentWaveNumber = wave + 1;
            m_Runtime.NotifyWaveStart(CurrentWaveNumber);
            Debug.Log("[TowerWave] WAVE " + CurrentWaveNumber + "/" + WaveCount + " 开始（提示）");

            yield return new WaitForSeconds(WaveIntroDelay);
            if (!CanContinue()) yield break;

            SpawnWave(wave);

            // 等待本波全清（死亡/销毁都算清）
            while (CountAlive() > 0)
            {
                if (!CanContinue()) yield break;
                yield return null;
            }

            Debug.Log("[TowerWave] WAVE " + CurrentWaveNumber + "/" + WaveCount + " 全清");

            if (wave >= WaveCount - 1) break; // 最后一波：直接判定胜利

            // 波间 3s 倒计时提示（HUD 未显示倒计时前先打日志；engine-lead 可在 TowerHUD 里补 UI）
            for (int seconds = Mathf.RoundToInt(ClearedToNextWaveDelay); seconds > 0; seconds--)
            {
                Debug.Log("[TowerWave] WAVE " + CurrentWaveNumber + " 全清，" + seconds +
                          "s 后进入 WAVE " + (CurrentWaveNumber + 1) + "（波间共 " +
                          Mathf.RoundToInt(ClearedToNextWaveDelay + WaveIntroDelay) + "s）");
                yield return new WaitForSeconds(1f);
            }
        }

        if (!CanContinue()) yield break;

        AllWavesCleared = true;
        Debug.Log("[TowerWave] 全部 " + WaveCount + " 波清空 → NotifyAllWavesCleared()");
        m_Runtime.NotifyAllWavesCleared();
    }

    /// <summary>运行时可继续推进波次：运行时存在、玩家未死、未在重启。</summary>
    private bool CanContinue()
    {
        if (m_Runtime == null) return false;
        if (m_Runtime.PlayerDead) return false;
        if (m_Runtime.Restarting) return false;
        return true;
    }

    // ================================================================
    // 刷怪
    // ================================================================

    private void SpawnWave(int waveIndex)
    {
        int count = s_WaveCounts[waveIndex];
        bool elite = s_WaveElite[waveIndex];
        Vector3 spawnCenter = m_Runtime.SpawnPoint;
        Transform player = m_Runtime.PlayerTransform;

        for (int i = 0; i < count; i++)
        {
            GameObject go = m_Runtime.SpawnEnemy(elite);
            if (go == null)
            {
                Debug.LogWarning("[TowerWave] SpawnEnemy 返回 null，跳过一只敌人。");
                continue;
            }

            go.transform.position = PickSpawnPosition(spawnCenter, player, go.transform.position.y);

            TowerEnemy enemy = go.GetComponent<TowerEnemy>();
            if (enemy == null) enemy = go.AddComponent<TowerEnemy>();
            enemy.Initialize(elite);
            m_Alive.Add(enemy);
        }

        Debug.Log("[TowerWave] WAVE " + (waveIndex + 1) + " 生成 " + count + " 只" +
                  (elite ? "精英" : "普通") + "敌人（存活 " + m_Alive.Count + "）");
    }

    /// <summary>SpawnPoint 水平半径 8m 圆盘内随机取点，避开玩家 2.5m 内；y 沿用运行时给出的落地高度。</summary>
    private static Vector3 PickSpawnPosition(Vector3 center, Transform player, float groundY)
    {
        for (int attempt = 0; attempt < SpawnPositionAttempts; attempt++)
        {
            Vector2 offset = Random.insideUnitCircle * SpawnRadius;
            Vector3 position = new Vector3(center.x + offset.x, groundY, center.z + offset.y);

            if (player != null)
            {
                Vector3 toPosition = position - player.position;
                toPosition.y = 0f;
                if (toPosition.magnitude < MinSpawnDistanceFromPlayer) continue;
            }

            return position;
        }

        // 兜底：正对 SpawnPoint（几乎不会触发）
        return new Vector3(center.x, groundY, center.z);
    }

    /// <summary>清理已死/已销毁项并返回存活数。</summary>
    private int CountAlive()
    {
        for (int i = m_Alive.Count - 1; i >= 0; i--)
        {
            TowerEnemy enemy = m_Alive[i];
            if (enemy == null || !enemy.IsAlive) m_Alive.RemoveAt(i);
        }
        return m_Alive.Count;
    }
}
