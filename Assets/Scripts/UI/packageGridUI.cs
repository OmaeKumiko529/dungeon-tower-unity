using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

//背包里的物品展示：5列2行共10个格子由脚本生成，右侧详情区是场景里的物体，这里只负责填内容
public class packageGridUI : MonoBehaviour
{
    //格子布局
    private const int Cols = 5; //列数
    private const int Rows = 2; //行数
    private const int SlotCount = Cols * Rows; //格子总数
    private const float SlotSize = 200f; //格子边长
    private const float SlotGap = 24f; //格子间距
    private const float GridLeft = -1060f; //第一列左边缘（背包底图局部坐标）
    private const float GridTop = 250f; //第一行上边缘（背包底图局部坐标），和右侧详情卡上下居中

    //配色
    private static readonly Color PaperColor = new(0.965f, 0.955f, 0.925f, 1f); //纸面
    private static readonly Color EmptyPaperColor = new(0.72f, 0.71f, 0.67f, 1f); //空格子
    private static readonly Color FrameColor = new(0.07f, 0.07f, 0.07f, 1f); //黑边框
    private static readonly Color TextColor = new(0.08f, 0.08f, 0.08f, 1f); //文字

    [Header("背包数据")]
    [SerializeField] private packageSystem system; //背包数据来源，没连时自动在场景里找

    [Header("格子")]
    [SerializeField] private TMP_FontAsset slotFont; //格子里数量文字的字体，没连时用TMP默认字体

    [Header("右侧详情区（场景物体）")]
    [SerializeField] private GameObject detailRoot; //详情区根物体，背包空时收起
    [SerializeField] private Image detailIcon; //大图标
    [SerializeField] private Image detailProp; //词条标签图（神圣/物理/魅惑）
    [SerializeField] private TMP_Text detailName; //名字横幅上的字
    [SerializeField] private TMP_Text detailType; //类型，如“装备 · 武器”
    [SerializeField] private TMP_Text detailDesc; //详细面板里的描述
    [SerializeField] private TMP_Text detailCount; //持有数量
    [SerializeField] private TMP_Text detailMods; //数值修正
    [SerializeField] private TMP_Text detailEffects; //词条效果

    [Header("详情底板动画")]
    [SerializeField] private RectTransform[] detailBases; //名字、详细、类型三块底板，弹入和轻晃都作用在它们身上
    [SerializeField] private float baseAnimTime = 0.28f; //弹入时长
    [SerializeField] private float baseAnimDelay = 0.05f; //相邻底板错开的时间
    [SerializeField] private float baseAnimScale = 0.9f; //弹入起始缩放
    [SerializeField] private float baseAnimSwing = 5f; //弹入时的摆动角度
    [SerializeField] private float baseAnimRise = 14f; //从下方弹上来的距离
    [SerializeField] private float baseIdleBob = 2f; //静止时上下浮动的像素
    [SerializeField] private float baseIdleSway = 0.5f; //静止时摆动的角度
    [SerializeField] private float baseIdleSpeed = 1.5f; //浮动/摆动的速度

    //背包数据
    private readonly List<packageSlot> slots = new();

    //格子控件
    private readonly List<packageGridSlot> slotViews = new();
    private readonly List<Image> slotPapers = new();
    private readonly List<Image> slotIcons = new();
    private readonly List<TMP_Text> slotCounts = new();
    private readonly List<GameObject> slotTags = new();

    //图标序号->精灵
    private readonly Dictionary<int, Sprite> icons = new();

    //词条标签：holy/physical/charm -> 精灵
    private readonly Dictionary<string, Sprite> propIcons = new();

    private TMP_FontAsset font;
    private bool ready;
    private int selected = -1; //选中的格子索引，-1表示没有
    private int hover = -1; //鼠标悬停的格子索引
    private static bool wasdBound; //WASD只往EventSystem的Move动作里加一次

