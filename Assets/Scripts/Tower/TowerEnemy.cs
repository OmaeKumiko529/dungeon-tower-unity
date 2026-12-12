// TowerEnemy.cs
// 《Dungeon Tower》3D 塔层战斗垂直切片 —— 胶囊敌人 AI（engine-6）
//
// 依赖（engine-lead 的 Assets/Scripts/Tower/TowerCombatRuntime.cs，接口以其文件为准）：
//   TowerCombat.TowerCombatRuntime.Instance / PlayerTransform / PlayerDead / DamagePlayer(int)
//   TowerCombat.ICombatEnemy：Transform Transform / bool IsAlive / void TakeDamage(int, Vector3)
//   注册：Start 里 Instance.RegisterEnemy(this)；死亡 Instance.NotifyEnemyDeath(this)
// 挂载方式：TowerWaveManager 用 Instance.SpawnEnemy(isElite) 生成胶囊 → AddComponent<TowerEnemy>() → Initialize(isElite)
//
// 状态机：Chasing → Windup(0.65s) → Attack(0.15s) → Recover(1.2s) → Chasing
//         任意非死亡状态受击 → Hit(0.25s 硬直 + 0.1s 红闪 + 小幅击退)
//         攻击判定：windup 结束瞬间玩家水平距离 ≤ 2.0m 才调用 DamagePlayer(普通 2 / 精英 4)
//         死亡：HP ≤ 0 → NotifyEnemyDeath → 侧倒 90°(0.35s) + 压暗 → 1.2s 后 Destroy
// 外形：把 runtime 给的 1.4× 埋地胶囊纠正为 1.1×（总高 2.2m）并贴地；
//       运行时生成灰盒配件：胶囊顶部双角 + 右前手长条武器（不改场景资产）。
// 不做寻路/避障：水平直线朝玩家移动（垂直切片阶段可接受，后续 T3 再补）。
// 不修改场景资产：胶囊的 Mesh/Collider/Material 全部由 TowerCombatRuntime.SpawnEnemy 创建。
using System.Collections.Generic;
using UnityEngine;
using TowerCombat;

[DisallowMultipleComponent]
public class TowerEnemy : MonoBehaviour, ICombatEnemy
{
    public enum EnemyState
    {
        Chasing,
        Windup,
        Attack,
        Recover,
        Hit,
        Dead
    }

    // ---- 数值（与 TowerCombatRuntime 常量保持单一来源）----
    public const int NormalMaxHp = TowerCombatRuntime.EnemyHP;      // 520
    public const int EliteMaxHp = TowerCombatRuntime.EliteHP;       // 780
    public const int NormalDamage = TowerCombatRuntime.EnemyDamage; // 2
    public const int EliteDamage = TowerCombatRuntime.EliteDamage;  // 4

    public const float MoveSpeed = 2.0f;        // 追击速度 m/s
    public const float StopDistance = 1.8f;     // 追到该距离内停下并起手
    public const float AttackRange = 2.0f;      // 命中判定距离
    public const float WindupDuration = 0.65f;  // 起手
    public const float AttackDuration = 0.15f;  // 出手
    public const float RecoverDuration = 1.2f;  // 收招硬直
    public const float HitStunDuration = 0.25f; // 受击硬直
    public const float FlashDuration = 0.25f;   // 闪红时长（0.25s，便于肉眼/截图看到 30% 红闪）
    public const float FlashBlend = 0.30f;      // 受击红闪混合比例（30% 红色叠加，避免整只全红）
    public const float DeathDelay = 1.2f;       // 死亡到 Destroy
    public const float EliteScale = 1.1f;       // 精英体型
    public const float TurnSpeed = 540f;        // 面向玩家转速 deg/s
    public const float KnockbackSpeed = 3.6f;   // 击退初速度
    public const float KnockbackDuration = 0.12f;

