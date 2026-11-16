using System;
using System.Collections.Generic;
using UnityEngine;

//一条玩家数值的全部静态数据，唯一来源是 Resources/statTable.json
[Serializable]
public class statDefinition
{
    public string id; //数值ID，代码里统一用这个字符串取
    public string label; //显示名
    public string group; //分组：resource/body/attribute/skill/special
    public int min; //下限
    public int max; //基础上限，装备加成在这上面算
    public int initial; //初始值
    public string[] levels; //档位词表，从第1档开始；空数组表示没有档位词
    public bool maxBonus; //装备是否能加它的上限
    public string bodyKeyword; //身体数值的正文关键词（chest/butt），其它为空
}

//statTable.json 的根对象
[Serializable]
public class statTableFile
{
    public statDefinition[] stats;
}

//数值表：加载校验 + 档位换算，纯数据工具，不挂场景
public static class statLibrary
{
    //合法分组，写错的分组能建表但界面分不出区块
    private static readonly HashSet<string> GROUPS = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "resource", "body", "attribute", "skill", "special",
    };

    //解析并校验数值表；有问题的条目按行报错，能修的顺手修掉
    public static List<statDefinition> Load(TextAsset json)
    {
        List<statDefinition> list = new List<statDefinition>();

        if (json == null)
        {
            Debug.LogError("statLibrary.Load()没有传入statTable.json");
            return list;
        }

        statTableFile file = null;
        try
        {
            file = JsonUtility.FromJson<statTableFile>(json.text);
        }
        catch (Exception e)
        {
            Debug.LogError($"statTable.json解析失败:{e.Message}");
            return list;
        }

        if (file == null || file.stats == null || file.stats.Length == 0)
        {
            Debug.LogError("statTable.json里没有任何数值定义");
            return list;
        }

        HashSet<string> ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        HashSet<string> bodyKeywords = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var def in file.stats)
        {
            if (def == null) continue;

            //id 是运行时的唯一键，没有id或重复的条目建不了表，直接跳过
            if (string.IsNullOrWhiteSpace(def.id))
            {
                Debug.LogError("statTable.json里有数值没有id，已跳过");
                continue;
            }
            def.id = def.id.Trim();
            if (!ids.Add(def.id))
            {
                Debug.LogError($"statTable.json里数值id重复:{def.id}，后一条已跳过");
                continue;
            }

            if (string.IsNullOrWhiteSpace(def.label))
            {
                Debug.LogError($"数值{def.id}没有label");
                def.label = def.id;
            }

            if (!GROUPS.Contains(def.group))
            {
                Debug.LogError($"数值{def.id}的group不合法:{def.group}");
            }

            if (def.min < 0)
            {
                Debug.LogError($"数值{def.id}的min不能小于0:{def.min}");
                def.min = 0;
            }

            if (def.max <= def.min)
            {
                Debug.LogError($"数值{def.id}的max必须大于min:{def.min}~{def.max}");
                def.max = def.min + 1;
            }

            int clamped = Mathf.Clamp(def.initial, def.min, def.max);
            if (clamped != def.initial)
            {
                Debug.LogWarning($"数值{def.id}的initial超出范围，已夹到{clamped}:{def.initial}");
                def.initial = clamped;
            }

            //有档位词的条目，每一档都不能是空词
            if (def.levels != null && def.levels.Length > 0)
            {
                for (int i = 0; i < def.levels.Length; i++)
                {
                    if (string.IsNullOrWhiteSpace(def.levels[i]))
                    {
                        Debug.LogError($"数值{def.id}的第{i + 1}档没有词");
                        def.levels[i] = "";
                    }
                }
            }

            //身体数值的正文关键词要唯一，正文按关键词反查数值ID
            if (!string.IsNullOrWhiteSpace(def.bodyKeyword))
            {
                def.bodyKeyword = def.bodyKeyword.Trim();
                if (!bodyKeywords.Add(def.bodyKeyword))
                {
                    Debug.LogError($"数值{def.id}的bodyKeyword重复:{def.bodyKeyword}");
                }
            }

            list.Add(def);
        }

        return list;
    }

    //档位下标：从1开始，n=词表长度；没有档位词返回0
    //公式（面板必须一致）：tier = clamp(floor((value-min)*n/(max-min+1))+1, 1, n)
    public static int GetTierIndex(statDefinition def, int value)
    {
        if (def == null || def.levels == null || def.levels.Length == 0) return 0;

        int n = def.levels.Length;
        int span = def.max - def.min + 1;
        if (span <= 0) return 0;

        //value 先夹到定义范围内，保证被除数非负，整数除法就是 floor
        int clamped = Mathf.Clamp(value, def.min, def.max);
        int index = (clamped - def.min) * n / span + 1;

        return Mathf.Clamp(index, 1, n);
    }

    //档位词；没有档位词返回空串
    public static string GetTierWord(statDefinition def, int value)
    {
        int index = GetTierIndex(def, value);
        if (index <= 0) return "";

        return def.levels[index - 1];
    }
}
