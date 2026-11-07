using System;
using UnityEngine;
using UnityEngine.UI;

//诱惑值系统：单独维护一条不参与HP/MP/SD结算的数值
//人物当前诱惑值 = 角色自身属性 + 身上装备mods里的temptation之和 + 临时修正
//装备、角色属性变动后调用Refresh整一遍
public class temptationSystem : MonoBehaviour
{
    //角色数值，用来取当前穿戴的装备ID
    [SerializeField] private playerStats stats;

    //装备库，用来汇总装备上的temptation修正
    [SerializeField] private equipLibrary library;

    //诱惑条表现，没挂就只维护数值
    [SerializeField] private statBarView barView;

    //简单的Fill图片表现，和barView二选一；两个都没挂就只维护数值
    [SerializeField] private Image fillImage;

    //角色自身属性带来的基础诱惑值
    [SerializeField] private int baseTemptation = 0;

    //诱惑条上限
    [SerializeField] private int maxTemptation = 100;

    //当前值
    private int current;

    //剧情/战斗等临时加减，Refresh不会清掉
    private int extra;

    public int Current => current;

    public int Max => maxTemptation;

    //数值变化后给外部留的钩子
    public event Action<int, int> Changed;

    void Awake()
    {
        //装备一变动就重算
        if (stats != null) stats.EquipmentChanged += Refresh;
    }

    void Start()
    {
        //Awake顺序不保证，启动时先同步一次
        Refresh();
    }

    void OnDestroy()
    {
        if (stats != null) stats.EquipmentChanged -= Refresh;
    }

    //整一遍：基础值+装备+临时修正
    public void Refresh()
    {
        Apply(baseTemptation + EquipValue() + extra);
    }

    //临时加减，Refresh时保留
    public void Adjust(int delta)
    {
        extra += delta;
        Refresh();
    }

    //改角色自身属性带来的基础值
    public void SetBase(int value)
    {
        baseTemptation = value;
        Refresh();
    }

    //改上限，当前值跟着夹取
    public void SetMax(int value)
    {
        maxTemptation = Mathf.Max(0, value);
        Refresh();
    }

    //直接指定当前值，反推临时修正
    public void SetValue(int value)
    {
        extra = value - baseTemptation - EquipValue();
        Refresh();
    }

    //装备提供的诱惑值合计
    private int EquipValue()
    {
        if (library == null || stats == null) return 0;
        return library.SumTemptation(stats.GetEquippedIDs());
    }

    //夹取后刷新表现和钩子
    private void Apply(int value)
    {
        current = Mathf.Clamp(value, 0, maxTemptation);
        if (barView != null)
        {
            barView.SetValue(current, maxTemptation);
        }
        else if (fillImage != null)
        {
            //Filled图片按比例填，竖直填充方式在Image组件上设置
            fillImage.fillAmount = maxTemptation > 0 ? (float) current / maxTemptation : 0f;
        }

        Changed?.Invoke(current, maxTemptation);
    }
}