    // ---- 外形 / 死亡表现 ----
    public const float BodyScaleY = 1.1f;          // 胶囊网格高 2m × 1.1 = 2.2m（需求 2.0~2.2m）
    public const float BodyRadius = 0.55f;         // 胶囊半径（世界单位）
    public const float GroundY = 0f;               // test3D 地面 Plane 位于 y=0
    public const float DeathFallDuration = 0.35f;  // 死亡侧倒时长
    public const float DeathLyingHeight = 0.56f;   // 倒地后胶囊中心离地高度（≈半径）
    private static readonly Color GrayBoxColor = new Color(0.70f, 0.70f, 0.72f); // 灰盒材质色

    private static readonly Color FlashColor = new Color(1f, 0.12f, 0.08f);   // 受击闪红
    private static readonly Color WindupColor = new Color(1f, 0.45f, 0.05f);  // 起手预警橙
    private static readonly Color AttackColor = new Color(1f, 0.85f, 0.25f);  // 出手亮黄
    private static readonly Color DeathColor = new Color(0.35f, 0.05f, 0.05f); // 死亡暗红
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorId = Shader.PropertyToID("_Color");

    // ---- 对外状态 ----
    public EnemyState CurrentState { get; private set; } = EnemyState.Chasing;
    public bool IsElite { get; private set; }
    public int MaxHp { get; private set; } = NormalMaxHp;
    public int CurrentHp { get; private set; } = NormalMaxHp;
    public bool IsAlive => !m_Dead;
    public Transform Transform => transform;
    public Vector3 LastHitDirection => m_LastHitDirection;

    // ---- 内部引用 ----
    private TowerCombatRuntime m_Runtime;
    private Transform m_Player;
    private Renderer m_Renderer;
    private Material m_Material; // 每实例材质，避免闪红串到其它敌人
    private Collider m_Collider;
    private CharacterController m_Controller;
    private Rigidbody m_Rigidbody;

    // ---- 内部状态 ----
    private Color m_BaseColor = Color.white;
    private Vector3 m_BaseScale = Vector3.one;
    private Vector3 m_TargetScale = Vector3.one;
    private float m_StateTimer;
    private float m_FlashTimer;
    private Transform m_HealthBarRoot;      // 头顶血条根（Billboard 朝向相机）
    private Transform m_HealthBarFill;      // 血条填充（按 HP 比例缩放）
    private float m_DeathTimer;
    private float m_KnockbackTimer;
    private Vector3 m_KnockbackVelocity;
    private Vector3 m_LastHitDirection;
    private bool m_Dead;
    private bool m_Registered;
    private Material m_GrayMaterial;
    private Quaternion m_DeathStartRotation;
    private Vector3 m_DeathStartPosition;
    private bool m_DemoDummy;

    // ================================================================
    // 生命周期
    // ================================================================

    private void Awake()
    {
        m_Runtime = TowerCombatRuntime.Instance;
        m_Collider = GetComponent<Collider>();
        m_Controller = GetComponent<CharacterController>();
        m_Rigidbody = GetComponent<Rigidbody>();
        m_Renderer = GetComponent<Renderer>();
        if (m_Renderer == null) m_Renderer = GetComponentInChildren<Renderer>();

        MaxHp = NormalMaxHp;
        CurrentHp = MaxHp;

        CacheMaterial();   // 先取 runtime 敌人材质（灰盒材质复用其 shader）
        ApplyBodyShape();  // ① 纠正胶囊体型：1.1×（总高 2.2m）+ 胶囊原点贴地 + 碰撞体重心对齐
        BuildGrayBox();    // ② 灰盒外形：双角 + 右前手武器
        BuildHealthBar();  // ③ 头顶世界空间血条（受击可见掉血）
        ResolvePlayer();
    }

    private void Start()
    {
        EnsureRegistered();
    }

    private void OnDestroy()
    {
        // 被外部销毁（如运行时 RestartCombat）时也要把注册表里的自己摘掉，避免幽灵敌人
        if (!m_Dead && m_Registered && m_Runtime != null) m_Runtime.NotifyEnemyDeath(this);
        m_Registered = false;

        // 运行时创建的材质实例由本组件负责释放，避免泄漏
        if (m_Material != null) Destroy(m_Material);
        if (m_GrayMaterial != null) Destroy(m_GrayMaterial);
    }

