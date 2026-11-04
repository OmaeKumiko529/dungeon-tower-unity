
using UnityEngine;
using System;
using System.Collections.Generic;
using UnityEngine.InputSystem;

[Serializable]
public class IndexFile
{
    public string story;
}

public class storyEngine : MonoBehaviour
{
    [Header("JSON解析器")]
    [SerializeField] private JSONReader jsonReader;

    [Header("剧情索引")]
    [SerializeField] private TextAsset indexJson;

    [Header("UI变化")]
    [SerializeField] private conversationWrite conversationWrite;
    [SerializeField] private heroChanges heroChanges;

    [Header("数值变化")]
    [SerializeField] private playerStats playerStats;

    [Header("背包")]
    [SerializeField] private packageSystem packageSystem;

    [Header("获得物品提示")]
    [SerializeField] private getBoxUI getBoxUI;

    //当前加载的剧情
    private StoryFile currentStory;

    //当前显示的节点索引
    private int currentNodeIndex = 0;

    //剧情是否已经开始
    private bool isStoryStarted = false;

    public void startStory()
    {
        //检查索引文件
        if (indexJson == null)
        {
            Debug.LogError("TextAsset(indexJson)所指定的索引为空");
            return;
        }
        if (jsonReader == null)
        {
            Debug.LogError("尚未指定JSONReader");
            return;
        }

        //读索引
        IndexFile index = JsonUtility.FromJson<IndexFile>(indexJson.text);
        if (index == null || string.IsNullOrWhiteSpace(index.story))
        {
            Debug.LogError("剧情索引错误或缺少story字段");
            return;
        }

        //读剧情
        currentStory = jsonReader.ReadStoryJSON($"Assets/Scripts/StoryEngine/{index.story}");
        if (currentStory == null ||
            currentStory.nodes == null ||
            currentStory.nodes.Length == 0)
        {
            Debug.LogError($"{index.story}剧情读取失败或剧情没有节点");
            return;
        }

        //初始化剧情状态
        currentNodeIndex = 0;
        isStoryStarted = true;
        writeStory();
    }

    public void writeStory()
    {
        if (currentStory == null ||
            currentNodeIndex < 0 ||
            currentNodeIndex >= currentStory.nodes.Length)
        {
            isStoryStarted = false;
            return;
        }

        StoryNode node = currentStory.nodes[currentNodeIndex];
        
        //优先做fight值判断
        if(node.fight == true)
        {
            //传入给fightJSONReader 暂时占位
        }
        else
        {
            //正常写剧情
            string speaker;
            string displayText = resolveNodeText(node, out speaker);
            conversationWrite.WriteConv(speaker, displayText);
            //没有立绘改动就不切换
            if(!string.IsNullOrWhiteSpace(node.artChanges)) heroChanges.heroChange(node.artChanges);
        }

        //结算数值变化
        applyAdjust(node.adjust);

        //结算物品发放
        applyAddItem(node.addItem);

        //最后结算遮罩
        applyMask(node.isMask);
        
    }

    //应用剧情节点的遮罩
    private void applyMask(bool isMask)
    {
        //没连线就跳过
        if (heroChanges == null)
        {
            if (isMask) Debug.LogError("尚未指定heroChanges，剧情遮罩不会生效");
            return;
        }

        heroChanges.setMask(isMask);
    }

    //应用剧情节点的数值变化
    private void applyAdjust(StoryStatAdjust[] adjust)
    {
        //没配置就跳过
        if (adjust == null) return;

        if (playerStats == null)
        {
            Debug.LogError("尚未指定playerStats");
            return;
        }

        //逐条把名字换成StatType再结算
        foreach (StoryStatAdjust item in adjust)
        {
            if (item == null) continue;
            //名字和StatType对不上就跳过
            if (!Enum.TryParse(item.stat, true, out StatType type))
            {
                Debug.LogWarning($"剧情{currentStory.nodes[currentNodeIndex].adjust}中未配置的数值类型:{item.stat}");
                continue;
            }
            playerStats.Adjust(type, item.value, item.min);
        }
    }

