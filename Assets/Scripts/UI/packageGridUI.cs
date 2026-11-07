using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

//背包界面
public class packageGridUI : MonoBehaviour
{
    private const int VisibleRows = 5; //一屏显示几行
    private const int CapacityTotal = 64; //背包容量上限

    //行动画，设计稿像素
    private const float MarkerShift = 69f; //标记行在错落基础上再向右弹出
    private const float RowEnterOffset = 90f; //行入场时从右边滑进来
    private const float RowRemoveOffset = 420f; //丢弃时行向左滑出
    private const float EquipBaseShiftX = 1150f; //选项展开时装备底图往右挪到的X
    private const float EquipBaseEnterOffset = 140f; //装备底图入场时从右边多出的偏移

    [Header("背包数据")]
    [SerializeField] private packageSystem system; //背包数据来源，没连时自动在场景里找
    [SerializeField] private playerStats player; //使用装备时找它，没连时自动在场景里找

    //背包数据
    private readonly List<packageSlot> slots = new();

    //装备槽位筛选：点右侧装备栏时只看那个槽位
    private string filterSlot = string.Empty; //当前只看哪个槽位，空表示看全部
    [SerializeField] private Color equippedColor = new Color(1f, 0.86f, 0.55f, 1f); //穿着中那行的名字颜色
    private readonly List<Color> rowNameHomes = new(); //名字原本的颜色
    private readonly List<Color> rowCountHomes = new(); //数量原本的颜色

    //列表控件，按行复用，场景里摆好
    [SerializeField] private List<Image> rowTags = new();
    [SerializeField] private List<Image> rowStamps = new();
    [SerializeField] private List<TMP_Text> rowNames = new();
    [SerializeField] private List<TMP_Text> rowCounts = new();
    [SerializeField] private List<packageGridRow> rowHits = new();

    //行容器：整行移动用在标记、入场和丢弃上
    [SerializeField] private List<RectTransform> rowRoots = new();
    private readonly List<Vector2> rowHomes = new();
    private readonly List<Vector2> tagHomes = new();
    private readonly List<Vector2> tagSizes = new();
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
    [SerializeField] private RectTransform hubRect;
    [SerializeField] private RectTransform equipBase; //装备底图，选项展开时往右让位
    private float equipBaseX; //装备底图当前X
    private float detailCloseTime = -1f; //详情收起动画的进度时间

    //图标与印章
    private readonly Dictionary<string, Sprite> tagSprites = new();
    private readonly Dictionary<string, Sprite> stampSprites = new();
    private readonly Dictionary<int, Sprite> iconSprites = new();

    //放射菜单
    [SerializeField] private RectTransform radialGroup;
    [SerializeField] private CanvasGroup hubGroup;
    private bool radialWanted; //有选中项时菜单才展开
    private bool radialShown; //刀片当前是否处于展开状态
    private bool radialOpen; //选项是否展开着，点到别处会收起
    [SerializeField] private RectTransform bandRect;
    [SerializeField] private RectTransform cursorRect;
    [SerializeField] private TMP_Text capacityValue;
    [SerializeField] private TMP_Text goldText;
    [SerializeField] private TMP_Text expText;
    [SerializeField] private TMP_Text capacityLabel; //容量字样，和数字一起入场
    [SerializeField] private RectTransform bannerRect; //底部装饰条
    [SerializeField] private RectTransform heroRect; //左侧立绘
    [SerializeField] private RectTransform bubbleRect; //左下对话泡

    [SerializeField] private List<packageRadialBlade> blades = new();
    [SerializeField] private TMP_Text useBladeLabel; //使用刀片上的字，装备时改成穿上/脱下
    private string useLabelHome = "使用"; //使用刀片原本的字

