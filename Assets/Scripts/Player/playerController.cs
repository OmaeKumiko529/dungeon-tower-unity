using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 主角控制。
/// 移动方向相对摄像机；角色沿自身朝向（heading）前进，朝向以 turnSpeed 追着输入方向转，
/// 因此转向永远是"人在转"，不会出现贴着地面横滑、绕身后某点画扇形的效果。
/// walk：WASD / 轻推左摇杆
/// run ：Shift + WASD / 推满左摇杆
/// 飞扑：空格 / 手柄 B
/// 踢  ：鼠标右键 / 手柄 Y
/// 拔剑 / 挥砍：鼠标左键 / 手柄 X（未拔剑时拔剑，持剑时挥砍）
/// 收剑：键盘 F / 手柄 Select（持剑时可收，收剑动画完整播完后剑才消失）
/// </summary>
[RequireComponent(typeof(Animator))]
public class playerController : MonoBehaviour
{
    [Header("移动")]
    [Tooltip("走路速度（单位/秒），与走路动画自带的位移速度一致，避免脚底打滑")]
    [SerializeField] private float walkSpeed = 0.624f;
    [Tooltip("奔跑速度（单位/秒），与奔跑动画自带的位移速度一致")]
    [SerializeField] private float runSpeed = 2.272f;
    [Tooltip("加速度（单位/秒²）")]
    [SerializeField] private float acceleration = 6f;
    [Tooltip("减速度（单位/秒²）")]
    [SerializeField] private float deceleration = 10f;
    [Tooltip("转身速度（度/秒）：角色朝向追输入方向的最大角速度")]
    [SerializeField] private float turnSpeed = 720f;
    [Tooltip("起步（几乎静止）时的转身倍率，让起步方向更干脆")]
    [SerializeField] private float standUpTurnMultiplier = 1.8f;
    [Tooltip("模型朝向修正，模型自身前方与 +Z 不一致时调整")]
    [SerializeField] private float modelYawOffset = 0f;

    [Header("输入")]
    [Tooltip("左摇杆死区")]
    [SerializeField] private float stickDeadzone = 0.2f;
    [Tooltip("左摇杆推到该值以上算奔跑")]
    [SerializeField] private float runStickThreshold = 0.7f;
    [Tooltip("移动输入死区")]
    [SerializeField] private float moveInputDeadzone = 0.1f;

    [Header("动画")]
    [SerializeField] private Animator animator;
    [Tooltip("走路动画的位移速度（单位/秒）")]
    [SerializeField] private float walkClipSpeed = 0.624f;
    [Tooltip("奔跑动画的位移速度（单位/秒）")]
    [SerializeField] private float runClipSpeed = 2.272f;
    [Tooltip("动画播放倍速下限")]
    [SerializeField] private float animSpeedMin = 0.6f;
    [Tooltip("动画播放倍速上限")]
    [SerializeField] private float animSpeedMax = 1.6f;

    [Header("动作")]
    [Tooltip("飞扑前进距离（单位），以奔跑速度起跳时生效")]
    [SerializeField] private float diveDistance = 4.6f;
    [Tooltip("原地起跳飞扑时保留的前进比例")]
    [Range(0.3f, 1f)]
    [SerializeField] private float diveStandstillDistanceFactor = 0.75f;
    [Tooltip("飞扑动画播放倍速")]
    [SerializeField] private float divePlaybackSpeed = 1.35f;
    [Tooltip("踢击动画播放倍速")]
    [SerializeField] private float kickPlaybackSpeed = 1.65f;
    [Tooltip("拔剑动画播放倍速")]
    [SerializeField] private float drawPlaybackSpeed = 1f;
    [Tooltip("收剑动画播放倍速（收剑动画本身是拔剑的倒放）")]
    [SerializeField] private float sheathePlaybackSpeed = 1f;
    [Tooltip("持剑挥砍动画播放倍速")]
    [SerializeField] private float swordAttackPlaybackSpeed = 1.3f;
    [Tooltip("动作播到动画的百分比后结束，切回移动状态")]
    [Range(0.5f, 1f)]
    [SerializeField] private float actionExitNormalized = 0.9f;
    [Tooltip("飞扑水平位移曲线（横轴 0~1 为动画进度，纵轴为距离比例）")]
    [SerializeField] private AnimationCurve diveMotion = new AnimationCurve(
        new Keyframe(0f, 0f),
        new Keyframe(0.1f, 0.019f),
        new Keyframe(0.2f, 0.089f),
        new Keyframe(0.3f, 0.222f),
        new Keyframe(0.4f, 0.382f),
        new Keyframe(0.5f, 0.559f),
        new Keyframe(0.6f, 0.741f),
        new Keyframe(0.7f, 0.859f),
        new Keyframe(0.8f, 0.926f),
        new Keyframe(0.9f, 1f),
        new Keyframe(1f, 1f));