    private readonly List<RectTransform> baseRects = new(); //三块详情底板
    private readonly List<Vector2> baseHomePos = new(); //底板原始位置
    private readonly List<float> baseHomeAngle = new(); //底板原始倾斜角
    private readonly List<Vector3> baseHomeScale = new(); //底板原始缩放
    private readonly List<float> basePhase = new(); //每块底板浮动时的相位，避免同步
    private float baseAnimTimer = 999f; //弹入计时，Initialize后从0开始

    //背包界面打开时由packageUI调用：格子在这里生成，详情区直接用场景里的物体
    public void Initialize()
    {
        font = slotFont;
        //没给字体就退回TMP默认字体，中文可能会缺字
        if (font == null) font = TMP_Settings.defaultFontAsset;
        if (font == null) Debug.LogWarning("packageGridUI还没拿到字体，格子里的中文可能不显示");

        //背包和背包界面在同一个场景里，没连的话直接找
        if (system == null) system = FindAnyObjectByType<packageSystem>();
        if (system == null) Debug.LogError("packageGridUI找不到场景里的packageSystem，背包格子不会显示物品");

        if (detailRoot == null || detailIcon == null || detailName == null || detailType == null
            || detailDesc == null || detailCount == null || detailMods == null || detailEffects == null
            || detailProp == null)
        {
            Debug.LogError("packageGridUI的详情区引用没有连全，右侧详情会缺东西");
        }

        loadIcons();
        loadPropIcons();
        buildSlots();
        cacheDetailBases();

        //详情区放到最后画，防止被底图盖住
        if (detailRoot != null) detailRoot.transform.SetAsLastSibling();

        ready = true;
        Refresh();
    }

    //背包每次打开时刷新一遍
    private void OnEnable()
    {
        if (!ready) return;
        Refresh();
        playDetailBaseAnim();
        bindWASDToEventSystem();

        //重新打开时旧焦点可能还停在已经隐藏的格子上，先清掉再放回当前格子
        if (EventSystem.current != null)
        {
            EventSystem.current.SetSelectedGameObject(null);
            focusSelected();
        }
    }

    private void Update()
    {
        if (!ready) return;

        //焦点丢了或者停在别的物体上，就重新放回当前格子，这样方向键可以继续用
        if (EventSystem.current != null && !focusOnGrid()) focusSelected();

        //格子缩放、抬起和晃动的缓动
        float deltaTime = Time.deltaTime;
        for (int i = 0; i < slotViews.Count; i++)
        {
            slotViews[i].animate(deltaTime);
        }

        //详情底板的弹入和轻晃
        animateDetailBases(deltaTime);
    }

    //读图标表：Gui_icons里切出来的精灵按名字后缀编号
    private void loadIcons()
    {
        icons.Clear();
        Sprite[] sprites = Resources.LoadAll<Sprite>("Icon/Gui_icons");
        if (sprites == null || sprites.Length == 0)
        {
            Debug.LogError("packageGridUI找不到Resources/Icon/Gui_icons里的图标");
            return;
        }

        foreach (Sprite sprite in sprites)
        {
            if (sprite == null) continue;
            string name = sprite.name;
            if (!name.StartsWith("Gui_icons_")) continue;
            if (int.TryParse(name.Substring("Gui_icons_".Length), out int index)) icons[index] = sprite;
        }
    }

