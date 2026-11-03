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

    //初始化类型表对象
    private readonly Dictionary<StatType, StatData> Stats = new();

    //槽位->装备ID，一个槽位只能穿一件
    private readonly Dictionary<string, string> equippedBySlot = new();

    //初始化时同步一次
    void Awake()
    {
        Stats.Clear();
        foreach (var e in initialStats)
        {
            Stats[e.type] = new StatData
            {
                max = e.max,
                current = e.initial > 0 ? e.initial : e.max
            };
        }
        //初始化的时候就整一遍，把上限也带上
        RefreshStats();
    }

    //通用方法，min为下限
    public void Adjust(StatType type, int delta, int min = 0)
    {
        //先做类型判断
        if(!Stats.TryGetValue(type, out var data))
        {
            Debug.LogWarning($"在StatType中未配置的数值类型:{type}");
            return;
        }

        //下限不能高过上限
        int floor = Mathf.Min(min, data.max);
        data.current = Mathf.Clamp(data.current + delta, floor, data.max);

        //然后刷新一遍
        RefreshHPBar();
        RefreshMPBar();
        RefreshSDBar();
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
            data.current = Mathf.Clamp(data.current, 0, data.max); //current超过max就夹回上限
        }

        RefreshHPBar();
        RefreshMPBar();
        RefreshSDBar();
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
