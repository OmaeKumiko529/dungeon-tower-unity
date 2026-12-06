// TowerPlayerCombat.cs
// 3D 塔层战斗切片 —— 玩家战斗组件（engine-2，2026-12-06）
// 老板 2026-12-06 16:00 指令：把玩家战斗挂到现有 playerController 上（不改 playerController / TowerCombatRuntime / TowerHUD / 注入器）。
// 职责：
//   ① 普攻：跟随 playerController 的 SwordAttack 动作，在动作进度 ≈0.35~0.45 触发一次扇形命中；
//      以 playerController 私有状态（activeAction/actionElapsed/actionClipLength/actionPlaybackSpeed）为准（反射只读），
//      Animator 状态作为兜底；两条路径共用「一次挥砍只结算一次」的开关，不会重复命中。
//   ② 闪避/i-frame：Kick（右键）/Dive（空格/飞扑）起手时给 0.30s 无敌帧（T2 简化版）。
//   ③ 受击广播：HP 由 TowerCombatRuntime.DamagePlayer 统一扣（本组件不重复扣血），这里只转发受击事件。
//   ④ 对外暴露 Instance / IsInvulnerable / HP / MaxHP，供 HUD/外部查询。
using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TowerCombat
{
    /// <summary>
    /// 玩家战斗组件：运行时自动挂到 test3D 场景的玩家（seletrea）身上。
    /// </summary>
    public class TowerPlayerCombat : MonoBehaviour
    {
        public static TowerPlayerCombat Instance { get; private set; }

        // T2 v1.1 简化版参数
        public const float DodgeInvulnerabilitySeconds = 0.30f;
        public const float AttackHitWindowStart = 0.35f;   // 动画归一化时间：命中判定窗口起点
        public const float AttackHitWindowEnd = 0.45f;     // 上限仅作记录；实际帧步进可能跨过，>= 起点即触发一次

        // playerController 里的 ActionKind 枚举值（None=0, Dive=1, Kick=2, Draw=3, Sheathe=4, SwordAttack=5）
        private const int ActionNone = 0;
        private const int ActionDive = 1;
        private const int ActionKick = 2;
        private const int ActionSwordAttack = 5;

        // 动画状态名（Assets/Animations/Seletrea.controller 里的状态名），仅作兜底
        private static readonly string SwordAttackStateName = "SwordAttack";
        private static readonly int SwordAttackStateHash = Animator.StringToHash("SwordAttack");

        /// <summary>玩家受击广播（伤害值）。HP 由 TowerCombatRuntime 扣减。</summary>
        public event Action<int> OnPlayerHit;
        /// <summary>玩家普攻命中广播（命中敌人数量）。</summary>
        public event Action<int> OnAttackHit;
        /// <summary>HP 变化转发（current, max）。</summary>
        public event Action<int, int> OnHealthChanged;

        private TowerCombatRuntime m_Runtime;
        private playerController m_PlayerController;
        private Animator m_Animator;
        private Transform m_PlayerRoot;

        // 反射缓存（只读 playerController 私有字段，不改它）
        private FieldInfo m_ActionField;
        private FieldInfo m_ActionElapsedField;
        private FieldInfo m_ActionClipLengthField;
        private FieldInfo m_ActionPlaybackSpeedField;
        private bool m_ReflectionReady;

        private bool m_Attached;
        private bool m_Subscribed;
        private bool m_HitAppliedThisSwing;
        private bool m_AnimatorFallbackArmed;
        private int m_LastAction = -1;
        private int m_LastStateHash;
        private float m_InvulnerableUntil = -1f;
        private int m_LastHp = -1;
        private float m_NextBindRetryTime;
        private bool m_HasWarnedAnimator;
        private bool m_HasWarnedPlayerController;

        // ------------------------------------------------------------------
        // 生命周期 / 自动装配
        // ------------------------------------------------------------------

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoBootstrap()
        {
            if (!Application.isPlaying) return;
            if (SceneManager.GetActiveScene().name != "test3D") return;
            if (FindAnyObjectByType<TowerPlayerCombat>() != null) return;
            var boot = new GameObject("TowerPlayerCombatBoot");
            boot.AddComponent<Bootstrapper>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;
        }

        private void Start()
        {
            TryAttach();
        }

        private void Update()
        {
            if (m_Runtime == null)
            {
                TryAttach();
                if (m_Runtime == null) return;
            }

            // playerController / Animator 可能比 Runtime 晚一帧就绪，未绑定时低频重试
            if (!m_Attached && Time.unscaledTime >= m_NextBindRetryTime)
            {
                m_NextBindRetryTime = Time.unscaledTime + 0.5f;
                TryAttach();
            }

            bool driven = PollPlayerControllerAction();

            if (!driven)
            {
                if (m_Animator == null)
                {
                    CacheAnimator(transform); // 编译修复保留行：缓存玩家 Animator
                    if (m_Animator == null) return;
                }
                PollAnimatorState();
            }
        }

        private void OnDestroy()
        {
            if (m_Runtime != null)
            {
                m_Runtime.OnHealthChanged -= HandleHealthChanged;
                if (m_Runtime.PlayerInvulnerability != null && m_Runtime.PlayerInvulnerability.Target == this)
                {
                    m_Runtime.PlayerInvulnerability = null;
                }
            }
            if (Instance == this) Instance = null;
        }

        /// <summary>绑定 Runtime / playerController / Animator（可重复调用，内部幂等）。</summary>
        public bool TryAttach()
        {
            m_Runtime = TowerCombatRuntime.Instance;
            if (m_Runtime == null) return false;

            Transform player = m_Runtime.PlayerTransform != null ? m_Runtime.PlayerTransform : transform;
            m_PlayerRoot = player;

            if (m_PlayerController == null)
            {
                m_PlayerController = FindAnyObjectByType<playerController>();
                if (m_PlayerController != null)
                {
                    CachePlayerControllerReflection();
                    if (!m_HasWarnedPlayerController)
                    {
                        m_HasWarnedPlayerController = true;
                        Debug.Log("[TowerPlayerCombat] 找到 playerController：" + GetPath(m_PlayerController.transform)
                                  + "，动作状态反射可用=" + m_ReflectionReady);
                    }
                }
                else if (!m_HasWarnedPlayerController && Time.unscaledTime > 3f)
                {
                    m_HasWarnedPlayerController = true;
                    Debug.LogWarning("[TowerPlayerCombat] 暂未找到 playerController，继续重试。");
                }
            }

            if (m_Animator == null) CacheAnimator(player);

            if (m_Animator == null && !m_HasWarnedAnimator && Time.unscaledTime > 3f)
            {
                m_HasWarnedAnimator = true;
                Debug.LogWarning("[TowerPlayerCombat] 未找到玩家 Animator，将只依赖 playerController 动作状态。");
            }

            if (m_Runtime.PlayerInvulnerability == null)
            {
                m_Runtime.PlayerInvulnerability = () => IsInvulnerable;
            }

            if (!m_Subscribed)
            {
                m_Subscribed = true;
                m_Runtime.OnHealthChanged -= HandleHealthChanged;
                m_Runtime.OnHealthChanged += HandleHealthChanged;
                m_LastHp = m_Runtime.PlayerHP;
                Debug.Log("[TowerPlayerCombat] 已挂接：玩家=" + player.name + "，playerController="
                          + (m_PlayerController != null) + "，animator="
                          + (m_Animator != null ? (m_Animator.runtimeAnimatorController != null
                              ? m_Animator.runtimeAnimatorController.name : "无Controller") : "无")
                          + "，i-frame=" + DodgeInvulnerabilitySeconds + "s，普攻窗口=" + AttackHitWindowStart
                          + "~" + AttackHitWindowEnd);
            }

            m_Attached = m_PlayerController != null || m_Animator != null;
            return m_Attached;
        }

        private void BindPlayerController(Transform player)
        {
            if (m_PlayerController == null)
            {
                m_PlayerController = player.GetComponentInChildren<playerController>(true);
            }
        }

        private void CachePlayerControllerReflection()
        {
            if (m_PlayerController == null) return;
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            Type t = typeof(playerController);
            m_ActionField = t.GetField("activeAction", flags);
            m_ActionElapsedField = t.GetField("actionElapsed", flags);
            m_ActionClipLengthField = t.GetField("actionClipLength", flags);
            m_ActionPlaybackSpeedField = t.GetField("actionPlaybackSpeed", flags);
            m_ReflectionReady = m_ActionField != null && m_ActionElapsedField != null
                                && m_ActionClipLengthField != null && m_ActionPlaybackSpeedField != null;
            if (!m_ReflectionReady)
            {
                Debug.LogWarning("[TowerPlayerCombat] playerController 私有字段反射失败：activeAction="
                                 + (m_ActionField != null) + "，actionElapsed=" + (m_ActionElapsedField != null)
                                 + "，actionClipLength=" + (m_ActionClipLengthField != null)
                                 + "，actionPlaybackSpeed=" + (m_ActionPlaybackSpeedField != null));
            }
        }

        private void CacheAnimator(Transform player)
        {
            if (m_Animator != null && m_Animator.runtimeAnimatorController != null) return;
            if (player == null) player = transform;

            // 优先选带 Seletrea 控制器的 Animator（玩家模型里可能不止一个 Animator / 控制器为空）
            Animator[] animators = player.GetComponentsInChildren<Animator>(true);
            Animator best = null;
            foreach (Animator a in animators)
            {
                if (a == null) continue;
                if (best == null) best = a;
                if (a.runtimeAnimatorController != null
                    && a.runtimeAnimatorController.name.ToLowerInvariant().Contains("seletrea"))
                {
                    best = a;
                    break;
                }
                if (a.runtimeAnimatorController != null) best = a;
            }
            if (best != null) m_Animator = best;
            if (m_Animator == null) m_Animator = GetComponentInChildren<Animator>(true);
        }

        // ------------------------------------------------------------------
        // 动画 / playerController 状态驱动的命中与 i-frame
        // ------------------------------------------------------------------

        /// <summary>读取 playerController 私有动作状态（权威数据源）。返回 true 表示已接管本帧判断。</summary>
        private bool PollPlayerControllerAction()
        {
            if (m_PlayerController == null || !m_ReflectionReady) return false;

            int action;
            float elapsed;
            float clipLength;
            float playbackSpeed;
            try
            {
                action = Convert.ToInt32(m_ActionField.GetValue(m_PlayerController));
                elapsed = Convert.ToSingle(m_ActionElapsedField.GetValue(m_PlayerController));
                clipLength = Convert.ToSingle(m_ActionClipLengthField.GetValue(m_PlayerController));
                playbackSpeed = Convert.ToSingle(m_ActionPlaybackSpeedField.GetValue(m_PlayerController));
            }
            catch (Exception e)
            {
                m_ReflectionReady = false;
                Debug.LogWarning("[TowerPlayerCombat] 读取 playerController 动作状态失败，改用 Animator 兜底：" + e.Message);
                return false;
            }

            if (action != m_LastAction)
            {
                m_LastAction = action;
                if (action == ActionDive || action == ActionKick)
                {
                    GrantInvulnerability(action == ActionKick ? "Kick(右键)" : "Dive(飞扑)");
                }
                if (action == ActionSwordAttack)
                {
                    Debug.Log("[TowerPlayerCombat] 进入 SwordAttack 动作（以 playerController 状态为准）");
                }
            }

            if (action != ActionSwordAttack)
            {
                m_HitAppliedThisSwing = false;
                return true;
            }

            float progress = clipLength > 0.01f ? Mathf.Clamp01(elapsed * playbackSpeed / clipLength) : 0f;
            if (!m_HitAppliedThisSwing && progress >= AttackHitWindowStart)
            {
                m_HitAppliedThisSwing = true;
                PerformAttackHit(progress);
            }
            return true;
        }

        /// <summary>Animator 状态兜底：playerController 反射不可用 / 绑定晚时才走这里。</summary>
        private void PollAnimatorState()
        {
            if (m_Animator == null || m_Animator.runtimeAnimatorController == null) return;

            AnimatorStateInfo info = m_Animator.GetCurrentAnimatorStateInfo(0);
            int stateHash = info.shortNameHash;

            if (stateHash != m_LastStateHash)
            {
                m_LastStateHash = stateHash;
                Debug.Log("[TowerPlayerCombat][anim] 状态切换 hash=" + stateHash
                          + "，SwordAttack=" + (stateHash == SwordAttackStateHash || info.IsName(SwordAttackStateName)));
            }

            bool inAttack = stateHash == SwordAttackStateHash || info.IsName(SwordAttackStateName);
            if (!inAttack)
            {
                m_HitAppliedThisSwing = false;
                return;
            }

            if (!m_HitAppliedThisSwing && info.normalizedTime >= AttackHitWindowStart)
            {
                m_HitAppliedThisSwing = true;
                PerformAttackHit(info.normalizedTime);
            }
        }

        private void GrantInvulnerability(string source)
        {
            m_InvulnerableUntil = Time.time + DodgeInvulnerabilitySeconds;
            Debug.Log("[TowerPlayerCombat] 闪避起手（" + source + "），i-frame " + DodgeInvulnerabilitySeconds + "s");
        }

        private void PerformAttackHit(float progress)
        {
            if (m_Runtime == null) return;

            int baseDamage = TowerCombatRuntime.PlayerAttackDamage;
            float variance = UnityEngine.Random.Range(0.9f, 1.1f);
            bool critical = UnityEngine.Random.Range(0, 100) < TowerCombatRuntime.PlayerAttackCritPercent;
            int damage = Mathf.RoundToInt(baseDamage * variance * (critical ? TowerCombatRuntime.PlayerAttackCritMultiplier : 1f));

            // 用真正驱动位移/旋转的 playerController 所在 Transform 作为扇形中心与朝向
            Transform source = m_PlayerController != null ? m_PlayerController.transform
                              : (m_PlayerRoot != null ? m_PlayerRoot : transform);
            Vector3 origin = source.position;
            Vector3 forward = source.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;
            forward.Normalize();

            int hits = m_Runtime.DamageEnemiesInArc(origin, forward, TowerCombatRuntime.PlayerAttackRange,
                TowerCombatRuntime.PlayerAttackAngle, damage);

            Debug.Log("[TowerPlayerCombat] 普攻命中判定：进度=" + progress.ToString("F2") + "，伤害=" + damage
                      + (critical ? "（暴击）" : "") + "，命中=" + hits + " 个敌人");
            OnAttackHit?.Invoke(hits);
        }

        // ------------------------------------------------------------------
        // 对外状态（HUD / 外部查询）
        // ------------------------------------------------------------------

        public bool IsInvulnerable
        {
            get
            {
                if (m_Runtime == null) return false;
                if (m_Runtime.PlayerDead) return false;
                return Time.time < m_InvulnerableUntil;
            }
        }

        public int HP
        {
            get { return m_Runtime != null ? m_Runtime.PlayerHP : 0; }
        }

        public int MaxHP
        {
            get { return m_Runtime != null ? m_Runtime.MaxHP : 0; }
        }

        // ------------------------------------------------------------------
        // 受击广播（HP 的实际扣减在 TowerCombatRuntime.DamagePlayer）
        // ------------------------------------------------------------------

        private void HandleHealthChanged(int current, int max)
        {
            if (m_LastHp > current)
            {
                int damage = m_LastHp - current;
                Debug.Log("[TowerPlayerCombat] 玩家受击 -" + damage + "，HP=" + current + "/" + max);
                OnPlayerHit?.Invoke(damage);
            }
            m_LastHp = current;
            OnHealthChanged?.Invoke(current, max);
        }

        private static string GetPath(Transform t)
        {
            if (t == null) return "null";
            string path = t.name;
            Transform p = t.parent;
            while (p != null)
            {
                path = p.name + "/" + path;
                p = p.parent;
            }
            return path;
        }

        // ------------------------------------------------------------------
        // 自动装配器：等 TowerCombatRuntime 找到玩家后，把组件挂到玩家身上
        // ------------------------------------------------------------------

        private sealed class Bootstrapper : MonoBehaviour
        {
            private const float AttachTimeout = 20f;
            private float m_Elapsed;

            private void Update()
            {
                m_Elapsed += Time.deltaTime;

                TowerCombatRuntime runtime = TowerCombatRuntime.Instance;
                if (runtime != null && runtime.PlayerTransform != null)
                {
                    GameObject player = runtime.PlayerTransform.gameObject;
                    if (player.GetComponent<TowerPlayerCombat>() == null)
                    {
                        player.AddComponent<TowerPlayerCombat>();
                    }
                    Destroy(gameObject);
                    return;
                }

                if (m_Elapsed >= AttachTimeout)
                {
                    Debug.LogWarning("[TowerPlayerCombat] 等待 TowerCombatRuntime/玩家超时（" + AttachTimeout + "s），未挂接。");
                    Destroy(gameObject);
                }
            }
        }
    }
}
