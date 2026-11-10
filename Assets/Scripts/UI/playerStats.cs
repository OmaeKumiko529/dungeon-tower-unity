using System;
using UnityEngine;
using UnityEngine.UI;

using System.Collections.Generic;

//维护数值类型表
public enum StatType
{
    HP,
    MP,
    SD,
    //最重要的三个先维护
    //身体成长档位：1 是最小的一档（数字 1~6），词表见 playerStats 里的 CHEST_LEVELS / BUTT_LEVELS
    Chest,
    Butt,

    //属性：描述玩家的主要状态，最多 100，初始为下限 1（圣洁/力量/意志/学识/魔法除外）
    //剧情里的选项可以要求某项属性到某个值才开分支，也靠 adjust 改
    //JSON 里写小写名字：holiness / beauty / strength / will / lust / exposure
    Holiness, //圣洁
    Beauty,   //容貌
    Strength, //力量
    Will,     //意志
    Lust,     //淫乱
    Exposure, //暴露

    //技能：最多 100，用来在厄运事件里避免负面影响，甚至把局面翻过来
    //JSON 里写小写名字：charm / guile / debate / dexterity / athletics / lore / magic
    Charm,     //魅惑
    Guile,     //诡计
    Debate,    //辩论
    Dexterity, //灵巧
    Athletics, //运动
    Lore,      //学识
    Magic,     //魔法
}

//然后维护类型表的数值
public class StatData
{
    public int max;
    public int current;
}

[Serializable]
public class StatEntry
{
    public StatType type;
    public int max;
    public int initial; //0则默认等于max
}

public class playerStats : MonoBehaviour
{

    //成长词表：下标就是 stat 的数值（1 是最小的一档，0 只占位，没有 0 档）
    //改这里要同步改面板的 tools/story-editor/core/storyTokens.js（那边是同一份词表）
    //容貌不是身体 stat，词表单独给，正文里用 {stats.Beauty} 取
    private static readonly string[] CHEST_LEVELS = { "", "平坦的", "微隆的", "小巧的", "适中的", "饱满的", "丰满的" };
    private static readonly string[] BUTT_LEVELS = { "", "纤细的", "苗条的", "适中的", "软弹的", "圆润的", "丰满的" };
    private static readonly string[] BEAUTY_LEVELS = { "", "可爱", "清秀", "玲珑", "花枝招展", "梳云掠月", "沉鱼落雁" };

    //身体档位上限 = 词表最后一档的下标（1~6，没有 0 档）
    public const int BODY_LEVEL_MAX = 6;

    //容貌档位上限：容貌也走 1~6 的词表，只是它的数值上限还是 ATTRIBUTE_MAX
    public const int BEAUTY_LEVEL_MAX = 6;

    //属性/技能的统一上限：都能涨到 100
    public const int ATTRIBUTE_MAX = 100;
    public const int SKILL_MAX = 100;

    //所有数值的下限：0 会让判定比例除 0、也会让「初始为 0」的判定直接报错，统一抬到 1
    public const int STAT_MIN = 1;

    //属性的顺序就是界面上的顺序
    public static readonly StatType[] ATTRIBUTE_TYPES =
    {
        StatType.Holiness, StatType.Beauty, StatType.Strength,
        StatType.Will, StatType.Lust, StatType.Exposure,
    };

    //技能的顺序就是界面上的顺序
    public static readonly StatType[] SKILL_TYPES =
    {
        StatType.Charm, StatType.Guile, StatType.Debate, StatType.Dexterity,
        StatType.Athletics, StatType.Lore, StatType.Magic,
    };

    [SerializeField] private Image hpBarFill; //HP填充物对象
    [SerializeField] private Image mpBarFill; //MP填充物对象
    [SerializeField] private Image sdBarFill; //SD填充物对象

    //数值条表现，挂上后走撕纸演出
    [SerializeField] private statBarView hpBarView;
    [SerializeField] private statBarView mpBarView;
    [SerializeField] private statBarView sdBarView;

    //Inspector初始值供Awake填充字典
    [SerializeField] private List<StatEntry> initialStats = new();