    [Header("剑")]
    [Tooltip("挂在右手骨骼下的剑（未拔剑时隐藏）")]
    [SerializeField] private GameObject swordInHand;
    [Tooltip("拔剑动画第几帧剑出现（按剪辑自身帧率换算成时间）")]
    [SerializeField] private float drawSwordShowFrame = 35f;
    [Tooltip("收剑动画第几帧剑消失（按剪辑自身帧率换算成时间）")]
    [SerializeField] private float sheatheSwordHideFrame = 40f;

    private static readonly int SpeedParam = Animator.StringToHash("Speed");
    private static readonly int DiveParam = Animator.StringToHash("Dive");
    private static readonly int KickParam = Animator.StringToHash("Kick");
    private static readonly int DrawSwordParam = Animator.StringToHash("DrawSword");
    private static readonly int SheatheSwordParam = Animator.StringToHash("SheatheSword");
    private static readonly int SwordAttackParam = Animator.StringToHash("SwordAttack");

    private enum ActionKind
    {
        None,
        Dive,
        Kick,
        Draw,
        Sheathe,
        SwordAttack,
        // T11 G1 三段攻击（与 TowerAttackSegments 的 actionKind 对应，勿改数值）
        SlashA = 6,
        SlashB = 7,
        HeavySlash = 8
    }

    private Camera viewCamera;
    private float currentSpeed;
    private Vector2 moveInput;
    private bool running;

    // 朝向：角色当前前进方向（世界坐标 yaw，度）。移动方向 = 朝向，避免横滑。
    private float headingYaw;
    private Vector3 headingDirection = Vector3.forward;

    private ActionKind activeAction = ActionKind.None;
    private float actionElapsed;
    private float actionLength;
    private float actionClipLength = 1f;
    private float actionPlaybackSpeed = 1f;
    private float diveProgress;
    private float diveDistanceThisAction;
    private Vector3 diveDirection = Vector3.forward;

    // actionEndTime 必须在使用前声明（编译器要求字段在使用位置之前定义）
    private float actionEndTime;

    // 收剑专用：是否真正进入过 Sheathe 状态，用于等动画播完再隐藏剑
    private bool sheatheStateReached;
    private const string SheatheStateName = "Sheathe";
    private const string DrawStateName = "Draw";

    // 拔剑专用：是否已经进入过 Draw 状态（进入后才按"第 N 帧"显示剑）
    private bool drawStateReached;

    private float diveClipLength = 2.708f;
    private float kickClipLength = 1.375f;
    private float drawClipLength = 1.483f;
    private float sheatheClipLength = 1.483f;
    private float swordAttackClipLength = 2.792f;

    // 剪辑自身帧率（拔剑/收剑是 60fps），用于把"第 N 帧"换算成归一化时间
    private float drawClipFrameRate = 60f;
    private float sheatheClipFrameRate = 60f;
    private float drawShowNormalized = 0.39f;
    private float sheatheHideNormalized = 0.45f;

