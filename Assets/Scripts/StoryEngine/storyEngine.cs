
using UnityEngine;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using UnityEngine.InputSystem;

[Serializable]
public class IndexFile
{
    public string story;
}

public class storyEngine : MonoBehaviour
{
    //剧情文件所在目录
    private const string STORY_DIR = "Assets/Scripts/StoryEngine";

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

    [Header("诱惑值")]
    [SerializeField] private temptationSystem temptationSystem;

    //当前加载的剧情
    private StoryFile currentStory;

    //storyID -> 剧情文件名，用于节点跳转
    private Dictionary<string, string> storyFileTable;

    //投骰结果表：变量名 -> 数值，剧情重启时清空，正文里用{变量名}取
    private readonly Dictionary<string, int> rollTable = new();

    //当前显示的节点索引
    private int currentNodeIndex = 0;

    //正文已经写出来、正等着玩家按回车投骰判定的节点，null表示没有待判定
    private StoryNode pendingCheckNode;

    //正文已经写出来、正等着玩家按回车挑条件出边的节点，null表示没有待选条件
    private StoryNode pendingLinksNode;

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

        //先建立storyID到剧情文件的表，节点跳转要用
        buildStoryFileTable();

        //读索引
        IndexFile index = JsonUtility.FromJson<IndexFile>(indexJson.text);
        if (index == null || string.IsNullOrWhiteSpace(index.story))
        {
            Debug.LogError("剧情索引错误或缺少story字段");
            return;
        }

        //读剧情
        currentStory = jsonReader.ReadStoryJSON($"{STORY_DIR}/{index.story}");
        if (currentStory == null ||
            currentStory.nodes == null ||
            currentStory.nodes.Length == 0)
        {
            Debug.LogError($"{index.story}剧情读取失败或剧情没有节点");
            return;
        }

