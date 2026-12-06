using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

//属性页：按 statTable.json 的 group 列出属性（6 条）和技能（7 条），还有身体档位，C 键开合
//这个面板是运行时自己搭的（不动 gameplay.unity），纸片风沿用背包那套：黑标题条 + 灰纸面板
public class statSheetUI : MonoBehaviour
{
    //面板尺寸与配色，改样式基本只动这几行
    private const float PANEL_W = 440f;
    private const float PANEL_H = 690f;
    private const float ROW_H = 30f;
    private const float HEAD_H = 26f;
    private const int FONT_TITLE = 38;
    private const int FONT_SECTION = 20;
    private const int FONT_ROW = 21;

    private static readonly Color PAPER = new Color(0.835f, 0.835f, 0.835f, 0.97f);
    private static readonly Color INK = new Color(0.06f, 0.06f, 0.06f, 1f);
    private static readonly Color BAR_BACK = new Color(0.72f, 0.72f, 0.72f, 1f);
    private static readonly Color[] BAR_COLORS =
    {
        new Color(0.55f, 0.12f, 0.14f, 1f), //属性：暗红
        new Color(0.13f, 0.22f, 0.45f, 1f), //技能：藏蓝
    };

    [Header("数值来源")]
    [SerializeField] private playerStats stats;

    [Header("开合")]
    [SerializeField] private Key toggleKey = Key.C;

    //面板根，没在场景里指定就自己建
    [SerializeField] private RectTransform panelRoot;

    //标题下的身体档位那一行
    private TextMeshProUGUI bodyLine;
    private bool isOpen;
    private bool isBuilt;
    private TMP_FontAsset font;

    //依赖 playerStats 时的惰性重试（防止 Awake 时序早于 playerStats 就绪）
    private const int MAX_BIND_ATTEMPTS = 10;
    private int bindAttempts;
    private float nextBindTime;

    //每行一个：数值ID + 数值文字 + 填充条
    private class rowView
    {
        public string statID;
        public TextMeshProUGUI valueText;
        public Image fill;
        public float barWidth;
    }

    private readonly List<rowView> rows = new();
    private TMP_FontAsset rowFont;

    //场景里没有这个组件时自动建一个，省得手动挂
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void autoCreate()
    {
        if (FindFirstObjectByType<statSheetUI>() != null) return;

        //属性页依赖 playerStats：test3D 这类没有玩家数值的场景不创建，
        //避免 play 时刷出「statSheetUI 找不到 playerStats」的误报错误日志
        if (FindFirstObjectByType<playerStats>() == null) return;

        GameObject go = new GameObject("statSheetUI");
        go.AddComponent<statSheetUI>();
    }

    private void Awake()
    {
        //没在 Inspector 里连就直接找场上唯一的那份
        if (stats == null) stats = FindFirstObjectByType<playerStats>();

        //场景依赖还没就绪时不要永久放弃：交给 Update 里限次惰性重试
        if (stats == null)
        {
            Debug.LogWarning("statSheetUI 暂时找不到 playerStats，稍后自动重试绑定");
            return;
        }

        bindStats();
    }

    //依赖就绪后建面板并订阅数值变化
    private void bindStats()
    {
        if (isBuilt || stats == null) return;

        buildPanel();
        stats.StatsChanged += refreshRows;
        refreshRows();
        setOpen(false);
    }

    //限次惰性绑定：每秒重试一次，最多 10 次，避免每帧 Find 造成卡顿
    private void tryBindStats()
    {
        if (stats != null)
        {
            bindStats();
            return;
        }

        if (bindAttempts >= MAX_BIND_ATTEMPTS) return;
        if (Time.unscaledTime < nextBindTime) return;

        bindAttempts++;
        nextBindTime = Time.unscaledTime + 1f;
        stats = FindFirstObjectByType<playerStats>();
        if (stats == null)
        {
            if (bindAttempts >= MAX_BIND_ATTEMPTS) Debug.LogWarning("statSheetUI 始终找不到 playerStats，本次运行属性页不显示");
            return;
        }

        Debug.Log("statSheetUI 已延迟绑定 playerStats，属性页可用（C 键）");
        bindStats();
    }

    private void OnDestroy()
    {
        if (stats != null) stats.StatsChanged -= refreshRows;
    }