    // 剑是否已经拔出（决定左键是拔剑还是收剑）
    private bool swordArmed;

    // ------------------------------------------------------------------
    // T11 G1：三段攻击（SlashA→SlashB→HeavySlash），段表唯一来源 TowerAttackSegments
    // ------------------------------------------------------------------
    [Header("三段攻击（T11 G1）")]
    [Tooltip("三段攻击剪辑播放倍速（段表按 1.0 设计）")]
    [SerializeField] private float slashPlaybackSpeed = 1.0f;
    [Tooltip("是否启用三段攻击；关掉则回退旧 SwordAttack 单段普攻")]
    [SerializeField] private bool useSlashSegments = true;

    // 段表索引 → 剪辑时长（CacheClipLengths 里从 Animator 实际 clip 读取）
    private readonly float[] segmentClipLengths = new float[TowerAttackSegments.Count];
    private int activeAttackSegment = TowerAttackSegments.None;
    private bool attackComboQueued;
    private float attackComboQueuedAt;

    private void Awake()
    {
        if (animator == null)
        {
            animator = GetComponent<Animator>();
        }

        if (swordInHand == null)
        {
            foreach (var t in GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "SwordInHand")
                {
                    swordInHand = t.gameObject;
                    break;
                }
            }
        }

        CacheClipLengths();
        RefreshCamera();

        headingYaw = transform.eulerAngles.y;
        headingDirection = FlatForward();