    //详情面板（场景里摆好）
    [SerializeField] private RectTransform detailPanel;
    [SerializeField] private float detailMaskOpacity = 0.6f; //详情遮罩不透明度
    [SerializeField] private Image detailMask; //详情展开时压住背包的遮罩
    [SerializeField] private Image detailIconImage;
    [SerializeField] private Image detailPropImage;
    [SerializeField] private TMP_Text detailNameText;
    [SerializeField] private TMP_Text detailTypeText;
    [SerializeField] private TMP_Text detailCountText;
    [SerializeField] private TMP_Text detailDescText;
    [SerializeField] private TMP_Text detailModsText;
    [SerializeField] private TMP_Text detailEffectsText;
    private float detailAnimTimer = 999f;

    private bool ready;
    private bool detailOpen;
    private int selected = -1; //确认选中的行，-1表示没选中
    private int cursor = -1; //光标停的行，挪过去不算选中
    private int windowStart; //列表第一行对应背包里的第几条
    private float rowOffset; //白条和放射菜单当前对齐的行中心
    private float rowOffsetTarget;
    private float cursorOffset; //光标白块当前对齐的行中心
    private float cursorOffsetTarget;

    //场景里摆好的原位，动画都相对原位偏移
    private Vector2 bandHome;
    private Vector2 cursorHome;
    private Vector2 radialHome;
    private Vector2 hubHome;
    private Vector2 equipBaseHome; //装备底图部署的原位

    //列表以外的装饰也记原位，打开时错落滑回来
    private Vector2 bannerHome;
    private Vector2 heroHome;
    private Vector2 bubbleHome;
    private Vector2 goldHome;
    private Vector2 expHome;
    private Vector2 capacityLabelHome;
    private Vector2 capacityValueHome;
    private Color goldHomeColor;
    private Color expHomeColor;
    private Color capacityLabelHomeColor;
    private Color capacityValueHomeColor;
    private float extraEnterTime = 999f; //列表以外元素的入场时间

    //背包界面打开时由packageUI调用：场景里的控件都摆好了，这里只做绑定
    public void Initialize()
    {
        //背包和背包界面在同一个场景里，没连的话直接找
        if (system == null) system = FindAnyObjectByType<packageSystem>();
        if (system == null) Debug.LogError("packageGridUI找不到场景里的packageSystem，背包列表不会显示物品");
        if (player == null) player = FindAnyObjectByType<playerStats>();

        if (rowRoots.Count < VisibleRows || blades.Count < 3)
        {
            Debug.LogError("packageGridUI场景里的列表行或刀片数量不够，检查Inspector里的引用");
            return;
        }

        loadSprites();
        loadIcons();
        bindScene();

        ready = true;
        Refresh();
    }

    //背包每次打开时刷新一遍
    private void OnEnable()
    {
        if (!ready) return;

        detailOpen = false;
        if (detailPanel != null) detailPanel.gameObject.SetActive(false);
        hideDetailMask();
        //每次打开都不算选中，光标也还没落到任何一行
        selected = -1;
        cursor = -1;
        filterSlot = string.Empty; //每次打开都看全部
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
        animateEquipBase(Time.deltaTime);
        animateExtras(Time.deltaTime);

        handleInput();
    }