    //装备库，挂场景物体后连过来
    [SerializeField] private equipLibrary equipLibrary;

    //初始金钱，背包面板显示用
    [SerializeField] private int initialMoney = 0;

    //金钱唯一来源，背包等UI读这个
    private int money;
    public int Money => money;
    public event Action<int> MoneyChanged;

    //装备变动后通知外部系统（比如诱惑值），在RefreshStats末尾触发
    public event Action EquipmentChanged;

    //任意数值变动后通知外部（属性页刷新用），在Adjust和RefreshStats末尾触发
    public event Action StatsChanged;

    //初始化类型表对象
    private readonly Dictionary<StatType, StatData> Stats = new();

    //槽位->装备ID，一个槽位只能穿一件
    private readonly Dictionary<string, string> equippedBySlot = new();

    //初始化时同步一次
    void Awake()
    {
        money = Mathf.Max(0, initialMoney);
        Stats.Clear();
        foreach (var e in initialStats)
        {
            Stats[e.type] = new StatData
            {
                max = e.max,
                current = e.initial > 0 ? e.initial : e.max
            };
        }
        //身体两个 stat 不在 initialStats 里，给默认档位：胸部=小巧的(3)、臀部=苗条的(2)
        EnsureBodyStat(StatType.Chest, 3);
        EnsureBodyStat(StatType.Butt, 2);

        //属性和技能也不走 initialStats，按固定初始值补齐
        EnsureDefaultStats();

        //初始化的时候就整一遍，把上限也带上
        RefreshStats();
    }

    //身体两个 stat 不写在 initialStats 里，按默认档位补上（玩家默认 小巧的 / 苗条的）
    private void EnsureBodyStat(StatType type, int defaultLevel)
    {
        if (Stats.ContainsKey(type)) return;
        Stats[type] = new StatData
        {
            max = BODY_LEVEL_MAX,
            current = Mathf.Clamp(defaultLevel, STAT_MIN, BODY_LEVEL_MAX)
        };
    }

    //属性/技能补齐：Inspector 里配过的以 Inspector 为准，没配的按初始值补
    private void EnsureDefaultStats()
    {
        for (int i = 0; i < ATTRIBUTE_TYPES.Length; i++)
        {
            StatType type = ATTRIBUTE_TYPES[i];
            EnsurePlainStat(type, ATTRIBUTE_MAX, getDefaultStatValue(type));
        }
        for (int i = 0; i < SKILL_TYPES.Length; i++)
        {
            StatType type = SKILL_TYPES[i];
            EnsurePlainStat(type, SKILL_MAX, getDefaultStatValue(type));
        }
    }

    //属性/技能的初始值：圣洁100、力量10、意志10、学识20、魔法20，其余用下限 1
    private static int getDefaultStatValue(StatType type)
    {
        switch (type)
        {
            case StatType.Holiness: return 100;
            case StatType.Strength: return 10;
            case StatType.Will: return 10;
            case StatType.Lore: return 20;
            case StatType.Magic: return 20;
            default: return 1;
        }
    }

    //普通 STAT_MIN~max 的数值补建，已有就不动
    private void EnsurePlainStat(StatType type, int max, int initial)
    {
        if (Stats.ContainsKey(type)) return;
        Stats[type] = new StatData
        {
            max = max,
            current = Mathf.Clamp(initial, STAT_MIN, max)
        };
    }

    //属性/技能/身体/三条主数值的中文名，界面和日志共用
    public static string GetStatLabel(StatType type)
    {
        switch (type)
        {
            case StatType.HP: return "生命";
            case StatType.MP: return "法力";
            case StatType.SD: return "SD";
            case StatType.Chest: return "胸部";
            case StatType.Butt: return "臀部";
            case StatType.Holiness: return "圣洁";
            case StatType.Beauty: return "容貌";
            case StatType.Strength: return "力量";
            case StatType.Will: return "意志";
            case StatType.Lust: return "淫乱";
            case StatType.Exposure: return "暴露";
            case StatType.Charm: return "魅惑";
            case StatType.Guile: return "诡计";
            case StatType.Debate: return "辩论";
            case StatType.Dexterity: return "灵巧";
            case StatType.Athletics: return "运动";
            case StatType.Lore: return "学识";
            case StatType.Magic: return "魔法";
            default: return type.ToString();
        }
    }