    //应用剧情节点的物品发放
    private void applyAddItem(StoryItemAdd[] addItem)
    {
        //没配置就跳过
        if (addItem == null || addItem.Length == 0) return;

        if (packageSystem == null)
        {
            Debug.LogError("剧情节点配置了addItem，但尚未指定packageSystem");
            return;
        }

        //这次实际放进背包的条目，用于弹窗提示
        List<string> gotLines = new List<string>();

        foreach (StoryItemAdd item in addItem)
        {
            if (item == null) continue;
            if (string.IsNullOrWhiteSpace(item.id))
            {
                Debug.LogWarning("剧情addItem里有一条记录没有id");
                continue;
            }

            //不写count时按1处理
            int count = item.count > 0 ? item.count : 1;

            //类型以背包index为准，未登记的ID由packageSystem报错
            if (!packageSystem.TryGetType(item.id, out ItemType type)) continue;

            //按实际放进背包的数量提示，堆叠溢出时不会虚报
            int granted = type == ItemType.Equipment
                ? packageSystem.AddEquip(item.id, count)
                : packageSystem.AddItem(item.id, count);

            //一件都没放进去就不提示
            if (granted <= 0) continue;

            string name = packageSystem.GetDisplayName(item.id);
            gotLines.Add($"获得了{granted}个{name}");
        }

        if (gotLines.Count == 0) return;

        //提示窗没连线就只发物品不弹窗
        if (getBoxUI == null)
        {
            Debug.LogWarning("剧情发放了物品，但尚未指定getBoxUI，获得物品提示不会显示");
            return;
        }

        //一次获得多条就换行展示
        getBoxUI.Show(string.Join("\n", gotLines));
    }

    //解析节点最终显示的文本
    private string resolveNodeText(StoryNode node, out string speaker)
    {
        speaker = node.characterName;

        //没配置规则就用原文
        if (node.textRules == null || node.textRules.Length == 0) return node.text;

        //按顺序取第一条命中的规则
        foreach (StoryTextRule rule in node.textRules)
        {
            if (rule == null) continue;
            if (!isRuleMatched(rule)) continue;

            //命中后就按规则覆盖
            if (!string.IsNullOrWhiteSpace(rule.characterName)) speaker = rule.characterName;
            return string.IsNullOrWhiteSpace(rule.text) ? node.text : rule.text;
        }

        return node.text;
    }

    //规则里的条件是否全部满足
    private bool isRuleMatched(StoryTextRule rule)
    {
        //没写条件就是无条件命中
        if (rule.conditions == null || rule.conditions.Length == 0) return true;

        foreach (StoryTextCondition condition in rule.conditions)
        {
            if (condition == null) continue;
            if (!isConditionMatched(condition)) return false;
        }

        return true;
    }

    //单条数值条件是否满足
    private bool isConditionMatched(StoryTextCondition condition)
    {
        if (playerStats == null)
        {
            Debug.LogError("尚未指定playerStats，文本条件无法判定");
            return false;
        }

        //名字和StatType对不上就跳过
        if (!Enum.TryParse(condition.stat, true, out StatType type))
        {
            Debug.LogWarning($"文本条件里未配置的数值类型:{condition.stat}");
            return false;
        }

        if (!playerStats.TryGetStat(type, out int current, out int max)) return false;

        //默认比当前值，可选比上限
        int left = condition.useMax ? max : current;
        if (condition.percent)
        {
            if (max <= 0) return false;
            left = Mathf.RoundToInt(current * 100f / max);
        }

        return compareValue(left, condition.op, condition.value);
    }

    //比较符映射，符号和单词都支持
    private bool compareValue(int left, string op, int right)
    {
        //先去掉两边空格
        string key = op == null ? null : op.Trim();

        switch (key)
        {
            case "gte":
            case ">=":
                return left >= right;
            case "lte":
            case "<=":
                return left <= right;
            case "gt":
            case ">":
                return left > right;
            case "lt":
            case "<":
                return left < right;
            case "eq":
            case "==":
            case "=":
                return left == right;
            case "neq":
            case "!=":
            case "<>":
                return left != right;
        }

        Debug.LogWarning($"文本条件里未配置的比较符:{op}");
        return false;
    }

    void Start()
    {
        startStory();
    }

    void Update()
    {
        if (!isStoryStarted)
            return;

        if (Keyboard.current != null &&
            Keyboard.current.enterKey.wasPressedThisFrame)
        {
            //弹窗还占着时，这一下Enter交给弹窗关闭，不推进剧情
            if (getBoxUI != null && getBoxUI.IsBlockingInput) return;

            currentNodeIndex++;
            writeStory();
        }
    }
}