        swordArmed = false;
        SetSwordVisible(false);
    }

    private void Update()
    {
        RefreshCamera();
        ReadMoveInput();

        // 动作进行中：计时未到，或者动作还没真正结束（收剑要等动画状态播完）
        bool inAction = activeAction != ActionKind.None || Time.time < actionEndTime;

        // 三个攻击段进行中：左键缓冲 / 连段窗口消费 / 闪避取消窗口
        UpdateAttackInput(inAction);

        if (!inAction)
        {
            TryStartAction();
            inAction = activeAction != ActionKind.None || Time.time < actionEndTime;
        }

        if (!inAction)
        {
            UpdateHeading();
        }

        UpdateSpeed();
        UpdateAction(inAction);

        if (!inAction)
        {
            MoveAlongHeading();
        }

        UpdateAnimator(inAction);
    }

    // ------------------------------------------------------------------
    // 动作
    // ------------------------------------------------------------------

    private void SetSwordVisible(bool visible)
    {
        if (swordInHand != null)
        {
            swordInHand.SetActive(visible);
        }
    }

    private void CacheClipLengths()
    {
        if (animator == null || animator.runtimeAnimatorController == null)
        {
            return;
        }
        foreach (var clip in animator.runtimeAnimatorController.animationClips)
        {
            if (clip == null)
            {
                continue;
            }

            if (clip.name == "SeletreaDive")
            {
                diveClipLength = clip.length;
            }
            else if (clip.name == "SeletreaKick")
            {
                kickClipLength = clip.length;
            }
            else if (clip.name == "SeletreaDraw")
            {
                drawClipLength = Mathf.Max(0.01f, clip.length);
                drawClipFrameRate = Mathf.Max(1f, clip.frameRate);
            }
            else if (clip.name == "SeletreaSheathe")
            {
                sheatheClipLength = Mathf.Max(0.01f, clip.length);
                sheatheClipFrameRate = Mathf.Max(1f, clip.frameRate);
            }
            else if (clip.name == "SeletreaPunch")
            {
                swordAttackClipLength = clip.length;
            }
            else if (clip.name == "SeletreaSlashA")
            {
                segmentClipLengths[TowerAttackSegments.SlashA] = clip.length;
            }
            else if (clip.name == "SeletreaSlashB")
            {
                segmentClipLengths[TowerAttackSegments.SlashB] = clip.length;
            }
            else if (clip.name == "SeletreaHeavySlash")
            {
                segmentClipLengths[TowerAttackSegments.HeavySlash] = clip.length;
            }
        }

        // 段 2/3 剪辑未到货时用段 1（或旧普攻剪辑）兜底，保证 Animator 状态能播放
        if (segmentClipLengths[TowerAttackSegments.SlashA] <= 0.05f)
        {
            segmentClipLengths[TowerAttackSegments.SlashA] = Mathf.Max(0.05f, swordAttackClipLength);
        }
        for (int i = 1; i < segmentClipLengths.Length; i++)
        {
            if (segmentClipLengths[i] <= 0.05f)
            {
                segmentClipLengths[i] = segmentClipLengths[0];
            }
        }

        RecalculateSwordFrameThresholds();
    }

    // 把"第 N 帧"换算成 0~1 的剪辑归一化时间
    private void RecalculateSwordFrameThresholds()
    {
        drawShowNormalized = Mathf.Clamp01(drawSwordShowFrame / (drawClipLength * drawClipFrameRate));
        sheatheHideNormalized = Mathf.Clamp01(sheatheSwordHideFrame / (sheatheClipLength * sheatheClipFrameRate));
    }

    private void TryStartAction()
    {
        var keyboard = Keyboard.current;
        var mouse = Mouse.current;
        var gamepad = Gamepad.current;

        bool divePressed = (keyboard != null && keyboard.spaceKey.wasPressedThisFrame)
                           || (gamepad != null && gamepad.buttonEast.wasPressedThisFrame);
        bool kickPressed = (mouse != null && mouse.rightButton.wasPressedThisFrame)
                           || (gamepad != null && gamepad.buttonNorth.wasPressedThisFrame);
        bool swordPressed = (mouse != null && mouse.leftButton.wasPressedThisFrame)
                            || (gamepad != null && gamepad.buttonWest.wasPressedThisFrame);
        bool sheathePressed = (keyboard != null && keyboard.fKey.wasPressedThisFrame)
                              || (gamepad != null && gamepad.leftShoulder.wasPressedThisFrame);

        if (divePressed)
        {
            BeginAction(ActionKind.Dive, diveClipLength, DiveParam);
        }
        else if (kickPressed)
        {
            BeginAction(ActionKind.Kick, kickClipLength, KickParam);
        }
        else if (sheathePressed)
        {
            // 收剑：已拔剑时倒放收剑动画，动画播完剑才消失
            if (swordArmed)
            {
                BeginAction(ActionKind.Sheathe, sheatheClipLength, SheatheSwordParam);
            }
        }
        else if (swordPressed)
        {
            // 未拔剑：播放拔剑动画，剑在动画第 drawSwordShowFrame 帧才出现；已拔剑：用剑挥砍
            if (!swordArmed)
            {
                swordArmed = true;
                drawStateReached = false;
                SetSwordVisible(false);
                BeginAction(ActionKind.Draw, drawClipLength, DrawSwordParam);
            }
            else
            {
                // T11 G1：三段攻击起始段（旧单段 SwordAttack 保留为 fallback）
                if (useSlashSegments)
                {
                    StartAttackSegment(TowerAttackSegments.SlashA);
                }
                else
                {
                    BeginAction(ActionKind.SwordAttack, swordAttackClipLength, SwordAttackParam);
                }
            }
        }
    }

    private void BeginAction(ActionKind kind, float clipLength, int trigger)
    {
        activeAttackSegment = TowerAttackSegments.None;
        attackComboQueued = false;
        activeAction = kind;
        actionElapsed = 0f;
        sheatheStateReached = false;
        drawStateReached = false;
        actionClipLength = Mathf.Max(0.05f, clipLength);

        if (kind == ActionKind.Dive)
        {
            actionPlaybackSpeed = Mathf.Max(0.1f, divePlaybackSpeed);
        }
        else if (kind == ActionKind.Kick)
        {
            actionPlaybackSpeed = Mathf.Max(0.1f, kickPlaybackSpeed);
        }
        else if (kind == ActionKind.Draw)
        {
            actionPlaybackSpeed = Mathf.Max(0.1f, drawPlaybackSpeed);
        }
        else if (kind == ActionKind.Sheathe)
        {
            actionPlaybackSpeed = Mathf.Max(0.1f, sheathePlaybackSpeed);
        }
        else
        {
            actionPlaybackSpeed = Mathf.Max(0.1f, swordAttackPlaybackSpeed);
        }

        actionLength = actionClipLength * actionExitNormalized / actionPlaybackSpeed;

        if (kind == ActionKind.Sheathe)
        {
            // 收剑必须等动画真正播完再把剑收掉，不能提前到 0.9
            actionLength = actionClipLength / actionPlaybackSpeed;
        }

        actionEndTime = Time.time + actionLength;

        diveProgress = 0f;

        if (kind == ActionKind.Dive)
        {
            diveDirection = FlatForward();
            // 跑动中飞扑能扑得更远，原地飞扑保留一部分距离（必须在清零速度之前取）
            float entryFactor = Mathf.Clamp01(currentSpeed / Mathf.Max(0.01f, runSpeed));
            diveDistanceThisAction = diveDistance * Mathf.Lerp(diveStandstillDistanceFactor, 1f, entryFactor);
        }
        else
        {
            diveDistanceThisAction = diveDistance;
        }

        currentSpeed = 0f;

        if (animator != null)
        {
            ResetAllActionTriggers();
            animator.SetTrigger(trigger);
            animator.speed = actionPlaybackSpeed;
        }
    }

    // ------------------------------------------------------------------
    // T11 G1：三段攻击 —— 段启动 / 输入缓冲 / 连段 / 闪避取消
    // ------------------------------------------------------------------

    private bool IsAttackSegmentAction(ActionKind kind)
    {
        return TowerAttackSegments.IsAttackActionKind((int)kind);
    }

    private float GetAttackProgress()
    {
        if (actionClipLength <= 0.01f)
        {
            return 0f;
        }
        return Mathf.Clamp01(actionElapsed * actionPlaybackSpeed / actionClipLength);
    }

    private void ResetAllActionTriggers()
    {
        if (animator == null)
        {
            return;
        }
        animator.ResetTrigger(DiveParam);
        animator.ResetTrigger(KickParam);
        animator.ResetTrigger(DrawSwordParam);
        animator.ResetTrigger(SheatheSwordParam);
        animator.ResetTrigger(SwordAttackParam);
        for (int i = 0; i < TowerAttackSegments.Count; i++)
        {
            AttackSegmentProfile profile = TowerAttackSegments.Get(i);
            if (profile != null)
            {
                animator.ResetTrigger(profile.triggerHash);
            }
        }
    }

    /// <summary>从段表启动一段攻击（索引见 TowerAttackSegments）。</summary>
    private void StartAttackSegment(int segmentIndex)
    {
        AttackSegmentProfile profile = TowerAttackSegments.Get(segmentIndex);
        if (profile == null)
        {
            return;
        }

        float clipLength = segmentClipLengths[segmentIndex];
        if (clipLength <= 0.05f)
        {
            clipLength = Mathf.Max(0.05f, swordAttackClipLength);
        }
        BeginAttackSegment(segmentIndex, profile, clipLength);
    }

    private void BeginAttackSegment(int segmentIndex, AttackSegmentProfile profile, float clipLength)
    {
        activeAttackSegment = segmentIndex;
        attackComboQueued = false;
        activeAction = (ActionKind)profile.actionKind;
        actionElapsed = 0f;
        sheatheStateReached = false;
        drawStateReached = false;
        actionClipLength = Mathf.Max(0.05f, clipLength);
        actionPlaybackSpeed = Mathf.Max(0.1f, slashPlaybackSpeed);
        // exit=1.0：攻击段用满长退出，不做 0.9 提前截断
        actionLength = actionClipLength / actionPlaybackSpeed;
        actionEndTime = Time.time + actionLength;

        diveProgress = 0f;
        diveDistanceThisAction = diveDistance;
        currentSpeed = 0f;

        if (animator != null)
        {
            ResetAllActionTriggers();
            animator.SetTrigger(profile.triggerHash);
            animator.speed = actionPlaybackSpeed;
        }

        Debug.Log("[G1] 攻击段开始：" + profile.name + "，clip=" + profile.clipName
                  + "，时长=" + actionClipLength.ToString("F3") + "s，倍率=" + profile.damageMultiplier.ToString("F2"));
    }

    /// <summary>攻击段进行中：左键缓冲（TTL 0.25s）→ 连段窗口消费；右键 Kick/空格 Dive 在闪避取消窗口打断。</summary>
    private void UpdateAttackInput(bool inAction)
    {
        if (!inAction || !IsAttackSegmentAction(activeAction) || activeAttackSegment == TowerAttackSegments.None)
        {
            if (!inAction)
            {
                attackComboQueued = false;
            }
            return;
        }

        AttackSegmentProfile profile = TowerAttackSegments.Get(activeAttackSegment);
        if (profile == null)
        {
            return;
        }

        var mouse = Mouse.current;
        var keyboard = Keyboard.current;

        bool attackPressed = mouse != null && mouse.leftButton.wasPressedThisFrame;
        bool kickPressed = mouse != null && mouse.rightButton.wasPressedThisFrame;
        bool divePressed = keyboard != null && keyboard.spaceKey.wasPressedThisFrame;

        if (attackPressed)
        {
            // 攻击中左键不丢：先缓存，到连段窗口起点消费（TTL 0.25s）
            attackComboQueued = true;
            attackComboQueuedAt = Time.time;
        }
        if (attackComboQueued && Time.time - attackComboQueuedAt > TowerAttackSegments.ComboInputBufferTtl)
        {
            attackComboQueued = false;
        }

        float progress = GetAttackProgress();

        // 闪避取消：窗口起点之后才允许（重击前摇锁定，收招可取消）
        if ((kickPressed || divePressed) && progress >= profile.dodgeCancelNormalized)
        {
            attackComboQueued = false;
            if (kickPressed)
            {
                Debug.Log("[G1] 闪避取消：第 " + (activeAttackSegment + 1) + " 段在进度 " + progress.ToString("F2")
                          + " 被 Kick 打断（取消点 " + profile.dodgeCancelNormalized.ToString("F2") + "）");
                BeginAction(ActionKind.Kick, kickClipLength, KickParam);
            }
            else
            {
                Debug.Log("[G1] 闪避取消：第 " + (activeAttackSegment + 1) + " 段在进度 " + progress.ToString("F2")
                          + " 被 Dive 打断（取消点 " + profile.dodgeCancelNormalized.ToString("F2") + "）");
                BeginAction(ActionKind.Dive, diveClipLength, DiveParam);
            }
            return;
        }

        // 连段：缓冲窗内消费，无缝切下一段（旧段动作被新段覆盖，Animator 0.08s crossfade）
        if (profile.nextSegment != TowerAttackSegments.None
            && attackComboQueued
            && progress >= profile.comboWindowStart)
        {
            AttackSegmentProfile next = TowerAttackSegments.Get(profile.nextSegment);
            attackComboQueued = false;
            Debug.Log("[G1] 连段：第 " + (activeAttackSegment + 1) + " 段进度 " + progress.ToString("F2")
                      + " → " + (next != null ? next.name : "?"));
            StartAttackSegment(profile.nextSegment);
        }
    }

    private void UpdateAction(bool inAction)
    {
        if (activeAction == ActionKind.None)
        {
            return;
        }

        actionElapsed += Time.deltaTime;

        // 拔剑：动画播到第 drawSwordShowFrame 帧时剑才出现
        if (activeAction == ActionKind.Draw)
        {
            UpdateDrawSwordVisibility();
        }

        // 收剑：由动画事件 OnSwordHideEvent（收剑动画第 sheatheSwordHideFrame 帧）触发隐藏；
        // 这里只做兜底——状态已经离开却还没收到事件时，也要把剑收掉
        if (activeAction == ActionKind.Sheathe)
        {
            bool inSheatheState = animator != null && animator.GetCurrentAnimatorStateInfo(0).IsName(SheatheStateName);
            if (inSheatheState)
            {
                sheatheStateReached = true;
            }

            bool hideNow = false;
            if (animator == null)
            {
                hideNow = actionElapsed >= actionLength * sheatheHideNormalized;
            }
            else if (sheatheStateReached && !inSheatheState)
            {
                hideNow = true;
            }

            if (hideNow)
            {
                swordArmed = false;
                SetSwordVisible(false);
                activeAction = ActionKind.None;
            }

            return;
        }

        if (activeAction == ActionKind.Dive && inAction && actionClipLength > 0.01f)
        {
            // 用"动画进度"而非"动作计时"取曲线，播放倍速改变时位移与动画仍然对齐
            float t = Mathf.Clamp01(actionElapsed * actionPlaybackSpeed / actionClipLength);
            float target = diveMotion.Evaluate(t) * diveDistanceThisAction;
            transform.position += diveDirection * (target - diveProgress);
            diveProgress = target;
        }

        if (actionElapsed >= actionLength)
        {
            if (activeAction == ActionKind.Draw)
            {
                UpdateDrawSwordVisibility(true); // 收尾兜底：拔剑结束时剑一定是显示状态
            }

            if (IsAttackSegmentAction(activeAction))
            {
                // 无输入则动作满长后回 Idle/Walk；清掉段状态与残留缓冲
                activeAttackSegment = TowerAttackSegments.None;
                attackComboQueued = false;
            }

            activeAction = ActionKind.None;
        }
    }

    // 拔剑动画事件：第 drawSwordShowFrame 帧剑出现
    public void OnSwordShowEvent()
    {
        if (activeAction == ActionKind.Draw || swordArmed)
        {
            drawStateReached = true;
            SetSwordVisible(true);
        }
    }

    // 收剑动画事件：第 sheatheSwordHideFrame 帧剑消失
    public void OnSwordHideEvent()
    {
        if (activeAction != ActionKind.Sheathe)
        {
            return;
        }

        swordArmed = false;
        SetSwordVisible(false);
        activeAction = ActionKind.None;
    }

    // 拔剑动画到达指定帧后显示剑；force 用于动作收尾时兜底
    private void UpdateDrawSwordVisibility(bool force = false)
    {
        if (swordInHand == null || swordInHand.activeSelf)
        {
            return;
        }

        if (animator == null)
        {
            if (force || actionElapsed >= actionLength * drawShowNormalized)
            {
                SetSwordVisible(true);
            }
            return;
        }

        var stateInfo = animator.GetCurrentAnimatorStateInfo(0);
        if (stateInfo.IsName(DrawStateName))
        {
            drawStateReached = true;
        }

        if (force || (drawStateReached && stateInfo.normalizedTime >= drawShowNormalized))
        {
            SetSwordVisible(true);
        }
    }

    // ------------------------------------------------------------------
    // 移动
    // ------------------------------------------------------------------

    private void UpdateHeading()
    {
        if (moveInput.sqrMagnitude <= 0.0001f)
        {
            return;
        }

        Vector3 desired = DesiredDirection();
        if (desired.sqrMagnitude < 0.0001f)
        {
            return;
        }

        float targetYaw = Mathf.Atan2(desired.x, desired.z) * Mathf.Rad2Deg;
        float rate = turnSpeed * (currentSpeed < 0.1f ? Mathf.Max(1f, standUpTurnMultiplier) : 1f);
        headingYaw = Mathf.MoveTowardsAngle(headingYaw, targetYaw, rate * Time.deltaTime);

        headingDirection = Quaternion.Euler(0f, headingYaw, 0f) * Vector3.forward;
        transform.rotation = Quaternion.Euler(0f, headingYaw + modelYawOffset, 0f);
    }

    private void UpdateSpeed()
    {
        float magnitude = Mathf.Clamp01(moveInput.magnitude);
        bool hasInput = magnitude > 0f;
        float baseSpeed = (running && hasInput) ? runSpeed : walkSpeed;
        float targetSpeed = hasInput ? baseSpeed * magnitude : 0f;

        float rate = targetSpeed > currentSpeed ? acceleration : deceleration;
        currentSpeed = Mathf.MoveTowards(currentSpeed, targetSpeed, rate * Time.deltaTime);
    }

    private void MoveAlongHeading()
    {
        if (currentSpeed <= 0.0001f)
        {
            return;
        }

        transform.position += headingDirection * (currentSpeed * Time.deltaTime);
    }

    private Vector3 FlatForward()
    {
        Vector3 forward = transform.forward;
        forward.y = 0f;
        return forward.sqrMagnitude < 0.0001f ? Vector3.forward : forward.normalized;
    }

    private Vector3 DesiredDirection()
    {
        Vector3 forward = Vector3.forward;
        Vector3 right = Vector3.right;

        if (viewCamera != null)
        {
            forward = viewCamera.transform.forward;
            forward.y = 0f;
            right = viewCamera.transform.right;
            right.y = 0f;

            if (forward.sqrMagnitude < 0.0001f)
            {
                forward = Vector3.forward;
            }
            if (right.sqrMagnitude < 0.0001f)
            {
                right = Vector3.right;
            }

            forward.Normalize();
            right.Normalize();
        }

        Vector3 world = forward * moveInput.y + right * moveInput.x;
        return world.sqrMagnitude < 0.0001f ? Vector3.zero : world.normalized;
    }

    private void ReadMoveInput()
    {
        Vector2 input = Vector2.zero;
        bool wantRun = false;

        var keyboard = Keyboard.current;
        if (keyboard != null)
        {
            if (keyboard.wKey.isPressed) input.y += 1f;
            if (keyboard.sKey.isPressed) input.y -= 1f;
            if (keyboard.dKey.isPressed) input.x += 1f;
            if (keyboard.aKey.isPressed) input.x -= 1f;

            wantRun = keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed;
        }

        var gamepad = Gamepad.current;
        if (gamepad != null)
        {
            Vector2 stick = gamepad.leftStick.ReadValue();
            if (stick.magnitude > stickDeadzone)
            {
                input += stick;
                if (stick.magnitude >= runStickThreshold)
                {
                    wantRun = true;
                }
            }
        }

        if (input.magnitude < moveInputDeadzone)
        {
            input = Vector2.zero;
        }

        moveInput = Vector2.ClampMagnitude(input, 1f);
        running = wantRun && moveInput.sqrMagnitude > 0f;
    }

    // ------------------------------------------------------------------
    // 动画
    // ------------------------------------------------------------------

    private void UpdateAnimator(bool inAction)
    {
        if (animator == null)
        {
            return;
        }

        animator.SetFloat(SpeedParam, currentSpeed);

        if (inAction)
        {
            animator.speed = actionPlaybackSpeed;
            return;
        }

        if (currentSpeed < 0.02f)
        {
            animator.speed = 1f;
            return;
        }

        float clipSpeed = running ? runClipSpeed : walkClipSpeed;
        animator.speed = Mathf.Clamp(currentSpeed / Mathf.Max(0.01f, clipSpeed), animSpeedMin, animSpeedMax);
    }

    private void RefreshCamera()
    {
        if (viewCamera == null)
        {
            viewCamera = Camera.main;
        }
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        if (walkSpeed <= 0f) walkSpeed = 0.624f;
        if (runSpeed <= walkSpeed) runSpeed = walkSpeed + 0.1f;
        if (turnSpeed <= 0f) turnSpeed = 720f;
        RecalculateSwordFrameThresholds();
    }
#endif
}