    // ================================================================
    // 对外初始化（TowerWaveManager 在 AddComponent 之后调用）
    // ================================================================

    /// <summary>覆盖精英参数：HP 780、体型 1.1×。重复调用安全（不会叠加缩放）。</summary>
    public void Initialize(bool elite)
    {
        IsElite = elite;
        MaxHp = elite ? EliteMaxHp : NormalMaxHp;
        CurrentHp = MaxHp;
        CurrentState = EnemyState.Chasing;
        m_StateTimer = 0f;
        m_Dead = false;
        m_FlashTimer = 0f;
        m_KnockbackTimer = 0f;
        m_DeathTimer = 0f;
        m_TargetScale = new Vector3(1f, BodyScaleY, 1f) * (elite ? EliteScale : 1f);
        transform.localScale = m_TargetScale;
        SnapFeetToGround();
        if (m_Collider != null) m_Collider.enabled = true;
        if (m_Controller != null) m_Controller.enabled = true;
        ResolvePlayer();
        UpdateVisual();
        RefreshHealthBar();
    }

    // ================================================================
    // 主循环
    // ================================================================

    /// <summary>演示假人模式：静止、不追击/不攻击，仅保留受击红闪与头顶血条（G1 可视化录屏用）。</summary>
    public void SetDemoDummy(bool dummy, int hp = -1)
    {
        m_DemoDummy = dummy;
        if (!dummy) return;
        CurrentState = EnemyState.Chasing;
        m_StateTimer = 0f;
        if (hp > 0)
        {
            MaxHp = hp;
            CurrentHp = hp;
        }
        RefreshHealthBar();
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        UpdateHealthBar();

        if (m_DemoDummy)
        {
            // 假人：保持静止，只推进受击闪红与视觉刷新。
            if (m_FlashTimer > 0f) m_FlashTimer = Mathf.Max(0f, m_FlashTimer - dt);
            UpdateVisual();
            return;
        }

        if (m_Dead)
        {
            TickDeath(dt);
            return;
        }

        if (m_FlashTimer > 0f) m_FlashTimer = Mathf.Max(0f, m_FlashTimer - dt);

        TowerCombatRuntime runtime = ResolveRuntime();
        ResolvePlayer();

        bool canFight = runtime != null && !runtime.PlayerDead && m_Player != null;
        if (!canFight)
        {
            // 玩家已死/运行时未就绪：停止行动（但保持受击/材质反馈）
            UpdateVisual();
            return;
        }

        m_StateTimer += dt;

        switch (CurrentState)
        {
            case EnemyState.Chasing:
                TickChasing(dt);
                break;

            case EnemyState.Windup:
                FacePlayer(dt, TurnSpeed);
                if (m_StateTimer >= WindupDuration)
                {
                    EnterState(EnemyState.Attack);
                    TryHitPlayer();
                }
                break;

            case EnemyState.Attack:
                if (m_StateTimer >= AttackDuration) EnterState(EnemyState.Recover);
                break;

            case EnemyState.Recover:
                FacePlayer(dt, TurnSpeed * 0.5f);
                if (m_StateTimer >= RecoverDuration) EnterState(EnemyState.Chasing);
                break;

            case EnemyState.Hit:
                TickKnockback(dt);
                if (m_StateTimer >= HitStunDuration) EnterState(EnemyState.Chasing);
                break;
        }

        UpdateVisual();
    }

    // ================================================================
    // 状态逻辑
    // ================================================================

    private void TickChasing(float dt)
    {
        Vector3 toPlayer = HorizontalToPlayer();
        float distance = toPlayer.magnitude;

        FacePlayer(dt, TurnSpeed);

        if (distance > StopDistance)
        {
            Vector3 dir = distance > 0.001f ? toPlayer / distance : transform.forward;
            Move(dir * (MoveSpeed * dt));
        }
        else
        {
            // 进入起手，面向玩家（0.65s 预警由材质变橙提示玩家翻滚）
            EnterState(EnemyState.Windup);
        }
    }

