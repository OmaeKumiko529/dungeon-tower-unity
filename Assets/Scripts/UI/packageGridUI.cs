using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

//背包界面：P5风格的竖排物品列表，右侧放射菜单和详情面板都是代码画的
public class packageGridUI : MonoBehaviour
{
    //设计稿尺寸与底图中心
    private const float BaseCenterX = 1289f; //底图中心在设计稿里的x
    private const float BaseCenterY = 730f; //底图中心在设计稿里的y
    private const float BaseWidth = 2360f; //底图原始宽度
    private const float BaseHeight = 1266f; //底图原始高度
    private const float BaseOffsetX = 9f; //底图中心相对画布中心的偏移
    private const float BaseOffsetY = -10f;

    //列表行布局，设计稿像素，左上角原点
    private static readonly int[] RowTop = { 459, 544, 623, 706, 790 };
    private static readonly int[] RowHeight = { 54, 55, 54, 55, 55 };
    private static readonly int[] RowStagger = { 0, 21, 51, 81, 109 }; //手绘错落感，往下逐行偏右
    private const int RowBaseX = 203; //第一行徽章左边缘
    private const int NameOffsetX = 278; //名字相对徽章左边缘
    private const int CountOffsetX = 734; //数量相对徽章左边缘
    private const int StampOffsetX = 858; //印章相对徽章左边缘
    private const int VisibleRows = 5; //一屏显示几行
    private const int CapacityTotal = 64; //背包容量上限

    //选中白条，设计稿像素
    private const float BandLeft = 0f;
    private const float BandRight = 1520f;
    private const float BandTop = 606f;
    private const float BandBottom = 694f;

    //放射菜单，设计稿像素
    private const float RadialCenterX = 1785f; //底图中心
    private const float RadialCenterY = 700f;
    private const float RadialBaselineY = 650f; //菜单对齐的基准行中心
    private const float BandBaseY = 650f; //白条对齐的基准行中心

    //行动画，设计稿像素
    private const float MarkerShift = 69f; //标记行在错落基础上再向右弹出
    private const float RowEnterOffset = 90f; //行入场时从右边滑进来
    private const float RowRemoveOffset = 420f; //丢弃时行向左滑出

    //字体尺寸
    private const float NameFontSize = 56f;
    private const float CountFontSize = 56f;
    private const float CapacityFontSize = 42f;
    private const float CapacityValueFontSize = 66f;
    private const float GoldFontSize = 60f;
    private const float BubbleFontSize = 34f;

    //放射菜单选项文字（键位方框+白字），设计稿像素
    private const float OptionFontSize = 50f; //选项中文大小
    private const float OptionKeyFontSize = 26f; //键位方框里的字母大小
    private const float OptionKeySize = 47f; //键位方框边长
    private const float OptionKeyStroke = 4.5f; //键位方框描边粗细
    private const float OptionKeyRadius = 12f; //键位方框圆角
    private const float OptionKeyGap = 12f; //键位方框和文字的间距

    //配色
    private static readonly Color TextColor = new(0.08f, 0.08f, 0.08f, 1f);
    private const float CursorAlpha = 0.25f; //光标行的白块透明度

    [Header("背包数据")]
    [SerializeField] private packageSystem system; //背包数据来源，没连时自动在场景里找
    [SerializeField] private playerStats player; //使用装备时找它，没连时自动在场景里找

    [Header("字体")]
    [SerializeField] private TMP_FontAsset slotFont; //宋体字，没连时用TMP默认字体
    [SerializeField] private TMP_FontAsset optionFont; //放射菜单选项的粗黑体，没连时取系统微软雅黑

    //背包数据
    private readonly List<packageSlot> slots = new();

    //列表控件，按行复用
    private readonly List<Image> rowTags = new();
    private readonly List<Image> rowStamps = new();
    private readonly List<TMP_Text> rowNames = new();
    private readonly List<TMP_Text> rowCounts = new();
    private readonly List<packageGridRow> rowHits = new();

    //行容器：整行移动用在标记、入场和丢弃上
    private readonly List<RectTransform> rowRoots = new();
    private readonly List<float> rowShift = new();
    private readonly List<float> rowShiftFrom = new();
    private readonly List<float> rowShiftTarget = new();
    private readonly List<float> rowShiftTimer = new();
    private readonly List<float> rowShiftDuration = new();
    private readonly List<float> countPunch = new();
    private int markerRow = -1; //当前带右移标记的行
    private float rowEnterTime = 999f; //行入场动画用的时间
    private int removeRow = -1; //正在滑出的行
    private float removeTime = -1f; //行滑出的进度时间
    private float bandPulse; //白条落定的回弹量
    private float radialOpenTime = 999f; //刀片展开动画用的时间
    private float radialTuckTime = -1f; //切换选中项时刀片收起用的时间
    private RectTransform hubRect;
    private float detailCloseTime = -1f; //详情收起动画的进度时间

    //图标与印章
    private readonly Dictionary<string, Sprite> tagSprites = new();
    private readonly Dictionary<string, Sprite> stampSprites = new();
    private readonly Dictionary<int, Sprite> iconSprites = new();

    //界面根节点，重载后重建时复用
    private RectTransform uiRoot;

    //放射菜单
    private RectTransform radialGroup;
    private CanvasGroup hubGroup;
    private bool radialWanted; //有选中项时菜单才展开
    private bool radialShown; //刀片当前是否处于展开状态
    private RectTransform bandRect;
    private RectTransform cursorRect;
    private TMP_Text capacityValue;
    private TMP_Text goldText;
    private TMP_Text expText;

    private readonly List<packageRadialBlade> blades = new();

    //详情面板（运行时生成）
    private RectTransform detailPanel;
    private Image detailIconImage;
    private Image detailPropImage;
    private TMP_Text detailNameText;
    private TMP_Text detailTypeText;
    private TMP_Text detailCountText;
    private TMP_Text detailDescText;
    private TMP_Text detailModsText;
    private TMP_Text detailEffectsText;
    private float detailAnimTimer = 999f;

    private TMP_FontAsset font;
    private TMP_FontAsset numberFont;
    private TMP_FontAsset labelFont; //放射菜单选项文字用的粗黑体
    private Sprite keycapSprite; //键位方框，运行时画出来的小贴图
    private bool ready;
    private bool detailOpen;
    private int selected = -1; //确认选中的行，-1表示没选中
    private int cursor = -1; //光标停的行，挪过去不算选中
    private int windowStart; //列表第一行对应背包里的第几条
    private float rowOffset; //白条和放射菜单当前对齐的行中心
    private float rowOffsetTarget;
    private float cursorOffset; //光标白块当前对齐的行中心
    private float cursorOffsetTarget;