    //======================== 场景绑定与资源 ========================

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
    }

    private Sprite getTag(string key)
    {
        return tagSprites.TryGetValue(key, out Sprite sprite) ? sprite : null;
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

    //把场景里摆好的控件记下原位，动画都在原位基础上偏移
    private void bindScene()
    {
        bandHome = bandRect.anchoredPosition;
        cursorHome = cursorRect.anchoredPosition;
        radialHome = radialGroup.anchoredPosition;
        hubHome = hubRect.anchoredPosition;
        if (equipBase != null) equipBaseHome = equipBase.anchoredPosition;
        equipBaseX = equipBaseHome.x;

        //装饰和底部的字也记下原位、原色
        if (bannerRect != null) bannerHome = bannerRect.anchoredPosition;
        if (heroRect != null) heroHome = heroRect.anchoredPosition;
        if (bubbleRect != null) bubbleHome = bubbleRect.anchoredPosition;
        if (goldText != null)
        {
            goldHome = goldText.rectTransform.anchoredPosition;
            goldHomeColor = goldText.color;
        }
        if (expText != null)
        {
            expHome = expText.rectTransform.anchoredPosition;
            expHomeColor = expText.color;
        }
        if (capacityLabel != null)
        {
            capacityLabelHome = capacityLabel.rectTransform.anchoredPosition;
            capacityLabelHomeColor = capacityLabel.color;
        }
        if (capacityValue != null)
        {
            capacityValueHome = capacityValue.rectTransform.anchoredPosition;
            capacityValueHomeColor = capacityValue.color;
        }

        rowHomes.Clear();
        tagHomes.Clear();
        tagSizes.Clear();
        rowNameHomes.Clear();
        rowCountHomes.Clear();
        for (int i = 0; i < rowNames.Count; i++)
        {
            rowNameHomes.Add(rowNames[i].color);
            rowCountHomes.Add(rowCounts[i].color);
        }
        if (useBladeLabel != null) useLabelHome = useBladeLabel.text;
        rowShift.Clear();
        rowShiftFrom.Clear();
        rowShiftTarget.Clear();
        rowShiftTimer.Clear();
        rowShiftDuration.Clear();
        countPunch.Clear();
        for (int i = 0; i < rowRoots.Count; i++)
        {
            rowHomes.Add(rowRoots[i].anchoredPosition);
            tagHomes.Add(rowTags[i].rectTransform.anchoredPosition);
            tagSizes.Add(rowTags[i].rectTransform.sizeDelta);
            rowShift.Add(0f);
            rowShiftFrom.Add(0f);
            rowShiftTarget.Add(0f);
            rowShiftTimer.Add(1f);
            rowShiftDuration.Add(0.2f);
            countPunch.Add(0f);
        }

        //刀片记住展开后停留的位置，没选中时先缩回hub藏起来
        for (int i = 0; i < blades.Count; i++)
        {
            packageRadialBlade blade = blades[i];
            if (blade == null || blade.rect == null) continue;
            blade.home = blade.rect.anchoredPosition;
            blade.rect.anchoredPosition = hubHome;
            blade.rect.localScale = new Vector3(0.5f, 0.5f, 1f);
            if (blade.group != null)
            {
                blade.group.alpha = 0f;
                blade.group.blocksRaycasts = false;
            }
        }
        if (hubRect != null) hubRect.localScale = Vector3.one * 0.6f;
        if (hubGroup != null) hubGroup.alpha = 0f;

        markerRow = -1;
        removeRow = -1;
        removeTime = -1f;
    }

    //按当前背包刷新列表和容量
    private void Refresh()
    {
        slots.Clear();
        if (system != null) slots.AddRange(system.GetBagSnapshot());
        //容量按整个背包算，筛选只是显示变了
        int bagCount = slots.Count;
        capacityValue.text = bagCount + "\\" + CapacityTotal;

        //金币显示读playerStats，金钱唯一来源
        if (goldText != null)
        {
            int gold = player != null ? player.Money : 0;
            goldText.text = "GOLD " + gold.ToString("N0");
        }
        if (filterSlot.Length > 0) applyFilter();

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
            //穿着中的那件换成高亮色
            bool wearing = isWearing(entry.id);
            rowNames[i].color = wearing ? equippedColor : rowNameHomes[i];
            rowCounts[i].color = wearing ? equippedColor : rowCountHomes[i];
            //任务物品没有徽章，跳过尺寸对齐，避免空图报错
            if (rowTags[i].sprite != null) fitTag(i, rowTags[i]);
        }

        applyLayout();
        updateUseLabel();
        if (detailOpen) updateDetail();
    }

    //======================== 装备筛选 ========================

    //点右侧装备栏：只看这个槽位的装备，传空串看全部
    public void filterBySlot(string slotID)
    {
        filterSlot = slotID == null ? string.Empty : slotID;
        selected = -1;
        cursor = -1;
        windowStart = 0;
        radialOpen = false;
        detailOpen = false;
        if (detailPanel != null) detailPanel.gameObject.SetActive(false);
        hideDetailMask();
        Refresh();
        //筛选换了整页内容，行重新滑进来
        rowEnterTime = 0f;
    }

    //筛选时重排：正在穿的那件排第一，其余按背包顺序
    private void applyFilter()
    {
        List<packageSlot> all = new(slots);
        slots.Clear();
        string equippedID = player == null ? string.Empty : player.GetEquipped(filterSlot);
        if (!string.IsNullOrEmpty(equippedID))
        {
            foreach (packageSlot entry in all)
            {
                if (entry.id != equippedID) continue;
                slots.Add(entry);
                break;
            }
        }
        foreach (packageSlot entry in all)
        {
            if (entry.id == equippedID) continue;
            if (!isSlotEquip(entry.id)) continue;
            slots.Add(entry);
        }
    }

    //这件物品是不是当前筛选槽位的装备
    private bool isSlotEquip(string id)
    {
        if (system == null) return false;
        ItemType type = ItemType.Consumable;
        if (!system.TryGetType(id, out type)) return false;
        if (type != ItemType.Equipment) return false;
        equipData equip = system.GetEquipData(id);
        return equip != null && equip.slot == filterSlot;
    }

    //这件装备是不是正穿着
    private bool isWearing(string id)
    {
        if (system == null || player == null) return false;
        ItemType type = ItemType.Consumable;
        if (!system.TryGetType(id, out type)) return false;
        if (type != ItemType.Equipment) return false;
        equipData equip = system.GetEquipData(id);
        if (equip == null || string.IsNullOrEmpty(equip.slot)) return false;
        return player.GetEquipped(equip.slot) == id;
    }

    //使用刀片上的字跟着选中项变：穿上/脱下/使用
    private void updateUseLabel()
    {
        if (useBladeLabel == null) return;
        //没选中任何东西就回到原来的字
        if (system == null || slots.Count == 0 || selected < 0 || selected >= slots.Count)
        {
            useBladeLabel.text = useLabelHome;
            return;
        }

        ItemType type = ItemType.Consumable;
        system.TryGetType(slots[selected].id, out type);
        if (type != ItemType.Equipment)
        {
            useBladeLabel.text = useLabelHome;
            return;
        }
        useBladeLabel.text = isWearing(slots[selected].id) ? "脱下" : "穿上";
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

        Vector2 size = tag.sprite.rect.size;
        tag.rectTransform.sizeDelta = size;
        //原位是按烘焙时的徽章高度记的，换高度时保持上边缘不动
        Vector2 home = tagHomes[row];
        home.y += (tagSizes[row].y - size.y) * 0.5f;
        tag.rectTransform.anchoredPosition = home;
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
        //选中行还在窗口里、并且菜单没被点到别处收起来时才展开
        radialWanted = valid && radialOpen;
        if (!valid)
        {
            radialOpen = false;
            bandRect.gameObject.SetActive(false);
            setMarkerRow(-1);

            return;
        }

        int row = selected - windowStart;
        rowOffsetTarget = bandHome.y - rowCenter(row);
        bandRect.gameObject.SetActive(true);
        setMarkerRow(row);
        applyRowOffset();
    }

    //白条和放射菜单相对基准行的位移
    private void applyRowOffset()
    {
        if (bandRect == null || radialGroup == null) return;

        bandRect.anchoredPosition = bandHome + new Vector2(0f, -rowOffset);
        radialGroup.anchoredPosition = radialHome + new Vector2(0f, -rowOffset);
    }

    //装备底图：选项展开时往右让位，收起时滑回部署位置
    private void animateEquipBase(float deltaTime)
    {
        if (equipBase == null) return;

        float target = radialWanted ? EquipBaseShiftX : equipBaseHome.x;
        float t = 1f - Mathf.Exp(-14f * deltaTime);
        equipBaseX = Mathf.Lerp(equipBaseX, target, t);
        equipBase.anchoredPosition = new Vector2(equipBaseX, equipBaseHome.y);
    }

    //光标白块跟着光标行滑，不算选中
    private void updateCursorHighlight()
    {
        if (cursorRect == null) return;

        int row = cursor >= 0 ? cursor - windowStart : -1;
        bool visible = row >= 0 && row < VisibleRows && cursor < slots.Count;
        if (visible)
        {
            cursorOffsetTarget = cursorHome.y - rowCenter(row);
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
        cursorRect.anchoredPosition = cursorHome + new Vector2(0f, -cursorOffset);
        if (cursorRect.gameObject.activeSelf != visible) cursorRect.gameObject.SetActive(visible);
    }

    private float rowCenter(int row)
    {
        //行号只对当前窗口内的5行有效
        if (row < 0 || row >= VisibleRows) return bandHome.y;
        return rowHomes[row].y;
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
            rowRoot.anchoredPosition = rowHomes[i] + new Vector2(rowShift[i] + offset, 0f);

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

    //列表以外的装饰：打开时错落滑入，底部的字同时淡入
    private void animateExtras(float deltaTime)
    {
        extraEnterTime += deltaTime;

        slideExtra(bannerRect, bannerHome, new Vector2(0f, -90f), 0f);
        slideExtra(heroRect, heroHome, new Vector2(-170f, 0f), 0.04f);
        slideExtra(bubbleRect, bubbleHome, new Vector2(-80f, -20f), 0.10f);
        if (goldText != null) slideExtra(goldText.rectTransform, goldHome, new Vector2(0f, -45f), 0.06f);
        if (expText != null) slideExtra(expText.rectTransform, expHome, new Vector2(0f, -45f), 0.09f);
        if (capacityLabel != null) slideExtra(capacityLabel.rectTransform, capacityLabelHome, new Vector2(0f, -45f), 0.12f);
        if (capacityValue != null) slideExtra(capacityValue.rectTransform, capacityValueHome, new Vector2(0f, -45f), 0.14f);

        fadeExtra(goldText, goldHomeColor, 0.06f);
        fadeExtra(expText, expHomeColor, 0.09f);
        fadeExtra(capacityLabel, capacityLabelHomeColor, 0.12f);
        fadeExtra(capacityValue, capacityValueHomeColor, 0.14f);
    }

    //从偏移处滑回原位，p到1后就和原位一致
    private void slideExtra(RectTransform rect, Vector2 home, Vector2 from, float delay)
    {
        if (rect == null) return;
        float p = Mathf.Clamp01((extraEnterTime - delay) / 0.34f);
        rect.anchoredPosition = home + from * (1f - easeOutCubic(p));
    }

    //文字淡入，结束后颜色和bindScene记下的一致
    private void fadeExtra(TMP_Text text, Color home, float delay)
    {
        if (text == null) return;
        float p = easeOutCubic(Mathf.Clamp01((extraEnterTime - delay) / 0.26f));
        Color color = home;
        color.a = home.a * p;
        text.color = color;
    }

    //打开背包时列表和放射菜单重新入场
    private void playOpenAnims()
    {
        rowEnterTime = 0f;
        extraEnterTime = 0f;
        radialOpenTime = 0f;
        radialTuckTime = -1f;
        radialWanted = false;
        radialShown = false;
        radialOpen = false;
        bandPulse = 0f;
        markerRow = -1;
        removeRow = -1;
        removeTime = -1f;
        equipBaseX = equipBaseHome.x + EquipBaseEnterOffset;
        if (equipBase != null) equipBase.anchoredPosition = new Vector2(equipBaseX, equipBaseHome.y);
        for (int i = 0; i < rowShift.Count; i++)
        {
            rowShift[i] = 0f;
            rowShiftFrom[i] = 0f;
            rowShiftTarget[i] = 0f;
            rowShiftTimer[i] = 1f;
        }
    }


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

        //选项展开时点到刀片和列表行以外的地方，就把选项收起来
        if (radialOpen && !detailOpen && mouse != null && mouse.leftButton.wasPressedThisFrame)
        {
            if (!pointerOnMenuOrRow()) closeRadial();
        }

        //详情展开时点到遮罩上，就把详情收起来
        if (detailOpen && mouse != null && mouse.leftButton.wasPressedThisFrame && pointerOnDetailMask()) closeDetail();

        //回车才算选中，选中后刀片和白条才过来
        if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame) selectCursor();

        if (keyboard.qKey.wasPressedThisFrame) doAction(RadialAction.Discard);
        if (keyboard.uKey.wasPressedThisFrame) doAction(RadialAction.Use);
        if (keyboard.aKey.wasPressedThisFrame) doAction(RadialAction.Detail);
    }

    //点到刀片或列表行上：这些地方自己处理点击，不算点到空白
    private bool pointerOnMenuOrRow()
    {
        if (EventSystem.current == null || Mouse.current == null) return false;

        PointerEventData data = new PointerEventData(EventSystem.current);
        data.position = Mouse.current.position.ReadValue();
        List<RaycastResult> hits = new List<RaycastResult>();
        EventSystem.current.RaycastAll(data, hits);
        for (int i = 0; i < hits.Count; i++)
        {
            GameObject target = hits[i].gameObject;
            if (target.GetComponentInParent<packageRadialBlade>() != null) return true;
            if (target.GetComponentInParent<packageGridRow>() != null) return true;
        }

        return false;
    }

    //把展开的选项收回hub，白条和选中行留着
    private void closeRadial()
    {
        radialOpen = false;
        applyLayout();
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
        //同一行再按一次回车：把收起来的选项重新展开
        if (selected == cursor)
        {
            if (!radialOpen)
            {
                radialOpen = true;
                applyLayout();
            }

            return;
        }

        bool hadSelection = selected >= 0;
        selected = cursor;
        radialOpen = true;
        applyLayout();
        updateUseLabel();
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
        //丢的是身上穿的，先脱下来再减
        if (isWearing(entry.id))
        {
            equipData equip = system.GetEquipData(entry.id);
            if (equip != null) player.Unequip(equip.slot);
        }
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
            equipData equip = system == null ? null : system.GetEquipData(entry.id);
            if (equip == null) return;

            //穿着的那件再点一次就是脱下来
            if (player.GetEquipped(equip.slot) == entry.id)
            {
                if (player.Unequip(equip.slot)) Debug.Log($"脱下了{system.GetDisplayName(entry.id)}");
            }
            else if (player.Equip(entry.id)) Debug.Log($"穿上了{system.GetDisplayName(entry.id)}");

            //穿脱后列表要重排，穿着中的排第一
            refreshKeep(entry);
            return;
        }
        if (type == ItemType.Consumable)
        {
            Debug.Log($"使用了{system.GetDisplayName(entry.id)}，消耗品效果还没接");
            return;
        }
        Debug.Log($"{system.GetDisplayName(entry.id)}不能使用");
    }

    //穿脱后重排列表，把选中和菜单留在这件上
    private void refreshKeep(packageSlot entry)
    {
        Refresh();
        selected = -1;
        cursor = -1;
        //Refresh后slots里是新对象，只能按ID找
        for (int i = 0; i < slots.Count; i++)
        {
            if (slots[i].id != entry.id) continue;
            selected = i;
            cursor = i;
            break;
        }
        clampWindow();
        rowEnterTime = 0f;
        applyLayout();
        updateUseLabel();
        if (detailOpen) updateDetail();
    }

    //======================== 详情面板 ========================

    //A键/详细刀片：呼出详情面板
    private void toggleDetail()
    {
        detailOpen = !detailOpen;
        if (detailOpen)
        {
            updateDetail();
            playDetailPanelAnim();
            showDetailMask();
        }
        else closeDetail();
    }

    //收掉详情：面板先播退场，遮罩跟着淡出
    private void closeDetail()
    {
        detailOpen = false;
        if (detailPanel != null && detailPanel.gameObject.activeSelf)
        {
            detailCloseTime = 0f;
            return;
        }
        hideDetailMask();
    }

    //详情打开时把遮罩压上来，透明起手
    private void showDetailMask()
    {
        if (detailMask == null || detailMask.gameObject.activeSelf) return;
        fitDetailMaskToScreen();
        detailMask.gameObject.SetActive(true);
        fadeDetailMask(0f);
    }

    //按画布尺寸铺满，背包底图只有那么一块
    private void fitDetailMaskToScreen()
    {
        Canvas maskCanvas = detailMask.canvas;
        float scale = maskCanvas == null ? 1f : maskCanvas.scaleFactor;
        if (scale <= 0f) scale = 1f;
        //四周多留一圈，分辨率比背包大也盖得住
        Vector2 size = new Vector2(Screen.width / scale, Screen.height / scale);
        detailMask.rectTransform.sizeDelta = size + new Vector2(400f, 400f);
    }

    //遮罩不用了就关掉
    private void hideDetailMask()
    {
        if (detailMask == null) return;
        fadeDetailMask(0f);
        detailMask.gameObject.SetActive(false);
    }

    //遮罩按进度淡入淡出
    private void fadeDetailMask(float amount)
    {
        if (detailMask == null) return;
        Color color = detailMask.color;
        color.a = detailMaskOpacity * Mathf.Clamp01(amount);
        detailMask.color = color;
    }

    //点到的UI是不是详情遮罩，点在面板上不算
    private bool pointerOnDetailMask()
    {
        if (detailMask == null || detailPanel == null || Mouse.current == null) return false;
        //面板铺在遮罩上面，点面板不关
        if (RectTransformUtility.RectangleContainsScreenPoint(detailPanel, Mouse.current.position.ReadValue(), null)) return false;
        return detailMask.gameObject.activeSelf;
    }

    //选中物品的详情：图标、名字、类型、数量、词条、数值、效果、描述
    private void updateDetail()
    {
        bool hasItem = selected >= 0 && selected < slots.Count;
        if (detailPanel != null) detailPanel.gameObject.SetActive(detailOpen && hasItem);
        //有内容就把遮罩带出来，没内容收掉
        if (hasItem) showDetailMask();
        else hideDetailMask();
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
        if (detailPanel == null || !detailPanel.gameObject.activeSelf)
        {
            //面板没开，遮罩也不该留着
            if (!detailOpen) hideDetailMask();
            return;
        }

        //先播收起动画，收完再关掉面板
        if (detailCloseTime >= 0f)
        {
            detailCloseTime += deltaTime;
            float close = Mathf.Clamp01(detailCloseTime / 0.16f);
            float shrink = easeInCubic(close);
            detailPanel.localScale = Vector3.one * Mathf.Lerp(1f, 0.88f, shrink);
            detailPanel.localEulerAngles = new Vector3(0f, 0f, -3f + shrink * 5f);
            fadeDetailMask(1f - close);
            if (close >= 1f)
            {
                detailCloseTime = -1f;
                detailPanel.gameObject.SetActive(false);
                hideDetailMask();
            }

            return;
        }

        detailAnimTimer += deltaTime;
        float t = Mathf.Clamp01(detailAnimTimer / 0.28f);
        float ease = easeOutBack(t, 1.6f);
        detailPanel.localScale = Vector3.one * Mathf.Lerp(0.9f, 1f, ease);
        detailPanel.localEulerAngles = new Vector3(0f, 0f, -3f + (1f - ease) * 4f);
        //遮罩比面板快一点压下来
        fadeDetailMask(Mathf.Clamp01(t * 1.8f));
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
        Vector2 hubCenter = hubHome;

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

}

//放射菜单的三种动作

public enum RadialAction
{
    Discard,
    Use,
    Detail
}