    /// <summary>windup 结束瞬间判定：水平距离 ≤ 2.0m 才算命中。</summary>
    private void TryHitPlayer()
    {
        if (m_Runtime == null || m_Player == null) return;
        if (m_Runtime.PlayerDead) return;

        Vector3 toPlayer = HorizontalToPlayer();
        if (toPlayer.magnitude > AttackRange)
        {
            Debug.Log("[TowerEnemy] 攻击落空（玩家已拉开距离）");
            return;
        }

        m_Runtime.DamagePlayer(IsElite ? EliteDamage : NormalDamage);
    }

    private void FacePlayer(float dt, float degPerSecond)
    {
        Vector3 toPlayer = HorizontalToPlayer();
        if (toPlayer.sqrMagnitude < 0.0001f) return;

        Quaternion target = Quaternion.LookRotation(toPlayer, Vector3.up);
        transform.rotation = Quaternion.RotateTowards(transform.rotation, target, degPerSecond * dt);
    }

    private void Move(Vector3 delta)
    {
        if (delta.sqrMagnitude < 1e-8f) return;

        if (m_Controller != null && m_Controller.enabled)
        {
            m_Controller.Move(delta);
            return;
        }
        if (m_Rigidbody != null && !m_Rigidbody.isKinematic)
        {
            m_Rigidbody.MovePosition(m_Rigidbody.position + delta);
            return;
        }
        transform.position += delta;
    }

    private void EnterState(EnemyState next)
    {
        CurrentState = next;
        m_StateTimer = 0f;
    }

    private Vector3 HorizontalToPlayer()
    {
        Vector3 delta = m_Player.position - transform.position;
        delta.y = 0f;
        return delta;
    }

    // ================================================================
    // 受击 / 死亡
    // ================================================================

    /// <summary>ICombatEnemy 实现。hitDir = 受击方向（通常为玩家→敌人水平方向）。</summary>
    public void TakeDamage(int damage, Vector3 hitDir)
    {
        if (m_Dead || damage <= 0) return;

        EnsureRegistered();

        CurrentHp -= damage;
        m_FlashTimer = FlashDuration;
        m_LastHitDirection = hitDir;
        RefreshHealthBar();

        Vector3 knockDir = hitDir;
        knockDir.y = 0f;
        if (knockDir.sqrMagnitude < 0.0001f && m_Player != null)
        {
            knockDir = transform.position - m_Player.position;
            knockDir.y = 0f;
        }
        if (knockDir.sqrMagnitude > 0.0001f)
        {
            m_KnockbackVelocity = knockDir.normalized * KnockbackSpeed;
            m_KnockbackTimer = KnockbackDuration;
        }

        if (CurrentHp <= 0)
        {
            Die();
            return;
        }

        // 受击打断起手/收招：进入 Hit 硬直（起手被打断对玩家是正反馈）
        EnterState(EnemyState.Hit);
        UpdateVisual(); // 立即红闪，不等下一帧
    }

    private void TickKnockback(float dt)
    {
        if (m_KnockbackTimer <= 0f) return;
        float step = Mathf.Min(dt, m_KnockbackTimer);
        Move(m_KnockbackVelocity * step);
        m_KnockbackTimer -= step;
    }

    private void Die()
    {
        if (m_Dead) return;
        m_Dead = true;
        CurrentState = EnemyState.Dead;
        m_StateTimer = 0f;
        m_DeathTimer = 0f;
        m_KnockbackTimer = 0f;
        m_FlashTimer = 0f;
        m_DeathStartRotation = transform.rotation;
        m_DeathStartPosition = transform.position;

        if (m_Collider != null) m_Collider.enabled = false;
        if (m_Controller != null) m_Controller.enabled = false;

        if (m_Registered && m_Runtime != null) m_Runtime.NotifyEnemyDeath(this);
        m_Registered = false;

        ApplyColor(DeathColor, 1f);
        Debug.Log("[TowerEnemy] " + (IsElite ? "精英" : "普通") + "敌人死亡（总计 " + MaxHp + " HP）");
    }