    private void Update()
    {
        //依赖还没绑上就限次重试，绑上后正常响应 C 键
        if (!isBuilt)
        {
            tryBindStats();
            return;
        }

        if (Keyboard.current == null) return;
        if (Keyboard.current[toggleKey].wasPressedThisFrame) setOpen(!isOpen);
    }

    //建画布 + 面板；已经有 panelRoot 就只补内容
    private void buildPanel()
    {
        font = Resources.Load<TMP_FontAsset>("Fonts/SourceHanSerifSC-Bold SDF");
        if (font == null) Debug.LogError("属性页没找到字体 Resources/Fonts/SourceHanSerifSC-Bold SDF");
        rowFont = font;

        if (panelRoot == null) panelRoot = buildOwnCanvas();
        buildContent(panelRoot);
        buildHintTab(panelRoot.parent as RectTransform);
        isBuilt = true;
    }

    //右下角常驻一个小提示，告诉玩家 C 键能开属性页
    private void buildHintTab(RectTransform canvasRoot)
    {
        if (canvasRoot == null) return;

        RectTransform tab = newRect("keyHint", canvasRoot);
        tab.anchorMin = new Vector2(1f, 0f);
        tab.anchorMax = new Vector2(1f, 0f);
        tab.pivot = new Vector2(1f, 0f);
        tab.anchoredPosition = new Vector2(-40f, 36f);
        tab.sizeDelta = new Vector2(132f, 34f);
        tab.localRotation = Quaternion.Euler(0f, 0f, -1.2f);

        Image tabBg = tab.gameObject.AddComponent<Image>();
        tabBg.color = Color.white;
        tabBg.raycastTarget = false;

        TextMeshProUGUI tabText = newText("keyHintText", tab, "C 属性", 19, INK);
        tabText.alignment = TextAlignmentOptions.Center;
        tabText.rectTransform.anchorMin = Vector2.zero;
        tabText.rectTransform.anchorMax = Vector2.one;
        tabText.rectTransform.offsetMin = Vector2.zero;
        tabText.rectTransform.offsetMax = Vector2.zero;
    }

    //自建一个屏幕空间画布放面板
    private RectTransform buildOwnCanvas()
    {
        GameObject canvasGo = new GameObject("statSheetCanvas");
        Canvas canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 40;
        CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        canvasGo.AddComponent<GraphicRaycaster>();

        RectTransform root = new GameObject("panel").AddComponent<RectTransform>();
        root.SetParent(canvasGo.transform, false);
        root.anchorMin = new Vector2(0f, 0f);
        root.anchorMax = new Vector2(0f, 0f);
        root.pivot = new Vector2(0f, 0f);
        root.anchoredPosition = new Vector2(60f, 110f);
        root.sizeDelta = new Vector2(PANEL_W, PANEL_H);
        //稍微歪一点，贴合纸片感
        root.localRotation = Quaternion.Euler(0f, 0f, -1.2f);

        Image bg = root.gameObject.AddComponent<Image>();
        bg.color = PAPER;
        bg.raycastTarget = false;
        return root;
    }

