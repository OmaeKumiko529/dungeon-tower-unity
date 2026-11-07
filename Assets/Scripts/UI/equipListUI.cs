using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

//装备栏：背包右侧的装备槽位，按玩家身上的装备亮暗
public class equipListUI : MonoBehaviour
{
    private const float EnterOffset = 90f; //入场时从右边滑进来的距离
    private const float EnterDelay = 0.045f; //每行入场错开的时间
    private const float EnterDuration = 0.26f; //单行入场的时长
    private const float HoverShift = 24f; //悬停行向右弹出的距离
    private const float SelectShift = 44f; //选中行向左让位的距离
    private const float HoverScale = 1.04f; //悬停行放大一点
    private const float EmptyAlpha = 0.35f; //槽位空着时徽章的透明度
    private const float PunchScale = 0.15f; //换装时徽章鼓起的比例

    [Header("装备数据")]
    [SerializeField] private playerStats player; //装备状态来源，没连时自动在场景里找
    [SerializeField] private packageGridUI grid; //左边背包列表，点槽位时让它只显示这个槽位
    //行从上到下对应的槽位，顺序和场景里的徽章一致
    [SerializeField] private string[] slotIDs =
    {
        "head.helmet", "head.hat", "chest.underwear", "chest.shirt", "chest.armor",
        "buttock.underwear", "legs.pants", "legs.armor", "feet.socks", "feet.shoes"
    };
    [SerializeField] private Color highlightColor = new Color(1f, 0.86f, 0.55f, 1f); //选中行的颜色

    //场景里摆好的10行徽章，原位记在bindScene
    [SerializeField] private List<Image> badges = new();

    private readonly List<Vector2> homes = new();
    private readonly List<Vector3> baseScales = new();
    private readonly List<Color> baseColors = new();
    private readonly List<string> equipped = new(); //每行当前穿的装备ID，空串表示没穿
    private readonly List<float> shift = new(); //悬停和选中让位用的位移
    private readonly List<float> grow = new(); //悬停放大用的比例
    private readonly List<float> punch = new(); //换装回弹的剩余量

    private bool ready;
    private float enterTime = 999f; //行入场动画用的时间
    private int hoverIndex = -1; //鼠标停的行
    private int selectIndex = -1; //点中的行

    //场景里的控件都摆好了，这里只做绑定
    private void Awake()
    {
        if (player == null) player = FindAnyObjectByType<playerStats>();

        if (badges.Count != slotIDs.Length)
        {
            Debug.LogError("equipListUI场景里的徽章行数量和槽位数量对不上，检查Inspector里的引用");
            return;
        }

        bindScene();
        ready = true;
    }

    //背包每次打开时重新入场
    private void OnEnable()
    {
        if (!ready) return;

        hoverIndex = -1;
        selectIndex = -1;
        enterTime = 0f;
        for (int i = 0; i < badges.Count; i++)
        {
            shift[i] = 0f;
            grow[i] = 1f;
            punch[i] = 0f;
            equipped[i] = string.Empty;
        }
        //打开时先静默同步一次，别让每行都弹
        pollSlots(true);
    }

    private void Update()
    {
        if (!ready) return;

        enterTime += Time.deltaTime;
        pollSlots(false);

        float smooth = 1f - Mathf.Exp(-18f * Time.deltaTime);
        for (int i = 0; i < badges.Count; i++)
        {
            Image badge = badges[i];
            if (badge == null) continue;

            //入场：从右边滑进来，逐行错开
            float enter = Mathf.Clamp01((enterTime - i * EnterDelay) / EnterDuration);
            float enterEase = easeOutCubic(enter);
            float offset = (1f - enterEase) * EnterOffset;

            //悬停行往右弹，选中行往左让出位置
            float shiftTarget = 0f;
            if (i == selectIndex) shiftTarget = -SelectShift;
            else if (i == hoverIndex) shiftTarget = HoverShift;
            shift[i] = Mathf.Lerp(shift[i], shiftTarget, smooth);

            float scaleTarget = i == hoverIndex && i != selectIndex ? HoverScale : 1f;
            grow[i] = Mathf.Lerp(grow[i], scaleTarget, smooth);

            //换装时鼓一下再慢慢收回
            punch[i] = Mathf.MoveTowards(punch[i], 0f, Time.deltaTime * 3.5f);

            badge.rectTransform.anchoredPosition = homes[i] + new Vector2(offset + shift[i], 0f);
            badge.rectTransform.localScale = baseScales[i] * (grow[i] * (1f + punch[i] * PunchScale));
            badge.color = rowColor(i, enterEase);
        }
    }

    //记下每行的原位和原色，动画都相对原位偏移
    private void bindScene()
    {
        homes.Clear();
        baseScales.Clear();
        baseColors.Clear();
        equipped.Clear();
        shift.Clear();
        grow.Clear();
        punch.Clear();
        for (int i = 0; i < badges.Count; i++)
        {
            homes.Add(badges[i].rectTransform.anchoredPosition);
            baseScales.Add(badges[i].rectTransform.localScale);
            baseColors.Add(badges[i].color);
            equipped.Add(string.Empty);
            shift.Add(0f);
            grow.Add(1f);
            punch.Add(0f);
        }
    }

    //读玩家身上换了什么，变了就让对应行弹一下
    private void pollSlots(bool silent)
    {
        if (player == null) return;

        for (int i = 0; i < slotIDs.Length; i++)
        {
            string now = player.GetEquipped(slotIDs[i]);
            if (now == null) now = string.Empty;
            if (equipped[i] == now) continue;

            equipped[i] = now;
            if (silent) continue;
            punch[i] = 1f;
        }
    }

    //没穿的槽位暗一点，选中的行亮成高亮色
    private Color rowColor(int index, float enterEase)
    {
        bool selected = index == selectIndex;
        Color color = selected ? highlightColor : baseColors[index];
        //空槽位压暗，但不影响选中行
        if (!selected) color.a *= equipped[index].Length > 0 ? 1f : EmptyAlpha;
        color.a *= enterEase;
        return color;
    }

    //鼠标移进某行：只弹出来，不算选中
    public void hoverRow(int index)
    {
        if (index < 0 || index >= badges.Count) return;
        hoverIndex = index;
    }

    //鼠标离开装备栏
    public void leaveRow()
    {
        hoverIndex = -1;
    }

    //左键点某行：选中槽位，再点一次取消筛选
    public void clickRow(int index)
    {
        if (index < 0 || index >= badges.Count) return;

        bool same = selectIndex == index;
        selectIndex = same ? -1 : index;
        if (grid != null) grid.filterBySlot(same ? string.Empty : slotIDs[index]);
    }

    private static float easeOutCubic(float t)
    {
        t -= 1f;
        return 1f + t * t * t;
    }
}