    private void TickDeath(float dt)
    {
        m_DeathTimer += dt;

        // ③ 死亡反馈：0.35s 内绕本地 Z 轴侧倒 90°，胶囊中心同时落到贴地高度
        float fall = Mathf.Clamp01(m_DeathTimer / DeathFallDuration);
        float ease = 1f - (1f - fall) * (1f - fall);
        transform.rotation = m_DeathStartRotation * Quaternion.Euler(0f, 0f, 92f * ease);

        Vector3 position = m_DeathStartPosition;
        position.y = Mathf.Lerp(m_DeathStartPosition.y, DeathLyingHeight, ease);
        transform.position = position;

        // 保留死亡 dissolve：1.2s 内颜色继续压暗
        float darken = Mathf.Clamp01(m_DeathTimer / DeathDelay);
        ApplyColor(Color.Lerp(DeathColor, new Color(0.06f, 0.02f, 0.02f), darken), 1f);

        if (m_DeathTimer >= DeathDelay) Destroy(gameObject);
    }

    // ================================================================
    // 外形（体型纠正 + 灰盒配件）
    // ================================================================

    /// <summary>纠正 runtime 给的 1.4× 胶囊：目标身高 2.2m（精英 1.1× 体型），并让胶囊原点贴地。</summary>
    private void ApplyBodyShape()
    {
        m_BaseScale = new Vector3(1f, BodyScaleY, 1f);
        m_TargetScale = m_BaseScale;
        transform.localScale = m_BaseScale;

        // runtime 的 CapsuleCollider 中心在 (0,1,0)，与网格（中心在原点）错层；
        // 这里把碰撞体对齐到胶囊网格，避免视觉与碰撞不一致。
        CapsuleCollider capsule = m_Collider as CapsuleCollider;
        if (capsule != null)
        {
            capsule.direction = 1;
            capsule.radius = BodyRadius;
            capsule.height = 2f;              // 本地高度 2 → 世界高度 = 2 × scale.y
            capsule.center = Vector3.zero;    // 网格中心即胶囊中心
            capsule.enabled = true;
        }

        SnapFeetToGround();
    }

    /// <summary>胶囊网格中心在原点，把根抬到「胶囊底部 = 地面」，此时视觉总高 = 2 × scale.y。</summary>
    private void SnapFeetToGround()
    {
        Vector3 position = transform.position;
        position.y = GroundY + transform.localScale.y + 0.01f; // 网格半高 = 1 × scale.y
        transform.position = position;
    }

    /// <summary>灰盒外形：胶囊顶部两只角 + 右前手一把长条武器；纯运行时生成，不依赖美术资源。</summary>
    private void BuildGrayBox()
    {
        Material gray = CreateGrayMaterial();
        m_GrayMaterial = gray;

        // 双角（顶部左右各一只，向外微张）
        CreatePart("Horn_L", PrimitiveType.Cube, new Vector3(-0.28f, 1.02f, 0.02f),
            new Vector3(0.16f, 0.44f, 0.16f), Quaternion.Euler(0f, 0f, 22f), gray);
        CreatePart("Horn_R", PrimitiveType.Cube, new Vector3(0.28f, 1.02f, 0.02f),
            new Vector3(0.16f, 0.44f, 0.16f), Quaternion.Euler(0f, 0f, -22f), gray);

        // 右前手武器（灰盒阶段用长条 Cube 表示剑，跟随根 transform）
        CreatePart("Weapon", PrimitiveType.Cube, new Vector3(0.56f, 0.55f, 0.72f),
            new Vector3(0.12f, 0.12f, 1.3f), Quaternion.Euler(-32f, 12f, 0f), gray);
    }