    //背包界面打开时由packageUI调用：整个界面在这里生成
    public void Initialize()
    {
        font = slotFont;
        //没给字体就退回TMP默认字体，中文可能会缺字
        if (font == null) font = TMP_Settings.defaultFontAsset;
        if (font == null) Debug.LogError("packageGridUI拿不到宋体字体，列表里的中文不会显示");
        numberFont = TMP_Settings.defaultFontAsset;

        //选项文字优先用Inspector连的粗黑体，没连就临时从系统字体生成一份
        labelFont = optionFont;
        if (labelFont == null) labelFont = loadSystemLabelFont();
        if (labelFont == null) labelFont = font;

        //背包和背包界面在同一个场景里，没连的话直接找
        if (system == null) system = FindAnyObjectByType<packageSystem>();
        if (system == null) Debug.LogError("packageGridUI找不到场景里的packageSystem，背包列表不会显示物品");
        if (player == null) player = FindAnyObjectByType<playerStats>();

        //重载脚本后可能还留着上一份界面，先清掉
        Transform oldRoot = transform.Find("p5ui");
        if (oldRoot != null) DestroyImmediate(oldRoot.gameObject);
        ClearRows();

        fitPackageBase();
        loadSprites();
        loadIcons();
        keycapSprite = buildOptionKeycap();
        buildStatic();
        buildRows();
        buildRadial();
        buildDetail();

        ready = true;
        Refresh();
    }

    //背包每次打开时刷新一遍
    private void OnEnable()
    {
        if (!ready) return;

        detailOpen = false;
        if (detailPanel != null) detailPanel.gameObject.SetActive(false);
        //每次打开都不算选中，光标也还没落到任何一行
        selected = -1;
        cursor = -1;
        playOpenAnims();
        Refresh();
        playDetailPanelAnim();
    }

    private void Update()
    {
        if (!ready) return;

        //白条和放射菜单滑到当前行
        float t = 1f - Mathf.Exp(-18f * Time.deltaTime);
        rowOffset = Mathf.Lerp(rowOffset, rowOffsetTarget, t);
        applyRowOffset();
        updateCursorHighlight();
        animateBlades(Time.deltaTime);
        animateRows(Time.deltaTime);
        animateDetailPanel(Time.deltaTime);

        handleInput();
    }

    //把底图改成设计稿尺寸和位置，之后所有坐标都按设计稿像素换算
    private void fitPackageBase()
    {
        RectTransform rect = transform as RectTransform;
        rect.sizeDelta = new Vector2(BaseWidth, BaseHeight);
        rect.anchoredPosition = new Vector2(BaseOffsetX, BaseOffsetY);
    }

    //设计稿像素转界面局部坐标，左上角原点
    private static Vector2 designPoint(float x, float y)
    {
        return new Vector2(x - BaseCenterX, BaseCenterY - y);
    }

    //读切片：徽章/刀片/hub/印章/底图/横幅/气泡/立绘
    private void loadSprites()
    {
        tagSprites.Clear();
        stampSprites.Clear();

        foreach (Sprite sprite in Resources.LoadAll<Sprite>("UI/itemProp"))
        {
            if (sprite == null) continue;
            switch (sprite.name)
            {
                case "itemProp_0": tagSprites["equip"] = sprite; break;
                case "itemProp_3": tagSprites["cons"] = sprite; break;
                case "itemProp_4": tagSprites["mater"] = sprite; break;
                case "itemProp_1": tagSprites["discard"] = sprite; break;
                case "itemProp_5": tagSprites["use"] = sprite; break;
                case "itemProp_6": tagSprites["detail"] = sprite; break;
                case "itemProp_2": tagSprites["hub"] = sprite; break;
            }
        }

        foreach (Sprite sprite in Resources.LoadAll<Sprite>("UI/equipProp"))
        {
            if (sprite == null) continue;
            switch (sprite.name)
            {
                case "holiness": stampSprites["holy"] = sprite; break;
                case "physics": stampSprites["physical"] = sprite; break;
                case "allure": stampSprites["charm"] = sprite; break;
                case "consumable": stampSprites["consumable"] = sprite; break;
                case "material": stampSprites["material"] = sprite; break;
            }
        }

        tagSprites["banner"] = firstSprite("UI/banner_bottom");
        tagSprites["bubble"] = firstSprite("UI/dialogBox");
        tagSprites["hero"] = firstSprite("Characters/hero_ca_q_lucency");
    }

    //取单图剪影的第一个精灵
    private static Sprite firstSprite(string path)
    {
        Sprite[] sprites = Resources.LoadAll<Sprite>(path);
        if (sprites == null || sprites.Length == 0)
        {
            Debug.LogError($"packageGridUI找不到Resources/{path}里的图");
            return null;
        }
        return sprites[0];
    }

    //详情面板用的大图标，按Gui_icons_数字取
    private void loadIcons()
    {
        iconSprites.Clear();

        foreach (Sprite sprite in Resources.LoadAll<Sprite>("Icon/Gui_icons"))
        {
            if (sprite == null) continue;
            string[] parts = sprite.name.Split('_');
            if (parts.Length < 2) continue;
            if (!int.TryParse(parts[parts.Length - 1], out int index)) continue;
            iconSprites[index] = sprite;
        }
    }

    private Sprite getIcon(int index)
    {
        return iconSprites.TryGetValue(index, out Sprite sprite) ? sprite : null;
    }

    //固定的底图内容：白条、放射底图、横幅、金币经验、气泡、立绘、容量
    private void buildStatic()
    {
        RectTransform root = createRect("p5ui", transform as RectTransform, new Vector2(1f, 1f), Vector2.zero);
        root.SetSiblingIndex(0);
        uiRoot = root;

        //白条先画，垫在列表下面
        Image band = createImage("band", root, designSize(BandRight - BandLeft, BandBottom - BandTop),
            designPoint((BandLeft + BandRight) * 0.5f, (BandTop + BandBottom) * 0.5f), Color.white);
        bandRect = band.rectTransform;

        //光标行的高亮白块，跟着鼠标和键盘走
        Image cursorMark = createImage("cursor", root, designSize(BandRight - BandLeft, BandBottom - BandTop),
            designPoint((BandLeft + BandRight) * 0.5f, (BandTop + BandBottom) * 0.5f), new Color(1f, 1f, 1f, CursorAlpha));
        cursorRect = cursorMark.rectTransform;
        cursorRect.gameObject.SetActive(false);

        //放射菜单整体：底图+刀片+hub，随选中行上下滑
        radialGroup = createRect("radial", root, new Vector2(950f, 720f), designPoint(RadialCenterX, RadialCenterY));

        //底部撕纸横幅和金币/经验
        Image banner = createImage("banner", root, new Vector2(1923f, 174f), designPoint(1251.5f, 1317f), Color.white);
        banner.sprite = getTag("banner");
        goldText = createText("gold", root, new Vector2(420f, 90f), designPoint(748f, 1282f), GoldFontSize,
            TextAlignmentOptions.MidlineLeft, numberFont);
        goldText.fontStyle = FontStyles.Bold;
        expText = createText("exp", root, new Vector2(460f, 90f), designPoint(1133f, 1280f), GoldFontSize,
            TextAlignmentOptions.MidlineLeft, numberFont);
        expText.fontStyle = FontStyles.Bold;
        //设计稿金币经验是窄体粗字，横向压到0.78
        goldText.rectTransform.localScale = new Vector3(0.78f, 1f, 1f);
        expText.rectTransform.localScale = new Vector3(0.78f, 1f, 1f);
        SetGoldExp(2300, 3);

        //左下Q版立绘和对话气泡
        Image hero = createImage("hero", root, designSize(423.6f, 706.2f), designPoint(152.8f, 1264.1f), Color.white);
        hero.sprite = getTag("hero");
        //立绘切片可能被重导入成整图，按精灵原始尺寸再缩到设计稿的0.6
        if (hero.sprite != null)
        {
            hero.SetNativeSize();
            hero.rectTransform.localScale = new Vector3(0.6f, 0.6f, 1f);
        }
        Image bubble = createImage("bubble", root, designSize(411f, 244.5f), designPoint(493.5f, 1127.25f), Color.white);
        bubble.sprite = getTag("bubble");
        createText("bubbleLine1", root, new Vector2(520f, 60f), designPoint(331f, 1078f), BubbleFontSize,
            TextAlignmentOptions.MidlineLeft, font).text = "让我看看身上带了什么。";
        createText("bubbleLine2", root, new Vector2(520f, 60f), designPoint(331f, 1136f), BubbleFontSize,
            TextAlignmentOptions.MidlineLeft, font).text = "要使用哪个道具呢？";

        //容量文字
        createText("capacityLabel", root, new Vector2(240f, 70f), designPoint(1255f, 917f), CapacityFontSize,
            TextAlignmentOptions.MidlineLeft, font).text = "背包容量";
        capacityValue = createText("capacityValue", root, new Vector2(260f, 80f), designPoint(1437f, 919f),
            CapacityValueFontSize, TextAlignmentOptions.MidlineLeft, numberFont);
        capacityValue.fontStyle = FontStyles.Bold;


    }

