using System.Collections.Generic;
using UnityEngine;

public class equipLibrary : MonoBehaviour
{
    //这个脚本专门维护装备库和词条库

    [SerializeField] private equipJSONReader reader; //装备库读取器

    //槽位表
    private readonly Dictionary<string, equipSlotData> slotTable = new();

    //装备表
    private readonly Dictionary<string, equipData> equipTable = new();

    //词条表
    private readonly Dictionary<string, equipEffectData> effectTable = new();

    void Awake()
    {
        if (reader == null)
        {
            Debug.LogError("equipLibrary.reader还没有在Inspector里指定");
            return;
        }
        Load(reader.ReadEquipLibrary());
    }

    //注册三张表，顺便把写错的ID先报出来
    private void Load(equipLibraryFile file)
    {
        if (file == null) return;

        equipTable.Clear();
        effectTable.Clear();
        slotTable.Clear();

        //先注册槽位
        if (file.slots != null)
        {
            foreach (var slot in file.slots)
            {
                if (string.IsNullOrWhiteSpace(slot.slotID))
                {
                    Debug.LogError("equipLibrary.Load()里有槽位没有slotID");
                    continue;
                }
                if (slotTable.ContainsKey(slot.slotID))
                {
                    Debug.LogError($"equipLibrary.Load()里槽位ID重复:{slot.slotID}");
                    continue;
                }
                slotTable[slot.slotID] = slot;
            }
        }

        //然后注册词条
        if (file.effects != null)
        {
            foreach (var effect in file.effects)
            {
                if (string.IsNullOrWhiteSpace(effect.effectID))
                {
                    Debug.LogError("equipLibrary.Load()里有词条没有effectID");
                    continue;
                }
                if (effectTable.ContainsKey(effect.effectID))
                {
                    Debug.LogError($"equipLibrary.Load()里词条ID重复:{effect.effectID}");
                    continue;
                }
                effectTable[effect.effectID] = effect;
            }
        }

        //注册装备
        if (file.equips != null)
        {
            foreach (var equip in file.equips)
            {
                if (string.IsNullOrWhiteSpace(equip.equipID))
                {
                    Debug.LogError("equipLibrary.Load()里有装备没有equipID");
                    continue;
                }
                if (equipTable.ContainsKey(equip.equipID))
                {
                    Debug.LogError($"equipLibrary.Load()里装备ID重复:{equip.equipID}");
                    continue;
                }
                equipTable[equip.equipID] = equip;

                //装备必须有一个存在的适用位置
                if (string.IsNullOrWhiteSpace(equip.slot))
                {
                    Debug.LogError($"装备{equip.equipID}没有配置适用位置");
                }
                else if (!slotTable.ContainsKey(equip.slot))
                {
                    Debug.LogError($"装备{equip.equipID}引用了不存在的槽位:{equip.slot}");
                }

                if (equip.effects == null) continue;
                foreach (var reference in equip.effects)
                {
                    if (!effectTable.ContainsKey(reference.effectID))
                    {
                        Debug.LogError($"装备{equip.equipID}引用了不存在的词条:{reference.effectID}");
                    }
                }
            }
        }
    }

    //通用方法
    public equipData GetEquip(string equipID)
    {
        if (equipTable.TryGetValue(equipID, out var equip)) return equip;

        Debug.LogError($"equipLibrary.GetEquip()未配置的装备ID:{equipID}");
        return null;
    }

    public equipEffectData GetEffect(string effectID)
    {
        if (effectTable.TryGetValue(effectID, out var effect)) return effect;

        Debug.LogError($"equipLibrary.GetEffect()未配置的词条ID:{effectID}");
        return null;
    }

    public equipSlotData GetSlot(string slotID)
    {
        if (slotTable.TryGetValue(slotID, out var slot)) return slot;

        Debug.LogError($"equipLibrary.GetSlot()未配置的槽位ID:{slotID}");
        return null;
    }

    //槽位是否存在：不报错的静默查询，剧情条件判断槽位写法用
    public bool HasSlot(string slotID)
    {
        return !string.IsNullOrWhiteSpace(slotID) && slotTable.ContainsKey(slotID);
    }

    //返回上限加成
    public Dictionary<StatType, int> SumMaxBonus(string[] equipIDs)
    {
        Dictionary<StatType, int> bonus = new();
        if (equipIDs == null) return bonus;

        foreach (var equipID in equipIDs)
        {
            equipData equip = GetEquip(equipID);
            if (equip == null || equip.mods == null) continue;

            foreach (var mod in equip.mods)
            {
                //temptation不是HP/MP/SD的上限加成，单独汇总
                if (mod.stat == "temptation") continue;

                if (!TryGetStatType(mod.stat, out var type)) continue;

                int oldValue = 0;
                bonus.TryGetValue(type, out oldValue);
                bonus[type] = oldValue + mod.value;
            }
        }

        return bonus;
    }

    //返回全身装备的诱惑值合计，正负都算
    public int SumTemptation(string[] equipIDs)
    {
        int total = 0;
        if (equipIDs == null) return total;

        foreach (var equipID in equipIDs)
        {
            equipData equip = GetEquip(equipID);
            if (equip == null || equip.mods == null) continue;

            foreach (var mod in equip.mods)
            {
                if (mod.stat == "temptation") total += mod.value;
            }
        }

        return total;
    }

    //trigger 相当于挂一个触发条件钩子
    public List<equipEffectRef> CollectEffects(string[] equipIDs, string trigger)
    {
        List<equipEffectRef> list = new();
        if (equipIDs == null) return list;

        foreach (var equipID in equipIDs)
        {
            equipData equip = GetEquip(equipID);
            if (equip == null || equip.effects == null) continue;

            foreach (var reference in equip.effects)
            {
                equipEffectData effect = GetEffect(reference.effectID);
                if (effect == null) continue;

                if (effect.trigger == trigger) list.Add(reference);
            }
        }

        return list;
    }

    //把词条模板里的{value}/{damageType}换成这次的参数，面板可以直接显示
    public string Describe(equipEffectRef reference)
    {
        equipEffectData effect = GetEffect(reference.effectID);
        if (effect == null || string.IsNullOrWhiteSpace(effect.text)) return "";

        string damageType = reference.damageType == null ? "" : reference.damageType;
        return effect.text.Replace("{value}", reference.value.ToString()).Replace("{damageType}", damageType);
    }

    //stat检查
    private bool TryGetStatType(string stat, out StatType type)
    {
        switch (stat)
        {
            case "maxHp":
                type = StatType.HP;
                return true;
            case "maxMp":
                type = StatType.MP;
                return true;
            case "sdMax":
                type = StatType.SD;
                return true;
            default:
                type = StatType.HP;
                Debug.LogError($"equipLibrary.TryGetStatType()还没有这个数值:{stat}");
                return false;
        }
    }
}