    //标题条 + 两段列表 + 身体档位行
    private void buildContent(RectTransform root)
    {
        float y = 0f;

        //黑标题条
        RectTransform titleBar = newRect("titleBar", root);
        titleBar.anchorMin = new Vector2(0f, 1f);
        titleBar.anchorMax = new Vector2(1f, 1f);
        titleBar.pivot = new Vector2(0.5f, 1f);
        titleBar.anchoredPosition = new Vector2(0f, 0f);
        titleBar.sizeDelta = new Vector2(0f, 62f);
        titleBar.localRotation = Quaternion.Euler(0f, 0f, -1.6f);
        Image titleBg = titleBar.gameObject.AddComponent<Image>();
        titleBg.color = INK;
        titleBg.raycastTarget = false;

        TextMeshProUGUI title = newText("title", titleBar, "STATUS", FONT_TITLE, Color.white);
        title.rectTransform.anchorMin = new Vector2(0f, 0f);
        title.rectTransform.anchorMax = new Vector2(1f, 1f);
        title.rectTransform.offsetMin = new Vector2(20f, 0f);
        title.rectTransform.offsetMax = new Vector2(-20f, 0f);
        title.enableWordWrapping = false;

        //标题下面的白色小纸条写“属性”
        RectTransform tag = newRect("tag", root);
        tag.anchorMin = new Vector2(0f, 1f);
        tag.anchorMax = new Vector2(0f, 1f);
        tag.pivot = new Vector2(0f, 1f);
        tag.anchoredPosition = new Vector2(30f, -52f);
        tag.sizeDelta = new Vector2(96f, 30f);
        tag.localRotation = Quaternion.Euler(0f, 0f, 1.4f);
        Image tagBg = tag.gameObject.AddComponent<Image>();
        tagBg.color = Color.white;
        tagBg.raycastTarget = false;
        TextMeshProUGUI tagText = newText("tagText", tag, "属 性", FONT_SECTION, INK);
        tagText.alignment = TextAlignmentOptions.Center;
        tagText.rectTransform.anchorMin = Vector2.zero;
        tagText.rectTransform.anchorMax = Vector2.one;
        tagText.rectTransform.offsetMin = Vector2.zero;
        tagText.rectTransform.offsetMax = Vector2.zero;

        y = -96f;
        y = buildSection(root, "属 性", statIDsOfGroup("attribute"), 0, y);
        y -= 6f;
        y = buildSection(root, "技 能", statIDsOfGroup("skill"), 1, y);

        //底部身体档位一行（正文里 {body.chest} 会用到，顺手显示）
        RectTransform bodyRow = newRect("bodyLine", root);
        bodyRow.anchorMin = new Vector2(0f, 1f);
        bodyRow.anchorMax = new Vector2(1f, 1f);
        bodyRow.pivot = new Vector2(0.5f, 1f);
        bodyRow.anchoredPosition = new Vector2(0f, y - 4f);
        bodyRow.sizeDelta = new Vector2(-48f, 26f);
        bodyLine = newText("bodyText", bodyRow, "", 18, INK);
        bodyLine.rectTransform.anchorMin = Vector2.zero;
        bodyLine.rectTransform.anchorMax = Vector2.one;
        bodyLine.rectTransform.offsetMin = Vector2.zero;
        bodyLine.rectTransform.offsetMax = Vector2.zero;
        bodyLine.enableWordWrapping = false;
    }

    //按分组从数值表里取ID，顺序沿用 statTable.json
    private string[] statIDsOfGroup(string group)
    {
        List<string> ids = new List<string>();
        if (stats == null) return ids.ToArray();

        foreach (statDefinition def in stats.Definitions)
        {
            if (def == null || string.IsNullOrWhiteSpace(def.id)) continue;
            if (!string.Equals(def.group, group, System.StringComparison.OrdinalIgnoreCase)) continue;

            ids.Add(def.id);
        }

        return ids.ToArray();
    }

    //一段：小标题 + 若干行，返回下一个可用的 y
    private float buildSection(RectTransform root, string title, string[] statIDs, int colorIndex, float y)
    {
        RectTransform head = newRect("head", root);
        head.anchorMin = new Vector2(0f, 1f);
        head.anchorMax = new Vector2(1f, 1f);
        head.pivot = new Vector2(0.5f, 1f);
        head.anchoredPosition = new Vector2(0f, y);
        head.sizeDelta = new Vector2(-48f, HEAD_H);
        TextMeshProUGUI headText = newText("headText", head, title, FONT_SECTION, INK);
        headText.rectTransform.anchorMin = Vector2.zero;
        headText.rectTransform.anchorMax = Vector2.one;
        headText.rectTransform.offsetMin = Vector2.zero;
        headText.rectTransform.offsetMax = Vector2.zero;
        y -= HEAD_H + 2f;

        for (int i = 0; i < statIDs.Length; i++)
        {
            buildRow(root, statIDs[i], colorIndex, y);
            y -= ROW_H;
        }
        return y;
    }

