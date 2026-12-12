// TowerAttackSegments.cs
// T11 G1 —— 玩家三段攻击段表（唯一权威，与 docs/plan/3D战斗动作与怪物资产设计方案v0.1.md §2.2 同步）
// 时间均为「60fps 归一化」，播放速度 1.0；伤害=48×倍率；输入缓冲 TTL 0.25s；Animator 过渡 0.08s。
// 使用方：playerController（动作/连段/闪避取消）、TowerPlayerCombat（命中窗口/伤害倍率/事件）。
using UnityEngine;

/// <summary>单段攻击配置（字段与验收清单 §3 一一对应）。</summary>
public sealed class AttackSegmentProfile
{
    /// <summary>段名（日志/事件用）：SlashA / SlashB / HeavySlash。</summary>
    public string name;
    /// <summary>剪辑名（Assets/Animations/Attack/SeletreaSlashA.fbx 内的 action 名）。</summary>
    public string clipName;
    /// <summary>Animator Trigger 参数名（= 状态名）。</summary>
    public string triggerName;
    /// <summary>Trigger 参数 hash（静态构造里算好）。</summary>
    public int triggerHash;
    /// <summary>对应 playerController.ActionKind 的整数值：SlashA=6/SlashB=7/HeavySlash=8。</summary>
    public int actionKind;
    /// <summary>命中窗口起点（归一化）。</summary>
    public float hitNormalizedStart;
    /// <summary>命中窗口终点（归一化，仅记录；帧步进跨过时以起点帧结算一次）。</summary>
    public float hitNormalizedEnd;
    /// <summary>连段缓冲窗起点（归一化）；终结技=1（无连段）。</summary>
    public float comboWindowStart;
    /// <summary>闪避取消起点（归一化）：之前不可取消，之后可被右键 Kick / 空格 Dive 打断。</summary>
    public float dodgeCancelNormalized;
    /// <summary>下一段在段表中的索引；-1 = 终结。</summary>
    public int nextSegment;
    /// <summary>伤害倍率（相对 TowerCombatRuntime.PlayerAttackDamage=48）。</summary>
    public float damageMultiplier;
}

/// <summary>
/// 三段攻击段表常量。调参只改这里；playerController / TowerPlayerCombat 都从此读取，避免双份硬编码。
/// 段表数值来源：docs/plan/3D战斗动作与怪物资产设计方案v0.1.md §2.2。
/// </summary>
public static class TowerAttackSegments
{
    public const int None = -1;
    public const int SlashA = 0;
    public const int SlashB = 1;
    public const int HeavySlash = 2;
    public const int Count = 3;

    /// <summary>攻击中左键缓冲 TTL（秒）：超时未进连段窗口则丢弃。</summary>
    public const float ComboInputBufferTtl = 0.25f;

    /// <summary>Animator 状态过渡时长（秒）。</summary>
    public const float TransitionDuration = 0.08f;

    /// <summary>段表（只读；索引=SlashA/SlashB/HeavySlash）。</summary>
    private static readonly AttackSegmentProfile[] Segments = new AttackSegmentProfile[]
    {
        new AttackSegmentProfile
        {
            name = "SlashA",
            clipName = "SeletreaSlashA",
            triggerName = "SlashA",
            actionKind = 6,
            hitNormalizedStart = 0.30f,
            hitNormalizedEnd = 0.38f,
            comboWindowStart = 0.42f,
            dodgeCancelNormalized = 0.30f,
            nextSegment = SlashB,
            damageMultiplier = 1.00f
        },
        new AttackSegmentProfile
        {
            name = "SlashB",
            clipName = "SeletreaSlashB",
            triggerName = "SlashB",
            actionKind = 7,
            hitNormalizedStart = 0.241f,
            hitNormalizedEnd = 0.33f,
            comboWindowStart = 0.40f,
            dodgeCancelNormalized = 0.241f,
            nextSegment = HeavySlash,
            damageMultiplier = 1.30f
        },
        new AttackSegmentProfile
        {
            name = "HeavySlash",
            clipName = "SeletreaHeavySlash",
            triggerName = "HeavySlash",
            actionKind = 8,
            hitNormalizedStart = 0.444f,
            hitNormalizedEnd = 0.50f,
            comboWindowStart = 1.00f,      // 终结技：无连段
            dodgeCancelNormalized = 0.567f, // 重击前摇锁定，收招可闪避取消
            nextSegment = None,
            damageMultiplier = 1.60f
        }
    };

    static TowerAttackSegments()
    {
        for (int i = 0; i < Segments.Length; i++)
        {
            Segments[i].triggerHash = Animator.StringToHash(Segments[i].triggerName);
        }
    }

    /// <summary>按段表索引取配置；越界返回 null。</summary>
    public static AttackSegmentProfile Get(int index)
    {
        if (index < 0 || index >= Segments.Length) return null;
        return Segments[index];
    }

    /// <summary>按 playerController.ActionKind 整数值反查段表索引；非攻击动作返回 None。</summary>
    public static int IndexOfActionKind(int actionKind)
    {
        for (int i = 0; i < Segments.Length; i++)
        {
            if (Segments[i].actionKind == actionKind) return i;
        }
        return None;
    }

    /// <summary>动作整数值是否属于三段新攻击（6/7/8；不含旧 SwordAttack=5）。</summary>
    public static bool IsAttackActionKind(int actionKind)
    {
        return IndexOfActionKind(actionKind) >= 0;
    }

    /// <summary>按动作整数值取配置。</summary>
    public static AttackSegmentProfile GetByActionKind(int actionKind)
    {
        return Get(IndexOfActionKind(actionKind));
    }

    /// <summary>剪辑名数组（供 CacheClipLengths / 日志）。</summary>
    public static string[] GetClipNames()
    {
        string[] names = new string[Segments.Length];
        for (int i = 0; i < Segments.Length; i++) names[i] = Segments[i].clipName;
        return names;
    }
}
