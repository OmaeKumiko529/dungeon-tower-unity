using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

//运行时的单条数值：上限和当前值
public class StatData
{
    public int max;
    public int current;
}

//玩家数值：唯一数据源是 Resources/statTable.json，装备修正走 equipLibrary.SumMods
public class playerStats : MonoBehaviour
{
    //三条主数值和诱惑值的ID，代码里多处引用，集中在这里
    private const string HP_ID = "HP";
    private const string MP_ID = "MP";
    private const string SD_ID = "SD";
    private const string TEMPTATION_ID = "Temptation";

    [SerializeField] private Image hpBarFill; //HP填充物对象
    [SerializeField] private Image mpBarFill; //MP填充物对象
    [SerializeField] private Image sdBarFill; //SD填充物对象

    //数值条表现，挂上后走撕纸演出
    [SerializeField] private statBarView hpBarView;
    [SerializeField] private statBarView mpBarView;
    [SerializeField] private statBarView sdBarView;

    //数值表JSON，留空则走 Resources/statTable.json
    [SerializeField] private TextAsset statTableJson;

    //装备库，挂场景物体后连过来
    [SerializeField] private equipLibrary equipLibrary;

    //初始金钱，背包面板显示用
    [SerializeField] private int initialMoney = 0;

    //数值定义，顺序就是 JSON 里的顺序，界面按这个排
    private readonly List<statDefinition> definitions = new List<statDefinition>();

    //id -> 数值定义，检索大小写不敏感
    private readonly Dictionary<string, statDefinition> defs = new Dictionary<string, statDefinition>(StringComparer.OrdinalIgnoreCase);

    //身体关键词 -> 数值定义，正文 {body.chest} 这类写法靠它反查
    private readonly Dictionary<string, statDefinition> bodyDefs = new Dictionary<string, statDefinition>(StringComparer.OrdinalIgnoreCase);

    //运行时数值表：id -> 当前值/上限
    private readonly Dictionary<string, StatData> Stats = new Dictionary<string, StatData>(StringComparer.OrdinalIgnoreCase);

    //剧情/战斗对诱惑值的临时加减，RefreshStats不会清零
    private int temptationExtra;

    //取不到数值时只警告一次，避免每帧刷屏
    private readonly HashSet<string> warnedUnknown = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    //槽位->装备ID，一个槽位只能穿一件
    private readonly Dictionary<string, string> equippedBySlot = new Dictionary<string, string>();

    //数值定义对外只读，顺序同 JSON
    public IReadOnlyList<statDefinition> Definitions => definitions;

    //金钱唯一来源，背包等UI读这个
    private int money;
    public int Money => money;
    public event Action<int> MoneyChanged;

    //装备变动后通知外部系统，在RefreshStats末尾触发
    public event Action EquipmentChanged;

    //任意数值变动后通知外部（属性页刷新用），在Adjust和RefreshStats末尾触发
    public event Action StatsChanged;

    //单条数值变动：id / 当前值 / 上限，RefreshStats只对真正变了的条目触发
    public event Action<string, int, int> StatChanged;

    //初始化时同步一次
    void Awake()
    {
        money = Mathf.Max(0, initialMoney);

        LoadStatTable();
        BuildStats();

        //初始化的时候就整一遍，把装备修正也带上
        RefreshStats();
    }

    //读数值表：Inspector 指定的优先，否则走 Resources
    private void LoadStatTable()
    {
        definitions.Clear();
        defs.Clear();
        bodyDefs.Clear();
        Stats.Clear();

        TextAsset json = statTableJson;
        if (json == null) json = Resources.Load<TextAsset>("statTable");

        if (json == null)
        {
            Debug.LogError("playerStats 没有找到数值表：statTableJson 未指定，Resources/statTable 也不存在");
            return;
        }

        List<statDefinition> loaded = statLibrary.Load(json);
        if (loaded == null) return;

        foreach (var def in loaded)
        {
            definitions.Add(def);
            defs[def.id] = def;
            if (!string.IsNullOrWhiteSpace(def.bodyKeyword)) bodyDefs[def.bodyKeyword] = def;
        }

        //三条主数值和诱惑值是硬依赖，缺了要说出来
        checkRequiredStat(HP_ID);
        checkRequiredStat(MP_ID);
        checkRequiredStat(SD_ID);
        checkRequiredStat(TEMPTATION_ID);
    }

