using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class packageUI : MonoBehaviour
{
    //背包界面的开合

    [Header("界面对象")]
    [SerializeField] private RectTransform packageIcon; //背包按键
    [SerializeField] private Image packageBase; //背包底图

    [Header("动画参数")]
    [SerializeField] private float animTime = 0.3f; //单程时长
    [SerializeField] private float iconMargin = 40f; //按键退出后超出画面的距离
    [SerializeField] private float baseStartScale = 0.8f; //底图起始缩放
    [SerializeField] private float iconExitScale = 1.4f; //按键退出时放大到的倍数

    //开合进度，0关1开
    private float openAmount;
    //开合目标
    private bool isOpen;
    //按键原位
    private Vector2 iconHome;
    //按键原始缩放
    private Vector3 iconHomeScale;
    //按键退出落点
    private Vector2 iconOut;
    //落点是否已按画布算好
    private bool iconOutReady;
    //开合协程
    private Coroutine toggleRoutine;

    private void Start()
    {
        if (packageIcon == null || packageBase == null)
        {
            Debug.LogError("packageUI.packageIcon或packageBase还没有在Inspector里指定");
            return;
        }

        //记录按键原位
        iconHome = packageIcon.anchoredPosition;
        iconHomeScale = packageIcon.localScale;

        //底图默认关闭
        openAmount = 0f;
        applyOpen(openAmount);
        packageBase.gameObject.SetActive(false);
    }

    private void Update()
    {
        //B键开合背包
        if (Keyboard.current == null) return;
        if (!Keyboard.current.bKey.wasPressedThisFrame) return;
        if (packageIcon == null || packageBase == null) return;

        //第一次开合时画布尺寸才可靠
        if (!iconOutReady) buildIconOutPoint();

        //切换目标，动画中途按下就从当前进度折返
        isOpen = !isOpen;
        if (toggleRoutine != null) StopCoroutine(toggleRoutine);
        toggleRoutine = StartCoroutine(toggleAnim(isOpen ? 1f : 0f));
    }

    //退出落点=画布右上角外侧
    private void buildIconOutPoint()
    {
        RectTransform area = packageIcon.parent as RectTransform;
        if (area == null)
        {
            iconOut = iconHome;
            Debug.LogError("packageIcon的父物体不是RectTransform，按键不会退出画面");
            return;
        }

        Vector2 iconSize = packageIcon.rect.size;
        iconOut = new Vector2(area.rect.width / 2 + iconSize.x / 2 + iconMargin,
                              area.rect.height / 2 + iconSize.y / 2 + iconMargin);
        iconOutReady = true;
    }

    //开合动画
    private IEnumerator toggleAnim(float target)
    {
        //打开时先显示底图
        if (target > 0f) packageBase.gameObject.SetActive(true);

        float start = openAmount;
        float time = 0f;

        while (time < animTime)
        {
            time += Time.deltaTime;
            openAmount = Mathf.Lerp(start, target, Mathf.Clamp01(time / animTime));
            applyOpen(openAmount);
            yield return null;
        }

        openAmount = target;
        applyOpen(openAmount);

        //完全关闭后再隐藏底图
        if (openAmount <= 0f) packageBase.gameObject.SetActive(false);
        toggleRoutine = null;
    }

    //按进度摆放按键与底图
    private void applyOpen(float amount)
    {
        //按键先慢后快退出，关闭时倒放
        float iconT = amount * amount;
        packageIcon.anchoredPosition = Vector2.Lerp(iconHome, iconOut, iconT);

        //按键退出时放大，回来时缩回原大小
        packageIcon.localScale = iconHomeScale * Mathf.Lerp(1f, iconExitScale, iconT);

        //底图淡入放大
        Color color = packageBase.color;
        color.a = amount;
        packageBase.color = color;
        float scaleT = 1f - (1f - amount) * (1f - amount);
        packageBase.rectTransform.localScale = Vector3.one * Mathf.Lerp(baseStartScale, 1f, scaleT);
    }
}