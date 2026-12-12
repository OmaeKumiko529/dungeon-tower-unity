
using UnityEngine;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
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

    [Header("装备库（装备条件的槽位判断用）")]
    [SerializeField] private equipLibrary equipLibrary;

    [Header("背包")]
    [SerializeField] private packageSystem packageSystem;

    [Header("获得物品提示")]
    [SerializeField] private getBoxUI getBoxUI;

    [Header("选项面板")]
    [SerializeField] private optionsUI optionsUI;

    [Header("NPC数值")]
    [SerializeField] private npcSystem npcSystem;

    [Header("抽牌动画")]
    public drawCard drawCard; //抽牌动画组件，场景里没有会在 Start 自动创建

    //当前加载的剧情
    private StoryFile currentStory;

    //storyID -> 剧情文件名，用于节点跳转
    private Dictionary<string, string> storyFileTable;

    //投骰结果表：变量名 -> 数值，剧情重启时清空，正文里用{变量名}取
    private readonly Dictionary<string, int> rollTable = new();

    //flag表：flagID -> 是否开启。开局按 flagLibrary.json 全部注册成false，节点进入时读写
    private readonly Dictionary<string, bool> flagTable = new();

    //flag登记表里的全部flagID（用来提示没登记的写法，flagID要求全局唯一）
    private readonly HashSet<string> flagLibrary = new();

    //语料库：corpusID -> 候选文本，正文里 {corpus.corpusID} 随机取一条
    private readonly Dictionary<string, string[]> corpusTable = new();

    //正文内联条件 {条件}["文本"] 的解析缓存：条件串 -> 解析结果，剧情重启时清空
    private readonly Dictionary<string, storyConditionExpr> condExprCache = new();

    //解析失败过的条件串，避免同一段正文反复报同一条警告
    private readonly HashSet<string> badCondExpr = new();

    //内联条件的取值入口，第一次用到时创建
    private storyConditionExpr.IValueSource condSource;

    //当前显示的节点索引
    private int currentNodeIndex = 0;

    //正文已经写出来、正等着玩家按回车投骰判定的节点，null表示没有待判定
    private StoryNode pendingCheckNode;

    //正文已经写出来、正等着玩家按回车挑条件出边的节点，null表示没有待选条件
    private StoryNode pendingLinksNode;

    //正文已经写出来、正等着玩家按回车弹出选项的节点，null表示没有待选
    private StoryNode pendingOptionsNode;

    //正文已经写出来、正等着玩家按回车抽牌的节点，null表示没有待抽牌
    private StoryNode pendingDrawNode;

    //抽牌动画已经请求播放，等它播完再继续剧情
    private bool drawStarted;

    //最近一次抽牌的结果，正文里用{card}/{card.N}/{card.count}取
    private drawResult lastDrawResult;

    //剧情是否已经开始
    private bool isStoryStarted = false;

    //调试面板用：真正显示过的节点历史（storyID+nodeID），支持回退/前进
    private struct DebugNodeRef
    {
        public string storyID;
        public int nodeID;
    }

    private readonly List<DebugNodeRef> debugHistory = new();
    private int debugHistoryIndex = -1;
    private bool debugHistoryNavigating;

    //读档恢复节点/flag时压住节点副作用（调整、金钱、物品、立绘、遮罩），避免重复结算
    private bool suppressNodeSideEffects;

    //节点真正显示后触发（存档用）：参数为 storyID、nodeID
    public event Action<string, int> NodeShown;

    //当前剧情ID（存档用；未开始时为空）
    public string CurrentStoryID => currentStory != null ? currentStory.storyID : null;

    //当前显示节点ID（存档用；越界返回-1）
    public int CurrentNodeID
    {
        get
        {
            if (currentStory == null || currentStory.nodes == null) return -1;
            if (currentNodeIndex < 0 || currentNodeIndex >= currentStory.nodes.Length) return -1;
            return currentStory.nodes[currentNodeIndex].nodeID;
        }
    }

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

        //开局统一注册flag与语料：flag全部先置false，读不到没写入过的flag时也不会是null
        loadRuntimeTables();

        //开局把所有剧情文件里的跳转目标校验一遍，配错了这里就能看到
        validateJumpTargets();

        //读索引
        IndexFile index = JsonUtility.FromJson<IndexFile>(indexJson.text);
        if (index == null || string.IsNullOrWhiteSpace(index.story))
        {
            Debug.LogError("剧情索引错误或缺少story字段");
            return;
        }

        //读剧情（索引文件名固定，打包后也读持久化目录里同名文件）
        currentStory = jsonReader.ReadStoryJSON($"{corpusDirPath()}/{index.story}");
        if (currentStory == null ||
            currentStory.nodes == null ||
            currentStory.nodes.Length == 0)
        {
            Debug.LogError($"{index.story}剧情读取失败或剧情没有节点");
            return;
        }

        //初始化剧情状态，投骰变量表每次从头开始
        rollTable.Clear();
        condExprCache.Clear();
        badCondExpr.Clear();
        debugHistory.Clear();
        debugHistoryIndex = -1;
        pendingCheckNode = null;
        pendingLinksNode = null;
        pendingOptionsNode = null;
        pendingDrawNode = null;
        drawStarted = false;
        lastDrawResult = null;
        currentNodeIndex = 0;
        isStoryStarted = true;
        //重开剧情时把选项面板无动画收掉，避免留着上一轮的选择
        if (optionsUI != null) optionsUI.HideImmediate();
        writeStory();
    }

    //================== 调试面板接口（storyDebugger 用） ==================

    //当前显示的节点，形如 home:9；没有在播剧情时返回空串
    public string DebugCurrentRef
    {
        get
        {
            if (currentStory == null || currentStory.nodes == null ||
                currentNodeIndex < 0 || currentNodeIndex >= currentStory.nodes.Length)
            {
                return "";
            }
            return $"{currentStory.storyID}:{currentStory.nodes[currentNodeIndex].nodeID}";
        }
    }

    public bool DebugCanGoBack
    {
        get { return debugHistoryIndex > 0; }
    }

    public bool DebugCanGoForward
    {
        get { return debugHistoryIndex >= 0 && debugHistoryIndex < debugHistory.Count - 1; }
    }

    //跳转，refText 写成 storyID:nodeID；只写 nodeID 时在当前剧情里跳
    public bool DebugJump(string refText)
    {
        if (string.IsNullOrWhiteSpace(refText))
        {
            Debug.LogWarning("调试跳转：输入为空，格式 storyID:nodeID");
            return false;
        }

        string text = refText.Trim();
        int colon = text.IndexOf(':');
        string storyID = colon < 0 ? "" : text.Substring(0, colon).Trim();
        string nodeText = (colon < 0 ? text : text.Substring(colon + 1)).Trim();
        if (!int.TryParse(nodeText, out int nodeID))
        {
            Debug.LogError($"调试跳转：{refText} 格式错误，应写成 storyID:nodeID，例如 hotel:0");
            return false;
        }

        return debugJumpTo(storyID, nodeID);
    }

    //回退到历史里的上一个节点（不还原已经结算过的数值/flag，只是重新显示）
    public void DebugGoBack()
    {
        if (!DebugCanGoBack) return;
        int targetIndex = debugHistoryIndex - 1;
        DebugNodeRef target = debugHistory[targetIndex];
        debugHistoryNavigating = true;
        bool ok = debugJumpTo(target.storyID, target.nodeID);
        debugHistoryNavigating = false;
        if (ok) debugHistoryIndex = targetIndex;
    }

    //回退之后再前进
    public void DebugGoForward()
    {
        if (!DebugCanGoForward) return;
        int targetIndex = debugHistoryIndex + 1;
        DebugNodeRef target = debugHistory[targetIndex];
        debugHistoryNavigating = true;
        bool ok = debugJumpTo(target.storyID, target.nodeID);
        debugHistoryNavigating = false;
        if (ok) debugHistoryIndex = targetIndex;
    }

    //回退/前进不记录历史，避免来回跳时把历史撑爆
    private void recordDebugHistory(StoryNode node)
    {
        if (debugHistoryNavigating) return;

        //从中间回退后再往前走新节点：丢掉原来的“前进”部分
        if (debugHistoryIndex >= 0 && debugHistoryIndex < debugHistory.Count - 1)
        {
            debugHistory.RemoveRange(debugHistoryIndex + 1, debugHistory.Count - debugHistoryIndex - 1);
        }

        debugHistory.Add(new DebugNodeRef
        {
            storyID = currentStory != null ? currentStory.storyID : "",
            nodeID = node.nodeID,
        });
        if (debugHistory.Count > 200) debugHistory.RemoveAt(0);
        debugHistoryIndex = debugHistory.Count - 1;
    }

    //调试跳转：读目标剧情，按 nodeID 找到下标，清掉待处理状态后重新写正文
    private bool debugJumpTo(string storyID, int nodeID)
    {
        if (jsonReader == null)
        {
            Debug.LogError("调试跳转失败：storyEngine.jsonReader 还没有指定");
            return false;
        }

        if (storyFileTable == null || storyFileTable.Count == 0) buildStoryFileTable();

        if (string.IsNullOrWhiteSpace(storyID) && currentStory != null) storyID = currentStory.storyID;
        if (string.IsNullOrWhiteSpace(storyID) || storyFileTable == null ||
            !storyFileTable.TryGetValue(storyID, out string file))
        {
            Debug.LogError($"调试跳转失败：找不到 storyID={storyID}");
            return false;
        }

        StoryFile previousStory = currentStory;
        int previousIndex = currentNodeIndex;

        StoryFile nextStory = jsonReader.ReadStoryJSON($"{corpusDirPath()}/{file}");
        if (nextStory == null || nextStory.nodes == null || nextStory.nodes.Length == 0)
        {
            Debug.LogError($"调试跳转失败：{file} 读取失败或没有节点");
            return false;
        }

        currentStory = nextStory;
        int index = findNodeIndex(nodeID);
        if (index < 0)
        {
            //目标不存在，恢复原来的剧情/节点，避免卡在半路
            currentStory = previousStory;
            currentNodeIndex = previousIndex;
            Debug.LogError($"调试跳转失败：{storyID} 里没有 nodeID={nodeID}");
            return false;
        }
        currentNodeIndex = index;

        //清掉上一节点的待处理状态，避免跳过去之后接上旧的判定/选项/抽牌
        pendingCheckNode = null;
        pendingLinksNode = null;
        pendingOptionsNode = null;
        pendingDrawNode = null;
        drawStarted = false;
        lastDrawResult = null;
        if (optionsUI != null) optionsUI.HideImmediate();

        isStoryStarted = true;
        writeStory();
        return true;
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

            //节点配了跳转就立即切走，目标可以是本文件的nodeID，也可以写成 "home:7" 跨剧情
            //jumpNodeID 优先于 jumpStoryID，两个都配时只认 jumpNodeID
            string jumpTarget = null;
            if (!string.IsNullOrWhiteSpace(node.jumpNodeID))
            {
                jumpTarget = node.jumpNodeID;
                if (!string.IsNullOrWhiteSpace(node.jumpStoryID))
                {
                    Debug.LogWarning($"节点{node.nodeID}同时配了jumpStoryID和jumpNodeID，按jumpNodeID跳:{node.jumpNodeID}");
                }
            }
            else if (!string.IsNullOrWhiteSpace(node.jumpStoryID))
            {
                jumpTarget = node.jumpStoryID;
            }

            if (jumpTarget != null)
            {
                jumpCount++;
                if (!isJumpWithinLimit(jumpCount, $"节点{node.nodeID}跳{jumpTarget}")) return;
                if (!jumpToNodeRef(jumpTarget)) return;
                continue;
            }

            //调试面板：记录真正显示出来的节点，供回退/前进
            recordDebugHistory(node);

            //进入节点先结算flag：本节点的条件判定和正文都能读到最新值
            applyNodeFlags(node);

            //正文里的{变量名}必须在显示前就有值，所以节点配了可用roll就先投骰；
            //本节点的判定复用这一次骰值（判定要等玩家按回车才结算，不能等到那时才投）
            if (isRollUsable(node.roll))
            {
                //读档恢复时复用存档里的骰值，保证正文数字和判定结果不变
                if (!suppressNodeSideEffects || !rollTable.ContainsKey(node.roll.ans))
                {
                    int rollValue = rollDice(node.roll);
                    //纯投骰节点（没有五档判定）也把骰值亮给玩家，避免正文里的数字来得没头没脑
                    if (!isCheckUsable(node.check)) checkFeedbackUI.ShowRoll(node.roll, rollValue);
                }
            }

            //正常写剧情，正文里可以写{变量名}取投骰结果
            string speaker;
            string displayText = resolveNodeText(node, out speaker);

            conversationWrite.WriteConv(speaker, resolvePlaceholders(displayText));

            //读档恢复节点时只把正文切回来，不重复触发立绘/数值/物品/遮罩结算
            if (!suppressNodeSideEffects)
            {
                //没有立绘改动就不切换
                if (!string.IsNullOrWhiteSpace(node.artChanges)) heroChanges.heroChange(node.artChanges);

                //结算调整：配了调整条件时全部满足才结算，否则数值/金钱/物品/NPC 一起跳过
                if (isAdjustConditionMatched(node))
                {
                    //结算数值变化
                    applyAdjust(node.adjust);

                    //结算金钱增减、物品发放、NPC数值变化：要提示的条目合并进同一个获得弹窗
                    List<string> gotLines = new List<string>();
                    string moneyLine = applyMoney(node.money);
                    if (!string.IsNullOrWhiteSpace(moneyLine)) gotLines.Add(moneyLine);
                    applyAddItem(node.addItem, gotLines);
                    applyNpcAdjust(node.npcAdjust, gotLines);
                    showGotLines(gotLines);
                }

                //最后结算遮罩
                applyMask(node.isMask);
            }

            //节点已真正显示：通知存档模块（跳转节点不会记进度）
            NodeShown?.Invoke(currentStory.storyID, node.nodeID);

            //抽牌节点：正文播完后等回车触发抽牌动画
            //抽牌优先级高于选项/判定/条件出边/isEnd，抽完由finishPendingDraw决定停不停
            if (node.drawCard)
            {
                pendingDrawNode = node;
                return;
            }

            //本节点配了选项：正文先停在这里，等玩家按回车再弹出选项
            //不然选项面板会盖住这段正文
            if (node.options != null && node.options.Length > 0)
            {
                if (optionsUI == null)
                {
                    Debug.LogError($"节点{node.nodeID}配了选项，但storyEngine.optionsUI还没有在Inspector里指定，选项跳过");
                }
                else
                {
                    pendingOptionsNode = node;
                    return;
                }
            }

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

        string dir = corpusDirPath();
        if (!Directory.Exists(dir))
        {
            Debug.LogError($"剧情目录不存在:{dir}");
            return;
        }

        //排序保证storyID重复时取到的文件固定
        string[] files = Directory.GetFiles(dir, "*.json");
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

        return switchToStoryFile(storyID, file);
    }

    //读一个剧情文件并切过去，停在它的第一个节点
    //「第一个节点」按nodeID 0定位，不是取数组下标0：房间剧情这类nodeID乱序排过的文件，下标0不一定是nodeID 0
    private bool switchToStoryFile(string storyID, string file)
    {
        StoryFile nextStory = jsonReader.ReadStoryJSON($"{corpusDirPath()}/{file}");
        if (nextStory == null || nextStory.nodes == null || nextStory.nodes.Length == 0)
        {
            Debug.LogError($"剧情跳转失败，{file}读取失败或没有节点");
            isStoryStarted = false;
            return false;
        }

        currentStory = nextStory;
        currentNodeIndex = findNodeIndex(0);

        //没有nodeID 0就从头读，行为和老版本一致
        if (currentNodeIndex < 0)
        {
            Debug.LogWarning($"剧情{storyID}里没有nodeID 0，从文件里的第一个节点开始");
            currentNodeIndex = 0;
        }
        return true;
    }

    //当前剧情里按nodeID找节点下标，找不到返回-1
    private int findNodeIndex(int nodeID)
    {
        if (currentStory == null || currentStory.nodes == null) return -1;

        for (int i = 0; i < currentStory.nodes.Length; i++)
        {
            if (currentStory.nodes[i] == null) continue;
            if (currentStory.nodes[i].nodeID == nodeID) return i;
        }

        return -1;
    }

    //跨文件的nodeID分隔符：写成 "storyID:nodeID"，例如 "home:7"
    //本文件的节点直接写 "7"（老写法），也可以写 "#7"
    private const char NODE_REF_SEPARATOR = ':';

    //解析节点引用，返回要跳的剧情文件名；nodeID交给参数带回去
    //storyID返回null表示跳本文件
    //  "7"       → 本文件 nodeID 7
    //  "#7"      → 同上
    //  "home:7"  → storyID为home的剧情里nodeID 7
    //  "home"    → storyID为home的剧情的第一个节点（nodeID 0），兼容老的nextStoryID/jumpStoryID
    private bool resolveNodeRef(string text, out string storyID, out int nodeID)
    {
        storyID = null;
        nodeID = -1;

        if (string.IsNullOrWhiteSpace(text))
        {
            Debug.LogError("节点引用为空");
            return false;
        }

        string target = text.Trim();
        int split = target.IndexOf(NODE_REF_SEPARATOR);

        //没有冒号：本文件节点（可带#），或者只写了storyID
        if (split < 0)
        {
            string body = target.TrimStart('#').Trim();
            if (isNodeIDText(body))
            {
                nodeID = int.Parse(body);
                return true;
            }

            storyID = body;
            nodeID = 0;
            return true;
        }

        //有冒号：前面是storyID，后面是nodeID
        string storyPart = target.Substring(0, split).Trim();
        string nodePart = target.Substring(split + 1).Trim().TrimStart('#').Trim();
        if (string.IsNullOrWhiteSpace(storyPart) || !isNodeIDText(nodePart))
        {
            Debug.LogError($"节点引用格式错误:{target}（跨文件要写成 storyID:nodeID，例如 home:7）");
            return false;
        }

        storyID = storyPart;
        nodeID = int.Parse(nodePart);
        return true;
    }

    //是不是能直接当nodeID读的数字（可带#）
    private static bool isNodeIDText(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        return int.TryParse(text.Trim().TrimStart('#').Trim(), out _);
    }

    //按节点引用跳转：本文件就换下标，跨文件就换剧情文件再定位节点
    //所有出口（进入节点跳转/正文播完/判定档位/条件出边/选项）都走这里
    private bool jumpToNodeRef(string text)
    {
        string storyID;
        int nodeID;
        if (!resolveNodeRef(text, out storyID, out nodeID))
        {
            isStoryStarted = false;
            return false;
        }

        //本文件：直接换下标
        if (string.IsNullOrEmpty(storyID))
        {
            return jumpToNodeID(nodeID.ToString());
        }

        //跨文件：先切文件，再在新文件里找nodeID
        if (storyFileTable == null || !storyFileTable.TryGetValue(storyID, out string file))
        {
            Debug.LogError($"剧情跳转失败，找不到storyID:{storyID}（跳转目标:{text}）");
            isStoryStarted = false;
            return false;
        }

        if (!switchToStoryFile(storyID, file)) return false;

        if (nodeID == 0 && findNodeIndex(0) < 0) return true;

        int index = findNodeIndex(nodeID);
        if (index < 0)
        {
            Debug.LogError($"剧情跳转失败，剧情{storyID}里找不到nodeID:{nodeID}（跳转目标:{text}）");
            isStoryStarted = false;
            return false;
        }

        currentNodeIndex = index;
        return true;
    }

    //跳转前的循环次数检查：节点靠跳转串起来时，配错会原地打转
    private bool isJumpWithinLimit(int jumpCount, string what)
    {
        if (jumpCount <= 32) return true;

        Debug.LogError($"剧情跳转超过32次，可能存在循环:{what}");
        isStoryStarted = false;
        return false;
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

        //逐条结算：装备优先，其余按数值ID统一交给 playerStats（诱惑值也走这条管线）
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

            //未登记的数值ID由 playerStats 内部警告并跳过，这里不再重复刷日志
            playerStats.Adjust(item.stat, item.value, item.min);
        }
    }

    //应用剧情节点的物品发放：把实际放进背包的条目追加到 gotLines
    private void applyAddItem(StoryItemAdd[] addItem, List<string> gotLines)
    {
        //没配置物品就跳过
        if (addItem == null || addItem.Length == 0) return;

        if (packageSystem == null)
        {
            Debug.LogError("剧情节点配置了addItem，但尚未指定packageSystem");
            return;
        }

        foreach (StoryItemAdd item in addItem)
        {
            if (item == null) continue;
            if (string.IsNullOrWhiteSpace(item.id))
            {
                Debug.LogWarning("剧情addItem里有一条记录没有id");
                continue;
            }

            //可选flag条件：不满足就静默跳过这一条（flag留空=无条件发放）
            if (!isAddItemEnabled(item)) continue;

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

    //addItem 的可选flag条件：flag 留空=无条件发放；flagNot=false 要求flag为true，true 要求flag为false
    private bool isAddItemEnabled(StoryItemAdd item)
    {
        if (item == null || string.IsNullOrWhiteSpace(item.flag)) return true;

        if (!tryGetFlag(item.flag, out bool flagOn))
        {
            Debug.LogWarning($"剧情addItem里{item.id}的flag没有在flagLibrary.json里登记:{item.flag}，这条不发放");
            return false;
        }

        return flagOn != item.flagNot;
    }

    //应用剧情节点的NPC数值变化：把实际变化的条目追加到 gotLines
    private void applyNpcAdjust(StoryNpcAdjust[] npcAdjust, List<string> gotLines)
    {
        //没配置就跳过
        if (npcAdjust == null || npcAdjust.Length == 0) return;

        if (npcSystem == null)
        {
            Debug.LogError("剧情节点配置了npcAdjust，但尚未指定npcSystem");
            return;
        }

        foreach (StoryNpcAdjust item in npcAdjust)
        {
            if (item == null) continue;
            if (string.IsNullOrWhiteSpace(item.npcID) || string.IsNullOrWhiteSpace(item.valueID))
            {
                Debug.LogWarning("剧情npcAdjust里有一条记录缺少npcID或valueID");
                continue;
            }

            //增减量为0或已经顶到0/100时没有实际变化，不弹提示
            if (!npcSystem.Adjust(item.npcID, item.valueID, item.value, out int before, out int after)) continue;

            string npcName = npcSystem.GetNpcName(item.npcID);
            string valueName = npcSystem.GetValueName(item.npcID, item.valueID);
            gotLines.Add($"{npcName} · {valueName} {(after > before ? "+" : "")}{after - before}（{before} → {after}）");
        }
    }

    //把这次要提示的条目合并进获得物品弹窗
    private void showGotLines(List<string> gotLines)
    {
        if (gotLines == null || gotLines.Count == 0) return;

        //提示窗没连线就只结算不弹窗
        if (getBoxUI == null)
        {
            Debug.LogWarning("剧情发放了物品/金钱/NPC数值变化，但尚未指定getBoxUI，提示不会显示");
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

        //装备条件：stat 填槽位ID，equipID 填装备ID
        if (!string.IsNullOrWhiteSpace(condition.equipID)) return isEquipConditionMatched(condition);

        //flag条件：stat 填 flag.flagID，左值 true=1 / false=0
        if (isFlagName(condition.stat))
        {
            if (!tryGetFlag(condition.stat, out bool flagOn))
            {
                Debug.LogWarning($"文本条件里的flag没有在flagLibrary.json里登记:{condition.stat}");
                return false;
            }

            return compareValue(flagOn ? 1 : 0, condition.op, condition.value);
        }

        //装备词条：stat 填 effect.<槽位ID>.<词条ID>，带该词条=1，否则=0
        if (tryGetEquipEffectValue(condition.stat, out int effectValue))
        {
            return compareValue(effectValue, condition.op, condition.value);
        }

        //数值条件：stat 填数值ID（HP/Lust/Temptation...），也认 .max / % 后缀
        bool useMax = condition.useMax;
        bool percent = condition.percent;
        string statID = condition.stat;
        if (!string.IsNullOrWhiteSpace(statID))
        {
            string key = statID.Trim();
            if (key.EndsWith(".max", StringComparison.OrdinalIgnoreCase)) useMax = true;
            else if (key.EndsWith("%", StringComparison.Ordinal)) percent = true;
            statID = stripValueSuffix(key);
        }

        if (playerStats.TryGetStat(statID, out int current, out int max))
        {
            //默认比当前值，可选比上限
            int left = useMax ? max : current;
            if (percent)
            {
                if (max <= 0) return false;
                left = Mathf.RoundToInt(current * 100f / max);
            }

            return compareValue(left, condition.op, condition.value);
        }

        //不是数值名，可能是只写了槽位ID（想判断该部位有没有穿装备）
        if (isSlotID(condition.stat))
        {
            return compareValue(string.IsNullOrWhiteSpace(playerStats.GetEquipped(condition.stat)) ? 0 : 1,
                condition.op, condition.value);
        }

        Debug.LogWarning($"文本条件里未配置的数值类型:{condition.stat}");
        return false;
    }

    //装备条件：stat 是槽位ID，equipID 是装备ID
    //左值固定为 1（该槽位穿的是这件）/ 0（不是这件或没穿），再交给 compareValue 比 value
    private bool isEquipConditionMatched(StoryTextCondition condition)
    {
        if (string.IsNullOrWhiteSpace(condition.stat))
        {
            Debug.LogError($"文本条件填了equipID={condition.equipID}，但stat没填槽位ID");
            return false;
        }

        if (playerStats == null)
        {
            Debug.LogError("尚未指定playerStats，装备条件无法判定");
            return false;
        }

        string equipped = playerStats.GetEquipped(condition.stat);
        if (string.IsNullOrWhiteSpace(equipped)) return compareValue(0, condition.op, condition.value);

        bool worn = string.Equals(equipped, condition.equipID, StringComparison.OrdinalIgnoreCase);
        return compareValue(worn ? 1 : 0, condition.op, condition.value);
    }

    //是不是装备库里的槽位ID（把只填了槽位名的条件认成「该部位有没有穿装备」）
    //GetSlot 遇到未知ID会报错，这里只做静默查询，避免正常写法被刷错误日志
    private bool isSlotID(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || equipLibrary == null) return false;
        return equipLibrary.HasSlot(name.Trim());
    }

    //装备词条条件：effect.<槽位ID>.<词条ID>，当前槽位装备带该词条=1，否则=0
    //写错槽位/词条只警告并按不满足处理，避免整个条件变成「求值失败」把原文留在正文里
    private bool tryGetEquipEffectValue(string name, out int value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(name)) return false;

        string key = name.Trim();
        if (!key.StartsWith(EQUIP_EFFECT_PREFIX, StringComparison.OrdinalIgnoreCase)) return false;

        string rest = key.Substring(EQUIP_EFFECT_PREFIX.Length).Trim();
        int split = rest.LastIndexOf('.');
        if (split <= 0 || split >= rest.Length - 1)
        {
            Debug.LogWarning($"装备词条条件写法不完整，应为 effect.<槽位ID>.<词条ID>:{key}");
            return true;
        }

        string slotID = rest.Substring(0, split).Trim();
        string effectID = rest.Substring(split + 1).Trim();

        if (equipLibrary == null || playerStats == null)
        {
            Debug.LogError($"装备词条条件读不到装备库/玩家数值:{key}");
            return true;
        }

        if (!equipLibrary.HasSlot(slotID))
        {
            Debug.LogWarning($"装备词条条件里的槽位没有在equipLibrary.json里登记:{slotID}（{key}）");
            return true;
        }

        if (!equipLibrary.HasEffectID(effectID))
        {
            Debug.LogWarning($"装备词条条件里的词条没有在equipLibrary.json里登记:{effectID}（{key}）");
            return true;
        }

        value = playerStats.HasEquippedEffect(slotID, effectID) ? 1 : 0;
        return true;
    }

    //装备词条条件前缀：正文/分支条件里写 effect.<槽位ID>.<词条ID>
    private const string EQUIP_EFFECT_PREFIX = "effect.";

    //flag 关键字前缀：stat / 分支条件里写 flag.flagID，正文里不做替换
    private const string FLAG_PREFIX = "flag.";

    //名字是不是flag关键字（flag.xxx）
    private static bool isFlagName(string name)
    {
        return !string.IsNullOrWhiteSpace(name) &&
               name.Trim().StartsWith(FLAG_PREFIX, StringComparison.OrdinalIgnoreCase);
    }

    //读一个flag：名字可以写成 flag.xxx，也可以写裸的flagID
    private bool tryGetFlag(string name, out bool value)
    {
        value = false;
        if (string.IsNullOrWhiteSpace(name)) return false;

        string key = name.Trim();
        if (key.StartsWith(FLAG_PREFIX, StringComparison.OrdinalIgnoreCase))
        {
            key = key.Substring(FLAG_PREFIX.Length).Trim();
        }

        return flagTable.TryGetValue(key, out value);
    }

    //节点进入时结算 setFlags / clearFlags
    private void applyNodeFlags(StoryNode node)
    {
        applyFlagList(node.setFlags, true);
        applyFlagList(node.clearFlags, false);
    }

    private void applyFlagList(string[] list, bool value)
    {
        if (list == null) return;

        foreach (string raw in list)
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            string flagID = raw.Trim();
            if (!flagLibrary.Contains(flagID))
            {
                Debug.LogWarning($"节点里的flag没有在flagLibrary.json里登记:{flagID}（照样能用，但建议登记，开局注册才能保证读到false）");
            }

            flagTable[flagID] = value;
        }
    }

    //flag登记表的路径：编辑器里读源文件；打包后从 StreamingAssets 解包/直读
    private string flagLibraryPath()
    {
        return StoryDataBootstrap.ResolveFlagLibraryPath();
    }

    //剧情/语料目录：编辑器里读源目录；打包后从 StreamingAssets 解包到持久化目录再读
    private string corpusDirPath()
    {
        return StoryDataBootstrap.ResolveStoryDir();
    }

    //打包后的运行时数据目录（解包后的剧情 json 落在这里）
    private string persistentDataPath()
    {
        return $"{Application.persistentDataPath}{Path.DirectorySeparatorChar}StoryEngine";
    }

    //开局注册flag：flagLibrary.json 里的flag全部先置false
    private void loadFlagLibrary()
    {
        flagTable.Clear();
        flagLibrary.Clear();

        string path = flagLibraryPath();
        if (!File.Exists(path))
        {
            Debug.LogWarning($"没有找到flag登记表{path}，flag会在第一次写入时才出现（读没写过的flag会取不到）");
            return;
        }

        StoryFlagFile library;
        try
        {
            library = JsonUtility.FromJson<StoryFlagFile>(File.ReadAllText(path));
        }
        catch (Exception e)
        {
            Debug.LogError($"解析flag登记表失败{path}:{e.Message}");
            return;
        }

        if (library == null || library.flags == null) return;

        foreach (StoryFlag flag in library.flags)
        {
            if (flag == null || string.IsNullOrWhiteSpace(flag.flagID)) continue;
            string flagID = flag.flagID.Trim();
            if (!flagLibrary.Add(flagID))
            {
                Debug.LogWarning($"flag登记表里有重名flag:{flagID}（flagID要求全局唯一）");
                continue;
            }

            flagTable[flagID] = false;
        }
    }

    //扫描剧情目录里的语料文件（结构 {"corpusID":"...","corpus":["...",...]}）
    private void loadCorpusTable()
    {
        corpusTable.Clear();
        string dir = corpusDirPath();
        if (!Directory.Exists(dir)) return;

        string[] files = Directory.GetFiles(dir, "*.json");
        Array.Sort(files, StringComparer.Ordinal);

        foreach (string file in files)
        {
            StoryCorpus corpus;
            try
            {
                corpus = JsonUtility.FromJson<StoryCorpus>(File.ReadAllText(file));
            }
            catch (Exception)
            {
                //剧情/flag登记表等其它 JSON 解析出空对象，这里直接跳过
                continue;
            }

            if (corpus == null || string.IsNullOrWhiteSpace(corpus.corpusID) ||
                corpus.corpus == null || corpus.corpus.Length == 0) continue;

            string corpusID = corpus.corpusID.Trim();
            if (corpusTable.ContainsKey(corpusID))
            {
                Debug.LogWarning($"语料ID重复:{corpusID}（{Path.GetFileName(file)}），保留先读到的");
                continue;
            }

            corpusTable[corpusID] = corpus.corpus;
        }
    }

    //开局和F5热更都要重读的几张表：flag登记表、语料、storyID到文件
    private void loadRuntimeTables()
    {
        buildStoryFileTable();
        loadFlagLibrary();
        loadCorpusTable();
    }

    //把剧情里所有跳转目标过一遍，看storyID和nodeID是否都存在
    //开局和F5热更时各跑一次：配错了在这里一次报出来，不用等玩家玩到那一步才发现
    private void validateJumpTargets()
    {
        if (jsonReader == null || storyFileTable == null || storyFileTable.Count == 0) return;

        int errorCount = 0;
        foreach (KeyValuePair<string, string> pair in storyFileTable)
        {
            StoryFile story = jsonReader.ReadStoryJSON($"{corpusDirPath()}/{pair.Value}");
            if (story == null || story.nodes == null) continue;

            string where = $"剧情{story.storyID}（{pair.Value}）";
            foreach (StoryNode node in story.nodes)
            {
                if (node == null) continue;

                string jumpTarget = null;
                if (!string.IsNullOrWhiteSpace(node.jumpNodeID)) jumpTarget = node.jumpNodeID;
                else if (!string.IsNullOrWhiteSpace(node.jumpStoryID)) jumpTarget = node.jumpStoryID;
                if (jumpTarget != null && !tryCheckJumpTarget(where, node.nodeID, jumpTarget)) errorCount++;

                string nextTarget = null;
                if (!string.IsNullOrWhiteSpace(node.nextNodeID)) nextTarget = node.nextNodeID;
                else if (!string.IsNullOrWhiteSpace(node.nextStoryID)) nextTarget = node.nextStoryID;
                if (nextTarget != null && !tryCheckJumpTarget(where, node.nodeID, nextTarget)) errorCount++;

                if (node.links != null)
                {
                    foreach (StoryLink link in node.links)
                    {
                        if (link == null) continue;

                        string linkTarget = null;
                        if (!string.IsNullOrWhiteSpace(link.jumpNodeID)) linkTarget = link.jumpNodeID;
                        else if (!string.IsNullOrWhiteSpace(link.jumpStoryID)) linkTarget = link.jumpStoryID;
                        if (linkTarget == null) continue;
                        if (!tryCheckJumpTarget(where, node.nodeID, linkTarget)) errorCount++;
                    }
                }

                if (node.options != null)
                {
                    foreach (StoryOption option in node.options)
                    {
                        if (option == null) continue;

                        string optionTarget = null;
                        if (!string.IsNullOrWhiteSpace(option.jumpNodeID)) optionTarget = option.jumpNodeID;
                        else if (!string.IsNullOrWhiteSpace(option.jumpStoryID)) optionTarget = option.jumpStoryID;
                        if (optionTarget == null)
                        {
                            Debug.LogError($"{where}节点{node.nodeID}的选项没有配跳转目标");
                            errorCount++;
                            continue;
                        }

                        if (!tryCheckJumpTarget(where, node.nodeID, optionTarget)) errorCount++;
                    }
                }
            }
        }

        if (errorCount > 0)
        {
            Debug.LogWarning($"剧情跳转校验完成：{errorCount} 个跳转目标有问题，详情见上面的报错");
        }
        else
        {
            Debug.LogWarning($"剧情跳转校验完成：{storyFileTable.Count} 个剧情文件的跳转目标都有效");
        }
    }

    //校验单个跳转目标，只报错不打断剧情
    private bool tryCheckJumpTarget(string where, int nodeID, string text)
    {
        string storyID;
        int targetNodeID;
        if (!resolveNodeRef(text, out storyID, out targetNodeID))
        {
            Debug.LogError($"{where}节点{nodeID}的跳转目标解析失败:{text}");
            return false;
        }

        //本文件节点
        if (string.IsNullOrEmpty(storyID)) return true;

        string file;
        if (!storyFileTable.TryGetValue(storyID, out file))
        {
            Debug.LogError($"{where}节点{nodeID}的跳转目标找不到storyID:{storyID}（跳转目标:{text}）");
            return false;
        }

        StoryFile targetStory = jsonReader.ReadStoryJSON($"{corpusDirPath()}/{file}");
        if (targetStory == null || targetStory.nodes == null)
        {
            Debug.LogError($"{where}节点{nodeID}的跳转目标剧情{storyID}读取失败或没有节点（跳转目标:{text}）");
            return false;
        }

        //不带nodeID的写法只要求剧情文件读得出来，跳的时候从第一个节点开始
        if (text.IndexOf(NODE_REF_SEPARATOR) < 0) return true;

        foreach (StoryNode targetNode in targetStory.nodes)
        {
            if (targetNode != null && targetNode.nodeID == targetNodeID) return true;
        }

        Debug.LogError($"{where}节点{nodeID}的跳转目标在剧情{storyID}里找不到nodeID:{targetNodeID}（跳转目标:{text}）");
        return false;
    }

    //F5热重载：只重读 JSON，不动玩家数值和剧情进度
    //编辑器里先读 Assets 下的源文件，改完不用重进游戏
    //打包后 Unity 不会带 Assets 里的 json，改读持久化目录，把改好的 json 覆盖过去就能生效
    public void reloadRuntimeTables()
    {
        if (jsonReader == null) return;

        loadRuntimeTables();

        //改完json按F5，跳转目标改错了也能马上看到
        validateJumpTargets();

        //等玩家决定的节点：正文已经写出去了，重读选项文字时只换选项，不重播正文
        if (pendingOptionsNode != null && optionsUI != null)
        {
            string[] optionTexts;
            if (tryGetOptionTexts(pendingOptionsNode, out optionTexts))
            {
                optionsUI.Show(optionTexts);
                Debug.LogWarning("选项面板正开着，已按新配置刷新选项文字");
            }
        }

        Debug.LogWarning($"热重载完成：flag {flagTable.Count} 个、语料 {corpusTable.Count} 组、剧情文件 {storyFileTable.Count} 个");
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

    //判定档位的跳转目标：和别的出口同一套节点引用写法
    //  "#3" / "3" → 本文件的nodeID 3
    //  "home:7"   → home 的nodeID 7
    //  "home"     → home 的第一个节点
    private bool jumpToCheckTarget(string target)
    {
        if (string.IsNullOrWhiteSpace(target)) return false;

        return jumpToNodeRef(target);
    }

    //本节点正文播完后要不要跳走：配了nextNodeID或nextStoryID就跳并返回true
    //跳失败也算处理过，不再往后读下一个节点
    private bool handleNextTarget()
    {
        if (currentStory == null || currentStory.nodes == null) return false;
        if (currentNodeIndex < 0 || currentNodeIndex >= currentStory.nodes.Length) return false;

        StoryNode node = currentStory.nodes[currentNodeIndex];
        if (node == null) return false;

        //nextNodeID 是节点引用，能跨文件写 "home:7"
        if (!string.IsNullOrWhiteSpace(node.nextNodeID))
        {
            if (!string.IsNullOrWhiteSpace(node.nextStoryID))
            {
                Debug.LogWarning($"节点{node.nodeID}同时配了nextStoryID和nextNodeID，按nextNodeID跳:{node.nextNodeID}");
            }

            jumpToNodeRef(node.nextNodeID);
            return true;
        }

        if (!string.IsNullOrWhiteSpace(node.nextStoryID))
        {
            jumpToNodeRef(node.nextStoryID);
            return true;
        }

        return false;
    }

    //抽牌动画播完：按节点的 isEnd/next*/顺序继续剧情
    private void finishPendingDraw()
    {
        StoryNode node = pendingDrawNode;
        pendingDrawNode = null;
        if (node == null) return;

        //抽牌节点配了isEnd：抽完就停住，不再往下读
        if (node.isEnd)
        {
            isStoryStarted = false;
            return;
        }

        //和回车推进同一套：先看有没有配播完后的跳转，没有就顺次读下一个节点
        if (handleNextTarget())
        {
            if (isStoryStarted) writeStory();
            return;
        }

        currentNodeIndex++;
        writeStory();
    }

    //玩家按回车后，给停在这里的节点投骰并判定，跳到命中档位的目标
    private void resolvePendingCheck()
    {
        StoryNode node = pendingCheckNode;
        pendingCheckNode = null;
        if (node == null || !isCheckUsable(node.check)) return;

        //投骰：正文显示前已经为本节点投过（writeStory 里），这里复用同一次骰值，
        //保证正文里 {rollAns} 显示的结果就是判定用的结果；取不到才补投
        int rollValue = 0;
        if (isRollUsable(node.roll))
        {
            if (!rollTable.TryGetValue(node.roll.ans, out rollValue)) rollValue = rollDice(node.roll);
        }

        //按固定比例分档，同时拿到命中的档位/被比较值，用于玩家可见反馈
        string checkTarget = pickCheckStoryID(node.check, rollValue, out int tierIndex, out int tierTarget);
        if (string.IsNullOrWhiteSpace(checkTarget))
        {
            Debug.LogWarning($"节点{node.nodeID}的判定命中了空档位，剧情停在这里");
            return;
        }

        //判定可见反馈：骰值 vs 被比较值 → 命中档位
        checkFeedbackUI.ShowCheckResult(node.roll, rollValue, resolveValueLabel(node.check.against), tierTarget, tierIndex);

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

            if (!string.IsNullOrWhiteSpace(link.jumpNodeID))
            {
                if (!string.IsNullOrWhiteSpace(link.jumpStoryID))
                {
                    Debug.LogWarning($"节点{node.nodeID}的条件出边同时配了jumpStoryID和jumpNodeID，按jumpNodeID跳:{link.jumpNodeID}");
                }

                if (!jumpToNodeRef(link.jumpNodeID)) return;
            }
            else
            {
                if (!jumpToNodeRef(link.jumpStoryID)) return;
            }

            writeStory();
            return;
        }

        //一条条件都不满足就停在这里，等作者配一个无条件兜底边
        Debug.LogWarning($"节点{node.nodeID}的条件出边都不满足，剧情停在这里");
        isStoryStarted = false;
    }

    //玩家按回车后，把待选节点的选项文字解析出来交给面板
    private void showPendingOptions()
    {
        StoryNode node = pendingOptionsNode;
        if (node == null || node.options == null) return;
        if (optionsUI == null) return;

        string[] optionTexts;
        if (!tryGetOptionTexts(node, out optionTexts)) return;

        optionsUI.Show(optionTexts);
    }

    //把节点选项的 optionText 解析成面板要的文字；热重载时也用它刷新已弹出的面板
    private bool tryGetOptionTexts(StoryNode node, out string[] optionTexts)
    {
        optionTexts = new string[0];
        if (node == null || node.options == null) return false;

        //面板只摆得下3块板，多出来的报错不显示
        int count = node.options.Length;
        if (count > 3)
        {
            Debug.LogError($"节点{node.nodeID}配了{count}个选项，选项面板只显示前3个");
            count = 3;
        }

        optionTexts = new string[count];
        for (int i = 0; i < count; i++)
        {
            StoryOption option = node.options[i];
            if (option == null || string.IsNullOrWhiteSpace(option.optionText))
            {
                Debug.LogError($"节点{node.nodeID}的第{i + 1}个选项optionText为空");
                optionTexts[i] = "";
                continue;
            }

            //选项文字和正文一样支持关键字替换
            optionTexts[i] = resolvePlaceholders(option.optionText);
        }

        return true;
    }

    //玩家选完选项后，按选中项跳转
    private void resolvePendingOption(int selectedOption)
    {
        StoryNode node = pendingOptionsNode;
        pendingOptionsNode = null;
        if (node == null || node.options == null) return;

        if (selectedOption < 0 || selectedOption >= node.options.Length)
        {
            Debug.LogError($"节点{node.nodeID}的选项下标越界:{selectedOption}");
            return;
        }

        StoryOption option = node.options[selectedOption];
        if (option == null)
        {
            Debug.LogError($"节点{node.nodeID}的第{selectedOption + 1}个选项为空，剧情停在这里");
            return;
        }

        //jumpNodeID 是节点引用，可以写本文件的 "9"/"#9"，也可以跨文件写 "home:7"
        if (!string.IsNullOrWhiteSpace(option.jumpNodeID))
        {
            if (!string.IsNullOrWhiteSpace(option.jumpStoryID))
            {
                Debug.LogWarning($"节点{node.nodeID}的第{selectedOption + 1}个选项同时配了jumpStoryID和jumpNodeID，按jumpNodeID跳:{option.jumpNodeID}");
            }

            if (!jumpToNodeRef(option.jumpNodeID)) return;
        }
        else if (!string.IsNullOrWhiteSpace(option.jumpStoryID))
        {
            if (!jumpToNodeRef(option.jumpStoryID)) return;
        }
        else
        {
            Debug.LogError($"节点{node.nodeID}的第{selectedOption + 1}个选项没有配跳转目标，剧情停在这里");
            return;
        }

        writeStory();
    }

    //调整条件：全部满足才结算本节点的数值/金钱/物品/NPC变化；不配=无条件结算
    private bool isAdjustConditionMatched(StoryNode node)
    {
        if (node == null || node.adjustConditions == null || node.adjustConditions.Length == 0) return true;

        foreach (StoryCondition condition in node.adjustConditions)
        {
            if (condition == null) continue;
            if (!isConditionMatched(node, condition)) return false;
        }

        return true;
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
        return pickCheckStoryID(check, rollValue, out _, out _);
    }

    //重载：同时吐出命中的档位序号（0大成功/1成功/2艰难/3失败/4大失败）和被比较值，供玩家可见反馈
    private string pickCheckStoryID(StoryCheck check, int rollValue, out int tierIndex, out int target)
    {
        tierIndex = -1;
        target = 0;

        //被比较的值取玩家「当前」数值（残血时更容易失败），取不到就没法判定
        if (!resolveValue(check.against, false, out target) || target <= 0)
        {
            Debug.LogError($"判定的被比较值不合法:{check.against}");
            return null;
        }

        float ratio = (float)rollValue / target;

        if (ratio <= TIER_CRIT_SUCCESS) { tierIndex = 0; return check.critSuccess; }
        if (ratio <= TIER_SUCCESS) { tierIndex = 1; return check.success; }
        if (ratio <= TIER_HARD) { tierIndex = 2; return check.hard; }
        if (ratio <= TIER_FAIL) { tierIndex = 3; return check.fail; }
        tierIndex = 4;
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

        //flag.flagID：全局标记，真=1 / 假=0
        if (isFlagName(name))
        {
            if (!tryGetFlag(name, out bool flagOn))
            {
                Debug.LogWarning($"分支条件里的flag没有在flagLibrary.json里登记:{name}");
                return false;
            }

            value = flagOn ? 1 : 0;
            return true;
        }

        //布尔字面量：分支条件里写 flag.xxx eq true / false，按 1 / 0 处理（面板里也接受 true/false）
        if (string.Equals(name, "true", StringComparison.OrdinalIgnoreCase))
        {
            value = 1;
            return true;
        }
        if (string.Equals(name, "false", StringComparison.OrdinalIgnoreCase))
        {
            value = 0;
            return true;
        }

        //数字字面量放在数值名前面，免得被当成数值ID去查表
        if (int.TryParse(name, out value)) return true;

        //身体档位：body.chest / body.butt，取当前档位数字（1~6，1 是最小的一档）
        if (name.StartsWith("body.", StringComparison.OrdinalIgnoreCase))
        {
            if (playerStats == null)
            {
                Debug.LogError("尚未指定playerStats，身体档位读不到");
                return false;
            }

            string bodyKeyword = stripValueSuffix(name.Substring(5));
            if (!playerStats.TryGetBodyStatID(bodyKeyword, out string bodyStatID))
            {
                Debug.LogWarning($"身体关键字在statTable.json里没有对应的bodyKeyword:{name}");
                return false;
            }

            if (!playerStats.TryGetStat(bodyStatID, out int bodyLevel, out _)) return false;
            value = bodyLevel;
            return true;
        }

        //装备词条：effect.<槽位ID>.<词条ID>，带该词条=1，否则=0
        if (tryGetEquipEffectValue(name, out int effectValue))
        {
            value = effectValue;
            return true;
        }

        //玩家数值（HP/Lust/Temptation...），名字带 .max / % 后缀时按上限 / 百分比取
        if (playerStats == null)
        {
            Debug.LogError("尚未指定playerStats，分支条件读不到玩家数值");
            return false;
        }

        string statName = name.Trim();

        //task-23：分支/判定里写 stats.X 也按 statTable 的 ID 取（与正文 {stats.X} 显示一致）
        if (statName.StartsWith("stats.", StringComparison.OrdinalIgnoreCase))
        {
            statName = statName.Substring(6).Trim();
        }

        bool percent = false;
        if (statName.EndsWith(".max", StringComparison.OrdinalIgnoreCase))
        {
            useMax = true;
        }
        else if (statName.EndsWith("%", StringComparison.Ordinal))
        {
            percent = true;
        }

        statName = stripValueSuffix(statName);
        if (playerStats.TryGetStatDefinition(statName, out statDefinition statDef) &&
            playerStats.TryGetStat(statDef.id, out int current, out int max))
        {
            if (percent)
            {
                if (max <= 0) return false;
                value = Mathf.RoundToInt(current * 100f / max);
            }
            else
            {
                value = useMax ? max : current;
            }
            return true;
        }

        Debug.LogWarning($"分支条件里既不是投骰变量、也不是数字、也不是数值名:{name}");
        return false;
    }

    //去掉名字上的 .max / % 后缀和花括号，只留数值名
    private static string stripValueSuffix(string name)
    {
        string key = name.Trim().Trim('{', '}').Trim();
        if (key.EndsWith(".max", StringComparison.OrdinalIgnoreCase)) return key.Substring(0, key.Length - 4).Trim();
        if (key.EndsWith("%", StringComparison.Ordinal)) return key.Substring(0, key.Length - 1).Trim();
        return key;
    }

    //把正文里的关键字换成实际内容：{投骰变量}→骰值，{equip.槽位ID}→该槽位穿着的装备名
    private string resolvePlaceholders(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;

        //先把内联条件段展开：{条件}["条件为真时显示的文本"]
        //必须在其它关键字替换之前做，被隐藏的文本就不会触发关键字警告、也不会消耗语料随机
        text = resolveInlineConditions(text);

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
                    //空槽位展开为空串，绝不把 {equip.x} 花括号暴露给玩家；warning 方便作者发现写错或没穿
                    Debug.LogWarning($"正文关键字{ match.Value }对应的槽位没有穿装备，已按空串处理");
                    return string.Empty;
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
                if (!playerStats.TryGetBodyDisplay(match.Groups[1].Value, out string bodyLabel) ||
                    string.IsNullOrEmpty(bodyLabel))
                {
                    Debug.LogWarning($"正文关键字{match.Value}取不到身体档位（检查statTable.json里的bodyKeyword），已原样保留");
                    return match.Value;
                }

                return bodyLabel;
            });
        }

        //数值关键字：{stats.Beauty} 换成档位词（有词表）或当前数字（无词表），例如「清秀」
        //身体档位走上面的 {body.chest}/{body.butt}，这里的写法对应 statTable.json 里的数值ID
        if (text.Contains("{stats.") && playerStats != null)
        {
            text = Regex.Replace(text, @"\{stats\.([^{}\s]+)\}", match =>
            {
                if (!playerStats.TryGetStatDisplay(match.Groups[1].Value, out string statWord) ||
                    string.IsNullOrEmpty(statWord))
                {
                    Debug.LogWarning($"正文关键字{match.Value}取不到数值（statTable.json里没登记这个ID），已原样保留");
                    return match.Value;
                }

                return statWord;
            });
        }

        //诱惑值关键字：{temptation} 换成当前诱惑值（Temptation 现在也是普通数值，走 playerStats）
        if (text.Contains("{temptation}") && playerStats != null)
        {
            text = text.Replace("{temptation}", playerStats.GetCurrent("Temptation").ToString());
        }

        //语料关键字：{corpus.corpusID} 随机取该语料里的一条
        //语料行里可以继续写 {corpus.其它语料ID}（语料引用语料），逐层展开；最多 8 层，避免循环引用时无限递归
        if (text.Contains("{corpus."))
        {
            const int MAX_CORPUS_DEPTH = 8;
            HashSet<string> warnedMissingCorpus = new HashSet<string>();
            for (int corpusDepth = 0; corpusDepth < MAX_CORPUS_DEPTH; corpusDepth++)
            {
                bool replaced = false;
                text = Regex.Replace(text, @"\{corpus\.([^{}\s]+)\}", match =>
                {
                    string corpusID = match.Groups[1].Value.Trim();
                    if (!corpusTable.TryGetValue(corpusID, out string[] lines) ||
                        lines == null || lines.Length == 0)
                    {
                        //同一个缺失的语料在多轮展开里会重复遇到，只提醒一次
                        if (warnedMissingCorpus.Add(corpusID))
                            Debug.LogWarning($"正文关键字{match.Value}没有对应的语料，已原样保留");
                        return match.Value;
                    }

                    replaced = true;
                    return lines[UnityEngine.Random.Range(0, lines.Length)];
                });

                //展开结果里还有语料关键字就继续展开一层；没有再引用的就结束
                if (!replaced || !text.Contains("{corpus.")) break;
            }

            //循环到底还有语料关键字：只有「还认识的语料ID」才说明是层数/循环超限；
            //不认识的ID上面已经按缺失告警过，不再误报成嵌套超限
            if (text.Contains("{corpus."))
            {
                bool depthExceeded = false;
                foreach (Match leftover in Regex.Matches(text, @"\{corpus\.([^{}\s]+)\}"))
                {
                    if (corpusTable.ContainsKey(leftover.Groups[1].Value.Trim())) { depthExceeded = true; break; }
                }

                if (depthExceeded)
                {
                    Debug.LogWarning($"语料嵌套超过 {MAX_CORPUS_DEPTH} 层（可能存在循环引用），剩余的语料关键字已原样保留：{text}");
                }
            }
        }

        //金钱关键字：{gold} 换成当前持有的金币数
        if (text.Contains("{gold}") && playerStats != null)
        {
            text = text.Replace("{gold}", playerStats.Money.ToString());
        }

        //抽牌关键字：先换长的，避免{card}抢先匹配
        if (text.Contains("{card.") || text.Contains("{card}"))
        {
            //{card.count}：本次抽牌张数，没抽过牌按0
            text = text.Replace("{card.count}",
                lastDrawResult == null ? "0" : lastDrawResult.count.ToString());

            //{card.N}：第N张牌名（1基），没抽过牌或越界换成空串
            text = Regex.Replace(text, @"\{card\.(\d+)\}", match =>
            {
                if (!int.TryParse(match.Groups[1].Value, out int cardIndex)) return "";
                if (lastDrawResult == null || lastDrawResult.names == null) return "";
                if (cardIndex < 1 || cardIndex > lastDrawResult.names.Length) return "";

                return lastDrawResult.names[cardIndex - 1] ?? "";
            });

            //{card}：本次抽到的牌名用「、」连接，没抽过牌换成空串
            string cardNames = "";
            if (lastDrawResult != null && lastDrawResult.names != null && lastDrawResult.names.Length > 0)
            {
                cardNames = string.Join("、", lastDrawResult.names);
            }

            text = text.Replace("{card}", cardNames);
        }

        return text;
    }

    private enum InlineCondResult
    {
        False,
        True,
        Invalid
    }

    //展开正文里的内联条件段：{条件}["条件为真时显示的文本"]
    //条件为真只保留 [] 里的文字（[]里的关键字交给后面的替换继续处理），为假整段去掉
    //[] 里可以再写条件段（嵌套），从里往外展开；条件表达式本身仍然不能含花括号
    //语法不完整或条件写错时整段原样保留，方便作者在游戏里直接看到哪里写错了
    private string resolveInlineConditions(string text)
    {
        if (string.IsNullOrEmpty(text) || text.IndexOf('}') < 0) return text;

        int index = 0;
        return resolveInlineSequence(text, ref index, false);
    }

    //按位置展开一段正文；inBracket 表示当前正处在某段条件 [] 的文字里
    //扫到这一层的收尾 "]" 时，把 index 移到 ] 之后并返回这一层的文字
    //这一层写坏了（条件里出现 {、缺少收尾的 "]）就返回 null，由调用方决定怎么降级
    private string resolveInlineSequence(string src, ref int index, bool inBracket)
    {
        StringBuilder output = new StringBuilder();
        int i = index;
        while (i < src.Length)
        {
            char c = src[i];

            //[] 里的文字支持 \" \\ \] 转义，防止正文里的引号提前结束这一段
            if (inBracket && c == '\\' && i + 1 < src.Length &&
                (src[i + 1] == '"' || src[i + 1] == '\\' || src[i + 1] == ']'))
            {
                output.Append(src[i + 1]);
                i += 2;
                continue;
            }

            if (inBracket && c == '"')
            {
                int end = i + 1;
                while (end < src.Length && char.IsWhiteSpace(src[end])) end++;
                if (end >= src.Length || src[end] != ']') return null;
                index = end + 1;
                return output.ToString();
            }

            if (c != '{')
            {
                output.Append(c);
                i++;
                continue;
            }

            int saved = i;
            string expanded;
            if (!tryResolveInlineCondition(src, ref i, out expanded))
            {
                //不是完整的条件段：这个 { 当普通字符，继续往后扫（和旧行为一致）
                i = saved + 1;
                output.Append('{');
                continue;
            }
            output.Append(expanded);
        }

        if (inBracket) return null;
        index = i;
        return output.ToString();
    }

    //尝试从 index 处的 { 开始解析一整段内联条件
    //成功时把 index 移到收尾 ] 之后，并把展开后的文字写进 expanded
    private bool tryResolveInlineCondition(string src, ref int index, out string expanded)
    {
        expanded = null;
        int start = index;

        //条件表达式里不允许再出现花括号，所以第一个 } 就是条件结束
        int close = src.IndexOf('}', start + 1);
        int nextOpen = src.IndexOf('{', start + 1);
        if (close < 0 || (nextOpen >= 0 && nextOpen < close)) return false;

        //} 后面（可隔空格）紧跟 [" 才算条件段，否则还是原来的 {关键字}，留给后面的替换
        int bracket = close + 1;
        while (bracket < src.Length && char.IsWhiteSpace(src[bracket])) bracket++;
        if (bracket >= src.Length || src[bracket] != '[') return false;

        int quote = bracket + 1;
        while (quote < src.Length && char.IsWhiteSpace(src[quote])) quote++;
        if (quote >= src.Length || src[quote] != '"') return false;

        //先把 [] 里的文字展开（里面可能还有嵌套的条件段），同时找到这一层的收尾
        int bodyIndex = quote + 1;
        string body = resolveInlineSequence(src, ref bodyIndex, true);
        if (body == null) return false;

        string conditionText = src.Substring(start + 1, close - start - 1).Trim();
        InlineCondResult result = evaluateInlineCondition(conditionText);

        if (result == InlineCondResult.True)
        {
            expanded = body;
        }
        else if (result == InlineCondResult.False)
        {
            //条件不满足：整段去掉（连同 [] 里的文本）
            expanded = string.Empty;
        }
        else
        {
            //条件写错：整段原样保留
            expanded = src.Substring(start, bodyIndex - start);
        }

        index = bodyIndex;
        return true;
    }

    //求值一个内联条件；解析结果按条件串缓存，剧情重启时清空
    private InlineCondResult evaluateInlineCondition(string conditionText)
    {
        if (string.IsNullOrWhiteSpace(conditionText))
        {
            Debug.LogWarning("正文内联条件的 {} 里是空的，按不满足处理");
            return InlineCondResult.False;
        }

        if (badCondExpr.Contains(conditionText)) return InlineCondResult.Invalid;

        storyConditionExpr expr;
        if (!condExprCache.TryGetValue(conditionText, out expr))
        {
            string error;
            expr = storyConditionExpr.Parse(conditionText, out error);
            if (expr == null)
            {
                badCondExpr.Add(conditionText);
                Debug.LogWarning($"正文内联条件 {{{conditionText}}} 写错了：{error}；整段按原样保留");
                return InlineCondResult.Invalid;
            }
            condExprCache[conditionText] = expr;
        }

        if (condSource == null) condSource = new InlineCondSource(this);

        bool valid;
        bool result = expr.Evaluate(condSource, out valid);
        if (!valid)
        {
            //把解析后的式子一起打出来，好定位是哪个名字没登记
            string hint = (playerStats == null || equipLibrary == null)
                ? "；storyEngine 的 playerStats/equipLibrary 引用为空，先检查场景挂载"
                : "";
            Debug.LogWarning($"正文内联条件 {{{conditionText}}}（{expr.Describe()}）求值失败（数值/flag 没登记，或类型对不上），按不满足处理{hint}");
            return InlineCondResult.False;
        }
        return result ? InlineCondResult.True : InlineCondResult.False;
    }

    //内联条件的取值入口：flag → 装备槽位 → 投骰变量 → gold → 数值名（支持 .max / % 后缀）
    private sealed class InlineCondSource : storyConditionExpr.IValueSource
    {
        private readonly storyEngine owner;

        public InlineCondSource(storyEngine owner)
        {
            this.owner = owner;
        }

        public bool TryGetFlag(string name, out bool value)
        {
            return owner.tryGetFlag(name, out value);
        }

        public bool TryGetNumber(string name, out int value)
        {
            value = 0;
            if (owner.playerStats == null || string.IsNullOrWhiteSpace(name)) return false;

            string key = name.Trim();

            //task-23：条件里允许写 stats.X（和正文显示 token {stats.X} 一致），剥掉前缀再按 statTable 的 ID 查。
            //裸名（HP/SD/Beauty 等）继续保持兼容；stats.X.max 与 stats.X% 也能走后面的后缀逻辑。
            if (key.StartsWith("stats.", StringComparison.OrdinalIgnoreCase))
            {
                key = key.Substring(6).Trim();
                if (key.Length == 0) return false;
            }

            //布尔字面量：条件里写 true / false 按 1 / 0 处理（和分支条件、adjustConditions 一致）
            if (string.Equals(key, "true", StringComparison.OrdinalIgnoreCase))
            {
                value = 1;
                return true;
            }

            if (string.Equals(key, "false", StringComparison.OrdinalIgnoreCase))
            {
                value = 0;
                return true;
            }

            //装备槽位：有穿 = 1，没穿 = 0（和 textRules 里槽位条件的左值一致）
            if (owner.isSlotID(key))
            {
                value = string.IsNullOrWhiteSpace(owner.playerStats.GetEquipped(key)) ? 0 : 1;
                return true;
            }

            //装备词条：effect.<槽位ID>.<词条ID>，带该词条 = 1，否则 = 0
            if (owner.tryGetEquipEffectValue(key, out value)) return true;

            int rollValue;
            if (owner.rollTable.TryGetValue(key, out rollValue))
            {
                value = rollValue;
                return true;
            }

            if (string.Equals(key, "gold", StringComparison.OrdinalIgnoreCase))
            {
                value = owner.playerStats.Money;
                return true;
            }

            //数值名.max（上限）/ 数值名%（当前占上限的百分比）
            bool useMax = false;
            bool percent = false;
            string statName = key;
            if (statName.EndsWith(".max", StringComparison.OrdinalIgnoreCase))
            {
                useMax = true;
                statName = statName.Substring(0, statName.Length - 4).Trim();
            }
            else if (statName.EndsWith("%", StringComparison.Ordinal))
            {
                percent = true;
                statName = statName.Substring(0, statName.Length - 1).Trim();
            }

            //数值名：HP/Lust/Temptation...，按 statTable.json 里的ID取
            if (!owner.playerStats.TryGetStatDefinition(statName, out statDefinition statDef)) return false;
            if (!owner.playerStats.TryGetStat(statDef.id, out int current, out int max)) return false;

            if (percent)
            {
                value = max <= 0 ? 0 : Mathf.RoundToInt(current * 100f / max);
            }
            else
            {
                value = useMax ? max : current;
            }
            return true;
        }

        public bool TryGetEquip(string slotID, out string equipID)
        {
            equipID = "";
            if (owner.playerStats == null || string.IsNullOrWhiteSpace(slotID)) return false;

            string key = slotID.Trim();
            if (!owner.isSlotID(key)) return false;

            equipID = owner.playerStats.GetEquipped(key);
            if (equipID == null) equipID = "";
            return true;
        }
    }

    //================== 存档（SaveSystem 用） ==================

    //抓当前剧情进度：当前节点 + 已投出的骰值 + 已开启的flag
    public StoryProgressSave CaptureProgress()
    {
        if (currentStory == null) return null;

        StoryProgressSave save = new StoryProgressSave();
        save.storyID = currentStory.storyID;
        save.nodeID = CurrentNodeID;

        foreach (var pair in rollTable)
        {
            if (string.IsNullOrWhiteSpace(pair.Key)) continue;
            save.rolls.Add(new RollValueSave { name = pair.Key, value = pair.Value });
        }

        foreach (var pair in flagTable)
        {
            if (pair.Value && !string.IsNullOrWhiteSpace(pair.Key)) save.trueFlags.Add(pair.Key);
        }

        return save;
    }

    //恢复剧情进度：回到存档节点、恢复骰值/flag，并重新显示该节点正文
    //恢复时压住节点副作用，避免重复加数值/发物品/切立绘
    public bool RestoreProgress(StoryProgressSave save)
    {
        if (save == null || string.IsNullOrWhiteSpace(save.storyID))
        {
            Debug.LogWarning("[save] 存档里没有剧情进度，跳过恢复");
            return false;
        }

        loadRuntimeTables();

        if (!storyFileTable.TryGetValue(save.storyID, out string fileName))
        {
            Debug.LogError($"[save] 读档失败：找不到剧情 {save.storyID}");
            return false;
        }

        currentStory = jsonReader.ReadStoryJSON($"{corpusDirPath()}/{fileName}");
        if (currentStory == null)
        {
            Debug.LogError($"[save] 读档失败：剧情文件解析失败 {fileName}");
            return false;
        }

        rollTable.Clear();
        if (save.rolls != null)
        {
            foreach (RollValueSave entry in save.rolls)
            {
                if (entry == null || string.IsNullOrWhiteSpace(entry.name)) continue;
                rollTable[entry.name] = entry.value;
            }
        }

        //loadRuntimeTables 已把登记过的flag全部复位成false，这里只把存档里的true打开
        if (save.trueFlags != null)
        {
            foreach (string flagID in save.trueFlags)
            {
                if (string.IsNullOrWhiteSpace(flagID)) continue;
                flagTable[flagID] = true;
            }
        }

        //直接定位到存档节点
        int index = findNodeIndex(save.nodeID);
        if (index < 0)
        {
            Debug.LogWarning($"[save] 存档节点 {save.nodeID} 在当前剧情里不存在，回到第一个节点");
            index = Mathf.Max(0, findNodeIndex(0));
        }
        currentNodeIndex = index;

        condExprCache.Clear();
        badCondExpr.Clear();
        pendingCheckNode = null;
        pendingLinksNode = null;
        pendingOptionsNode = null;
        pendingDrawNode = null;
        drawStarted = false;
        lastDrawResult = null;

        debugHistory.Clear();
        debugHistoryIndex = -1;
        debugHistoryNavigating = false;

        isStoryStarted = true;

        //重新显示存档节点的正文：副作用由 suppress 压住，骰值优先复用存档
        suppressNodeSideEffects = true;
        try
        {
            writeStory();
        }
        finally
        {
            suppressNodeSideEffects = false;
        }

        Debug.Log($"[save] 剧情进度已恢复：{save.storyID}:{save.nodeID}" +
                  $"（flag {(save.trueFlags != null ? save.trueFlags.Count : 0)} 个，骰值 {(save.rolls != null ? save.rolls.Count : 0)} 个）");
        return true;
    }

    //判定的被比较值展示名：数值名取显示名，数字/投骰变量原样显示
    private string resolveValueLabel(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "?";

        if (rollTable.ContainsKey(name)) return name;
        if (int.TryParse(name, out _)) return name;

        if (playerStats != null && playerStats.TryGetStatDefinition(name, out statDefinition def) && def != null)
        {
            string label = playerStats.GetStatLabel(name);
            if (!string.IsNullOrWhiteSpace(label)) return label;
        }

        return name;
    }

    void Start()
    {
        //Inspector 里漏连引用时先兜底找一遍：否则正文里的数值/装备条件会全部求值失败
        if (playerStats == null) playerStats = FindAnyObjectByType<playerStats>();
        if (equipLibrary == null) equipLibrary = FindAnyObjectByType<equipLibrary>();
        if (packageSystem == null) packageSystem = FindAnyObjectByType<packageSystem>();
        if (npcSystem == null) npcSystem = FindAnyObjectByType<npcSystem>();
        if (playerStats == null || equipLibrary == null)
        {
            Debug.LogError("storyEngine 缺少 playerStats / equipLibrary 引用（已在场景里兜底查找仍没找到）：" +
                           "正文的数值条件和装备条件会全部表现为「求值失败」，请在 Inspector 里指定");
        }

        //抽牌动画组件：场景里没配就自己建一个，抽牌不依赖手动挂载
        drawCard = FindAnyObjectByType<drawCard>();
        if (drawCard == null)
        {
            drawCard = new GameObject("drawCardSystem").AddComponent<drawCard>();
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        //调试面板：场景里没挂就自己建一个，省得每次手动加组件；正式包里这段不编译
        if (FindAnyObjectByType<storyDebugger>() == null)
        {
            gameObject.AddComponent<storyDebugger>();
        }
#endif

        //自动存档：开局前建好并存档判定（没有存档就走正常新游戏）
        SaveSystem.PrepareBeforeStart(this);

        startStory();

        //有存档则在开局流程之后恢复进度与数值（顺序不能反，否则会被 startStory 的清空逻辑覆盖）
        SaveSystem.AfterStoryStarted(this);
    }

    void Update()
    {
        if (Keyboard.current == null) return;

        //F5热重载：flag表、语料表、storyID表都是开局读一次，改完JSON按F5重读，不用重进游戏
        //剧情进度和玩家数值不动，正在播的正文不会被重播
        if (Keyboard.current.f5Key.wasPressedThisFrame)
        {
            reloadRuntimeTables();
        }

        if (!isStoryStarted) return;

        //调试面板的跳转输入框正在打字时，不要让回车顺手把剧情也推进了
        if (storyDebugger.IsTyping) return;

        //弹窗还占着时，这一下输入交给弹窗，不推进剧情
        if (getBoxUI != null && getBoxUI.IsBlockingInput) return;

        //选项面板还占着时，输入交给面板点选，不推进剧情
        if (optionsUI != null && optionsUI.IsBlockingInput) return;

        //抽牌动画播放中，屏蔽推进输入
        if (drawCard != null && drawCard.IsBlockingInput) return;

        //抽牌动画播完了：先收尾继续剧情，这一下输入不再算推进
        if (drawStarted && drawCard != null && !drawCard.IsBlockingInput)
        {
            drawStarted = false;
            finishPendingDraw();
            return;
        }

        //选项面板刚关完：这一下输入用来取玩家选的分支
        if (optionsUI != null && optionsUI.TryTakeSelected(out int selectedOption))
        {
            resolvePendingOption(selectedOption);
            return;
        }

        //回车推进到下一个节点
        if (Keyboard.current.enterKey.wasPressedThisFrame)
        {
            //正文已经写完、在等玩家按回车抽牌的节点：这一下回车开始抽牌动画
            if (pendingDrawNode != null)
            {
                //组件在Start里兜底创建，正常不会为空；真丢了就直接按抽完继续，避免剧情卡死
                if (drawCard == null)
                {
                    finishPendingDraw();
                    return;
                }

                int count = pendingDrawNode.quality > 0 ? pendingDrawNode.quality : 1;
                //drawCards 指定了抽牌结果：张数至少要够放这些指定牌（quality 没填时按数组长度）
                if (pendingDrawNode.drawCards != null && pendingDrawNode.drawCards.Length > count)
                {
                    count = pendingDrawNode.drawCards.Length;
                }
                lastDrawResult = drawCard.Draw(count, pendingDrawNode.drawCards);
                drawStarted = true;
                return;
            }

            //正文已经写完、在等玩家按回车弹出选项的节点
            if (pendingOptionsNode != null)
            {
                showPendingOptions();
                return;
            }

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
