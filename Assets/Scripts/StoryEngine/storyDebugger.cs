using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

//剧情调试面板：
// F6 显示/隐藏
// 填 storyID:nodeID 直接跳转剧情
// 上一步/下一步在已经显示过的节点之间回退/前进
// 直接加减玩家数值（数值表 statTable.json 里的全部条目，按资源/身体/属性/技能/特殊分组排）和金钱
// 只在编辑器与开发版（Development Build）里生效，正式包不显示也不响应热键
public class storyDebugger : MonoBehaviour
{
    [Header("热键")]
    [SerializeField] private Key toggleKey = Key.F6;

    [Header("启动时显示")]
    [SerializeField] private bool showOnStart = false; //默认隐藏，按 F6 才展开

    [Header("引用（留空会自动查找）")]
    [SerializeField] private storyEngine engine;
    [SerializeField] private playerStats stats;

    private bool visible;
    private string jumpInput = "";
    private Vector2 scrollPosition;

    //跳转输入框正在输入时为true，storyEngine.Update 会暂时忽略回车，避免打字时把剧情也推进了
    public static bool IsTyping { get; private set; }

    //分组展示顺序：资源 -> 身体 -> 属性 -> 技能 -> 特殊
    private static readonly string[] GROUP_ORDER =
    {
        "resource", "body", "attribute", "skill", "special",
    };

    //按分组排好的数值ID，启动时从 playerStats.Definitions 生成，分组内顺序沿用 statTable.json
    private readonly List<string> statOrder = new List<string>();

    //正式包里整个面板关掉
    private static bool debugEnabled
    {
        get
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            return true;
#else
            return false;
#endif
        }
    }

    void Start()
    {
        if (engine == null) engine = FindAnyObjectByType<storyEngine>();
        if (stats == null) stats = FindAnyObjectByType<playerStats>();
        visible = debugEnabled && showOnStart;

        //数值表的定义在 playerStats 里，启动时排一次序
        buildStatOrder();

        //默认把跳转框填成当前节点，方便直接点「跳转」重播
        if (string.IsNullOrWhiteSpace(jumpInput)) jumpInput = engine != null ? engine.DebugCurrentRef : "";
    }

    //按 GROUP_ORDER 把数值ID分组排好，分组内的顺序就是 statTable.json 里的顺序
    private void buildStatOrder()
    {
        statOrder.Clear();
        if (stats == null) return;

        foreach (string group in GROUP_ORDER)
        {
            foreach (statDefinition def in stats.Definitions)
            {
                if (def == null || string.IsNullOrWhiteSpace(def.id)) continue;
                if (!string.Equals(def.group, group, System.StringComparison.OrdinalIgnoreCase)) continue;

                statOrder.Add(def.id);
            }
        }
    }

    void Update()
    {
        if (!debugEnabled || Keyboard.current == null) return;
        if (Keyboard.current[toggleKey].wasPressedThisFrame) visible = !visible;
    }

    void OnGUI()
    {
        IsTyping = false;
        if (!debugEnabled || !visible || engine == null) return;

        GUILayout.BeginArea(new Rect(10f, 10f, 380f, Mathf.Min(Screen.height - 20f, 900f)), GUI.skin.box);
        scrollPosition = GUILayout.BeginScrollView(scrollPosition);

        GUILayout.Label($"剧情调试  [{toggleKey} 隐藏]");
        GUILayout.Label($"当前节点：{engine.DebugCurrentRef}");

        //跳转
        GUILayout.Space(4f);
        GUILayout.Label("跳转（storyID:nodeID，例如 hotel:0）");
        GUILayout.BeginHorizontal();
        GUI.SetNextControlName("StoryDebugJumpField");
        jumpInput = GUILayout.TextField(jumpInput ?? "");
        if (GUILayout.Button("跳转", GUILayout.Width(50f)))
        {
            engine.DebugJump(jumpInput);
        }
        GUILayout.EndHorizontal();

        //只有跳转框在焦点里时回车才触发跳转，避免和剧情回车推进抢输入
        IsTyping = GUI.GetNameOfFocusedControl() == "StoryDebugJumpField";
        if (Event.current.type == EventType.KeyDown &&
            GUI.GetNameOfFocusedControl() == "StoryDebugJumpField" &&
            (Event.current.keyCode == KeyCode.Return || Event.current.keyCode == KeyCode.KeypadEnter))
        {
            engine.DebugJump(jumpInput);
        }

        //上一步/下一步
        GUILayout.BeginHorizontal();
        GUI.enabled = engine.DebugCanGoBack;
        if (GUILayout.Button("← 上一步")) engine.DebugGoBack();
        GUI.enabled = engine.DebugCanGoForward;
        if (GUILayout.Button("下一步 →")) engine.DebugGoForward();
        GUI.enabled = true;
        if (GUILayout.Button("重播")) engine.DebugJump(engine.DebugCurrentRef);
        GUILayout.EndHorizontal();

        GUILayout.Space(8f);
        GUILayout.Label("数值（改完点「重播」刷新正文）");

        //金钱
        GUILayout.BeginHorizontal();
        GUILayout.Label("金钱", GUILayout.Width(60f));
        GUILayout.Label(stats != null ? stats.Money.ToString() : "-", GUILayout.Width(60f));
        GUI.enabled = stats != null;
        if (GUILayout.Button("-100")) stats.AddMoney(-100);
        if (GUILayout.Button("-10")) stats.AddMoney(-10);
        if (GUILayout.Button("+10")) stats.AddMoney(10);
        if (GUILayout.Button("+100")) stats.AddMoney(100);
        GUI.enabled = true;
        GUILayout.EndHorizontal();

        //各项数值：全从数值表来，Temptation 在「特殊」分组里，不再单独一行
        if (stats == null)
        {
            GUILayout.Label("场景里找不到 playerStats，数值列表不可用");
        }
        else
        {
            for (int i = 0; i < statOrder.Count; i++)
            {
                drawStatRow(statOrder[i]);
            }
        }

        GUILayout.EndScrollView();
        GUILayout.EndArea();
    }

    //一行：中文名 + ±按钮 + 当前/上限，数值表里没有的ID直接不画
    private void drawStatRow(string statID)
    {
        if (stats == null || !stats.TryGetStat(statID, out int current, out int max)) return;

        GUILayout.BeginHorizontal();
        GUILayout.Label(stats.GetStatLabel(statID), GUILayout.Width(56f));
        if (GUILayout.Button("-100", GUILayout.Width(40f))) stats.Adjust(statID, -100);
        if (GUILayout.Button("-10", GUILayout.Width(34f))) stats.Adjust(statID, -10);
        if (GUILayout.Button("-1", GUILayout.Width(30f))) stats.Adjust(statID, -1);
        GUILayout.Label($"{current}/{max}", GUILayout.Width(60f));
        if (GUILayout.Button("+1", GUILayout.Width(30f))) stats.Adjust(statID, 1);
        if (GUILayout.Button("+10", GUILayout.Width(34f))) stats.Adjust(statID, 10);
        if (GUILayout.Button("+100", GUILayout.Width(40f))) stats.Adjust(statID, 100);
        GUILayout.EndHorizontal();
    }
}
