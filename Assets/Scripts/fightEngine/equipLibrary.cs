using System;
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

    //词条是否存在：不报错的静默查询，剧情条件判断词条写法用
    public bool HasEffectID(string effectID)
    {
        return !string.IsNullOrWhiteSpace(effectID) && effectTable.ContainsKey(effectID);
    }

    //某件装备是否带某个词条：不报错的静默查询，剧情条件判断词条写法用
    public bool HasEffect(string equipID, string effectID)
    {
        if (string.IsNullOrWhiteSpace(equipID) || string.IsNullOrWhiteSpace(effectID)) return false;
        if (!equipTable.TryGetValue(equipID, out var equip) || equip.effects == null) return false;

        foreach (var reference in equip.effects)
        {
            if (reference != null && reference.effectID == effectID) return true;
        }

        return false;
    }

    //按mode汇总全身装备的数值修正：max=加上限，current=加当前值，返回 数值ID->合计
    public Dictionary<string, int> SumMods(IEnumerable<string> equipIDs, string mode)
    {
        Dictionary<string, int> mods = new(StringComparer.OrdinalIgnoreCase);

        //未知mode直接报错返回空表，免得静默算错
        if (mode != "max" && mode != "current")
        {
            Debug.LogWarning($"equipLibrary.SumMods()没有这个mode:{mode}");
            return mods;
        }

        if (equipIDs == null) return mods;

        foreach (var equipID in equipIDs)
        {
            equipData equip = GetEquip(equipID);
            if (equip == null || equip.mods == null) continue;

            foreach (var mod in equip.mods)
            {
                //只收同一mode的修正，stat的具体含义交给playerStats解释
                if (mod == null || mod.mode != mode) continue;
                if (string.IsNullOrWhiteSpace(mod.stat)) continue;

                int oldValue = 0;
                mods.TryGetValue(mod.stat, out oldValue);
                mods[mod.stat] = oldValue + mod.value;
            }
        }

        return mods;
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
}