    //清空列表控件缓存
    private void ClearRows()
    {
        rowTags.Clear();
        rowStamps.Clear();
        rowNames.Clear();
        rowCounts.Clear();
        rowHits.Clear();
        rowRoots.Clear();
        rowShift.Clear();
        rowShiftFrom.Clear();
        rowShiftTarget.Clear();
        rowShiftTimer.Clear();
        rowShiftDuration.Clear();
        countPunch.Clear();
        markerRow = -1;
        removeRow = -1;
        removeTime = -1f;
    }

    //5行列表：徽章、名字、数量、印章，行可点可悬停
    private void buildRows()
    {
        RectTransform root = uiRoot;
        if (root == null) return;
        ClearRows();

        for (int i = 0; i < VisibleRows; i++)
        {
            int top = RowTop[i];
            int height = RowHeight[i];
            int left = RowBaseX + RowStagger[i];
            float centerY = top + height * 0.5f;
            //每行套一个容器，标记和入场动画都靠它整行移动
            RectTransform rowRoot = createRect("row_" + i, root, Vector2.zero, Vector2.zero);

            Image tag = createImage("tag_" + i, rowRoot, new Vector2(247f, 63f),
                designPoint(left - 1 + 123.5f, top - 1 + 31.5f), Color.white);
            Image stamp = createImage("stamp_" + i, rowRoot, new Vector2(270f, 54f),
                designPoint(left + StampOffsetX + 135f, centerY), Color.white);
            TMP_Text name = createText("name_" + i, rowRoot, new Vector2(560f, 70f),
                designPoint(left + NameOffsetX, centerY + 2f), NameFontSize, TextAlignmentOptions.MidlineLeft, font);
            TMP_Text count = createText("count_" + i, rowRoot, new Vector2(150f, 70f),
                designPoint(left + CountOffsetX, centerY + 2f), CountFontSize, TextAlignmentOptions.MidlineLeft, numberFont);
            count.fontStyle = FontStyles.Bold;
            name.overflowMode = TextOverflowModes.Overflow;
            count.overflowMode = TextOverflowModes.Overflow;

            //整行的点击区域，透明图也要接射线
            Image hit = createImage("hit_" + i, rowRoot, new Vector2(1500f, height + 24f),
                designPoint(750f, centerY), new Color(1f, 1f, 1f, 0f));
            hit.raycastTarget = true;
            packageGridRow row = hit.gameObject.AddComponent<packageGridRow>();
            row.owner = this;
            row.index = i;

            rowRoots.Add(rowRoot);
            rowShift.Add(0f);
            rowShiftFrom.Add(0f);
            rowShiftTarget.Add(0f);
            rowShiftTimer.Add(1f);
            rowShiftDuration.Add(0.2f);
            countPunch.Add(0f);
            rowTags.Add(tag);
            rowStamps.Add(stamp);
            rowNames.Add(name);
            rowCounts.Add(count);
            rowHits.Add(row);
        }
    }

    //放射菜单：三把刀片加中心hub
    private void buildRadial()
    {
        blades.Clear();
        addBlade("discard", new Vector2(-58f, 198.5f), new Vector2(428f, 253f), RadialAction.Discard);
        addBlade("use", new Vector2(-22.5f, 80.5f), new Vector2(409f, 155f), RadialAction.Use);
        addBlade("detail", new Vector2(-38.5f, -80.5f), new Vector2(397f, 251f), RadialAction.Detail);
        //选项文字按设计稿贴在刀片上：左边键位方框，右边粗白字
        addOptionLabel(blades[0], "丢弃", "Q", new Vector2(57f, 23f), 30f);
        addOptionLabel(blades[1], "使用", "U", new Vector2(88.5f, -5.5f), 2f);
        addOptionLabel(blades[2], "详细", "A", new Vector2(14f, 17f), -22f);
        Image hub = createImage("hub", radialGroup, new Vector2(70f, 61f), new Vector2(-236f, 51.5f), Color.white);
        hub.sprite = getTag("hub");
        hubRect = hub.rectTransform;
        //没有选中项时连hub一起淡掉
        hubGroup = hub.gameObject.AddComponent<CanvasGroup>();
        hubGroup.alpha = 0f;
    }

    private void addBlade(string key, Vector2 position, Vector2 size, RadialAction action)
    {
        Image image = createImage(key, radialGroup, size, position, Color.white);
        image.sprite = getTag(key);
        image.raycastTarget = true;
        packageRadialBlade blade = image.gameObject.AddComponent<packageRadialBlade>();
        blade.owner = this;
        blade.action = action;
        blade.rect = image.rectTransform;
        blade.home = position;
        blade.group = image.gameObject.AddComponent<CanvasGroup>();
        blades.Add(blade);
    }

    //刀片上的选项文字：键位方框+字母+中文，整条跟着刀片的角度转
    private void addOptionLabel(packageRadialBlade blade, string label, string keyName, Vector2 offset, float angle)
    {
        if (blade == null) return;
        float textWidth = OptionFontSize * label.Length;
        float totalWidth = OptionKeySize + OptionKeyGap + textWidth;
        RectTransform group = createRect("option", blade.rect, new Vector2(totalWidth, OptionKeySize), offset);
        group.localRotation = Quaternion.Euler(0f, 0f, angle);

        //键位方框和框里的字母
        Vector2 keyPos = new(-totalWidth * 0.5f + OptionKeySize * 0.5f, 0f);
        Image keycap = createImage("keycap", group, new Vector2(OptionKeySize, OptionKeySize), keyPos, Color.white);
        keycap.sprite = keycapSprite;
        TMP_Text keyText = createText("key", group, new Vector2(OptionKeySize, OptionKeySize), keyPos,
            OptionKeyFontSize, TextAlignmentOptions.Center, labelFont);
        keyText.text = keyName;
        keyText.color = Color.white;

        //选项中文从键位方框右边开始
        TMP_Text text = createText("label", group, new Vector2(textWidth + 40f, OptionKeySize),
            new Vector2(-totalWidth * 0.5f + OptionKeySize + OptionKeyGap, 0f), OptionFontSize,
            TextAlignmentOptions.MidlineLeft, labelFont);
        text.text = label;
        text.color = Color.white;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.overflowMode = TextOverflowModes.Overflow;
    }

