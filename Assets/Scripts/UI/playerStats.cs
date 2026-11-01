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

    //Inspector初始值供Awake填充字典
    [SerializeField] private List<StatEntry> initialStats = new();

    //装备库，挂场景物体后连过来
    [SerializeField] private equipLibrary equipLibrary;

    //初始化类型表对象
    private readonly Dictionary<StatType, StatData> Stats = new();

    //身上穿着的装备ID，先支持一件
    private string[] equippedIDs = new string[0];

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

    //通用方法
    public void Adjust(StatType type, int delta)
    {
        //先做类型判断
        if(!Stats.TryGetValue(type, out var data))
        {
            Debug.LogWarning($"在StatType中未配置的数值类型:{type}");
            return;
        }
        data.current = Mathf.Clamp(data.current + delta, 0, data.max);

        //然后刷新一遍
        RefreshHPBar();
        RefreshMPBar();
        RefreshSDBar();
    }

    //穿戴/脱下装备的统一入口，传空数组就是全脱
    public void SetEquip(string[] equipIDs)
    {
        equippedIDs = equipIDs == null ? new string[0] : equipIDs;
        Debug.Log($"当前装备:{string.Join("、", equippedIDs)}");

        RefreshStats();
    }

    //装备变动就整一遍：重算上限 -> 夹取当前值 -> 刷三根条
    public void RefreshStats()
    {
        //全量重算，不管刚脱的是哪件
        Dictionary<StatType, int> bonus = null;
        if (equipLibrary != null) bonus = equipLibrary.SumMaxBonus(equippedIDs);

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
        if (hpBarFill == null) return;

        if (!Stats.TryGetValue(StatType.HP, out var hp)) return;

        if (hp.max > 0){
            hpBarFill.fillAmount = (float) hp.current / hp.max;
        }

        Debug.Log($"HP:{hp.current}/{hp.max}");
    }

    public void RefreshMPBar()
    {
        if (mpBarFill == null) return;

        if (!Stats.TryGetValue(StatType.MP, out var mp)) return;

        if (mp.max > 0){
            mpBarFill.fillAmount = (float) mp.current / mp.max;
        }

        Debug.Log($"MP:{mp.current}/{mp.max}");
    }

    public void RefreshSDBar()
    {
        if (sdBarFill == null) return;

        if (!Stats.TryGetValue(StatType.SD, out var sd)) return;

        if (sd.max > 0){
            sdBarFill.fillAmount = (float) sd.current / sd.max;
        }

        Debug.Log($"SD:{sd.current}/{sd.max}");
    }
}