    //必需的数值ID是否在表里
    private void checkRequiredStat(string statID)
    {
        if (defs.ContainsKey(statID)) return;
        Debug.LogError($"statTable.json里缺少必需的数值:{statID}");
    }

    //按定义建表：上限取 def.max，当前值取 initial（加载时已夹过范围）
    private void BuildStats()
    {
        foreach (var def in definitions)
        {
            Stats[def.id] = new StatData
            {
                max = def.max,
                current = Mathf.Clamp(def.initial, def.min, def.max),
            };
        }
    }

    //给剧情判定用，取当前值和上限
    public bool TryGetStat(string statID, out int current, out int max)
    {
        current = 0;
        max = 0;

        if (!tryGetData(statID, out var data)) return false;

        current = data.current;
        max = data.max;
        return true;
    }

    //取数值定义，未知返回false
    public bool TryGetStatDefinition(string statID, out statDefinition def)
    {
        def = null;
        if (string.IsNullOrWhiteSpace(statID)) return false;

        return defs.TryGetValue(statID.Trim(), out def);
    }

    //取当前值，未知返回0并警告（同一id只警告一次）
    public int GetCurrent(string statID)
    {
        if (tryGetData(statID, out var data)) return data.current;

        warnUnknown(statID);
        return 0;
    }

    //取上限，未知返回0并警告（同一id只警告一次）
    public int GetMax(string statID)
    {
        if (tryGetData(statID, out var data)) return data.max;

        warnUnknown(statID);
        return 0;
    }

    //数值的中文名，界面和日志共用
    public string GetStatLabel(string statID)
    {
        if (TryGetStatDefinition(statID, out var def))
        {
            return string.IsNullOrWhiteSpace(def.label) ? def.id : def.label;
        }

        warnUnknown(statID);
        return "";
    }

    //给正文/界面用的显示值：有档位词的取档位词，没有档位词的取当前数字
    public bool TryGetStatDisplay(string statID, out string text)
    {
        text = "";

        if (!TryGetStatDefinition(statID, out var def)) return false;
        if (!Stats.TryGetValue(def.id, out var data)) return false;

        text = getDisplay(def, data.current);
        return true;
    }

    //TryGetStatDisplay 的便捷版，未知返回空串
    public string GetStatDisplay(string statID)
    {
        return TryGetStatDisplay(statID, out string text) ? text : "";
    }

    //正文 {body.chest} 这类关键词反查数值ID，大小写不敏感
    public bool TryGetBodyStatID(string bodyKeyword, out string statID)
    {
        statID = null;
        if (string.IsNullOrWhiteSpace(bodyKeyword)) return false;

        if (!bodyDefs.TryGetValue(bodyKeyword.Trim(), out var def)) return false;

        statID = def.id;
        return true;
    }

    //身体数值当前档位的词，正文 {body.chest} 用
    public bool TryGetBodyDisplay(string bodyKeyword, out string text)
    {
        text = "";
        if (!TryGetBodyStatID(bodyKeyword, out string statID)) return false;

        return TryGetStatDisplay(statID, out text);
    }

    //通用调整入口：普通数值直接改当前值，诱惑值走临时修正再由RefreshStats统一算
    public bool Adjust(string statID, int delta)
    {
        return Adjust(statID, delta, int.MinValue);
    }