    //选项文字用设计稿同款的粗黑体，找系统里的微软雅黑Bold临时生成
    private static TMP_FontAsset loadSystemLabelFont()
    {
        TMP_FontAsset systemFont = TMP_FontAsset.CreateFontAsset("Microsoft YaHei", "Bold", 90);
        if (systemFont == null) Debug.LogWarning("packageGridUI找不到系统微软雅黑，选项文字退回宋体");
        return systemFont;
    }

    private Sprite getTag(string key)
    {
        return tagSprites.TryGetValue(key, out Sprite sprite) ? sprite : null;
    }

    //按当前背包刷新列表和容量
    private void Refresh()
    {
        slots.Clear();
        if (system != null) slots.AddRange(system.GetBagSnapshot());
        capacityValue.text = slots.Count + "\\" + CapacityTotal;

        if (slots.Count == 0)
        {
            selected = -1;
            cursor = -1;
        }
        else
        {
            selected = Mathf.Clamp(selected, -1, slots.Count - 1);
            cursor = Mathf.Clamp(cursor, -1, slots.Count - 1);
        }
        int oldStart = windowStart;
        clampWindow();
        //翻页后整页行重新滑入，别让内容硬跳
        if (windowStart != oldStart) rowEnterTime = 0f;

        //界面还没建好时别刷，等Initialize建完再来
        if (rowTags.Count < VisibleRows) return;

        for (int i = 0; i < VisibleRows; i++)
        {
            int index = windowStart + i;
            bool hasItem = index < slots.Count;
            rowTags[i].gameObject.SetActive(hasItem);
            rowStamps[i].gameObject.SetActive(hasItem);
            rowNames[i].gameObject.SetActive(hasItem);
            rowCounts[i].gameObject.SetActive(hasItem);
            rowHits[i].gameObject.SetActive(hasItem);
            if (!hasItem) continue;

            packageSlot entry = slots[index];
            ItemType type = ItemType.Consumable;
            if (system != null) system.TryGetType(entry.id, out type);

            rowTags[i].sprite = tagSprite(type);
            rowStamps[i].sprite = stampSprite(entry.id, type);
            rowTags[i].enabled = rowTags[i].sprite != null;
            rowStamps[i].enabled = rowStamps[i].sprite != null;
            rowNames[i].text = system == null ? entry.id : system.GetDisplayName(entry.id);
            rowCounts[i].text = "×" + entry.count;
            //任务物品没有徽章，跳过尺寸对齐，避免空图报错
            if (rowTags[i].sprite != null) fitTag(i, rowTags[i]);
        }

        applyLayout();
        if (detailOpen) updateDetail();
    }

    //徽章：三种类型，任务物品不显示
    private Sprite tagSprite(ItemType type)
    {
        switch (type)
        {
            case ItemType.Equipment: return getTag("equip");
            case ItemType.Consumable: return getTag("cons");
            case ItemType.Material: return getTag("mater");
            default: return null;
        }
    }

    //印章：装备按词条，道具按消耗/素材
    private Sprite stampSprite(string id, ItemType type)
    {
        if (type == ItemType.Equipment)
        {
            string prop = system == null ? null : system.GetEquipProp(id);
            if (string.IsNullOrEmpty(prop) || !stampSprites.TryGetValue(prop, out Sprite stamp)) return null;
            return stamp;
        }
        if (type == ItemType.Consumable) return stampSprites.TryGetValue("consumable", out Sprite c) ? c : null;
        if (type == ItemType.Material) return stampSprites.TryGetValue("material", out Sprite m) ? m : null;
        return null;
    }

    //徽章按各自切片的原始大小摆，左上角对齐设计稿位置
    private void fitTag(int row, Image tag)
    {
        if (tag == null || tag.sprite == null) return;

        int top = RowTop[row];
        int left = RowBaseX + RowStagger[row];
        Vector2 size = tag.sprite.rect.size;
        tag.rectTransform.sizeDelta = size;
        tag.rectTransform.anchoredPosition = designPoint(left - 1 + size.x * 0.5f, top - 1 + size.y * 0.5f);
    }

    //窗口跟着光标走，保证光标那行在屏幕里
    private void clampWindow()
    {
        if (slots.Count <= VisibleRows)
        {
            windowStart = 0;
            return;
        }
        int focus = cursor >= 0 ? cursor : selected;
        if (focus >= 0)
        {
            if (focus < windowStart) windowStart = focus;
            if (focus >= windowStart + VisibleRows) windowStart = focus - VisibleRows + 1;
        }
        windowStart = Mathf.Clamp(windowStart, 0, slots.Count - VisibleRows);
    }

    //按当前选中行摆白条和放射菜单
    private void applyLayout()
    {
        bool valid = slots.Count > 0 && selected >= 0 && selected < slots.Count
            && selected >= windowStart && selected < windowStart + VisibleRows;
        radialWanted = valid;
        if (!valid)
        {
            bandRect.gameObject.SetActive(false);
            setMarkerRow(-1);

            return;
        }

        int row = selected - windowStart;
        rowOffsetTarget = rowCenter(row) - BandBaseY;
        bandRect.gameObject.SetActive(true);
        setMarkerRow(row);
        applyRowOffset();
    }

    //白条和放射菜单相对基准行的位移
    private void applyRowOffset()
    {
        if (bandRect == null || radialGroup == null) return;

        Vector2 bandHome = designPoint((BandLeft + BandRight) * 0.5f, BandBaseY);
        bandRect.anchoredPosition = bandHome + new Vector2(0f, -rowOffset);

        Vector2 radialHome = designPoint(RadialCenterX, RadialCenterY);
        radialGroup.anchoredPosition = radialHome + new Vector2(0f, -rowOffset);
    }

    //光标白块跟着光标行滑，不算选中
    private void updateCursorHighlight()
    {
        if (cursorRect == null) return;

        int row = cursor >= 0 ? cursor - windowStart : -1;
        bool visible = row >= 0 && row < VisibleRows && cursor < slots.Count;
        if (visible)
        {
            cursorOffsetTarget = rowCenter(row) - BandBaseY;
            //从看不见变成看得见时直接落位，别从别的行滑过来
            if (!cursorRect.gameObject.activeSelf) cursorOffset = cursorOffsetTarget;
            else
            {
                float t = 1f - Mathf.Exp(-24f * Time.deltaTime);
                cursorOffset = Mathf.Lerp(cursorOffset, cursorOffsetTarget, t);
            }
        }
        else
        {
            cursorOffset = cursorOffsetTarget;
        }
        Vector2 cursorHome = designPoint((BandLeft + BandRight) * 0.5f, BandBaseY);
        cursorRect.anchoredPosition = cursorHome + new Vector2(0f, -cursorOffset);
        if (cursorRect.gameObject.activeSelf != visible) cursorRect.gameObject.SetActive(visible);
    }

    private static float rowCenter(int row)
    {
        //行号只对当前窗口内的5行有效
        if (row < 0 || row >= VisibleRows) return BandBaseY;
        return RowTop[row] + RowHeight[row] * 0.5f;
    }

    //======================== 列表行动画 ========================

