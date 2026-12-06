using System;
using System.Collections.Generic;
using UnityEngine;

//NPC运行时数值系统：加载NPC表，读写每个NPC的下属数值（0~100）
//剧情节点配了npcAdjust时由storyEngine调用，数值有变化就弹getBox提示
public class npcSystem : MonoBehaviour
{
    //NPC表的读取器
    [Header("JSON解析器")]
    [SerializeField] private npcJSONReader reader;

    //当前加载的NPC表
    private npcLibraryFile library;

    //npcID -> NPC本体
    private readonly Dictionary<string, npcData> npcTable = new();

    //"npcID/valueID" -> 一条下属数值
    private readonly Dictionary<string, npcValueData> valueTable = new();

    //某个NPC的下属数值变化时触发：npcID, valueID, 变化前, 变化后
    public event Action<string, string, int, int> NpcValueChanged;

    void Awake()
    {
        LoadLibrary();
    }

    //从npcJSONReader读表，建好索引
    public void LoadLibrary()
    {
        npcTable.Clear();
        valueTable.Clear();

        if (reader == null)
        {
            Debug.LogError("npcSystem.reader还没有在Inspector里指定");
            return;
        }

        library = reader.ReadNpcLibrary();
        if (library == null || library.npcs == null) return;

        foreach (npcData npc in library.npcs)
        {
            if (npc == null || string.IsNullOrWhiteSpace(npc.npcID)) continue;
            if (npcTable.ContainsKey(npc.npcID))
            {
                Debug.LogError($"NPC表里npcID重复:{npc.npcID}");
                continue;
            }
            npcTable[npc.npcID] = npc;

            if (npc.values == null) continue;
            foreach (npcValueData value in npc.values)
            {
                if (value == null || string.IsNullOrWhiteSpace(value.valueID)) continue;
                string key = npc.npcID + "/" + value.valueID;
                if (valueTable.ContainsKey(key))
                {
                    Debug.LogError($"NPC表里数值标识重复:{key}");
                    continue;
                }
                //读到就夹到 0~100，坏数据也不会让后面的增减算错
                value.value = Mathf.Clamp(value.value, 0, 100);
                valueTable[key] = value;
            }
        }
    }

    //改一个NPC的下属数值（delta是增减量，结果夹在0~100）
    //找不到NPC/数值返回false；数值没有实际变化（增减量为0或已经顶到0/100）也返回false
    public bool Adjust(string npcID, string valueID, int delta, out int before, out int after)
    {
        before = 0;
        after = 0;
        if (string.IsNullOrWhiteSpace(npcID) || string.IsNullOrWhiteSpace(valueID)) return false;

        string key = npcID + "/" + valueID;
        if (!valueTable.TryGetValue(key, out npcValueData data))
        {
            Debug.LogWarning($"NPC表里找不到数值:{key}");
            return false;
        }

        before = data.value;
        after = Mathf.Clamp(before + delta, 0, 100);
        if (after == before) return false;

        data.value = after;
        Debug.Log($"NPC数值变化:{npcID}/{valueID} {before} -> {after}");
        NpcValueChanged?.Invoke(npcID, valueID, before, after);
        return true;
    }

    //查询某个NPC的某个数值当前是多少
    public bool TryGetValue(string npcID, string valueID, out int value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(npcID) || string.IsNullOrWhiteSpace(valueID)) return false;
        if (!valueTable.TryGetValue(npcID + "/" + valueID, out npcValueData data)) return false;
        value = data.value;
        return true;
    }

    //取NPC显示名（NPC表里没有就返回id）
    public string GetNpcName(string npcID)
    {
        return npcTable.TryGetValue(npcID, out npcData npc) ? npc.npcName : npcID;
    }

    //取数值显示名（NPC表里没有就返回id）
    public string GetValueName(string npcID, string valueID)
    {
        string key = npcID + "/" + valueID;
        return valueTable.TryGetValue(key, out npcValueData value) ? value.valueName : valueID;
    }

    //整张表的引用（存档或其它界面读取用）
    public npcLibraryFile Library => library;

    //================== 存档（SaveSystem 用） ==================

    //抓全部NPC下属数值
    public NpcSave CaptureSave()
    {
        NpcSave save = new NpcSave();
        foreach (var pair in valueTable)
        {
            npcValueData value = pair.Value;
            if (value == null) continue;

            int split = pair.Key.IndexOf('/');
            if (split <= 0) continue;

            save.values.Add(new NpcValueSave
            {
                npcID = pair.Key.Substring(0, split),
                valueID = pair.Key.Substring(split + 1),
                value = value.value,
            });
        }

        return save;
    }

    //恢复NPC数值：只恢复字典里本来就有的条目（NPC表刷新后多出来的值保持默认）
    public void RestoreSave(NpcSave save)
    {
        if (save == null || save.values == null) return;

        int restored = 0;
        foreach (NpcValueSave entry in save.values)
        {
            if (entry == null || string.IsNullOrWhiteSpace(entry.npcID) || string.IsNullOrWhiteSpace(entry.valueID)) continue;

            string key = entry.npcID + "/" + entry.valueID;
            if (!valueTable.TryGetValue(key, out npcValueData data)) continue;

            int before = data.value;
            data.value = Mathf.Clamp(entry.value, 0, 100);
            restored++;
            if (data.value != before) NpcValueChanged?.Invoke(entry.npcID, entry.valueID, before, data.value);
        }

        Debug.Log($"[save] NPC 数值已恢复：{restored} 条");
    }
}