    //按背包里的记录刷新10个格子
    private void Refresh()
    {
        slots.Clear();

        if (system != null)
        {
            slots.AddRange(system.GetBagSnapshot());
            if (slots.Count > SlotCount)
            {
                Debug.LogWarning($"背包里有{slots.Count}条物品，当前只显示前{SlotCount}格，分页还没做");
            }
        }

        for (int i = 0; i < SlotCount; i++)
        {
            bool hasItem = i < slots.Count;
            if (!hasItem)
            {
                slotPapers[i].color = EmptyPaperColor;
                slotIcons[i].enabled = false;
                slotCounts[i].text = "";
                slotTags[i].SetActive(false);
                continue;
            }

            packageSlot entry = slots[i];
            ItemType type = ItemType.Consumable;
            if (system != null) system.TryGetType(entry.id, out type);
            bool isEquip = type == ItemType.Equipment;

            slotPapers[i].color = PaperColor;
            slotTags[i].SetActive(isEquip);
            slotCounts[i].text = isEquip ? "" : "×" + entry.count;

            Sprite icon = getIcon(system == null ? -1 : system.GetIconIndex(entry.id));
            slotIcons[i].sprite = icon;
            slotIcons[i].enabled = icon != null;
        }

        //背包空了就收起选中，否则把选中收回到可见范围
        int visible = Mathf.Min(slots.Count, SlotCount);
        if (visible == 0) selected = -1;
        else if (selected < 0 || selected >= visible) selected = 0;

        applyHighlight();
        updateDetail();
        focusSelected();
    }

    private Sprite getIcon(int iconIndex)
    {
        if (icons.TryGetValue(iconIndex, out Sprite sprite)) return sprite;
        return null;
    }

    //创建10个格子和它们的交互组件
    private void buildSlots()
    {
        RectTransform self = transform as RectTransform;
        float[] angles = { -1.4f, 1.1f, -0.7f, 1.5f, -1.0f };

        for (int i = 0; i < SlotCount; i++)
        {
            int col = i % Cols;
            int row = i / Cols;
            Vector2 home = new(GridLeft + SlotSize * 0.5f + col * (SlotSize + SlotGap),
                               GridTop - SlotSize * 0.5f - row * (SlotSize + SlotGap));

            RectTransform root = createRect("slot_" + i, self, new Vector2(SlotSize, SlotSize), home);
            float baseAngle = angles[i % angles.Length];
            root.localRotation = Quaternion.Euler(0f, 0f, baseAngle);

            Image frame = createImage("frame", root, new Vector2(SlotSize + 10f, SlotSize + 10f), Vector2.zero, FrameColor);
            Image paper = createImage("paper", root, new Vector2(SlotSize, SlotSize), Vector2.zero, PaperColor);
            paper.raycastTarget = true;

            //让EventSystem能选中这个格子：方向键/WASD在下标之间导航
            Button button = paper.gameObject.AddComponent<Button>();
            button.targetGraphic = paper;
            button.transition = Selectable.Transition.None;
            button.navigation = new Navigation { mode = Navigation.Mode.Automatic };

            //选中的标记：格子正上方的小菱形
            Image caret = createImage("caret", root, new Vector2(24f, 24f), new Vector2(0f, 120f), FrameColor);
            caret.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);
            caret.gameObject.SetActive(false);

            //单个格子的悬停和点击
            packageGridSlot view = paper.gameObject.AddComponent<packageGridSlot>();
            view.owner = this;
            view.index = i;
            view.rect = root;
            view.home = home;
            view.baseAngle = baseAngle;
            view.frame = frame;
            view.caret = caret.gameObject;

            //图标
            Image icon = createImage("icon", paper.rectTransform, new Vector2(120f, 120f), new Vector2(0f, 16f), Color.white);
            icon.preserveAspect = true;

            //数量
            TMP_Text count = createText("count", paper.rectTransform, new Vector2(130f, 40f), new Vector2(18f, -62f), 28f, TextAlignmentOptions.BottomRight);
            count.color = TextColor;

            //装备角标
            RectTransform tagRoot = createRect("equipTag", paper.rectTransform, new Vector2(64f, 32f), new Vector2(-60f, 76f));
            createImage("tagBg", tagRoot, new Vector2(64f, 32f), Vector2.zero, FrameColor);
            TMP_Text tagText = createText("tagText", tagRoot, new Vector2(64f, 32f), Vector2.zero, 19f, TextAlignmentOptions.Center);
            tagText.text = "装备";
            tagText.color = PaperColor;

            slotViews.Add(view);
            slotPapers.Add(paper);
            slotIcons.Add(icon);
            slotCounts.Add(count);
            slotTags.Add(tagRoot.gameObject);
            slotTags[i].SetActive(false);
        }