    //标记行：选中或悬停的那行向右弹出
    private void setMarkerRow(int row)
    {
        if (markerRow == row) return;
        markerRow = row;
        for (int i = 0; i < rowShiftTarget.Count; i++)
        {
            float target = i == markerRow ? MarkerShift : 0f;
            if (rowShiftTarget[i] == target) continue;
            rowShiftFrom[i] = rowShift[i];
            rowShiftTarget[i] = target;
            rowShiftTimer[i] = 0f;
            //弹出比回位慢一点，甩出去更有力
            rowShiftDuration[i] = target > 0f ? 0.24f : 0.16f;
            bandPulse = 1f;
        }
    }

    //行动画：入场滑入、标记行右移、丢弃滑出
    private void animateRows(float deltaTime)
    {
        rowEnterTime += deltaTime;
        bandPulse = Mathf.MoveTowards(bandPulse, 0f, deltaTime * 4f);

        //丢弃的行滑完再刷新列表
        if (removeTime >= 0f)
        {
            removeTime += deltaTime;
            if (removeTime >= 0.2f)
            {
                removeTime = -1f;
                removeRow = -1;
                rowEnterTime = 0f;
                Refresh();
            }
        }

        for (int i = 0; i < rowRoots.Count; i++)
        {
            RectTransform rowRoot = rowRoots[i];
            if (rowRoot == null) continue;

            //标记行弹到右边，其余行回位
            if (rowShiftTimer[i] < rowShiftDuration[i])
            {
                rowShiftTimer[i] += deltaTime;
                float p = Mathf.Clamp01(rowShiftTimer[i] / rowShiftDuration[i]);
                float ease = rowShiftTarget[i] > rowShiftFrom[i] ? easeOutBack(p, 1.8f) : easeOutCubic(p);
                rowShift[i] = Mathf.LerpUnclamped(rowShiftFrom[i], rowShiftTarget[i], ease);
            }
            else rowShift[i] = rowShiftTarget[i];

            //打开背包或翻页时行从右边滑进来
            float enter = Mathf.Clamp01((rowEnterTime - i * 0.045f) / 0.26f);
            float offset = (1f - easeOutCubic(enter)) * RowEnterOffset;
            //丢弃的行往左滑出去
            if (i == removeRow && removeTime >= 0f)
            {
                float outT = Mathf.Clamp01(removeTime / 0.2f);
                offset -= easeInCubic(outT) * RowRemoveOffset;
            }
            rowRoot.anchoredPosition = new Vector2(rowShift[i] + offset, 0f);

            //数量变化时数字弹一下
            float punch = countPunch[i];
            if (punch > 0f) countPunch[i] = Mathf.MoveTowards(punch, 0f, deltaTime * 3.5f);
            rowCounts[i].rectTransform.localScale = Vector3.one * (1f + punch * 0.3f);
        }

        //白条和行一起落下，切换标记时压一下
        if (bandRect != null && bandRect.gameObject.activeSelf)
        {
            float open = Mathf.Clamp01(rowEnterTime / 0.26f);
            float stamp = easeOutBack(open, 2.2f);
            bandRect.localScale = new Vector3(Mathf.LerpUnclamped(0.2f, 1f, stamp) * (1f + bandPulse * 0.02f),
                Mathf.LerpUnclamped(0.55f, 1f, stamp) * (1f + bandPulse * 0.06f), 1f);
        }
    }

    //打开背包时列表和放射菜单重新入场
    private void playOpenAnims()
    {
        rowEnterTime = 0f;
        radialOpenTime = 0f;
        radialTuckTime = -1f;
        radialWanted = false;
        radialShown = false;
        bandPulse = 0f;
        markerRow = -1;
        removeRow = -1;
        removeTime = -1f;
        for (int i = 0; i < rowShift.Count; i++)
        {
            rowShift[i] = 0f;
            rowShiftFrom[i] = 0f;
            rowShiftTarget[i] = 0f;
            rowShiftTimer[i] = 1f;
        }
    }

    //======================== 输入 ========================

