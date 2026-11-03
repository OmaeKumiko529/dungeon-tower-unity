
using UnityEngine;
using System;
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

        //最后结算数值变化
        applyAdjust(node.adjust);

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
            currentNodeIndex++;
            writeStory();
        }
    }
}