        //格子插到最前面，压在packageArt和详情区下面
        for (int i = 0; i < slotViews.Count; i++)
        {
            slotViews[i].rect.SetSiblingIndex(i);
        }
    }

    //三个词条标签：equipProp_0神圣、_1物理、_2魅惑
    private void loadPropIcons()
    {
        propIcons.Clear();
        Sprite[] sprites = Resources.LoadAll<Sprite>("UI/equipProp");
        if (sprites == null || sprites.Length == 0)
        {
            Debug.LogWarning("packageGridUI找不到Resources/UI/equipProp里的词条标签");
            return;
        }

        foreach (Sprite sprite in sprites)
        {
            if (sprite == null) continue;
            int cut = sprite.name.LastIndexOf('_');
            if (cut < 0 || !int.TryParse(sprite.name.Substring(cut + 1), out int index)) continue;

            switch (index)
            {
                case 0: propIcons["holy"] = sprite; break;
                case 1: propIcons["physical"] = sprite; break;
                case 2: propIcons["charm"] = sprite; break;
            }
        }
    }

    //选中格子的详情：图标、名字、类型、数量、词条标签、数值和效果、描述
    private void updateDetail()
    {
        bool hasItem = selected >= 0 && selected < slots.Count;
        if (detailRoot != null) detailRoot.SetActive(hasItem);
        if (!hasItem) return;

        packageSlot entry = slots[selected];
        ItemType type = ItemType.Consumable;
        if (system != null) system.TryGetType(entry.id, out type);

        Sprite icon = getIcon(system == null ? -1 : system.GetIconIndex(entry.id));
        if (detailIcon != null)
        {
            detailIcon.sprite = icon;
            detailIcon.enabled = icon != null;
        }
        if (detailName != null) detailName.text = system == null ? entry.id : system.GetDisplayName(entry.id);
        if (detailProp != null) detailProp.gameObject.SetActive(false);
        if (detailMods != null) detailMods.text = string.Empty;
        if (detailEffects != null) detailEffects.text = string.Empty;

        if (type == ItemType.Equipment)
        {
            equipData equip = system == null ? null : system.GetEquipData(entry.id);
            if (detailType != null) detailType.text = equipTypeName(equip);
            if (detailDesc != null) detailDesc.text = equip == null ? string.Empty : equip.desc;
            if (detailCount != null) detailCount.text = "持有 " + entry.count + " 件";
            if (detailMods != null) detailMods.text = modsText(equip);
            if (detailEffects != null) detailEffects.text = effectsText(equip);
            setProp(system == null ? string.Empty : system.GetEquipProp(entry.id));
        }
        else
        {
            itemData item = system == null ? null : system.GetItemData(entry.id);
            if (detailType != null) detailType.text = typeName(type);
            if (detailDesc != null) detailDesc.text = item == null ? string.Empty : item.itemDescription;
            if (detailCount != null) detailCount.text = "持有 " + entry.count + " 个";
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
    private void setProp(string prop)
    {
        if (detailProp == null || string.IsNullOrEmpty(prop) || !propIcons.TryGetValue(prop, out Sprite sprite)) return;

        detailProp.sprite = sprite;
        detailProp.gameObject.SetActive(true);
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

    //鼠标移进移出格子
    public void setHover(int index, bool inside)
    {
        if (inside) hover = index;
        else if (hover == index) hover = -1;
        applyHighlight();
    }

    //鼠标/键盘把焦点放到某个格子上
    public void onSlotSelected(int index)
    {
        if (index == selected) return;

        selected = index;
        applyHighlight();
        popSelected();
        updateDetail();
        playDetailBaseAnim();
    }

    //焦点离开格子时不清选中，详情继续显示；点空白处丢失的焦点会在Update里补回来

    //点击格子选中：交给EventSystem，方向键才能从这一格接着走
    public void selectSlot(int index)
    {
        if (index < 0 || index >= slotViews.Count) return;

        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(slotViews[index].gameObject);
        else onSlotSelected(index);
    }

    //焦点是不是还落在某个可见的格子上（用来判断要不要把焦点补回背包）
    private bool focusOnGrid()
    {
        GameObject current = EventSystem.current == null ? null : EventSystem.current.currentSelectedGameObject;
        if (current == null || !current.activeInHierarchy) return false;

        for (int i = 0; i < slotViews.Count; i++)
        {
            if (slotViews[i] != null && slotViews[i].gameObject == current) return true;
        }
        return false;
    }

    //让EventSystem把焦点放到当前格子上
    private void focusSelected()
    {
        if (EventSystem.current == null || !gameObject.activeInHierarchy) return;

        if (selected < 0 || selected >= slotViews.Count)
        {
            EventSystem.current.SetSelectedGameObject(null);
            return;
        }

        if (EventSystem.current.currentSelectedGameObject == slotViews[selected].gameObject) return;
        EventSystem.current.SetSelectedGameObject(slotViews[selected].gameObject);
    }

    //EventSystem默认的移动动作只认方向键，这里给Move动作补上WASD
    private void bindWASDToEventSystem()
    {
        if (wasdBound || EventSystem.current == null) return;
        if (!(EventSystem.current.currentInputModule is InputSystemUIInputModule module)) return;

        InputAction moveAction = module.move == null ? null : module.move.action;
        if (moveAction == null) return;

        wasdBound = true;
        bool wasEnabled = moveAction.enabled;
        if (wasEnabled) moveAction.Disable();
        moveAction.AddCompositeBinding("2DVector")
            .With("Up", "<Keyboard>/w")
            .With("Down", "<Keyboard>/s")
            .With("Left", "<Keyboard>/a")
            .With("Right", "<Keyboard>/d");
        if (wasEnabled) moveAction.Enable();
    }

    //选中和悬停的格子更大、更靠上，选中的格子头顶挂小菱形并轻微晃动
    private void applyHighlight()
    {
        for (int i = 0; i < slotViews.Count; i++)
        {
            bool isSelected = i == selected && i < slots.Count;
            bool isHover = i == hover && i < slots.Count;
            slotViews[i].selected = isSelected;
            slotViews[i].targetScale = isSelected ? 1.07f : (isHover ? 1.03f : 1f);
            slotViews[i].targetLift = isSelected ? 10f : 0f;
            if (slotViews[i].caret != null) slotViews[i].caret.SetActive(isSelected);
        }
    }

    //换选中时让新格子先弹大一点再落回去
    private void popSelected()
    {
        if (selected >= 0 && selected < slotViews.Count) slotViews[selected].scale = 1.16f;
    }

    //================ 详情底板动画 ================

    //记下三块底板的原始位置、角度和缩放
    private void cacheDetailBases()
    {
        baseRects.Clear();
        baseHomePos.Clear();
        baseHomeAngle.Clear();
        baseHomeScale.Clear();
        basePhase.Clear();
        if (detailBases == null) return;

        for (int i = 0; i < detailBases.Length; i++)
        {
            RectTransform rect = detailBases[i];
            if (rect == null) continue;
            baseRects.Add(rect);
            baseHomePos.Add(rect.anchoredPosition);
            baseHomeAngle.Add(rect.localEulerAngles.z);
            baseHomeScale.Add(rect.localScale);
            basePhase.Add(i * 1.7f); //错开相位，三块板不会一起上下
        }
    }

    //弹入：打开背包或切换选中物品时重新播一次
    private void playDetailBaseAnim()
    {
        baseAnimTimer = 0f;
    }

    private static float easeOutBack(float t, float strength)
    {
        t -= 1f;
        return 1f + t * t * ((strength + 1f) * t + strength);
    }

    //三块底板依次弹入（缩放+摆角+从下方升起），落位后保持轻微浮动
    private void animateDetailBases(float deltaTime)
    {
        if (baseRects.Count == 0) return;

        baseAnimTimer += deltaTime;
        float idleTime = Time.time * baseIdleSpeed;

        for (int i = 0; i < baseRects.Count; i++)
        {
            RectTransform rect = baseRects[i];
            if (rect == null) continue;

            float startDelay = baseAnimDelay * i;
            float t = Mathf.Clamp01((baseAnimTimer - startDelay) / Mathf.Max(0.01f, baseAnimTime));
            float ease = easeOutBack(t, 1.7f);
            float remain = 1f - ease; //弹入过程中大于0，回弹时略小于0

            float direction = i % 2 == 0 ? 1f : -1f;
            float bob = Mathf.Sin(idleTime + basePhase[i]) * baseIdleBob * t;
            float sway = Mathf.Sin(idleTime * 0.8f + basePhase[i]) * baseIdleSway * t;

            rect.localScale = baseHomeScale[i] * Mathf.Lerp(baseAnimScale, 1f, ease);
            rect.localRotation = Quaternion.Euler(0f, 0f, baseHomeAngle[i] + remain * baseAnimSwing * direction + sway);
            rect.anchoredPosition = baseHomePos[i] + new Vector2(0f, -remain * baseAnimRise + bob);
        }
    }

    //================ 创建UI的小工具 ================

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

    private TMP_Text createText(string name, RectTransform parent, Vector2 size, Vector2 position, float fontSize, TextAlignmentOptions alignment)
    {
        RectTransform rect = createRect(name, parent, size, position);
        TextMeshProUGUI text = rect.gameObject.AddComponent<TextMeshProUGUI>();
        if (font != null) text.font = font;
        text.fontSize = fontSize;
        text.alignment = alignment;
        text.color = TextColor;
        text.raycastTarget = false;
        return text;
    }
}

//单个格子的鼠标交互，同时接EventSystem的选中事件
public class packageGridSlot : MonoBehaviour, ISelectHandler, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
{
    public packageGridUI owner;
    public int index;
    public RectTransform rect;
    public Vector2 home; //原始位置
    public float scale = 1f;
    public float targetScale = 1f;
    public float lift;
    public float targetLift;

    public float baseAngle; //格子本身的歪斜角度
    public float selectAmount; //选中过渡量：0没选中，1选中
    public bool selected; //当前是不是选中的格子
    public Image frame; //黑边框，选中时变粗
    public GameObject caret; //头顶的小菱形

    public float wobbleSpeed = 6.5f; //晃动速度
    public float wobbleAngle = 2f; //晃动幅度（度）

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (owner != null) owner.setHover(index, true);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        if (owner != null) owner.setHover(index, false);
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (owner != null) owner.selectSlot(index);
    }

    //EventSystem把焦点移到这个格子
    public void OnSelect(BaseEventData eventData)
    {
        if (owner != null) owner.onSlotSelected(index);
    }

    //缩放、抬起、晃动和边框粗细的缓动
    public void animate(float deltaTime)
    {
        float t = 1f - Mathf.Exp(-14f * deltaTime);
        scale = Mathf.Lerp(scale, targetScale, t);
        lift = Mathf.Lerp(lift, targetLift, t);
        selectAmount = Mathf.Lerp(selectAmount, selected ? 1f : 0f, t);
        if (rect == null) return;

        rect.localScale = new Vector3(scale, scale, 1f);
        rect.anchoredPosition = home + new Vector2(0f, lift);

        //选中的格子像被拿在手里一样轻轻晃
        float wobble = Mathf.Sin(Time.time * wobbleSpeed) * wobbleAngle * selectAmount;
        rect.localRotation = Quaternion.Euler(0f, 0f, baseAngle + wobble);

        //选中时黑边框变粗一点
        if (frame != null)
        {
            float frameScale = 1f + 0.10f * selectAmount;
            frame.rectTransform.localScale = new Vector3(frameScale, frameScale, 1f);
        }
    }
}