    //取某个身体 stat 当前档位的词；不是身体 stat 或没配置时返回空串
    public string GetBodyLabel(StatType type)
    {
        string[] levels = GetBodyLevels(type);
        if (levels == null)
        {
            Debug.LogWarning($"GetBodyLabel 只支持Chest/Butt/Beauty:{type}");
            return "";
        }

        if (!Stats.TryGetValue(type, out var data))
        {
            Debug.LogWarning($"身体数值还没初始化:{type}");
            return "";
        }

        int index = Mathf.Clamp(data.current, STAT_MIN, levels.Length - 1);
        return levels[index];
    }

    //身体词表，非身体 stat 返回null
    public static string[] GetBodyLevels(StatType type)
    {
        if (type == StatType.Chest) return CHEST_LEVELS;
        if (type == StatType.Butt) return BUTT_LEVELS;
        if (type == StatType.Beauty) return BEAUTY_LEVELS;
        return null;
    }

    //取某个 stat 的成长档位词，给正文 {stats.名字} 用
    //身体 stat 走 body.chest/body.butt，这里只认容貌，别的名字返回空串
    public string GetStatWord(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "";

        //和正文关键字一样，两种写法都认：stats.Beauty 和 Beauty
        string key = name.Trim();
        if (key.StartsWith("stats.", StringComparison.OrdinalIgnoreCase)) key = key.Substring(6);
        key = key.Trim();

        if (!Enum.TryParse(key, true, out StatType type) || type != StatType.Beauty) return "";
        return GetBodyLabel(type);
    }

    //通用方法，min为下限（默认 STAT_MIN，任何数值都不会掉到 0）
    public void Adjust(StatType type, int delta, int min = STAT_MIN)
    {
        //先做类型判断
        if(!Stats.TryGetValue(type, out var data))
        {
            Debug.LogWarning($"在StatType中未配置的数值类型:{type}");
            return;
        }

        //下限不能高过上限，也不能低于 STAT_MIN
        int floor = Mathf.Min(Mathf.Max(min, STAT_MIN), data.max);
        data.current = Mathf.Clamp(data.current + delta, floor, data.max);

        //然后刷新一遍
        RefreshHPBar();
        RefreshMPBar();
        RefreshSDBar();

        //属性/技能没有条，通知界面自己刷新
        StatsChanged?.Invoke();
    }

    //给剧情判定用，取当前值和上限
    public bool TryGetStat(StatType type, out int current, out int max)
    {
        //没配置的数值直接返回
        if(!Stats.TryGetValue(type, out var data))
        {
            current = 0;
            max = 0;
            return false;
        }

        current = data.current;
        max = data.max;
        return true;
    }

    //金钱：加钱，负数不允许
    public void AddMoney(int delta)
    {
        money = Mathf.Max(0, money + delta);
        MoneyChanged?.Invoke(money);
    }

    //金钱：尝试花钱，钱不够返回false
    public bool TrySpend(int amount)
    {
        if (amount <= 0 || money < amount) return false;
        money -= amount;
        MoneyChanged?.Invoke(money);
        return true;
    }

    //金钱：直接设置，读档/调试用
    public void SetMoney(int value)
    {
        money = Mathf.Max(0, value);
        MoneyChanged?.Invoke(money);
    }

    //穿戴统一入口：装备按自己的适用位置上身，同槽旧装备被顶掉
    public bool Equip(string equipID)
    {
        //先做空引用判断
        if (equipLibrary == null)
        {
            Debug.LogError("playerStats.equipLibrary还没有在Inspector里指定");
            return false;
        }

        equipData equip = equipLibrary.GetEquip(equipID);
        if (equip == null) return false;

        //没有适用位置的装备不上身
        if (string.IsNullOrWhiteSpace(equip.slot))
        {
            Debug.LogError($"装备{equipID}没有配置适用位置");
            return false;
        }

        //然后同槽替换
        if (equippedBySlot.TryGetValue(equip.slot, out var oldID))
        {
            Debug.Log($"槽位{equip.slot}替换装备:{oldID}->{equipID}");
        }
        equippedBySlot[equip.slot] = equipID;

        //最后重算并刷条
        RefreshStats();
        return true;
    }