    //带下限覆盖的调整入口：floorOverride 沿用剧情 adjust 的 min 字段语义，
    //只有比数值自身下限更高时才生效，最高不超过上限
    public bool Adjust(string statID, int delta, int floorOverride)
    {
        if (!TryGetStatDefinition(statID, out var def))
        {
            warnUnknown(statID);
            return false;
        }

        //诱惑值的当前值由 RefreshStats 统一算，这里只累加剧情临时修正
        if (isTemptation(def.id))
        {
            temptationExtra += delta;
            RefreshStats();
            return true;
        }

        if (!Stats.TryGetValue(def.id, out var data)) return false;

        int floor = def.min;
        if (floorOverride > def.min) floor = Mathf.Min(floorOverride, data.max);

        int old = data.current;
        data.current = Mathf.Clamp(data.current + delta, floor, data.max);

        RefreshBars();

        //属性/技能没有条，通知界面自己刷新
        if (data.current != old) StatChanged?.Invoke(def.id, data.current, data.max);
        StatsChanged?.Invoke();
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
        if (!equipInternal(equipID)) return false;

        //最后重算并刷条
        RefreshStats();
        return true;
    }

    //把装备记到对应槽位上，不动数值
    private bool equipInternal(string equipID)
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

    //该槽位当前装备是否带某个词条：没穿、装备没登记、词条没登记都返回false
    public bool HasEquippedEffect(string slotID, string effectID)
    {
        if (equipLibrary == null) return false;

        string equipID = GetEquipped(slotID);
        if (string.IsNullOrWhiteSpace(equipID)) return false;

        return equipLibrary.HasEffect(equipID, effectID);
    }

    //战斗JSON灌装入口，传空数组就是全脱，冲突按顺序后穿覆盖先穿
    public void SetEquip(string[] equipIDs)
    {
        equippedBySlot.Clear();
        if (equipIDs != null)
        {
            foreach (var equipID in equipIDs) equipInternal(equipID);
        }

        Debug.Log($"当前装备:{string.Join("、", equippedBySlot.Values)}");
        RefreshStats();
    }

    //测试用：三条主数值全部回满
    public void FillUp()
    {
        foreach (string statID in new[] { HP_ID, MP_ID, SD_ID })
        {
            if (!Stats.TryGetValue(statID, out var data)) continue;

            data.current = data.max;
            StatChanged?.Invoke(statID, data.current, data.max);
        }

        RefreshBars();
        StatsChanged?.Invoke();
    }

    //装备/剧情变动后整一遍：重算上限 -> 夹取当前值 -> 刷三根条
    public void RefreshStats()
    {
        //装备修正一次汇总：mode=max 加上限，mode=current 加当前值
        Dictionary<string, int> maxMods = null;
        Dictionary<string, int> currentMods = null;
        if (equipLibrary != null)
        {
            string[] ids = GetEquippedIDs();
            maxMods = equipLibrary.SumMods(ids, "max");
            currentMods = equipLibrary.SumMods(ids, "current");
        }

        foreach (var def in definitions)
        {
            if (!Stats.TryGetValue(def.id, out var data)) continue;

            int oldCurrent = data.current;
            int oldMax = data.max;

            //上限加成只对 maxBonus=true 的数值生效，上限至少是 min
            int maxMod = 0;
            if (def.maxBonus && maxMods != null) maxMods.TryGetValue(def.id, out maxMod);
            data.max = Mathf.Max(def.min, def.max + maxMod);

            if (isTemptation(def.id))
            {
                //诱惑值 = 初始值 + 装备当前值加成 + 剧情临时修正，上限只认定义
                int currentMod = 0;
                if (currentMods != null) currentMods.TryGetValue(def.id, out currentMod);

                data.max = def.max;
                data.current = Mathf.Clamp(def.initial + currentMod + temptationExtra, def.min, def.max);
            }
            else
            {
                data.current = Mathf.Clamp(data.current, def.min, data.max);
            }

            if (data.current != oldCurrent || data.max != oldMax)
            {
                StatChanged?.Invoke(def.id, data.current, data.max);
            }
        }

        RefreshBars();

        EquipmentChanged?.Invoke();

        //装备可能改了上限，属性页也要跟着刷
        StatsChanged?.Invoke();
    }

    //三根条一起刷
    private void RefreshBars()
    {
        RefreshHPBar();
        RefreshMPBar();
        RefreshSDBar();
    }

    public void RefreshHPBar()
    {
        RefreshBar(HP_ID, hpBarView, hpBarFill);
    }