    private void CreatePart(string partName, PrimitiveType type, Vector3 localPosition,
        Vector3 localScale, Quaternion localRotation, Material material)
    {
        GameObject part = GameObject.CreatePrimitive(type);
        part.name = partName;
        part.transform.SetParent(transform, false);
        part.transform.localPosition = localPosition;
        part.transform.localScale = localScale;
        part.transform.localRotation = localRotation;

        // 纯装饰件不参与物理（避免挡玩家走位/射线）
        Collider col = part.GetComponent<Collider>();
        if (col != null)
        {
            col.enabled = false;
            Destroy(col);
        }

        Renderer partRenderer = part.GetComponent<Renderer>();
        if (partRenderer != null && material != null) partRenderer.sharedMaterial = material;
    }

    /// <summary>灰盒材质：复用敌人材质的 shader（URP Lit / Standard），颜色统一灰。</summary>
    private Material CreateGrayMaterial()
    {
        Shader shader = m_Material != null ? m_Material.shader : null;
        if (shader == null) shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        if (shader == null) shader = Shader.Find("Sprites/Default");

        Material material = new Material(shader) { name = "TowerEnemyGrayBox" };
        if (material.HasProperty(BaseColorId)) material.SetColor(BaseColorId, GrayBoxColor);
        if (material.HasProperty(ColorId)) material.SetColor(ColorId, GrayBoxColor);
        return material;
    }

    // ================================================================
    // 头顶世界空间血条（受击可见掉血）
    // ================================================================

    private void BuildHealthBar()
    {
        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) shader = Shader.Find("Unlit/Color");

        GameObject rootGo = new GameObject("EnemyHealthBar");
        rootGo.transform.SetParent(transform, false);
        rootGo.transform.localPosition = new Vector3(0f, 0.86f, 0f); // 头顶上方、保证在相机 FOV 内（本地空间随体型缩放）
        m_HealthBarRoot = rootGo.transform;

        Material bgMat = new Material(shader) { name = "EnemyHpBarBg" };
        Material fillMat = new Material(shader) { name = "EnemyHpBarFill" };
        SetMatColor(bgMat, new Color(0.05f, 0.05f, 0.06f, 0.9f));
        SetMatColor(fillMat, new Color(0.85f, 0.18f, 0.14f, 1f));

        GameObject bg = GameObject.CreatePrimitive(PrimitiveType.Quad);
        bg.name = "HpBarBg";
        bg.transform.SetParent(m_HealthBarRoot, false);
        bg.transform.localPosition = Vector3.zero;
        bg.transform.localScale = new Vector3(1.02f, 0.13f, 1f);
        ApplyBarMaterial(bg, bgMat);

