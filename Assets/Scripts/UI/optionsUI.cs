using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class optionsUI : MonoBehaviour
{
    //选项面板：正文写完后按回车弹出，75%遮罩加三块手摆选项板

    [Header("界面对象")]
    [SerializeField] private Image mask; //75%黑遮罩
    [SerializeField] private Image[] plates; //三块选项板
    [SerializeField] private TextMeshProUGUI[] texts; //三块选项文字

    [Header("动画参数")]
    [SerializeField] private float animTime = 0.28f; //入场时长
    [SerializeField] private float closeTime = 0.18f; //收场时长
    [SerializeField] private float stagger = 0.12f; //三块板错开比例
    [SerializeField] private float startScale = 0.7f; //起飞缩放
    [SerializeField] private float closeScale = 0.62f; //收场缩回缩放
    [SerializeField] private float popScale = 1.06f; //选中弹一下的放大
    [SerializeField] private float hoverScale = 1.05f; //悬停放大
    [SerializeField] private float hoverOffsetX = 14f; //悬停右移距离
    [SerializeField] private float hoverOffsetY = 6f; //悬停上移距离
    [SerializeField] private float hoverTime = 12f; //悬停跟随速度

    [Header("遮罩")]
    [SerializeField] private float maskOpacity = 0.75f; //遮罩不透明度

    //三块板各自的原位、原角度、原缩放、原色
    private Vector2[] homePos;
    private Quaternion[] homeRot;
    private Vector3[] homeScale;
    private Color[] baseColor;
    //三块板各自的悬停进度，0没悬停1悬停满
    private float[] hoverAmount;
    //面板是否还显示着
    private bool isShowing;
    //是否正在播收场动画
    private bool isClosing;
    //入场是否播完，播完才接受选择
    private bool isReady;
    //这次显示几块板
    private int shownCount;
    //鼠标悬停中的板，-1表示没有
    private int hoverIndex = -1;
    //玩家选中的板
    private int selectedIndex = -1;
    //选好了、等引擎来取
    private bool hasSelection;
    //关完的那一帧，别让同一下回车串到下一句
    private int closeFrame = -1;
    //开合协程
    private Coroutine animRoutine;

    //剧情引擎每帧查这个：面板还占着就先别推进剧情
    public bool IsBlockingInput
    {
        get { return isShowing || Time.frameCount == closeFrame; }
    }

    void Awake()
    {
        //本物体在场景里默认不激活，第一次Show激活时才走到这里
        cacheHome();
    }

    //缓存三块板在场景里摆好的位置、角度和缩放
    private void cacheHome()
    {
        if (plates == null || plates.Length == 0 || texts == null || texts.Length < plates.Length)
        {
            Debug.LogError("optionsUI.plates或texts还没有在Inspector里指定");
            return;
        }

        homePos = new Vector2[plates.Length];
        homeRot = new Quaternion[plates.Length];
        homeScale = new Vector3[plates.Length];
        baseColor = new Color[plates.Length];
        hoverAmount = new float[plates.Length];

        for (int i = 0; i < plates.Length; i++)
        {
            RectTransform rect = plates[i].rectTransform;
            homePos[i] = rect.anchoredPosition;
            homeRot[i] = rect.localRotation;
            homeScale[i] = rect.localScale;
            baseColor[i] = plates[i].color;
        }
    }

    //节点正文写完、玩家按回车后调用：把解析好的选项文字摆出来
    public void Show(string[] optionTexts)
    {
        if (optionTexts == null || optionTexts.Length == 0) return;
        if (mask == null || plates == null || texts == null)
        {
            Debug.LogError("optionsUI的mask/plates/texts还没有在Inspector里指定");
            return;
        }

        //场景里默认不激活：第一次显示时先激活自己，Awake会缓存原位
        gameObject.SetActive(true);
        if (homePos == null) cacheHome();

        //只显示配了的选项，剩下的板连文字一起藏掉
        shownCount = Mathf.Clamp(optionTexts.Length, 0, plates.Length);
        for (int i = 0; i < plates.Length; i++)
        {
            bool used = i < shownCount && i < texts.Length;
            plates[i].gameObject.SetActive(used);
            if (used) texts[i].text = optionTexts[i];
            hoverAmount[i] = 0f;
        }

        //状态复位：入场播完之前不接受选择
        isShowing = true;
        isClosing = false;
        isReady = false;
        hasSelection = false;
        selectedIndex = -1;
        hoverIndex = -1;

        //遮罩立刻开始挡点击，透明度再慢慢压下来
        mask.raycastTarget = true;
        applyVisible(0f);

        if (animRoutine != null) StopCoroutine(animRoutine);
        animRoutine = StartCoroutine(openAnim());
    }

    void Update()
    {
        if (!isShowing || isClosing) return;

        //鼠标悬停：入场没播完也照样跟手，但不接受点选
        if (isReady) updateHover();

        //入场播完才接受选择，不然一弹出来就被误点
        if (!isReady) return;

        //鼠标左键点中哪块板就选哪块
        if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame && hoverIndex >= 0)
        {
            selectOption(hoverIndex);
            return;
        }

        //数字键1/2/3对着三块板
        if (Keyboard.current == null) return;
        if (Keyboard.current.digit1Key.wasPressedThisFrame) selectOption(0);
        else if (Keyboard.current.digit2Key.wasPressedThisFrame) selectOption(1);
        else if (Keyboard.current.digit3Key.wasPressedThisFrame) selectOption(2);
    }

    //鼠标悬停：手动算屏幕点，不依赖EventSystem
    private void updateHover()
    {
        bool hasMouse = Mouse.current != null;
        Vector2 mousePos = hasMouse ? Mouse.current.position.ReadValue() : Vector2.zero;

        hoverIndex = -1;
        if (hasMouse)
        {
            for (int i = 0; i < shownCount; i++)
            {
                if (RectTransformUtility.RectangleContainsScreenPoint(plates[i].rectTransform, mousePos, null))
                {
                    hoverIndex = i;
                    break;
                }
            }
        }

        //悬停的板放大上浮，没悬停的平滑回原位
        for (int i = 0; i < shownCount; i++)
        {
            float target = i == hoverIndex ? 1f : 0f;
            hoverAmount[i] = Mathf.Lerp(hoverAmount[i], target, Time.deltaTime * hoverTime);
            RectTransform rect = plates[i].rectTransform;
            rect.anchoredPosition = homePos[i] + new Vector2(hoverOffsetX, hoverOffsetY) * hoverAmount[i];
            rect.localRotation = homeRot[i];
            rect.localScale = homeScale[i] * (1f + (hoverScale - 1f) * hoverAmount[i]);
        }
    }

    //入场：遮罩压下，三块板从面板中心错开飞回原位
    private IEnumerator openAnim()
    {
        float time = 0f;

        while (time < animTime)
        {
            time += Time.deltaTime;
            applyVisible(Mathf.Clamp01(time / animTime));
            yield return null;
        }

        applyVisible(1f);
        animRoutine = null;
        isReady = true;
    }

    //按入场进度摆三块板
    private void applyVisible(float amount)
    {
        float clamped = Mathf.Clamp01(amount);
        setMaskAlpha(maskOpacity * Mathf.Clamp01(clamped * 1.8f));

        //三块板共用一段进度，各自的起点按stagger往后错
        float span = 1f - stagger * (plates.Length - 1);
        if (span <= 0f) span = 1f;

        for (int i = 0; i < shownCount; i++)
        {
            float plateT = Mathf.Clamp01((clamped - stagger * i) / span);
            //回弹缓动，落位时冲过头再收回
            float ease = easeOutBack(plateT, 2.2f);
            RectTransform rect = plates[i].rectTransform;

            //从面板中心飞回自己在场景里摆好的位置和角度
            rect.anchoredPosition = Vector2.Lerp(Vector2.zero, homePos[i], ease);
            rect.localRotation = Quaternion.Slerp(Quaternion.identity, homeRot[i], Mathf.Clamp01(ease));
            rect.localScale = homeScale[i] * Mathf.Lerp(startScale, 1f, ease);
            setPlateAlpha(i, Mathf.Clamp01(plateT * 2f));
        }
    }

    //选中某块板：记下来，进收场
    private void selectOption(int index)
    {
        if (!isShowing || isClosing) return;
        if (index < 0 || index >= shownCount) return;

        selectedIndex = index;
        isClosing = true;
        isReady = false;

        if (animRoutine != null) StopCoroutine(animRoutine);
        animRoutine = StartCoroutine(closeAnim());
    }

    //收场：选中的板先弹一下，然后三块板缩回中心、遮罩淡出
    private IEnumerator closeAnim()
    {
        float time = 0f;

        while (time < closeTime)
        {
            time += Time.deltaTime;
            applyClose(Mathf.Clamp01(time / closeTime));
            yield return null;
        }

        applyClose(1f);
        setMaskAlpha(0f);
        mask.raycastTarget = false;

        //先改状态再隐藏：SetActive(false)会中断协程，后面的代码可能不执行
        hasSelection = true;
        isShowing = false;
        isClosing = false;
        closeFrame = Time.frameCount;
        animRoutine = null;

        gameObject.SetActive(false);
    }

    //按收场进度把三块板收回面板中心
    private void applyClose(float progress)
    {
        setMaskAlpha(maskOpacity * (1f - Mathf.Clamp01(progress * 1.4f)));

        float span = 1f - stagger * (plates.Length - 1);
        if (span <= 0f) span = 1f;

        for (int i = 0; i < shownCount; i++)
        {
            float plateT = Mathf.Clamp01((progress - stagger * i) / span);
            //蓄力缓动，起步先往回顿一下再缩回去
            float ease = Mathf.Clamp01(easeInBack(plateT, 1.6f));
            RectTransform rect = plates[i].rectTransform;

            rect.anchoredPosition = Vector2.Lerp(homePos[i], Vector2.zero, ease);
            rect.localRotation = Quaternion.Slerp(homeRot[i], Quaternion.identity, ease);
            rect.localScale = homeScale[i] * Mathf.Lerp(1f, closeScale, ease);

            //选中的那块弹一下，选完有反馈
            if (i == selectedIndex)
            {
                float pop = Mathf.Sin(Mathf.PI * Mathf.Clamp01(progress * 2f));
                rect.localScale *= 1f + (popScale - 1f) * pop;
            }

            setPlateAlpha(i, 1f - Mathf.Clamp01(progress * 1.5f));
        }
    }

    //引擎每帧来问：玩家有没有选完。取走一次就清掉
    public bool TryTakeSelected(out int index)
    {
        index = -1;
        if (!hasSelection) return false;

        index = selectedIndex;
        hasSelection = false;
        selectedIndex = -1;
        return true;
    }

    //重开剧情时用：不播动画直接收掉
    public void HideImmediate()
    {
        if (animRoutine != null)
        {
            StopCoroutine(animRoutine);
            animRoutine = null;
        }

        isShowing = false;
        isClosing = false;
        isReady = false;
        hasSelection = false;
        selectedIndex = -1;
        hoverIndex = -1;

        if (mask != null)
        {
            setMaskAlpha(0f);
            mask.raycastTarget = false;
        }

        gameObject.SetActive(false);
    }

    //遮罩透明度，保留场景里摆的颜色
    private void setMaskAlpha(float alpha)
    {
        if (mask == null) return;

        Color color = mask.color;
        color.a = alpha;
        mask.color = color;
    }

    //底板和文字一起调透明度，保留底板原色
    private void setPlateAlpha(int index, float alpha)
    {
        Color color = baseColor[index];
        color.a = baseColor[index].a * alpha;
        plates[index].color = color;

        if (index < texts.Length) texts[index].alpha = alpha;
    }

    //回弹缓动，中途冲过头再收回
    private static float easeOutBack(float t, float strength)
    {
        float c3 = strength + 1f;
        t -= 1f;
        return 1f + c3 * t * t * t + strength * t * t;
    }

    //蓄力缓动，先往回顿一下再冲出去
    private static float easeInBack(float t, float strength)
    {
        return (strength + 1f) * t * t * t - strength * t * t;
    }

}