    public void RefreshMPBar()
    {
        RefreshBar(MP_ID, mpBarView, mpBarFill);
    }

    public void RefreshSDBar()
    {
        RefreshBar(SD_ID, sdBarView, sdBarFill);
    }

    //刷单根条：有表现组件就交给它演，没有就退回直接填
    private void RefreshBar(string statID, statBarView view, Image fill)
    {
        if (!Stats.TryGetValue(statID, out var data)) return;

        if (view != null)
        {
            view.SetValue(data.current, data.max);
        }
        else if (fill != null && data.max > 0)
        {
            fill.fillAmount = (float) data.current / data.max;
        }
    }

    //id 是否是诱惑值
    private static bool isTemptation(string statID)
    {
        return string.Equals(statID, TEMPTATION_ID, StringComparison.OrdinalIgnoreCase);
    }

    //按id取运行时数值，没建表或id非法返回false
    private bool tryGetData(string statID, out StatData data)
    {
        data = null;
        if (string.IsNullOrWhiteSpace(statID)) return false;

        return Stats.TryGetValue(statID.Trim(), out data);
    }

    //未知数值只警告一次
    private void warnUnknown(string statID)
    {
        if (!warnedUnknown.Add(statID ?? "")) return;

        Debug.LogWarning($"playerStats 没有这个数值:{statID}");
    }

    //显示值：有档位词的取档位词，没有档位词的取当前数字
    private static string getDisplay(statDefinition def, int value)
    {
        if (def.levels != null && def.levels.Length > 0) return statLibrary.GetTierWord(def, value);

        return value.ToString();
    }

    //================== 存档（SaveSystem 用） ==================

    //抓玩家数值当前状态：金钱、诱惑临时修正、全部数值、装备槽
    public PlayerSave CaptureSave()
    {
        PlayerSave save = new PlayerSave();
        save.money = money;
        save.temptationExtra = temptationExtra;

        foreach (var pair in Stats)
        {
            if (pair.Value == null || string.IsNullOrWhiteSpace(pair.Key)) continue;
            save.stats.Add(new StatValueSave { id = pair.Key, current = pair.Value.current, max = pair.Value.max });
        }

        foreach (var pair in equippedBySlot)
        {
            if (string.IsNullOrWhiteSpace(pair.Key) || string.IsNullOrWhiteSpace(pair.Value)) continue;
            save.equipped.Add(new EquipSlotSave { slot = pair.Key, equipID = pair.Value });
        }

        return save;
    }

    //恢复玩家数值：先恢复金钱/装备/诱惑临时修正并重算上限，再把存档里的当前值盖回去
    //注意诱惑值的当前值由 RefreshStats 统一算（初始+装备加成+临时修正），这里不直接覆盖
    public void RestoreSave(PlayerSave save)
    {
        if (save == null) return;

        money = Mathf.Max(0, save.money);
        MoneyChanged?.Invoke(money);

        temptationExtra = save.temptationExtra;

        equippedBySlot.Clear();
        if (save.equipped != null)
        {
            foreach (EquipSlotSave entry in save.equipped)
            {
                if (entry == null || string.IsNullOrWhiteSpace(entry.slot) || string.IsNullOrWhiteSpace(entry.equipID)) continue;
                equippedBySlot[entry.slot] = entry.equipID;
            }
        }

        //先按定义+装备重算，再把存档里的当前值盖回去（残血/半蓝要保真）
        RefreshStats();
        if (save.stats != null)
        {
            foreach (StatValueSave entry in save.stats)
            {
                if (entry == null || string.IsNullOrWhiteSpace(entry.id)) continue;
                if (!Stats.TryGetValue(entry.id, out var data)) continue;
                if (isTemptation(entry.id)) continue;
                data.current = Mathf.Clamp(entry.current, 0, data.max);
                StatChanged?.Invoke(entry.id, data.current, data.max);
            }
        }

        RefreshBars();
        StatsChanged?.Invoke();
        Debug.Log($"[save] 玩家数值已恢复：金钱={money} 数值条目={(save.stats != null ? save.stats.Count : 0)} 装备槽={equippedBySlot.Count}");
    }
}