        GameObject fill = GameObject.CreatePrimitive(PrimitiveType.Quad);
        fill.name = "HpBarFill";
        fill.transform.SetParent(m_HealthBarRoot, false);
        fill.transform.localPosition = new Vector3(0f, 0f, 0.01f);
        fill.transform.localScale = new Vector3(0.94f, 0.08f, 1f);
        ApplyBarMaterial(fill, fillMat);
        m_HealthBarFill = fill.transform;
    }

    private static void SetMatColor(Material mat, Color color)
    {
        if (mat == null) return;
        if (mat.HasProperty(BaseColorId)) mat.SetColor(BaseColorId, color);
        if (mat.HasProperty(ColorId)) mat.SetColor(ColorId, color);
    }

    private static void ApplyBarMaterial(GameObject bar, Material mat)
    {
        Collider col = bar.GetComponent<Collider>();
        if (col != null) { col.enabled = false; Destroy(col); }
        Renderer r = bar.GetComponent<Renderer>();
        if (r != null) r.sharedMaterial = mat;
    }

    private void RefreshHealthBar()
    {
        if (m_HealthBarFill == null) return;
        float ratio = MaxHp > 0 ? Mathf.Clamp01((float)CurrentHp / MaxHp) : 0f;
        m_HealthBarFill.localScale = new Vector3(0.94f * ratio, 0.08f, 1f);
        m_HealthBarFill.localPosition = new Vector3(-0.94f * (1f - ratio) * 0.5f, 0f, -0.01f);
    }

    private void UpdateHealthBar()
    {
        if (m_HealthBarRoot == null) return;
        Camera cam = Camera.main;
        if (cam == null) return;
        // Sprites/Default 双面渲染，billboard 直接贴相机旋转
        m_HealthBarRoot.rotation = cam.transform.rotation;
    }

    // ================================================================
    // 注册 / 引用解析
    // ================================================================

    private void EnsureRegistered()
    {
        if (m_Registered) return;
        ResolveRuntime();
        if (m_Runtime == null) return;
        m_Runtime.RegisterEnemy(this);
        m_Registered = true;
    }

    private TowerCombatRuntime ResolveRuntime()
    {
        if (m_Runtime == null) m_Runtime = TowerCombatRuntime.Instance;
        return m_Runtime;
    }

    private void ResolvePlayer()
    {
        if (m_Player != null) return;

        if (m_Runtime == null) m_Runtime = TowerCombatRuntime.Instance;
        if (m_Runtime != null && m_Runtime.PlayerTransform != null)
        {
            m_Player = m_Runtime.PlayerTransform;
            return;
        }

        // 兜底：运行时还没找到玩家时自己找一次（playerController 是全局命名空间类）
        playerController controller = FindAnyObjectByType<playerController>();
        if (controller != null) m_Player = controller.transform;
    }

    // ================================================================
    // 材质表现（起手橙 → 出手黄 → 受击红）
    // ================================================================

    private void CacheMaterial()
    {
        if (m_Renderer == null) return;
        m_Material = m_Renderer.material; // 实例化材质，避免影响 sharedMaterial
        m_BaseColor = ReadColor(m_Material);
    }

    private static Color ReadColor(Material mat)
    {
        if (mat == null) return Color.white;
        if (mat.HasProperty(BaseColorId)) return mat.GetColor(BaseColorId);
        if (mat.HasProperty(ColorId)) return mat.GetColor(ColorId);
        return Color.white;
    }

    private void ApplyColor(Color color, float grayBoxTint = 0f)
    {
        if (m_Material != null)
        {
            if (m_Material.HasProperty(BaseColorId)) m_Material.SetColor(BaseColorId, color);
            if (m_Material.HasProperty(ColorId)) m_Material.SetColor(ColorId, color);
        }

        // 灰盒配件平时保持灰色，受击/预警/死亡时跟随本体染色
        if (m_GrayMaterial == null) return;
        Color grayColor = grayBoxTint <= 0.001f
            ? GrayBoxColor
            : Color.Lerp(GrayBoxColor, color, Mathf.Clamp01(grayBoxTint));
        if (m_GrayMaterial.HasProperty(BaseColorId)) m_GrayMaterial.SetColor(BaseColorId, grayColor);
        if (m_GrayMaterial.HasProperty(ColorId)) m_GrayMaterial.SetColor(ColorId, grayColor);
    }

    private void UpdateVisual()
    {
        Color color = m_BaseColor;

        if (m_FlashTimer > 0f)
        {
            color = Color.Lerp(m_BaseColor, FlashColor, FlashBlend);
        }
        else if (CurrentState == EnemyState.Windup)
        {
            float progress = Mathf.Clamp01(m_StateTimer / WindupDuration);
            color = Color.Lerp(m_BaseColor, WindupColor, 0.35f + 0.6f * progress);
        }
        else if (CurrentState == EnemyState.Attack)
        {
            color = AttackColor;
        }
        else if (CurrentState == EnemyState.Hit)
        {
            color = Color.Lerp(m_BaseColor, FlashColor, FlashBlend);
        }

        float tint = 0f;
        if (m_FlashTimer > 0f) tint = FlashBlend;
        else if (CurrentState == EnemyState.Windup) tint = 0.45f;
        else if (CurrentState == EnemyState.Attack) tint = 1f;
        else if (CurrentState == EnemyState.Hit) tint = FlashBlend;

        ApplyColor(color, tint);
    }
}
