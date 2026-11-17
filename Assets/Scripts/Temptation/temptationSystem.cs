using System;
using UnityEngine;
using UnityEngine.UI;

//诱惑值系统的薄适配层：数值本体在 playerStats 里（id = Temptation）
//人物当前诱惑值 = statTable 里的 initial + 装备 mode=current 的修正 + 剧情临时修正
//这里只保留剧情/调试用到的 Current/Max/Adjust/Refresh，以及条的表现
public class temptationSystem : MonoBehaviour
{
    private const string STAT_ID = "Temptation";

    //数值来源，留空则启动时在场景里找
    [SerializeField] private playerStats stats;

    //诱惑条表现，没挂就只维护数值
    [SerializeField] private statBarView barView;

    //简单的Fill图片表现，和barView二选一；两个都没挂就只维护数值
    [SerializeField] private Image fillImage;

    //诱惑值变化后给外部留的钩子：当前值/上限
    public event Action<int, int> Changed;

    public int Current
    {
        get
        {
            if (stats != null && stats.TryGetStat(STAT_ID, out int current, out int _)) return current;

            return 0;
        }
    }

    public int Max
    {
        get
        {
            if (stats != null && stats.TryGetStat(STAT_ID, out int _, out int max)) return max;

            return 0;
        }
    }

    void Awake()
    {
        if (stats == null) stats = FindAnyObjectByType<playerStats>();
        if (stats == null)
        {
            Debug.LogError("temptationSystem.stats还没有在Inspector里指定");
            return;
        }

        //只关心诱惑值这一条
        stats.StatChanged += OnStatChanged;
    }

    void Start()
    {
        //Awake顺序不保证，启动时先同步一次
        Refresh();
    }

    void OnDestroy()
    {
        if (stats != null) stats.StatChanged -= OnStatChanged;
    }

    //整表重算，让playerStats把装备/剧情修正都算进去
    public void Refresh()
    {
        if (stats == null) return;

        stats.RefreshStats();

        //值没变时StatChanged不会触发，这里补一次表现
        ApplyBar();
    }

    //临时加减，走playerStats的诱惑值管线，Refresh不会清零
    public void Adjust(int delta)
    {
        if (stats == null) return;

        stats.Adjust(STAT_ID, delta);
    }

    //playerStats改到诱惑值时同步表现
    private void OnStatChanged(string statID, int current, int max)
    {
        if (!string.Equals(statID, STAT_ID, StringComparison.OrdinalIgnoreCase)) return;

        ApplyBar();
        Changed?.Invoke(current, max);
    }

    //把当前值画到条上
    private void ApplyBar()
    {
        if (stats == null) return;
        if (!stats.TryGetStat(STAT_ID, out int current, out int max)) return;

        if (barView != null)
        {
            barView.SetValue(current, max);
        }
        else if (fillImage != null)
        {
            //Filled图片按比例填，填充方式在Image组件上设置
            fillImage.fillAmount = max > 0 ? (float) current / max : 0f;
        }
    }
}
