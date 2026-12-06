// TowerCombatRuntime.cs
// 3D 塔层战斗垂直切片 —— 运行时框架（不修改场景资产）
// 老板 2026-12-06 16:00 指令：最短路径做可玩 3D 战斗切片。
// 启动：Play 模式加载 test3D 场景时通过 RuntimeInitializeOnLoadMethod 自动组装。
// 数值：T2 v1.1 简化版（玩家 HP=20、ATK=48、暴击 10%×1.5、i-frame 0.30s、敌人伤害 2/精英 4）。
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace TowerCombat
{
    /// <summary>敌人与玩家战斗组件共用的最小接口。</summary>
    public interface ICombatEnemy
    {
        Transform Transform { get; }
        bool IsAlive { get; }
        void TakeDamage(int damage, Vector3 hitDir);
    }

    /// <summary>
    /// 战斗运行时：负责玩家引用、玩家 HP、敌人注册表、波次事件、HUD、重开。
    /// 只依赖场景内 test3D 已有玩家（seletrea + playerController + Animator）。
    /// 若 TowerWaveManager（engine-6 提供）不存在，会使用内置 FallbackWave 保证可玩。
    /// </summary>
    public class TowerCombatRuntime : MonoBehaviour
    {
        public static TowerCombatRuntime Instance { get; private set; }

        // ---- 可调参数（T2 v1.1 简化版）----
        public int MaxHP = 20;
        public int PlayerHP = 20;
        public const int TotalWaves = 3;
        public const int PlayerAttackDamage = 48;
        public const float PlayerAttackRange = 2.2f;
        public const float PlayerAttackAngle = 70f;
        public const int PlayerAttackCritPercent = 10;
        public const float PlayerAttackCritMultiplier = 1.5f;
        public const int EnemyDamage = 2;
        public const int EliteDamage = 4;
        public const int EnemyHP = 520;
        public const int EliteHP = 780;

        public Transform PlayerTransform { get; private set; }
        public int CurrentWave { get; private set; }
        public bool PlayerDead { get; private set; }
        public bool AllWavesCleared { get; private set; }
        public bool Restarting { get; private set; }
        public Vector3 SpawnPoint = new Vector3(0f, 0f, 0f); // 塔层房间中心（kit layout 房间 12x16）
        public Material EnemyMaterial;
        public Material EliteMaterial;

        /// <summary>由玩家战斗组件（engine-2）设置：当前是否处于无敌帧。</summary>
        public Func<bool> PlayerInvulnerability;

        public event Action<int, int> OnHealthChanged;      // (current, max)
        public event Action<int> OnWaveStart;               // (waveIndex 1-based)
        public event Action<int> OnEnemyCountChanged;       // (aliveEnemies)
        public event Action OnAllWavesCleared;
        public event Action OnPlayerDied;

        public int AliveEnemyCount => m_Enemies.Count;

        private readonly List<ICombatEnemy> m_Enemies = new List<ICombatEnemy>();
        private TowerHUD m_Hud;
        private MonoBehaviour m_WaveManager;
        private bool m_FallbackWaves;
        private bool m_Started;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoBootstrap()
        {
            if (!Application.isPlaying) return;
            Scene scene = SceneManager.GetActiveScene();
            if (scene.name != "test3D") return;
            if (UnityEngine.Object.FindAnyObjectByType<TowerCombatRuntime>() != null) return;
            var root = new GameObject("TowerCombatRoot");
            root.AddComponent<TowerCombatRuntime>();
            root.AddComponent<TowerDebugInputInjector>();
            // Stage 2：塔层场景化（kit v1.2 房间 + 固定第三人称相机 + 氛围 + 接触阴影）
            TowerStageIntegration.Initialize();
            Debug.Log("[TowerCombat] 自动组装 3D 战斗切片（test3D）。");
        }

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
        }

        private void Start()
        {
            m_Hud = gameObject.AddComponent<TowerHUD>();
            m_Hud.Bind(this);
            BuildMaterials();
            FindPlayer();
            // 有 kit 塔层房间时不再生成占位立柱（Stage 2）
            if (!TowerStageIntegration.Initialized) SpawnArenaMarkers();
            PlayerHP = MaxHP;
            RaiseHealth();
            if (PlayerTransform == null)
            {
                Debug.LogError("[TowerCombat] 未找到玩家（期望场景根 seletrea）。战斗切片无法开始。");
                return;
            }
            BindWaveManager();
            StartCoroutine(StartFirstWaveDelayed());
        }

        private IEnumerator StartFirstWaveDelayed()
        {
            yield return new WaitForSeconds(0.6f);
            m_Started = true;
            if (m_FallbackWaves)
                StartFallbackWave(1);
            // 否则由 TowerWaveManager 自行调用 NotifyWaveStart
        }

        // ---------------- 场景辅助（运行时生成，不改场景资产）----------------

        private void BuildMaterials()
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            if (lit == null) lit = Shader.Find("Standard");
            if (lit == null) lit = Shader.Find("Sprites/Default");
            EnemyMaterial = new Material(lit) { name = "TowerEnemyMat" };
            EliteMaterial = new Material(lit) { name = "TowerEliteMat" };
            if (EnemyMaterial.HasProperty("_BaseColor")) EnemyMaterial.SetColor("_BaseColor", new Color(0.45f, 0.18f, 0.15f));
            else if (EnemyMaterial.HasProperty("_Color")) EnemyMaterial.SetColor("_Color", new Color(0.45f, 0.18f, 0.15f));
            if (EliteMaterial.HasProperty("_BaseColor")) EliteMaterial.SetColor("_BaseColor", new Color(0.75f, 0.42f, 0.10f));
            else if (EliteMaterial.HasProperty("_Color")) EliteMaterial.SetColor("_Color", new Color(0.75f, 0.42f, 0.10f));
        }

        private void SpawnArenaMarkers()
        {
            // 4 根立柱 + 一小段边界参考，给空旷场景最低限度的空间感与参照物。
            Vector3[] pillars =
            {
                new Vector3(-10f, 1.5f, -10f), new Vector3(10f, 1.5f, -10f),
                new Vector3(-10f, 1.5f, 10f), new Vector3(10f, 1.5f, 10f)
            };
            foreach (Vector3 p in pillars)
            {
                GameObject pillar = GameObject.CreatePrimitive(PrimitiveType.Cube);
                pillar.name = "TowerArenaPillar";
                pillar.transform.position = p;
                pillar.transform.localScale = new Vector3(1.2f, 3f, 1.2f);
                var col = pillar.GetComponent<BoxCollider>();
                if (col != null) Destroy(col);
                var mr = pillar.GetComponent<MeshRenderer>();
                if (mr != null) mr.sharedMaterial = EliteMaterial;
            }
        }

        // ---------------- 玩家 ----------------

        private void FindPlayer()
        {
            GameObject go = null;
            string[] candidates = { "seletrea", "Seletrea", "Player", "seletrea_remake" };
            foreach (string name in candidates)
            {
                go = GameObject.Find(name);
                if (go != null) break;
            }
            if (go == null)
            {
                Animator[] animators = UnityEngine.Object.FindObjectsByType<Animator>(FindObjectsSortMode.None);
                foreach (Animator a in animators)
                {
                    if (a != null && a.transform.root.name.ToLowerInvariant().Contains("seletrea"))
                    {
                        go = a.transform.root.gameObject;
                        break;
                    }
                }
            }
            if (go == null) return;
            PlayerTransform = go.transform;
            // 尝试读取 2D 数值（gameplay 场景才有 playerStats；test3D 下不可用，仅日志提示）
            Debug.Log("[TowerCombat] 玩家=" + go.name + " pos=" + go.transform.position);
        }

        /// <summary>玩家受击入口（敌人调用）。无敌帧/已死亡时忽略。</summary>
        public void DamagePlayer(int damage)
        {
            if (!m_Started || PlayerDead) return;
            if (PlayerInvulnerability != null && PlayerInvulnerability()) return;
            PlayerHP = Mathf.Max(0, PlayerHP - Mathf.Max(1, damage));
            RaiseHealth();
            if (PlayerHP <= 0 && !PlayerDead)
            {
                PlayerDead = true;
                Debug.Log("[TowerCombat] 玩家死亡。");
                OnPlayerDied?.Invoke();
            }
        }

        public void HealPlayer(int amount)
        {
            if (PlayerDead) return;
            PlayerHP = Mathf.Min(MaxHP, PlayerHP + Mathf.Max(0, amount));
            RaiseHealth();
        }

        private void RaiseHealth() => OnHealthChanged?.Invoke(PlayerHP, MaxHP);

        // ---------------- 敌人注册表 ----------------

        public void RegisterEnemy(ICombatEnemy enemy)
        {
            if (enemy == null || m_Enemies.Contains(enemy)) return;
            m_Enemies.Add(enemy);
            OnEnemyCountChanged?.Invoke(m_Enemies.Count);
        }

        public void NotifyEnemyDeath(ICombatEnemy enemy)
        {
            if (enemy != null) m_Enemies.Remove(enemy);
            OnEnemyCountChanged?.Invoke(m_Enemies.Count);
            if (!m_Started) return;
            if (m_Enemies.Count > 0) return;
            if (m_FallbackWaves)
            {
                if (CurrentWave < TotalWaves) StartCoroutine(NextFallbackWaveDelayed(CurrentWave + 1));
                else MarkAllWavesCleared();
            }
            // 有 TowerWaveManager 时由它统管波次推进
        }

        /// <summary>扇形范围伤害（玩家普攻调用）。返回命中数量。</summary>
        public int DamageEnemiesInArc(Vector3 origin, Vector3 forward, float radius, float angleDeg, int damage)
        {
            int hits = 0;
            Vector3 fwd = forward; fwd.y = 0f; fwd.Normalize();
            for (int i = m_Enemies.Count - 1; i >= 0; i--)
            {
                ICombatEnemy e = m_Enemies[i];
                if (e == null || !e.IsAlive) continue;
                Vector3 to = e.Transform.position - origin; to.y = 0f;
                if (to.magnitude > radius) continue;
                if (Vector3.Angle(fwd, to) > angleDeg * 0.5f) continue;
                e.TakeDamage(damage, to.normalized);
                hits++;
            }
            return hits;
        }

        // ---------------- 波次 ----------------

        public void NotifyWaveStart(int waveIndex)
        {
            CurrentWave = Mathf.Max(1, waveIndex);
            Debug.Log("[TowerCombat] WAVE " + CurrentWave + "/" + TotalWaves + " 开始。");
            OnWaveStart?.Invoke(CurrentWave);
        }

        public void NotifyAllWavesCleared()
        {
            MarkAllWavesCleared();
        }

        private void MarkAllWavesCleared()
        {
            if (AllWavesCleared) return;
            AllWavesCleared = true;
            Debug.Log("[TowerCombat] 全部波次清除。");
            OnAllWavesCleared?.Invoke();
        }

        private void BindWaveManager()
        {
            Type t = Type.GetType("TowerWaveManager");
            if (t == null)
            {
                m_FallbackWaves = true;
                Debug.LogWarning("[TowerCombat] 未找到 TowerWaveManager，使用内置 FallbackWave（3 波 1/2/1 精英）。");
                return;
            }
            var go = new GameObject("TowerWaveManager");
            m_WaveManager = go.AddComponent(t) as MonoBehaviour;
            if (m_WaveManager == null) m_FallbackWaves = true;
        }

        private void StartFallbackWave(int wave)
        {
            NotifyWaveStart(wave);
            int count = wave == 1 ? 1 : (wave == 2 ? 2 : 1);
            for (int i = 0; i < count; i++)
            {
                GameObject go = SpawnEnemy(wave == 3);
                if (go == null) continue;
                var e = go.AddComponent<FallbackEnemy>();
                e.Init(this, wave == 3);
            }
            Debug.Log("[TowerCombat] FallbackWave " + wave + " 生成 " + count + " 敌人。");
        }

        private IEnumerator NextFallbackWaveDelayed(int wave)
        {
            yield return new WaitForSeconds(3f);
            if (!PlayerDead && !AllWavesCleared) StartFallbackWave(wave);
        }

        // ---------------- 敌人生成（engine-6 波次管理器也使用此入口）----------------

        /// <summary>生成一个胶囊敌人（未挂 AI；调用方负责 AddComponent&lt;TowerEnemy&gt;）。</summary>
        public GameObject SpawnEnemy(bool elite)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            go.name = elite ? "TowerEnemy_Elite" : "TowerEnemy";
            var col = go.GetComponent<CapsuleCollider>();
            if (col != null)
            {
                col.radius = 0.55f;
                col.height = 2f;      // 与 transform.scale.y=1.4 相乘 => 2.8m
                col.center = new Vector3(0f, 1f, 0f);
            }
            var mr = go.GetComponent<MeshRenderer>();
            if (mr != null) mr.sharedMaterial = elite ? EliteMaterial : EnemyMaterial;
            float side = UnityEngine.Random.Range(-2.6f, 2.6f);
            float ahead = UnityEngine.Random.Range(4.2f, 6.4f);
            Vector3 origin = PlayerTransform != null ? PlayerTransform.position : SpawnPoint;
            Vector3 forward = PlayerTransform != null ? PlayerTransform.forward : Vector3.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.01f) forward = Vector3.forward;
            forward.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            Vector3 pos = origin + forward * ahead + right * side;
            // 夹在塔层房间内（12.66 x 16.66，中心原点），避免刷到墙外
            pos.x = Mathf.Clamp(pos.x, -5.2f, 5.2f);
            pos.z = Mathf.Clamp(pos.z, -7.6f, 7.6f);
            pos.y = 0.05f;
            go.transform.position = pos;
            go.transform.localScale = new Vector3(1f, 1.1f, 1f); // 2.2m 总高（art-3 灰盒规格）
            return go;
        }

        // ---------------- 重开 ----------------

        private void Update()
        {
            if (Keyboard.current == null) return;
            if (Keyboard.current.rKey.wasPressedThisFrame)
            {
                if (PlayerDead || AllWavesCleared || Restarting) RestartCombat();
            }
        }

        public void RestartCombat()
        {
            if (Restarting) return;
            Restarting = true;
            Debug.Log("[TowerCombat] 重开战斗切片。");
            for (int i = m_Enemies.Count - 1; i >= 0; i--)
            {
                ICombatEnemy e = m_Enemies[i];
                if (e != null && e.Transform != null) Destroy(e.Transform.gameObject);
            }
            m_Enemies.Clear();
            if (m_WaveManager != null) Destroy(m_WaveManager.gameObject);
            m_WaveManager = null;
            // 兜底清理：任何叫 TowerEnemy/TowerEnemy_Elite 但没有 ICombatEnemy 组件的残留胶囊（调试/兜底刷怪遗留）
            foreach (Transform t in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude))
            {
                if (t == null) continue;
                if (!t.name.StartsWith("TowerEnemy")) continue;
                if (t.GetComponent<ICombatEnemy>() != null) continue;
                if (t.GetComponent("FallbackEnemy") != null) continue;
                Destroy(t.gameObject);
            }
            PlayerDead = false;
            AllWavesCleared = false;
            CurrentWave = 0;
            PlayerHP = MaxHP;
            RaiseHealth();
            OnEnemyCountChanged?.Invoke(0);
            m_Started = false;
            m_FallbackWaves = false;
            StartCoroutine(RestartFlow());
        }

        private IEnumerator RestartFlow()
        {
            yield return null;
            if (m_Hud != null) m_Hud.ResetView();
            BindWaveManager();
            yield return new WaitForSeconds(0.4f);
            m_Started = true;
            if (m_FallbackWaves) StartFallbackWave(1);
            Restarting = false;
        }
    }

    /// <summary>内置兜底敌人：仅当 TowerWaveManager/TowerEnemy 未提供时使用，保证切片可玩。</summary>
    public class FallbackEnemy : MonoBehaviour, ICombatEnemy
    {
        private TowerCombatRuntime m_Runtime;
        private int m_HP;
        private bool m_Elite;
        private bool m_Registered;
        private bool m_Dead;
        private float m_StateTime;
        private int m_State; // 0 chase 1 windup 2 recover
        private Renderer m_Renderer;
        private Color m_BaseColor;

        public Transform Transform => transform;
        public bool IsAlive => !m_Dead;

        public void Init(TowerCombatRuntime runtime, bool elite)
        {
            m_Runtime = runtime;
            m_Elite = elite;
            m_HP = elite ? TowerCombatRuntime.EliteHP : TowerCombatRuntime.EnemyHP;
        }

        private void Start()
        {
            m_Renderer = GetComponent<Renderer>();
            if (m_Renderer != null && m_Renderer.sharedMaterial != null)
                m_BaseColor = m_Renderer.sharedMaterial.HasProperty("_BaseColor")
                    ? m_Renderer.sharedMaterial.GetColor("_BaseColor")
                    : m_Renderer.sharedMaterial.color;
            if (m_Runtime != null)
            {
                m_Runtime.RegisterEnemy(this);
                m_Registered = true;
            }
        }

        private void Update()
        {
            if (m_Dead || m_Runtime == null || m_Runtime.PlayerDead) return;
            Transform player = m_Runtime.PlayerTransform;
            if (player == null) return;
            Vector3 to = player.position - transform.position;
            to.y = 0f;
            float dist = to.magnitude;
            if (dist > 0.01f) transform.rotation = Quaternion.LookRotation(to.normalized);
            m_StateTime += Time.deltaTime;
            if (m_State == 0)
            {
                if (dist > 1.9f) transform.position += to.normalized * (2f * Time.deltaTime);
                else { m_State = 1; m_StateTime = 0f; }
            }
            else if (m_State == 1)
            {
                if (m_StateTime >= 0.65f)
                {
                    if (dist <= 2.1f) m_Runtime.DamagePlayer(m_Elite ? TowerCombatRuntime.EliteDamage : TowerCombatRuntime.EnemyDamage);
                    m_State = 2; m_StateTime = 0f;
                }
            }
            else
            {
                if (m_StateTime >= 1.2f) { m_State = 0; m_StateTime = 0f; }
            }
        }

        public void TakeDamage(int damage, Vector3 hitDir)
        {
            if (m_Dead || damage <= 0) return;
            m_HP -= damage;
            StartCoroutine(Flash());
            if (hitDir.sqrMagnitude > 0.001f) transform.position += hitDir.normalized * 0.12f;
            if (m_HP <= 0) Die();
        }

        private IEnumerator Flash()
        {
            if (m_Renderer == null) yield break;
            m_Renderer.material.color = Color.red;
            yield return new WaitForSeconds(0.1f);
            if (m_Renderer != null) m_Renderer.material.color = m_BaseColor;
        }

        private void Die()
        {
            m_Dead = true;
            if (m_Registered && m_Runtime != null) m_Runtime.NotifyEnemyDeath(this);
            Destroy(gameObject);
        }

        private void OnDestroy()
        {
            if (m_Registered && m_Runtime != null && !m_Dead) m_Runtime.NotifyEnemyDeath(this);
        }
    }
}
