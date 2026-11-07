using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class getBoxUI : MonoBehaviour
{
    //获得物品的提示窗：显示获得了什么，按Enter关闭

    //单页最多显示几行，超出的部分关掉这一页后再弹下一页
    private const int MaxLinesPerBox = 3;

    [Header("界面对象")]
    [SerializeField] private RectTransform box; //提示窗底板，挂在本物体上
    [SerializeField] private TMP_Text label; //显示文本

    [Header("遮罩")]
    [SerializeField] private float maskOpacity = 0.75f; //遮罩不透明度

    [Header("动画参数")]
    [SerializeField] private float openTime = 0.3f; //入场时长
    [SerializeField] private float closeTime = 0.22f; //退场时长
    [SerializeField] private float startScale = 0.8f; //入场起始缩放
    [SerializeField] private float startAngle = -8f; //入场起始旋转
    [SerializeField] private float closeScale = 1.15f; //退场放大，先蓄力再缩回去
    [SerializeField] private float closeAngle = 9f; //退场旋转角度
    [SerializeField] private float riseDistance = 26f; //入场从下方浮上来的距离
    [SerializeField] private float openStrength = 2.4f; //入场回弹强度
    [SerializeField] private float closeStrength = 1.6f; //退场蓄力强度

    //弹窗是否还占着（包含关闭动画）
    private bool isShowing;
    //是否正在播放关闭动画
    private bool isClosing;
    //入场那一帧不响应Enter，避免和推进剧情的按键撞在一起
    private int showFrame = -1;
    //关闭完成的那一帧，防止同一帧里剧情继续推进
    private int closeFrame = -1;
    //开合协程
    private Coroutine animRoutine;
    //超过一页的剩余内容，按顺序等上一页关掉再弹
    private readonly Queue<string> pendingPages = new Queue<string>();
    //淡入淡出
    private CanvasGroup group;
    //盖在界面上的黑色遮罩，场景里摆好
    [SerializeField] private Image mask;
    //原位与原始缩放
    private Vector2 home;
    private Vector3 homeScale;

    //剧情引擎每帧查这个：弹窗还占着就先别推进剧情
    public bool IsBlockingInput
    {
        get { return isShowing || Time.frameCount == closeFrame; }
    }

    void Awake()
    {
        if (box == null || label == null || mask == null)
        {
            Debug.LogError("getBoxUI.box、label或mask还没有在Inspector里指定");
            return;
        }

        home = box.anchoredPosition;
        homeScale = box.localScale;

        //淡入淡出用场景里的CanvasGroup，文本框跟着一起淡
        group = box.GetComponent<CanvasGroup>();
        if (group == null)
        {
            Debug.LogError("getBoxUI.box上没有CanvasGroup，提示窗不会淡入淡出");
            return;
        }
        group.alpha = 0f;
        group.interactable = false;
        group.blocksRaycasts = false;

        //提示窗不挡点击
        label.raycastTarget = false;

        //初始隐藏由场景里的m_IsActive控制，这里不再强制关掉自己：
        //否则第一次Show激活本物体时会立刻触发Awake，又被Awake关回去，StartCoroutine就会报物体不激活
    }

    //展示提示，message可以带换行
    public void Show(string message)
    {
        if (box == null || label == null) return;
        if (string.IsNullOrWhiteSpace(message)) return;

        //场景里默认不激活：第一次显示时先激活自己
        if (!box.gameObject.activeSelf) box.gameObject.SetActive(true);

        //一次超过3行就分页，剩下的等这一页关掉后再弹
        splitPages(message);

        //已经在显示就只换文字，不重播动画
        if (isShowing && !isClosing) return;

        showFrame = Time.frameCount;

        if (animRoutine != null) StopCoroutine(animRoutine);
        isShowing = true;
        isClosing = false;
        if (mask != null) mask.gameObject.SetActive(true);
        animRoutine = StartCoroutine(openAnim());
    }

    //外部也可以直接关（剧情里强制收掉时用）
    public void Hide()
    {
        if (!isShowing || isClosing) return;
        pendingPages.Clear();
        Close();
    }

    //按每页MaxLinesPerBox行拆开：第一页立即显示，其余排进pendingPages
    private void splitPages(string message)
    {
        pendingPages.Clear();

        string[] lines = message.Replace("\r\n", "\n").Split('\n');

        for (int i = 0; i < lines.Length; i += MaxLinesPerBox)
        {
            int count = Mathf.Min(MaxLinesPerBox, lines.Length - i);
            string page = string.Join("\n", lines, i, count);

            //第一页直接交给label，后面的排队
            if (i == 0) label.text = page;
            else pendingPages.Enqueue(page);
        }
    }

    void Update()
    {
        if (!isShowing || isClosing) return;
        if (Keyboard.current == null) return;
        //入场那一帧的Enter留给剧情，不在这里吃掉
        if (Time.frameCount == showFrame) return;
        if (!Keyboard.current.enterKey.wasPressedThisFrame) return;

        Close();
    }

    //开始播关闭动画
    private void Close()
    {
        if (animRoutine != null) StopCoroutine(animRoutine);
        isClosing = true;
        animRoutine = StartCoroutine(closeAnim());
    }

    //入场：淡入 + 回弹放大 + 从下方浮上来
    private IEnumerator openAnim()
    {
        float time = 0f;

        while (time < openTime)
        {
            time += Time.deltaTime;
            float progress = Mathf.Clamp01(time / openTime);
            //回弹缓动，中途冲过头再收回
            float ease = easeOutBack(progress, openStrength);

            group.alpha = Mathf.Clamp01(progress * 2.5f);
            box.localScale = homeScale * Mathf.Lerp(startScale, 1f, ease);
            box.localRotation = Quaternion.Euler(0f, 0f, startAngle * (1f - ease));
            box.anchoredPosition = home + new Vector2(0f, riseDistance * (1f - ease));
            if (mask != null) mask.color = new Color(0f, 0f, 0f, maskOpacity * Mathf.Clamp01(progress * 1.8f));
            yield return null;
        }

        group.alpha = 1f;
        if (mask != null) mask.color = new Color(0f, 0f, 0f, maskOpacity);
        box.localScale = homeScale;
        box.localRotation = Quaternion.identity;
        box.anchoredPosition = home;

        animRoutine = null;
    }

    //退场：先蓄力放大，再缩回去淡出
    private IEnumerator closeAnim()
    {
        float time = 0f;

        while (time < closeTime)
        {
            time += Time.deltaTime;
            float progress = Mathf.Clamp01(time / closeTime);
            //蓄力缓动，起步会往回顿一下
            float ease = easeInBack(progress, closeStrength);

            group.alpha = 1f - Mathf.Clamp01(progress * 1.4f);
            box.localScale = homeScale * Mathf.Lerp(1f, closeScale, ease);
            box.localRotation = Quaternion.Euler(0f, 0f, closeAngle * ease);
            box.anchoredPosition = home + new Vector2(0f, riseDistance * ease);
            if (mask != null) mask.color = new Color(0f, 0f, 0f, maskOpacity * (1f - Mathf.Clamp01(progress * 1.4f)));
            yield return null;
        }

        group.alpha = 0f;
        box.localScale = homeScale;
        box.localRotation = Quaternion.identity;
        box.anchoredPosition = home;

        //还有没展示完的页：同一帧接着弹下一页，遮罩不关
        if (pendingPages.Count > 0)
        {
            label.text = pendingPages.Dequeue();
            //这一下Enter已经用来关上一页，别让下一页在同一帧被吃掉
            showFrame = Time.frameCount;
            isClosing = false;
            isShowing = true;
            animRoutine = StartCoroutine(openAnim());
            yield break;
        }

        if (mask != null)
        {
            mask.color = new Color(0f, 0f, 0f, 0f);
            mask.gameObject.SetActive(false);
        }

        //先改状态再隐藏：box就是本物体时，SetActive(false)会中断协程，后面的代码可能不执行
        isShowing = false;
        isClosing = false;
        closeFrame = Time.frameCount;
        animRoutine = null;

        box.gameObject.SetActive(false);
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