    private void handleInput()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null) return;
        //有行正在滑出时先不接受操作，避免列表刷到一半
        if (removeTime >= 0f) return;

        if (keyboard.upArrowKey.wasPressedThisFrame || keyboard.wKey.wasPressedThisFrame) moveCursor(-1);
        if (keyboard.downArrowKey.wasPressedThisFrame || keyboard.sKey.wasPressedThisFrame) moveCursor(1);

        //滚轮也能挪光标
        Mouse mouse = Mouse.current;
        if (mouse != null && mouse.scroll.ReadValue().y > 0.1f) moveCursor(-1);
        if (mouse != null && mouse.scroll.ReadValue().y < -0.1f) moveCursor(1);

        //回车才算选中，选中后刀片和白条才过来
        if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame) selectCursor();

        if (keyboard.qKey.wasPressedThisFrame) doAction(RadialAction.Discard);
        if (keyboard.uKey.wasPressedThisFrame) doAction(RadialAction.Use);
        if (keyboard.aKey.wasPressedThisFrame) doAction(RadialAction.Detail);
    }

    //光标上下挪：只走白块，不算选中
    private void moveCursor(int step)
    {
        if (slots.Count == 0) return;
        int next = Mathf.Clamp(cursor + step, 0, slots.Count - 1);
        if (next == cursor) return;

        cursor = next;
        //滚出当前窗口时要整页重刷，否则列表内容和光标会脱节
        Refresh();
    }

    //回车确认光标那行被选中
    private void selectCursor()
    {
        if (cursor < 0 || cursor >= slots.Count) return;
        if (selected == cursor) return;

        bool hadSelection = selected >= 0;
        selected = cursor;
        applyLayout();
        if (detailOpen) updateDetail();
        //已经展开过菜单的话先收回再展开
        if (hadSelection) playRadialSwitch();
    }

    //鼠标移进某一行：只把光标白块挪过去，不算选中
    public void hoverRow(int index)
    {
        if (index < 0 || index >= VisibleRows) return;
        int itemIndex = windowStart + index;
        if (itemIndex >= slots.Count) return;

        cursor = itemIndex;
    }

    //鼠标移出列表：光标白块也收起来
    public void leaveRow()
    {
        cursor = -1;
    }

    //鼠标左键点某一行：确认选中它
    public void clickRow(int index)
    {
        if (index < 0 || index >= VisibleRows) return;
        int itemIndex = windowStart + index;
        if (itemIndex >= slots.Count) return;
        if (removeTime >= 0f) return;

        cursor = itemIndex;
        selectCursor();
    }

    //鼠标移到刀片/离开刀片
    public void hoverBlade(packageRadialBlade blade, bool inside)
    {
        if (blade != null) blade.hover = inside;
    }

    //点中动作时对应刀片鼓一下
    private void punchBlade(RadialAction action)
    {
        foreach (packageRadialBlade blade in blades)
        {
            if (blade == null) continue;
            if (blade.action == action) blade.punch = 1f;
        }
    }

    //点刀片或按Q/U/A都走这里
    public void doAction(RadialAction action)
    {
        if (slots.Count == 0 || selected < 0 || selected >= slots.Count)
        {
            Debug.LogWarning("packageGridUI选中项为空，动作没有执行");
            return;
        }
        if (removeTime >= 0f) return;

        packageSlot entry = slots[selected];
        punchBlade(action);
        switch (action)
        {
            case RadialAction.Discard: discard(entry); break;
            case RadialAction.Use: use(entry); break;
            case RadialAction.Detail: toggleDetail(); break;
        }
    }

    //丢弃：从背包里减一个，装备一次丢一件
    private void discard(packageSlot entry)
    {
        if (system == null) return;
        int removed = system.RemoveItem(entry.id, 1);
        if (removed <= 0) return;
        Debug.Log($"丢弃了{system.GetDisplayName(entry.id)}");

        int row = Mathf.Clamp(selected - windowStart, 0, VisibleRows - 1);
        //还有剩的就让数字弹一下，丢光了再让整行滑走
        if (entry.count > 1)
        {
            countPunch[row] = 1f;
            Refresh();
            return;
        }
        removeRow = row;
        removeTime = 0f;
    }

    //使用：装备穿上，消耗品暂时只打日志
    private void use(packageSlot entry)
    {
        ItemType type = ItemType.Consumable;
        if (system != null) system.TryGetType(entry.id, out type);

        if (type == ItemType.Equipment)
        {
            if (player == null)
            {
                Debug.LogError("packageGridUI没有找到playerStats，装备穿不上");
                return;
            }
            if (player.Equip(entry.id)) Debug.Log($"穿上了{system.GetDisplayName(entry.id)}");
            return;
        }
        if (type == ItemType.Consumable)
        {
            Debug.Log($"使用了{system.GetDisplayName(entry.id)}，消耗品效果还没接");
            return;
        }
        Debug.Log($"{system.GetDisplayName(entry.id)}不能使用");
    }

    //A键/详细刀片：呼出详情面板
    private void toggleDetail()
    {
        detailOpen = !detailOpen;
        if (detailOpen)
        {
            updateDetail();
            playDetailPanelAnim();
        }
        else if (detailPanel != null && detailPanel.gameObject.activeSelf) detailCloseTime = 0f;
    }

    //======================== 详情面板 ========================

    //选中物品的详情：图标、名字、类型、数量、词条、数值、效果、描述
    private void updateDetail()
    {
        bool hasItem = selected >= 0 && selected < slots.Count;
        if (detailPanel != null) detailPanel.gameObject.SetActive(detailOpen && hasItem);
        if (!hasItem) return;

        packageSlot entry = slots[selected];
        ItemType type = ItemType.Consumable;
        if (system != null) system.TryGetType(entry.id, out type);

        Sprite icon = system == null ? null : getIcon(system.GetIconIndex(entry.id));
        if (detailIconImage != null)
        {
            detailIconImage.sprite = icon;
            detailIconImage.enabled = icon != null;
        }
        if (detailNameText != null) detailNameText.text = system == null ? entry.id : system.GetDisplayName(entry.id);
        if (detailPropImage != null) detailPropImage.gameObject.SetActive(false);
        if (detailModsText != null) detailModsText.text = string.Empty;
        if (detailEffectsText != null) detailEffectsText.text = string.Empty;

        if (type == ItemType.Equipment)
        {
            equipData equip = system == null ? null : system.GetEquipData(entry.id);
            if (detailTypeText != null) detailTypeText.text = equipTypeName(equip);
            if (detailDescText != null) detailDescText.text = equip == null ? string.Empty : equip.desc;
            if (detailCountText != null) detailCountText.text = "持有 " + entry.count + " 件";
            if (detailModsText != null) detailModsText.text = modsText(equip);
            if (detailEffectsText != null) detailEffectsText.text = effectsText(equip);
            setProp(system == null ? string.Empty : system.GetEquipProp(entry.id));
        }
        else
        {
            itemData item = system == null ? null : system.GetItemData(entry.id);
            if (detailTypeText != null) detailTypeText.text = typeName(type);
            if (detailDescText != null) detailDescText.text = item == null ? string.Empty : item.itemDescription;
            if (detailCountText != null) detailCountText.text = "持有 " + entry.count + " 个";
        }
    }

    //装备类型行，如“装备 · 武器”
    private string equipTypeName(equipData equip)
    {
        string slotName = system == null || equip == null ? string.Empty : system.GetEquipSlotName(equip.equipID);
        return string.IsNullOrEmpty(slotName) ? "装备" : "装备 · " + slotName;
    }

    //数值修正，一行一条
    private static string modsText(equipData equip)
    {
        if (equip == null || equip.mods == null || equip.mods.Length == 0) return string.Empty;

        string text = string.Empty;
        foreach (statModData mod in equip.mods)
        {
            if (text.Length > 0) text += "\n";
            text += statName(mod.stat) + " " + mod.value.ToString("+#;-#;0");
        }
        return text;
    }

    //装备效果，一行一条
    private string effectsText(equipData equip)
    {
        if (equip == null || equip.effects == null || equip.effects.Length == 0) return string.Empty;

        string text = string.Empty;
        foreach (equipEffectRef reference in equip.effects)
        {
            string line = system == null ? string.Empty : system.DescribeEquipEffect(reference);
            if (string.IsNullOrEmpty(line)) continue;
            if (text.Length > 0) text += "\n";
            text += line;
        }
        return text;
    }

    //显示词条标签图
    //显示词条标签图
    private void setProp(string prop)
    {
        if (detailPropImage == null || string.IsNullOrEmpty(prop) || !stampSprites.TryGetValue(prop, out Sprite sprite)) return;

        detailPropImage.sprite = sprite;
        detailPropImage.gameObject.SetActive(true);
    }

    private static string statName(string stat)
    {
        switch (stat)
        {
            case "maxHp": return "最大HP";
            case "maxMp": return "最大MP";
            case "sdMax": return "最大SD";
            default: return stat;
        }
    }

    private static string typeName(ItemType type)
    {
        switch (type)
        {
            case ItemType.Consumable: return "消耗品";
            case ItemType.Quest: return "任务物品";
            case ItemType.Material: return "素材";
            case ItemType.Equipment: return "装备";
            default: return "未知";
        }
    }

    //======================== 详情面板搭建 ========================

    //运行时搭详情面板：黑色斜板+白色描边，A键呼出
    private void buildDetail()
    {
        RectTransform root = uiRoot;
        if (root == null) return;

        detailPanel = createRect("detailPanel", root, new Vector2(1160f, 880f), designPoint(1280f, 700f));
        detailPanel.localEulerAngles = new Vector3(0f, 0f, -3f);
        detailPanel.SetAsLastSibling();

        createImage("detailBorder", detailPanel, new Vector2(1160f, 880f), Vector2.zero, Color.white);
        createImage("detailPlate", detailPanel, new Vector2(1112f, 832f), Vector2.zero, TextColor);

        TMP_Text title = createText("detailTitle", detailPanel, new Vector2(320f, 100f), new Vector2(-470f, 330f), 64f,
            TextAlignmentOptions.MidlineLeft, font);
        title.text = "详 细";
        title.fontStyle = FontStyles.Bold;
        title.color = Color.white;
        createImage("detailTitleLine", detailPanel, new Vector2(250f, 8f), new Vector2(-345f, 288f), Color.white);

        //左侧大图标：白框黑底
        createImage("detailIconBorder", detailPanel, new Vector2(248f, 248f), new Vector2(-430f, 160f), Color.white);
        createImage("detailIconBack", detailPanel, new Vector2(236f, 236f), new Vector2(-430f, 160f), TextColor);
        detailIconImage = createImage("detailIcon", detailPanel, new Vector2(220f, 220f), new Vector2(-430f, 160f), Color.white);

        detailNameText = createText("detailName", detailPanel, new Vector2(700f, 100f), new Vector2(-180f, 255f), 70f,
            TextAlignmentOptions.MidlineLeft, font);
        detailNameText.fontStyle = FontStyles.Bold;
        detailNameText.color = Color.white;
        detailNameText.overflowMode = TextOverflowModes.Overflow;

        detailTypeText = createText("detailType", detailPanel, new Vector2(700f, 60f), new Vector2(-180f, 175f), 40f,
            TextAlignmentOptions.MidlineLeft, font);
        detailTypeText.color = new Color(0.78f, 0.78f, 0.78f, 1f);
        detailCountText = createText("detailCount", detailPanel, new Vector2(700f, 60f), new Vector2(-180f, 118f), 40f,
            TextAlignmentOptions.MidlineLeft, font);
        detailCountText.color = new Color(0.78f, 0.78f, 0.78f, 1f);

        detailPropImage = createImage("detailProp", detailPanel, new Vector2(270f, 54f), new Vector2(330f, 300f), Color.white);

        createImage("detailLine", detailPanel, new Vector2(940f, 4f), new Vector2(0f, 20f), Color.white);

        TMP_Text descLabel = createText("detailDescLabel", detailPanel, new Vector2(200f, 50f), new Vector2(-470f, -30f), 30f,
            TextAlignmentOptions.MidlineLeft, font);
        descLabel.text = "描述";
        descLabel.color = new Color(0.6f, 0.6f, 0.6f, 1f);

        detailDescText = createText("detailDesc", detailPanel, new Vector2(940f, 150f), new Vector2(-470f, -70f), 34f,
            TextAlignmentOptions.TopLeft, font);
        detailDescText.rectTransform.pivot = new Vector2(0f, 1f);
        detailDescText.color = Color.white;
        detailDescText.textWrappingMode = TextWrappingModes.Normal;

        detailModsText = createText("detailMods", detailPanel, new Vector2(460f, 130f), new Vector2(-470f, -245f), 34f,
            TextAlignmentOptions.TopLeft, font);
        detailModsText.rectTransform.pivot = new Vector2(0f, 1f);
        detailModsText.color = Color.white;
        detailModsText.textWrappingMode = TextWrappingModes.Normal;
        detailEffectsText = createText("detailEffects", detailPanel, new Vector2(470f, 130f), new Vector2(-10f, -245f), 34f,
            TextAlignmentOptions.TopLeft, font);
        detailEffectsText.rectTransform.pivot = new Vector2(0f, 1f);
        detailEffectsText.color = Color.white;
        detailEffectsText.textWrappingMode = TextWrappingModes.Normal;

        TMP_Text hint = createText("detailHint", detailPanel, new Vector2(260f, 50f), new Vector2(330f, -395f), 28f,
            TextAlignmentOptions.MidlineLeft, font);
        hint.text = "A 关闭";
        hint.color = new Color(0.6f, 0.6f, 0.6f, 1f);

        detailPropImage.gameObject.SetActive(false);
        detailPanel.gameObject.SetActive(false);
    }

    //打开详情时重新播一次弹入
    private void playDetailPanelAnim()
    {
        detailAnimTimer = 0f;
        detailCloseTime = -1f;
    }

    private static float easeOutBack(float t, float strength)
    {
        t -= 1f;
        return 1f + t * t * ((strength + 1f) * t + strength);
    }

    private static float easeOutCubic(float t)
    {
        t -= 1f;
        return 1f + t * t * t;
    }

    private static float easeInCubic(float t)
    {
        return t * t * t;
    }

    //黑色斜板弹入后停住，只留一点回弹
    private void animateDetailPanel(float deltaTime)
    {
        if (detailPanel == null || !detailPanel.gameObject.activeSelf) return;

        //先播收起动画，收完再关掉面板
        if (detailCloseTime >= 0f)
        {
            detailCloseTime += deltaTime;
            float close = Mathf.Clamp01(detailCloseTime / 0.16f);
            float shrink = easeInCubic(close);
            detailPanel.localScale = Vector3.one * Mathf.Lerp(1f, 0.88f, shrink);
            detailPanel.localEulerAngles = new Vector3(0f, 0f, -3f + shrink * 5f);
            if (close >= 1f)
            {
                detailCloseTime = -1f;
                detailPanel.gameObject.SetActive(false);
            }

            return;
        }

        detailAnimTimer += deltaTime;
        float t = Mathf.Clamp01(detailAnimTimer / 0.28f);
        float ease = easeOutBack(t, 1.6f);
        detailPanel.localScale = Vector3.one * Mathf.Lerp(0.9f, 1f, ease);
        detailPanel.localEulerAngles = new Vector3(0f, 0f, -3f + (1f - ease) * 4f);
    }


    //======================== 刀片动画 ========================

    //切换选中项：三把刀先收回hub，收完再从新的行展开
    private void playRadialSwitch()
    {
        if (radialTuckTime >= 0f) return;
        radialTuckTime = 0f;
        foreach (packageRadialBlade blade in blades)
        {
            if (blade == null || blade.rect == null) continue;
            blade.tuckFrom = blade.rect.anchoredPosition;
            blade.tuckFromScale = blade.rect.localScale.x;
            if (blade.group != null) blade.tuckFromAlpha = blade.group.alpha;
        }
    }

    //刀片只在选中后出现，切换选中时先收回hub再展开
    private void animateBlades(float deltaTime)
    {
        Vector2 hubCenter = new Vector2(-236f, 51.5f);

        //没有选中项：刀片和hub全藏起来，也不接鼠标
        if (!radialWanted && !radialShown && radialTuckTime < 0f)
        {
            radialOpenTime = 0f;
            for (int i = 0; i < blades.Count; i++)
            {
                packageRadialBlade blade = blades[i];
                if (blade == null || blade.rect == null) continue;
                blade.punch = 0f;
                blade.rect.anchoredPosition = hubCenter;
                blade.rect.localScale = new Vector3(0.5f, 0.5f, 1f);
                if (blade.group != null)
                {
                    blade.group.alpha = 0f;
                    blade.group.blocksRaycasts = false;
                }
            }
            if (hubRect != null) hubRect.localScale = Vector3.one * 0.6f;
            if (hubGroup != null) hubGroup.alpha = 0f;

            return;
        }

        //该收起了，记下每把刀现在的位置再从那里收
        if (radialTuckTime < 0f && radialShown && !radialWanted) playRadialSwitch();

        //有选中项了，从hub开始展开
        if (radialTuckTime < 0f && radialWanted && !radialShown)
        {
            radialShown = true;
            radialOpenTime = 0f;
        }

        radialOpenTime += deltaTime;

        //收起阶段：回到hub就停下，把时间清零让下一帧重新展开
        if (radialTuckTime >= 0f)
        {
            radialTuckTime += deltaTime;
            float tuck = Mathf.Clamp01(radialTuckTime / 0.12f);
            float tuckEase = easeInCubic(tuck);
            for (int i = 0; i < blades.Count; i++)
            {
                packageRadialBlade blade = blades[i];
                if (blade == null || blade.rect == null) continue;
                blade.punch = Mathf.MoveTowards(blade.punch, 0f, deltaTime * 3.2f);
                float tuckSize = Mathf.Lerp(blade.tuckFromScale, 0.5f, tuckEase) * (1f + blade.punch * 0.12f);
                blade.rect.anchoredPosition = Vector2.LerpUnclamped(blade.tuckFrom, hubCenter, tuckEase);
                blade.rect.localScale = new Vector3(tuckSize, tuckSize, 1f);
                if (blade.group != null)
                {
                    blade.group.alpha = Mathf.Lerp(blade.tuckFromAlpha, 0f, tuckEase);
                    blade.group.blocksRaycasts = false;
                }
            }
            if (hubRect != null) hubRect.localScale = Vector3.one * Mathf.Lerp(1f, 0.6f, tuckEase);
            //切到别的行时hub留着，彻底没有选中项时hub也淡掉
            if (hubGroup != null) hubGroup.alpha = Mathf.Lerp(1f, radialWanted ? 1f : 0f, tuckEase);
            if (tuck >= 1f)
            {
                radialTuckTime = -1f;
                radialOpenTime = 0f;
                radialShown = radialWanted;
            }

            return;
        }

        float hubPop = easeOutBack(Mathf.Clamp01(radialOpenTime / 0.16f), 2.4f);
        if (hubRect != null) hubRect.localScale = Vector3.one * Mathf.LerpUnclamped(0.6f, 1f, hubPop);
        if (hubGroup != null) hubGroup.alpha = Mathf.Clamp01(hubPop);

        float hoverT = 1f - Mathf.Exp(-20f * deltaTime);
        for (int i = 0; i < blades.Count; i++)
        {
            packageRadialBlade blade = blades[i];
            if (blade == null || blade.rect == null) continue;

            //每把刀错开一点登场，从hub位置滑到自己的位置
            float open = Mathf.Clamp01((radialOpenTime - i * 0.05f) / 0.2f);
            float openEase = easeOutBack(open, 2.2f);
            blade.rect.anchoredPosition = Vector2.LerpUnclamped(hubCenter, blade.home, openEase);

            float target = blade.hover ? 1.04f : 1f;
            blade.scale = Mathf.Lerp(blade.scale, target, hoverT);
            float punch = Mathf.MoveTowards(blade.punch, 0f, deltaTime * 3.2f);
            blade.punch = punch;
            float size = Mathf.LerpUnclamped(0.5f, 1f, openEase) * blade.scale * (1f + punch * 0.12f);
            blade.rect.localScale = new Vector3(size, size, 1f);
            //飞出过程中一起淡入，收在hub时是透明的
            if (blade.group != null)
            {
                blade.group.alpha = Mathf.Clamp01(open * 1.4f);
                blade.group.blocksRaycasts = openEase > 0.5f;
            }
        }
    }

    //======================== 对外接口 ========================

    //金币和经验先接在这里，等playerStats加上字段再改成读数据
    public void SetGoldExp(int gold, int level)
    {
        if (goldText != null) goldText.text = "GOLD " + gold.ToString("N0");
        if (expText != null) expText.text = "EXP LEVEL " + level;
    }

    //======================== 创建UI的小工具 ========================

    //选项的键位方框：白描边圆角方框，2倍分辨率画出来自动磨平边
    private Sprite buildOptionKeycap()
    {
        int width = Mathf.RoundToInt(OptionKeySize * 2f);
        float stroke = OptionKeyStroke * 2f;
        float center = width * 0.5f;
        float halfSize = OptionKeySize;
        float radius = OptionKeyRadius * 2f;
        Texture2D texture = new(width, width, TextureFormat.RGBA32, false);
        texture.filterMode = FilterMode.Bilinear;
        texture.wrapMode = TextureWrapMode.Clamp;
        Color32[] pixels = new Color32[width * width];

        for (int y = 0; y < width; y++)
        {
            for (int x = 0; x < width; x++)
            {
                //4x4超采样，方框边角才不会有锯齿
                float coverage = 0f;
                for (int sy = 0; sy < 4; sy++)
                {
                    for (int sx = 0; sx < 4; sx++)
                    {
                        Vector2 point = new(x + (sx + 0.5f) * 0.25f - center, y + (sy + 0.5f) * 0.25f - center);
                        float distance = roundBoxDistance(point, halfSize, radius);
                        if (distance <= 0f && distance >= -stroke) coverage += 1f;
                    }
                }
                byte alpha = (byte)(Mathf.Clamp01(coverage / 16f) * 255f);
                pixels[y * width + x] = new Color32(255, 255, 255, alpha);
            }
        }

        texture.SetPixels32(pixels);
        texture.Apply();
        return Sprite.Create(texture, new Rect(0f, 0f, width, width), new Vector2(0.5f, 0.5f), 100f);
    }

    //点到圆角方框边缘的距离，框内是负的
    private static float roundBoxDistance(Vector2 point, float halfSize, float radius)
    {
        Vector2 q = new(Mathf.Abs(point.x) - (halfSize - radius), Mathf.Abs(point.y) - (halfSize - radius));
        return Vector2.Max(q, Vector2.zero).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0f) - radius;
    }

    private RectTransform createRect(string name, RectTransform parent, Vector2 size, Vector2 position)
    {
        GameObject go = new(name, typeof(RectTransform));
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = size;
        rect.anchoredPosition = position;
        return rect;
    }

    private Image createImage(string name, RectTransform parent, Vector2 size, Vector2 position, Color color)
    {
        RectTransform rect = createRect(name, parent, size, position);
        Image image = rect.gameObject.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    private TMP_Text createText(string name, RectTransform parent, Vector2 size, Vector2 position, float fontSize,
        TextAlignmentOptions alignment, TMP_FontAsset textFont)
    {
        RectTransform rect = createRect(name, parent, size, position);
        //左对齐的文本按左边缘定位，位置参数是文字起点
        if (alignment == TextAlignmentOptions.MidlineLeft) rect.pivot = new Vector2(0f, 0.5f);
        TextMeshProUGUI text = rect.gameObject.AddComponent<TextMeshProUGUI>();
        if (textFont != null) text.font = textFont;
        text.fontSize = fontSize;
        text.alignment = alignment;
        text.color = TextColor;
        text.raycastTarget = false;
        return text;
    }

    private static Vector2 designSize(float width, float height)
    {
        return new Vector2(width, height);
    }
}

//放射菜单的三种动作

public enum RadialAction
{
    Discard,
    Use,
    Detail
}

//列表行的鼠标交互
public class packageGridRow : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
{
    public packageGridUI owner;
    public int index;

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (owner != null) owner.hoverRow(index);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        if (owner != null) owner.leaveRow();
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        //只有左键才算确认，右键/中键不选
        if (eventData.button != PointerEventData.InputButton.Left) return;
        if (owner != null) owner.clickRow(index);
    }
}

//放射菜单刀片的鼠标交互
public class packageRadialBlade : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
{
    public packageGridUI owner;
    public RadialAction action;
    public RectTransform rect;
    public Vector2 home; //展开后停留的位置
    public Vector2 tuckFrom; //开始收起时所在的位置
    public float tuckFromScale = 1f; //开始收起时的缩放
    public float tuckFromAlpha = 1f; //开始收起时的透明度
    public CanvasGroup group; //收起和展开时渐变用
    public float scale = 1f;
    public float punch; //点中时鼓一下
    public bool hover;

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (owner != null) owner.hoverBlade(this, true);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        if (owner != null) owner.hoverBlade(this, false);
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (owner != null) owner.doAction(action);
    }
}