    //一行：名字 + 细条 + “当前 / 上限”
    private void buildRow(RectTransform root, string statID, int colorIndex, float y)
    {
        RectTransform row = newRect("row", root);
        row.anchorMin = new Vector2(0f, 1f);
        row.anchorMax = new Vector2(1f, 1f);
        row.pivot = new Vector2(0.5f, 1f);
        row.anchoredPosition = new Vector2(0f, y);
        row.sizeDelta = new Vector2(-56f, ROW_H);

        TextMeshProUGUI nameText = newText("name", row, stats.GetStatLabel(statID), FONT_ROW, INK);
        nameText.rectTransform.anchorMin = new Vector2(0f, 0f);
        nameText.rectTransform.anchorMax = new Vector2(0f, 1f);
        nameText.rectTransform.pivot = new Vector2(0f, 0.5f);
        nameText.rectTransform.anchoredPosition = Vector2.zero;
        nameText.rectTransform.sizeDelta = new Vector2(84f, 0f);
        nameText.enableWordWrapping = false;

        //细条背景
        RectTransform barBack = newRect("barBack", row);
        barBack.anchorMin = new Vector2(0f, 0.5f);
        barBack.anchorMax = new Vector2(0f, 0.5f);
        barBack.pivot = new Vector2(0f, 0.5f);
        barBack.anchoredPosition = new Vector2(88f, 0f);
        barBack.sizeDelta = new Vector2(200f, 8f);
        Image barBg = barBack.gameObject.AddComponent<Image>();
        barBg.color = BAR_BACK;
        barBg.raycastTarget = false;

        //填充条
        RectTransform barFill = newRect("barFill", barBack);
        barFill.anchorMin = new Vector2(0f, 0f);
        barFill.anchorMax = new Vector2(0f, 1f);
        barFill.pivot = new Vector2(0f, 0.5f);
        barFill.anchoredPosition = Vector2.zero;
        barFill.sizeDelta = Vector2.zero;
        Image fill = barFill.gameObject.AddComponent<Image>();
        fill.color = BAR_COLORS[colorIndex];
        fill.raycastTarget = false;

        TextMeshProUGUI value = newText("value", row, "", 18, INK);
        value.rectTransform.anchorMin = new Vector2(1f, 0f);
        value.rectTransform.anchorMax = new Vector2(1f, 1f);
        value.rectTransform.pivot = new Vector2(1f, 0.5f);
        value.rectTransform.anchoredPosition = Vector2.zero;
        value.rectTransform.sizeDelta = new Vector2(92f, 0f);
        value.alignment = TextAlignmentOptions.Right;
        value.enableWordWrapping = false;

        rowView view = new rowView
        {
            statID = statID,
            valueText = value,
            fill = fill,
            barWidth = 200f
        };
        rows.Add(view);
    }

    //按当前数值刷新所有行
    private void refreshRows()
    {
        for (int i = 0; i < rows.Count; i++)
        {
            rowView view = rows[i];
            if (view.valueText == null) continue;
            if (!stats.TryGetStat(view.statID, out int current, out int max))
            {
                view.valueText.text = "--";
                setFill(view, 0f);
                continue;
            }
            view.valueText.text = $"{current} / {max}";
            float ratio = max > 0 ? Mathf.Clamp01((float)current / max) : 0f;
            setFill(view, ratio);
        }

        if (bodyLine != null)
        {
            //身体档位词走 TryGetBodyDisplay，正文 {body.chest} 用的是同一套换算
            string chestText = stats.TryGetBodyDisplay("chest", out string chest) ? chest : "--";
            string buttText = stats.TryGetBodyDisplay("butt", out string butt) ? butt : "--";
            bodyLine.text = $"身体：胸部 {chestText}　臀部 {buttText}";
        }
    }

    //填充条宽度 = 比例 * 条宽
    private void setFill(rowView view, float ratio)
    {
        if (view.fill == null) return;
        RectTransform rt = view.fill.rectTransform;
        rt.anchorMin = new Vector2(0f, 0f);
        rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = new Vector2(view.barWidth * ratio, 0f);
    }

    //开合面板
    public void setOpen(bool open)
    {
        isOpen = open;
        if (panelRoot != null) panelRoot.gameObject.SetActive(open);
        if (open) refreshRows();
    }

    //建一个空 RectTransform
    private static RectTransform newRect(string name, Transform parent)
    {
        GameObject go = new GameObject(name);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.SetParent(parent, false);
        return rt;
    }

    //建一个文本
    private TextMeshProUGUI newText(string name, Transform parent, string content, int size, Color color)
    {
        GameObject go = new GameObject(name);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.SetParent(parent, false);
        TextMeshProUGUI text = go.AddComponent<TextMeshProUGUI>();
        if (rowFont != null) text.font = rowFont;
        text.text = content;
        text.fontSize = size;
        text.color = color;
        text.raycastTarget = false;
        text.alignment = TextAlignmentOptions.Left;
        return text;
    }
}