        //初始化剧情状态，投骰变量表每次从头开始
        rollTable.Clear();
        pendingCheckNode = null;
        pendingLinksNode = null;
        currentNodeIndex = 0;
        isStoryStarted = true;
        writeStory();
    }

    public void writeStory()
    {
        //跳转可能连续串好几段，限次防循环
        int jumpCount = 0;

        while (true)
        {
            if (currentStory == null ||
                currentNodeIndex < 0 ||
                currentNodeIndex >= currentStory.nodes.Length)
            {
                isStoryStarted = false;
                return;
            }

            StoryNode node = currentStory.nodes[currentNodeIndex];

            //节点配了跳转就立即切换剧情，从目标剧情的第一个节点继续
            if (!string.IsNullOrWhiteSpace(node.jumpStoryID))
            {
                jumpCount++;
                if (jumpCount > 32)
                {
                    Debug.LogError($"剧情跳转超过32次，可能存在循环:{node.jumpStoryID}");
                    isStoryStarted = false;
                    return;
                }

                if (!jumpToStory(node.jumpStoryID)) return;
                continue;
            }

            //只在本剧情文件里跳节点
            if (!string.IsNullOrWhiteSpace(node.jumpNodeID))
            {
                jumpCount++;
                if (jumpCount > 32)
                {
                    Debug.LogError($"剧情跳转超过32次，可能存在循环:节点{node.nodeID}跳{node.jumpNodeID}");
                    isStoryStarted = false;
                    return;
                }

                if (!jumpToNodeID(node.jumpNodeID)) return;
                continue;
            }

            //正常写剧情，正文里可以写{变量名}取投骰结果
            string speaker;
            string displayText = resolveNodeText(node, out speaker);

            conversationWrite.WriteConv(speaker, resolvePlaceholders(displayText));
            //没有立绘改动就不切换
            if (!string.IsNullOrWhiteSpace(node.artChanges)) heroChanges.heroChange(node.artChanges);

            //结算数值变化
            applyAdjust(node.adjust);

            //结算金钱增减（要提示的那一行传给物品弹窗一起显示）
            string moneyLine = applyMoney(node.money);

            //结算物品发放
            applyAddItem(node.addItem, moneyLine);

            //最后结算遮罩
            applyMask(node.isMask);

            //本节点配了判定：正文先停在这里，等玩家按回车再投骰判定
            //不然遭遇的描写会和结果正文挤在同一帧，被直接覆盖掉
            if (isCheckUsable(node.check))
            {
                //判定必须有骰值可比
                if (!isRollUsable(node.roll))
                {
                    Debug.LogError($"节点{node.nodeID}配了check却没有配可用的roll，判定跳过");
                    return;
                }

                pendingCheckNode = node;
                return;
            }

            //配了isEnd：正文播完就停住，不再往下读
            if (node.isEnd)
            {
                isStoryStarted = false;
                return;
            }

            //配了条件出边：正文先停在这里，等玩家按回车再按条件选一条走
            //和判定一样，不能当场跳走，不然这段正文会被下一段直接覆盖
            if (node.links != null && node.links.Length > 0)
            {
                pendingLinksNode = node;
                return;
            }

            //没配判定就停在本节点，等玩家回车往下读
            return;
        }
    }

    //扫描剧情目录，建立storyID到剧情文件的表
    private void buildStoryFileTable()
    {
        storyFileTable = new Dictionary<string, string>();

        if (!Directory.Exists(STORY_DIR))
        {
            Debug.LogError($"剧情目录不存在:{STORY_DIR}");
            return;
        }

        //排序保证storyID重复时取到的文件固定
        string[] files = Directory.GetFiles(STORY_DIR, "*.json");
        Array.Sort(files, StringComparer.Ordinal);

        foreach (string file in files)
        {
            StoryFile story = JsonUtility.FromJson<StoryFile>(File.ReadAllText(file));

            //索引文件之类没有节点的JSON直接跳过
            if (story == null || story.nodes == null || story.nodes.Length == 0) continue;
            if (string.IsNullOrWhiteSpace(story.storyID)) continue;

            if (storyFileTable.ContainsKey(story.storyID))
            {
                Debug.LogWarning($"剧情storyID重复:{story.storyID}，已使用{storyFileTable[story.storyID]}，忽略{Path.GetFileName(file)}");
                continue;
            }

            storyFileTable[story.storyID] = Path.GetFileName(file);
        }
    }

    //按storyID切换剧情，从第一个节点开始
    private bool jumpToStory(string storyID)
    {
        if (storyFileTable == null || !storyFileTable.TryGetValue(storyID, out string file))
        {
            Debug.LogError($"剧情跳转失败，找不到storyID:{storyID}");
            isStoryStarted = false;
            return false;
        }

        StoryFile nextStory = jsonReader.ReadStoryJSON($"{STORY_DIR}/{file}");
        if (nextStory == null || nextStory.nodes == null || nextStory.nodes.Length == 0)
        {
            Debug.LogError($"剧情跳转失败，{file}读取失败或没有节点");
            isStoryStarted = false;
            return false;
        }

        currentStory = nextStory;
        currentNodeIndex = 0;
        return true;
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

    //应用剧情节点的金钱增减：正数加钱，负数扣钱
    //返回要给玩家看的那一行（和物品获得合并成一个弹窗），没变化返回空串
    private string applyMoney(int money)
    {
        //没配置就跳过
        if (money == 0) return "";

        if (playerStats == null)
        {
            Debug.LogError("尚未指定playerStats");
            return "";
        }

        if (money > 0)
        {
            playerStats.AddMoney(money);
            Debug.Log($"剧情加钱:{money}，现在 {playerStats.Money}");
            return $"获得了{money}枚金币";
        }

        //扣钱扣不动就不扣，别让剧情因为没钱卡住
        int cost = -money;
        if (!playerStats.TrySpend(cost))
        {
            Debug.LogWarning($"剧情要扣{cost}，但玩家只有{playerStats.Money}，这次扣钱跳过");
            return "";
        }
        Debug.Log($"剧情扣钱:{cost}，现在 {playerStats.Money}");
        return $"花费了{cost}枚金币";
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

        //逐条结算：装备优先，其余把名字换成StatType
        foreach (StoryStatAdjust item in adjust)
        {
            if (item == null) continue;
            //填了equipID就是穿上/替换装备，不再处理数值
            if (!string.IsNullOrWhiteSpace(item.equipID))
            {
                //进背包再穿，背包面板里才有这一行；已经有的不重复放
                if (packageSystem != null && !packageSystem.HasItem(item.equipID))
                {
                    packageSystem.AddEquip(item.equipID);
                }
                if (!playerStats.Equip(item.equipID))
                {
                    Debug.LogWarning($"剧情里穿装备失败:{item.equipID}");
                }
                continue;
            }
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
    //extraLine 是金钱增减要显示的那一行，跟物品合并进同一个提示窗
    private void applyAddItem(StoryItemAdd[] addItem, string extraLine)
    {
        //这次实际放进背包的条目，用于弹窗提示；金钱那行排在前面
        List<string> gotLines = new List<string>();
        if (!string.IsNullOrWhiteSpace(extraLine)) gotLines.Add(extraLine);

        //没配置物品就只处理金钱提示
        if (addItem != null && addItem.Length > 0)
        {
            if (packageSystem == null)
            {
                Debug.LogError("剧情节点配置了addItem，但尚未指定packageSystem");
            }
            else
            {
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
            }
        }

        if (gotLines.Count == 0) return;

        //提示窗没连线就只结算不弹窗
        if (getBoxUI == null)
        {
            Debug.LogWarning("剧情发放了物品/金钱，但尚未指定getBoxUI，提示不会显示");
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

    //按nodeID在当前剧情文件里找节点，找到就切过去
    private bool jumpToNodeID(string nodeIDText)
    {
        if (!int.TryParse(nodeIDText, out int targetNodeID))
        {
            Debug.LogError($"分支跳转失败，jumpNodeID不是数字:{nodeIDText}");
            isStoryStarted = false;
            return false;
        }

        if (currentStory == null || currentStory.nodes == null)
        {
            Debug.LogError("分支跳转失败，当前没有加载剧情");
            isStoryStarted = false;
            return false;
        }

        for (int i = 0; i < currentStory.nodes.Length; i++)
        {
            if (currentStory.nodes[i] == null) continue;
            if (currentStory.nodes[i].nodeID != targetNodeID) continue;

            currentNodeIndex = i;
            return true;
        }

        Debug.LogError($"分支跳转失败，当前剧情里找不到nodeID:{targetNodeID}");
        isStoryStarted = false;
        return false;
    }

    //判定档位的跳转目标：以#开头是本文件里的nodeID，否则当作别的剧情文件
    private bool jumpToCheckTarget(string target)
    {
        if (string.IsNullOrWhiteSpace(target)) return false;

        //"#3"这种写法表示跳本文件的nodeID 3
        if (target[0] == '#') return jumpToNodeID(target.Substring(1).Trim());

        return jumpToStory(target);
    }

    //本节点正文播完后要不要跳走：配了nextStoryID或nextNodeID就跳并返回true
    //跳失败也算处理过，不再往后读下一个节点
    private bool handleNextTarget()
    {
        if (currentStory == null || currentStory.nodes == null) return false;
        if (currentNodeIndex < 0 || currentNodeIndex >= currentStory.nodes.Length) return false;

        StoryNode node = currentStory.nodes[currentNodeIndex];
        if (node == null) return false;

        //跨文件优先
        if (!string.IsNullOrWhiteSpace(node.nextStoryID))
        {
            jumpToStory(node.nextStoryID);
            return true;
        }

        if (!string.IsNullOrWhiteSpace(node.nextNodeID))
        {
            jumpToNodeID(node.nextNodeID);
            return true;
        }

        return false;
    }

    //玩家按回车后，给停在这里的节点投骰并判定，跳到命中档位的目标
    private void resolvePendingCheck()
    {
        StoryNode node = pendingCheckNode;
        pendingCheckNode = null;
        if (node == null || !isCheckUsable(node.check)) return;

        //开始投骰，骰子演出以后接在这里
        int rollValue = 0;
        if (isRollUsable(node.roll)) rollValue = rollDice(node.roll);

        //按固定比例分档，取这一档要跳的目标
        string checkTarget = pickCheckStoryID(node.check, rollValue);
        if (string.IsNullOrWhiteSpace(checkTarget))
        {
            Debug.LogWarning($"节点{node.nodeID}的判定命中了空档位，剧情停在这里");
            return;
        }

        if (!jumpToCheckTarget(checkTarget)) return;
        writeStory();
    }

    //空白对象（JSON 里写了 "roll": {} / "check": {}）当成没配，避免引擎卡在一个什么都判不了的节点上
    private static bool isRollUsable(StoryRoll roll)
    {
        return roll != null && roll.q > 0 && roll.d > 0 && !string.IsNullOrWhiteSpace(roll.ans);
    }

    private static bool isCheckUsable(StoryCheck check)
    {
        if (check == null || string.IsNullOrWhiteSpace(check.against)) return false;
        return !string.IsNullOrWhiteSpace(check.critSuccess) ||
               !string.IsNullOrWhiteSpace(check.success) ||
               !string.IsNullOrWhiteSpace(check.hard) ||
               !string.IsNullOrWhiteSpace(check.fail) ||
               !string.IsNullOrWhiteSpace(check.critFail);
    }

    //玩家按回车后，给停在这里的节点按顺序挑第一条满足条件的出边
    private void resolvePendingLinks()
    {
        StoryNode node = pendingLinksNode;
        pendingLinksNode = null;
        if (node == null || node.links == null) return;

        foreach (StoryLink link in node.links)
        {
            if (link == null) continue;
            if (!isConditionMatched(node, link.condition)) continue;

            if (string.IsNullOrWhiteSpace(link.jumpStoryID) &&
                string.IsNullOrWhiteSpace(link.jumpNodeID))
            {
                Debug.LogError($"节点{node.nodeID}的条件出边没有配跳转目标，跳过这条");
                continue;
            }

            if (!string.IsNullOrWhiteSpace(link.jumpStoryID))
            {
                if (!jumpToStory(link.jumpStoryID)) return;
            }
            else
            {
                if (!jumpToNodeID(link.jumpNodeID)) return;
            }

            writeStory();
            return;
        }

        //一条条件都不满足就停在这里，等作者配一个无条件兜底边
        Debug.LogWarning($"节点{node.nodeID}的条件出边都不满足，剧情停在这里");
        isStoryStarted = false;
    }

    //出边条件：左右两边都能填数值名/投骰变量名/数字，比较符复用compareValue
    private bool isConditionMatched(StoryNode node, StoryCondition condition)
    {
        //不配条件就是无条件边
        if (condition == null) return true;

        //两边都没填也当无条件处理，省得写条件又忘了填
        if (string.IsNullOrWhiteSpace(condition.left) &&
            string.IsNullOrWhiteSpace(condition.right)) return true;

        if (!resolveValue(condition.left, false, out int left))
        {
            Debug.LogWarning($"节点{node.nodeID}的出边条件左边取不到值:{condition.left}");
            return false;
        }

        if (!resolveValue(condition.right, false, out int right))
        {
            Debug.LogWarning($"节点{node.nodeID}的出边条件右边取不到值:{condition.right}");
            return false;
        }

        return compareValue(left, condition.op, right);
    }

    //投骰并把结果记进变量表
    private int rollDice(StoryRoll roll)
    {
        if (string.IsNullOrWhiteSpace(roll.ans))
        {
            Debug.LogError("roll缺少ans，投骰结果没有变量名可用，这次不投");
            return 0;
        }

        if (roll.q <= 0 || roll.d <= 0)
        {
            Debug.LogError($"roll参数不合法:{roll.q}D{roll.d}，个数和面数都要大于0");
            return 0;
        }

        //逐个投，Range的上限是开区间
        int sum = 0;
        for (int i = 0; i < roll.q; i++)
        {
            sum += UnityEngine.Random.Range(1, roll.d + 1);
        }

        rollTable[roll.ans] = sum;
        Debug.Log($"投骰 {roll.q}D{roll.d} = {sum}，记作{roll.ans}");
        return sum;
    }

    //判定分档比例：骰值 / 被比较的值，越小越好，改这四个数就能整体调难度
    private const float TIER_CRIT_SUCCESS = 0.30f; //大成功
    private const float TIER_SUCCESS = 0.45f; //成功
    private const float TIER_HARD = 0.65f; //艰难
    private const float TIER_FAIL = 0.85f; //失败，再往上就是大失败

    //按比例把投骰结果分五档，返回这一档要跳的storyID
    private string pickCheckStoryID(StoryCheck check, int rollValue)
    {
        //被比较的值取玩家「当前」数值（残血时更容易失败），取不到就没法判定
        if (!resolveValue(check.against, false, out int target) || target <= 0)
        {
            Debug.LogError($"判定的被比较值不合法:{check.against}");
            return null;
        }

        float ratio = (float)rollValue / target;

        if (ratio <= TIER_CRIT_SUCCESS) return check.critSuccess;
        if (ratio <= TIER_SUCCESS) return check.success;
        if (ratio <= TIER_HARD) return check.hard;
        if (ratio <= TIER_FAIL) return check.fail;
        return check.critFail;
    }

    //取一个值：先查投骰变量，再当数字读，最后当玩家数值名
    private bool resolveValue(string name, bool useMax, out int value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(name))
        {
            Debug.LogWarning("取值失败：名字为空");
            return false;
        }

        //投骰结果优先
        if (rollTable.TryGetValue(name, out int rollValue))
        {
            value = rollValue;
            return true;
        }

        //数字字面量放在数值名前面，免得被Enum当成枚举序号
        if (int.TryParse(name, out value)) return true;

        //身体档位：body.chest / body.butt，取当前档位数字（0~5）
        if (name.StartsWith("body.", StringComparison.OrdinalIgnoreCase))
        {
            if (playerStats == null)
            {
                Debug.LogError("尚未指定playerStats，身体档位读不到");
                return false;
            }

            if (!tryGetBodyType(name, out StatType bodyType))
            {
                Debug.LogWarning($"身体关键字只支持body.chest/body.butt:{name}");
                return false;
            }

            if (!playerStats.TryGetStat(bodyType, out int bodyLevel, out _)) return false;
            value = bodyLevel;
            return true;
        }

        //玩家数值，HP/MP/SD
        if (Enum.TryParse(name, true, out StatType type))
        {
            if (playerStats == null)
            {
                Debug.LogError("尚未指定playerStats，分支条件读不到玩家数值");
                return false;
            }

            if (!playerStats.TryGetStat(type, out int current, out int max)) return false;

            value = useMax ? max : current;
            return true;
        }

        Debug.LogWarning($"分支条件里既不是投骰变量、也不是数字、也不是数值名:{name}");
        return false;
    }

    //把 body.chest / body.butt 认成身体数值，别的返回false
    private static bool tryGetBodyType(string name, out StatType type)
    {
        type = StatType.Chest;
        if (string.IsNullOrWhiteSpace(name)) return false;

        //两种写法都认：body.chest 和 {body.chest}
        string key = name.Trim().Trim('{', '}').Trim();
        if (key.StartsWith("body.", StringComparison.OrdinalIgnoreCase)) key = key.Substring(5);
        key = key.Trim().ToLowerInvariant();
        if (key == "chest") return true;
        if (key == "butt")
        {
            type = StatType.Butt;
            return true;
        }
        return false;
    }

    //把正文里的关键字换成实际内容：{投骰变量}→骰值，{equip.槽位ID}→该槽位穿着的装备名
    private string resolvePlaceholders(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;

        //投骰变量
        foreach (KeyValuePair<string, int> pair in rollTable)
        {
            text = text.Replace("{" + pair.Key + "}", pair.Value.ToString());
        }

        //装备关键字，例如 {equip.hand.weapon}
        if (text.Contains("{equip.") && playerStats != null && packageSystem != null)
        {
            text = Regex.Replace(text, @"\{equip\.([^{}\s]+)\}", match =>
            {
                string slotID = match.Groups[1].Value.Trim();
                string equipID = playerStats.GetEquipped(slotID);
                if (string.IsNullOrEmpty(equipID))
                {
                    //空槽位不猜，把关键字原样留着，方便作者发现写错或没穿
                    Debug.LogWarning($"正文关键字{ match.Value }对应的槽位没有穿装备，已原样保留");
                    return match.Value;
                }

                string displayName = packageSystem.GetDisplayName(equipID);
                return string.IsNullOrEmpty(displayName) ? equipID : displayName;
            });
        }

        //身体档位关键字：{body.chest} / {body.butt} 换成当前档位的词，例如「小巧的」
        if (text.Contains("{body.") && playerStats != null)
        {
            text = Regex.Replace(text, @"\{body\.([^{}\s]+)\}", match =>
            {
                if (!tryGetBodyType(match.Groups[1].Value, out StatType bodyType))
                {
                    Debug.LogWarning($"正文关键字{match.Value}不认识，只支持body.chest/body.butt，已原样保留");
                    return match.Value;
                }

                string bodyLabel = playerStats.GetBodyLabel(bodyType);
                if (string.IsNullOrEmpty(bodyLabel))
                {
                    Debug.LogWarning($"正文关键字{match.Value}取不到身体档位，已原样保留");
                    return match.Value;
                }

                return bodyLabel;
            });
        }

        //金钱关键字：{gold} 换成当前持有的金币数
        if (text.Contains("{gold}") && playerStats != null)
        {
            text = text.Replace("{gold}", playerStats.Money.ToString());
        }

        return text;
    }

    void Start()
    {
        startStory();
    }

    void Update()
    {
        if (!isStoryStarted) return;
        if (Keyboard.current == null) return;

        //弹窗还占着时，这一下输入交给弹窗，不推进剧情
        if (getBoxUI != null && getBoxUI.IsBlockingInput) return;

        //回车推进到下一个节点
        if (Keyboard.current.enterKey.wasPressedThisFrame)
        {
            //正文已经写完、还在等判定的节点：这一下回车用来投骰
            if (pendingCheckNode != null)
            {
                resolvePendingCheck();
                return;
            }

            //正文已经写完、还在等条件出边的节点：这一下回车用来按条件选路
            if (pendingLinksNode != null)
            {
                resolvePendingLinks();
                return;
            }

            //本节点配了播完后的跳转，就先跳过去，不再顺次读下一个节点
            if (handleNextTarget())
            {
                if (isStoryStarted) writeStory();
                return;
            }

            currentNodeIndex++;
            writeStory();
        }
    }
}