    //脱下指定槽位，脱完重算
    public bool Unequip(string slotID)
    {
        if (!equippedBySlot.Remove(slotID))
        {
            Debug.LogWarning($"槽位{slotID}上没有装备");
            return false;
        }

        RefreshStats();
        return true;
    }

    //查该槽位当前装备，没穿返回null
    public string GetEquipped(string slotID)
    {
        equippedBySlot.TryGetValue(slotID, out var equipID);
        return equipID;
    }

    //给外部系统取全部已穿装备ID
    public string[] GetEquippedIDs()
    {
        string[] ids = new string[equippedBySlot.Count];
        equippedBySlot.Values.CopyTo(ids, 0);
        return ids;
    }

    //战斗JSON灌装入口，传空数组就是全脱，冲突按顺序后穿覆盖先穿
    public void SetEquip(string[] equipIDs)
    {
        equippedBySlot.Clear();
        if (equipIDs != null)
        {
            foreach (var equipID in equipIDs) Equip(equipID);
        }

        Debug.Log($"当前装备:{string.Join("、", equippedBySlot.Values)}");
        RefreshStats();
    }

    //测试用：三条全部回满
    public void FillUp()
    {
        foreach (var e in initialStats)
        {
            if (!Stats.TryGetValue(e.type, out var data)) continue;
            data.current = data.max;
        }

        RefreshHPBar();
        RefreshMPBar();
        RefreshSDBar();
    }

    //装备变动就整一遍：重算上限 -> 夹取当前值 -> 刷三根条
    public void RefreshStats()
    {
        //全量重算，不管刚脱的是哪件
        Dictionary<StatType, int> bonus = null;
        if (equipLibrary != null)
        {
            string[] ids = new string[equippedBySlot.Count];
            equippedBySlot.Values.CopyTo(ids, 0);
            bonus = equipLibrary.SumMaxBonus(ids);
        }

        foreach (var e in initialStats)
        {
            if (!Stats.TryGetValue(e.type, out var data)) continue;

            //基础值 + 身上装备的修正，不是累加
            int extra = 0;
            if (bonus != null) bonus.TryGetValue(e.type, out extra);

            data.max = e.max + extra;
            data.current = Mathf.Clamp(data.current, Mathf.Min(STAT_MIN, data.max), data.max); //下限 STAT_MIN，超过上限就夹回
        }

        RefreshHPBar();
        RefreshMPBar();
        RefreshSDBar();

        EquipmentChanged?.Invoke();

        //装备可能改了上限，属性页也要跟着刷
        StatsChanged?.Invoke();
    }

    public void RefreshHPBar()
    {
        if (!Stats.TryGetValue(StatType.HP, out var hp)) return;

        //有表现组件就交给它演，没有就退回直接填
        if (hpBarView != null)
        {
            hpBarView.SetValue(hp.current, hp.max);
        }
        else if (hpBarFill != null && hp.max > 0)
        {
            hpBarFill.fillAmount = (float) hp.current / hp.max;
        }

        Debug.Log($"HP:{hp.current}/{hp.max}");
    }

    public void RefreshMPBar()
    {
        if (!Stats.TryGetValue(StatType.MP, out var mp)) return;

        if (mpBarView != null)
        {
            mpBarView.SetValue(mp.current, mp.max);
        }
        else if (mpBarFill != null && mp.max > 0)
        {
            mpBarFill.fillAmount = (float) mp.current / mp.max;
        }

        Debug.Log($"MP:{mp.current}/{mp.max}");
    }

    public void RefreshSDBar()
    {
        if (!Stats.TryGetValue(StatType.SD, out var sd)) return;

        if (sdBarView != null)
        {
            sdBarView.SetValue(sd.current, sd.max);
        }
        else if (sdBarFill != null && sd.max > 0)
        {
            sdBarFill.fillAmount = (float) sd.current / sd.max;
        }

        Debug.Log($"SD:{sd.current}/{sd.max}");
    }
}
