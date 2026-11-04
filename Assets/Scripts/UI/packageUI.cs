using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class packageUI : MonoBehaviour
{
    //背包界面的开合

    [Header("界面对象")]
    [SerializeField] private RectTransform packageIcon; //背包底板
    [SerializeField] private RectTransform packageKey; //B键底板，没指定就自动叠
    [SerializeField] private Image packageBase; //背包底图

    [Header("动画参数")]
    [SerializeField] private float animTime = 0.42f; //单程时长
    [SerializeField] private float followDelay = 0.12f; //背包底板滞后比例
    [SerializeField] private float iconMargin = 40f; //按键退出后超出画面的距离
    [SerializeField] private float iconExitScale = 1.35f; //背包底板退出放大
    [SerializeField] private float keyExitScale = 1.75f; //B键退出放大
    [SerializeField] private float iconExitAngle = -14f; //背包底板退出旋转
    [SerializeField] private float keyExitAngle = 32f; //B键退出旋转
    [SerializeField] private float arcHeight = 140f; //退出途中向上拱的高度
    [SerializeField] private float backStrength = 1.6f; //蓄力回拉强度
    [SerializeField] private float keyPortion = 0.55f; //B键提前走完的比例
    [SerializeField] private float keyStretch = 0.35f; //B键飞行中的拉伸
    [SerializeField] private float settleTime = 0.24f; //按键落定的回弹时长
    [SerializeField] private float settleBounce = 34f; //落定回弹的距离
    [SerializeField] private float settleAngle = 14f; //落定回弹的角度
    [SerializeField] private float settleSquash = 0.22f; //落定时压扁的比例
    [SerializeField] private float baseStartScale = 0.8f; //底图起始缩放

    [Header("待机微动")]
    [SerializeField] private float idleAngle = 1.8f; //待机扭动角度
    [SerializeField] private float idleScale = 0.03f; //待机压扁比例
    [SerializeField] private float idleSpeed = 0.85f; //待机扭动速度
    [SerializeField] private float idleBob = 2.5f; //待机上下浮动

    [Header("背景遮罩")]
    [SerializeField] private float maskOpacity = 0.6f; //遮罩不透明度

    [Header("底板装饰")]
    [SerializeField] private RectTransform packageArt; //装饰容器，留空自动找父节点
    [SerializeField] private RectTransform[] decorations = new RectTransform[0]; //叠在底图上的装饰
    [SerializeField] private float decorDelay = 0.22f; //装饰滞后于底图的比例
    [SerializeField] private float decorStagger = 0.12f; //装饰之间错开的比例
    [SerializeField] private float decorScaleFrom = 0.82f; //装饰起始缩放
    [SerializeField] private float decorRise = 30f; //装饰起跳高度
    [SerializeField] private float decorSlide = 60f; //装饰横向滑入距离
    [SerializeField] private float decorAngle = 4f; //装饰起跳旋转
    [SerializeField] private float decorIdleAngle = 0.8f; //打开后装饰呼吸扭动
    [SerializeField] private float decorIdleBob = 2f; //打开后装饰呼吸浮动

    //开合进度，0关1开
    private float openAmount;
    //开合目标
    private bool isOpen;
    //背包底板原位
    private Vector2 iconHome;
    //B键原位
    private Vector2 keyHome;
    //背包底板原始缩放
    private Vector3 iconHomeScale;
    //B键原始缩放
    private Vector3 keyHomeScale;
    //背包底板落点
    private Vector2 iconOut;
    //B键落点
    private Vector2 keyOut;
    //落点是否已按画布算好
    private bool iconOutReady;
    //开合协程
    private Coroutine toggleRoutine;
    //背景遮罩
    private Image packageMask;
    //待机微动淡入进度
    private float idleFade;
    //装饰原位
    private Vector2[] decorHome;
    //装饰原始缩放
    private Vector3[] decorHomeScale;
    //装饰淡入组件
    private CanvasGroup[] decorGroups;

    private void Start()
    {
        if (packageIcon == null || packageBase == null)
        {
            Debug.LogError("packageUI.packageIcon或packageBase还没有在Inspector里指定");
            return;
        }

        //B键没连线就按子图位置自动叠一份
        buildKey();
        if (packageKey == null) return;

        //先铺背景遮罩，再关底图
        buildMask();

        //收好装饰并排到底图之上
        prepareDecor();

        //背包底图上的物品格子
        buildGrid();

        //记录两个按键的原位
        iconHome = packageIcon.anchoredPosition;
        iconHomeScale = packageIcon.localScale;
        keyHome = packageKey.anchoredPosition;
        keyHomeScale = packageKey.localScale;

        //底图默认关闭
        openAmount = 0f;
        applyOpen(openAmount);
        packageBase.gameObject.SetActive(false);
    }

    //背包底图上挂着的物品格子组件，打开时初始化
    private void buildGrid()
    {
        packageGridUI grid = packageBase.GetComponent<packageGridUI>();
        if (grid == null)
        {
            Debug.LogError("packageBase上没有挂packageGridUI，背包格子不会显示");
            return;
        }

        grid.Initialize();
    }

    private void Update()
    {
        //没在开合时，按键轻轻扭动
        if (toggleRoutine == null && openAmount <= 0f && packageIcon != null && packageKey != null)
        {
            applyIdle();
        }

        //打开后装饰轻轻呼吸
        if (toggleRoutine == null && openAmount >= 1f)
        {
            applyDecorIdle();
        }

        //B键开合背包
        if (Keyboard.current == null) return;
        if (!Keyboard.current.bKey.wasPressedThisFrame) return;
        if (packageIcon == null || packageKey == null || packageBase == null) return;

        //第一次开合时画布尺寸才可靠
        if (!iconOutReady) buildIconOutPoint();

        //切换目标，动画中途按下就从当前进度折返
        isOpen = !isOpen;
        if (toggleRoutine != null) StopCoroutine(toggleRoutine);
        toggleRoutine = StartCoroutine(toggleAnim(isOpen ? 1f : 0f));
    }

    //没指定B键，就按子图在原画布的位置叠上去
    private void buildKey()
    {
        if (packageKey != null) return;

        Sprite[] sprites = Resources.LoadAll<Sprite>("UI/PackageIconB");
        if (sprites.Length == 0)
        {
            Debug.LogError("找不到Resources/UI/PackageIconB，B键不会显示");
            return;
        }

        GameObject keyObject = new GameObject("packageKey", typeof(RectTransform));
        keyObject.transform.SetParent(packageIcon.parent, false);
        keyObject.transform.SetSiblingIndex(packageIcon.GetSiblingIndex() + 1);

        Image keyImage = keyObject.AddComponent<Image>();
        keyImage.sprite = sprites[0];
        keyImage.raycastTarget = false;
        packageKey = keyImage.rectTransform;

        //B键按子图在原画布里的位置贴回底板
        Rect spriteRect = sprites[0].rect;
        packageKey.anchorMin = packageIcon.anchorMin;
        packageKey.anchorMax = packageIcon.anchorMax;
        packageKey.pivot = packageIcon.pivot;
        packageKey.sizeDelta = spriteRect.size;
        packageKey.anchoredPosition = packageIcon.anchoredPosition
            + (spriteRect.center - packageIcon.rect.size * 0.5f);
        packageKey.localScale = packageIcon.localScale;
    }

    //自动建一层全屏遮罩，盖住背景和立绘，但压在背包纸面之下
    private void buildMask()
    {
        GameObject maskObject = new GameObject("packageMask", typeof(RectTransform));
        //挂在Canvas下才能铺满整屏；排在背包纸面前面，纸面保持原样
        maskObject.transform.SetParent(transform, false);
        maskObject.transform.SetSiblingIndex(packageBase.transform.GetSiblingIndex());

        packageMask = maskObject.AddComponent<Image>();
        //黑色底，靠alpha控制浓淡
        packageMask.color = new Color(0f, 0f, 0f, 0f);
        packageMask.raycastTarget = false;

        //铺满整个画布
        RectTransform maskRect = packageMask.rectTransform;
        maskRect.anchorMin = Vector2.zero;
        maskRect.anchorMax = Vector2.one;
        maskRect.offsetMin = Vector2.zero;
        maskRect.offsetMax = Vector2.zero;
    }

    //收装饰：记原位、补淡入组件、排到底图之上
    private void prepareDecor()
    {
        if (decorations == null || decorations.Length == 0) return;

        decorHome = new Vector2[decorations.Length];
        decorHomeScale = new Vector3[decorations.Length];
        decorGroups = new CanvasGroup[decorations.Length];

        //没填容器就自动认装饰的父节点
        if (packageArt == null && decorations[0] != null)
        {
            RectTransform parent = decorations[0].parent as RectTransform;
            if (parent != null && parent != packageBase.transform.parent) packageArt = parent;
        }

        //装饰要压在底图之上，按键之下
        int baseIndex = packageBase.transform.GetSiblingIndex();
        if (packageArt != null)
        {
            //装饰挂在一个容器下，只排容器
            packageArt.SetSiblingIndex(baseIndex + 1);
            packageArt.gameObject.SetActive(false);
        }
        else
        {
            for (int i = 0; i < decorations.Length; i++)
            {
                if (decorations[i] == null) continue;
                decorations[i].SetSiblingIndex(baseIndex + 1 + i);
            }
        }

        //记下原样，默认关掉
        for (int i = 0; i < decorations.Length; i++)
        {
            if (decorations[i] == null) continue;
            decorHome[i] = decorations[i].anchoredPosition;
            decorHomeScale[i] = decorations[i].localScale;

            CanvasGroup group = decorations[i].GetComponent<CanvasGroup>();
            if (group == null) group = decorations[i].gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.interactable = false;
            group.blocksRaycasts = false;
            decorGroups[i] = group;

            decorations[i].gameObject.SetActive(false);
        }
    }

    //退出落点=画布右上角外侧
    private void buildIconOutPoint()
    {
        RectTransform area = packageIcon.parent as RectTransform;
        if (area == null)
        {
            iconOut = iconHome;
            keyOut = keyHome;
            Debug.LogError("按键的父物体不是RectTransform，按键不会退出画面");
            return;
        }

        iconOut = getOutPoint(area, packageIcon);
        //两只按键错开飞，不让它们叠在一起
        keyOut = getOutPoint(area, packageKey) + new Vector2(80f, 60f);
        iconOutReady = true;
    }

    //单个按键飞出画布的落点
    private Vector2 getOutPoint(RectTransform area, RectTransform target)
    {
        Vector2 size = target.rect.size;
        return new Vector2(area.rect.width / 2 + size.x / 2 + iconMargin,
                           area.rect.height / 2 + size.y / 2 + iconMargin);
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

        if (openAmount <= 0f)
        {
            //完全关闭后先收底图
            packageBase.gameObject.SetActive(false);

            //B键落回原位再弹一下，收尾才有重量
            float settle = 0f;
            while (settle < settleTime)
            {
                settle += Time.deltaTime;
                applySettle(Mathf.Clamp01(settle / settleTime));
                yield return null;
            }

            applySettle(1f);
            idleFade = 0f;
        }

        toggleRoutine = null;
    }

    //B键落回原位时的回弹
    private void applySettle(float progress)
    {
        //振幅衰减到零，收尾正好停在原位
        float wave = Mathf.Exp(-5f * progress) * Mathf.Sin(Mathf.PI * 3f * progress);
        Vector2 flyDir = (keyOut - keyHome).normalized;
        packageKey.anchoredPosition = keyHome + flyDir * (settleBounce * wave);
        packageKey.localRotation = Quaternion.Euler(0f, 0f, settleAngle * wave);

        //落地那一下压扁再弹回
        float squash = settleSquash * Mathf.Abs(wave);
        packageKey.localScale = new Vector3(keyHomeScale.x * (1f + squash),
                                            keyHomeScale.y * (1f - squash),
                                            keyHomeScale.z);
    }

    //待机时按键轻轻扭动
    private void applyIdle()
    {
        //刚停稳时淡入，避免突然跳一下
        idleFade = Mathf.Clamp01(idleFade + Time.deltaTime / 0.35f);

        float time = Time.time * idleSpeed;
        //用柏林噪声，扭动没有固定节拍
        float sway = (Mathf.PerlinNoise(time, 0.37f) - 0.5f) * 2f * idleAngle * idleFade;
        float squash = (Mathf.PerlinNoise(time * 1.3f, 5.2f) - 0.5f) * 2f * idleScale * idleFade;
        float bob = (Mathf.PerlinNoise(time * 0.8f, 9.1f) - 0.5f) * 2f * idleBob * idleFade;

        //B键扭得更明显
        packageKey.anchoredPosition = keyHome + new Vector2(0f, bob);
        packageKey.localRotation = Quaternion.Euler(0f, 0f, sway * 1.4f);
        packageKey.localScale = new Vector3(keyHomeScale.x * (1f + squash),
                                            keyHomeScale.y * (1f - squash),
                                            keyHomeScale.z);

        //背包底板跟着晃，幅度小一半
        packageIcon.anchoredPosition = iconHome + new Vector2(-bob * 0.4f, bob * 0.6f);
        packageIcon.localRotation = Quaternion.Euler(0f, 0f, sway * 0.6f);
        packageIcon.localScale = new Vector3(iconHomeScale.x * (1f + squash * 0.5f),
                                             iconHomeScale.y * (1f - squash * 0.5f),
                                             iconHomeScale.z);
    }

    //打开后装饰轻轻呼吸，从原位算出，不会越漂越远
    private void applyDecorIdle()
    {
        if (decorations == null || decorations.Length == 0 || decorHome == null) return;

        float time = Time.time * idleSpeed;
        for (int i = 0; i < decorations.Length; i++)
        {
            if (decorations[i] == null) continue;
            //每件装饰错开相位
            float seed = 3.1f + i * 7.3f;
            float sway = (Mathf.PerlinNoise(time, seed) - 0.5f) * 2f * decorIdleAngle;
            float bob = (Mathf.PerlinNoise(time * 0.8f, seed + 2.5f) - 0.5f) * 2f * decorIdleBob;

            decorations[i].anchoredPosition = decorHome[i] + new Vector2(0f, bob);
            decorations[i].localRotation = Quaternion.Euler(0f, 0f, sway);
        }
    }

    //按进度摆放两段按键、遮罩与底图
    private void applyOpen(float amount)
    {
        //B键前半程就冲完，背包底板慢半拍跟上
        float keyT = easeInBack(Mathf.Clamp01(amount / keyPortion), backStrength);
        float iconT = easeInBack(Mathf.Clamp01((amount - followDelay) / (1f - followDelay)), backStrength * 1.2f);
        //弧线只跟着实际位移走，蓄力回拉时不往上飘
        float keyArc = arcHeight * Mathf.Sin(Mathf.PI * Mathf.Clamp01(keyT));
        float iconArc = arcHeight * 0.6f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(iconT));
        //按下时先缩一下再弹开
        float press = easeInBack(amount, 1.7f);

        //B键：先冲出去，飞行中被拉长
        float keyScale = 1f + (keyExitScale - 1f) * press;
        float stretch = keyStretch * Mathf.Sin(Mathf.PI * Mathf.Clamp01(keyT));
        packageKey.anchoredPosition = Vector2.Lerp(keyHome, keyOut, keyT) + new Vector2(0f, keyArc);
        packageKey.localScale = new Vector3(keyHomeScale.x * keyScale * (1f + stretch),
                                            keyHomeScale.y * keyScale * (1f - stretch * 0.5f),
                                            keyHomeScale.z);
        packageKey.localRotation = Quaternion.Euler(0f, 0f, keyExitAngle * keyT);

        //背包底板：反向旋转跟出，落回时有过冲
        packageIcon.anchoredPosition = Vector2.Lerp(iconHome, iconOut, iconT) + new Vector2(0f, iconArc);
        packageIcon.localScale = iconHomeScale * (1f + (iconExitScale - 1f) * press);
        packageIcon.localRotation = Quaternion.Euler(0f, 0f, iconExitAngle * iconT);

        //底图快速弹入，先冲过头再收回
        Color color = packageBase.color;
        color.a = Mathf.Clamp01(amount * 2f);
        packageBase.color = color;
        packageBase.rectTransform.localScale = Vector3.one * Mathf.Lerp(baseStartScale, 1f, easeOutBack(amount, 3f));

        //遮罩比底图更早压下来
        Color maskColor = packageMask.color;
        maskColor.a = maskOpacity * Mathf.Clamp01(amount * 1.8f);
        packageMask.color = maskColor;
        packageMask.gameObject.SetActive(amount > 0f);

        //装饰跟底图一起收，但比底图晚到
        applyDecor(amount);
    }

    //装饰的淡入淡出与弹跳
    private void applyDecor(float amount)
    {
        if (decorations == null || decorations.Length == 0 || decorGroups == null) return;

        //容器整体跟着开合显隐，编辑器里默认是关的
        if (packageArt != null)
        {
            if (amount > 0f && !packageArt.gameObject.activeSelf) packageArt.gameObject.SetActive(true);
            if (amount <= 0f && packageArt.gameObject.activeSelf) packageArt.gameObject.SetActive(false);
        }

        for (int i = 0; i < decorations.Length; i++)
        {
            if (decorations[i] == null || decorGroups[i] == null) continue;

            //每件装饰再错开一点，先后入场
            float delay = Mathf.Min(decorDelay + i * decorStagger, 0.9f);
            float p = Mathf.Clamp01((amount - delay) / (1f - delay));

            //完全收起后就关掉，省掉绘制
            if (amount <= 0f)
            {
                decorations[i].gameObject.SetActive(false);
                continue;
            }
            if (!decorations[i].gameObject.activeSelf) decorations[i].gameObject.SetActive(true);

            //先淡后弹，淡入比缩放快一点
            decorGroups[i].alpha = Mathf.Clamp01(p * 2.4f);

            //从小到大弹回原位，中途冲过头
            float pop = easeOutBack(p, 2.6f);
            Vector2 startOffset = new Vector2(-Mathf.Sign(decorHome[i].x) * decorSlide, -decorRise);
            decorations[i].anchoredPosition = decorHome[i] + startOffset * (1f - pop);
            decorations[i].localScale = decorHomeScale[i] * Mathf.Lerp(decorScaleFrom, 1f, pop);
            decorations[i].localRotation = Quaternion.Euler(0f, 0f, -decorAngle * (1f - pop));
        }
    }

    //蓄力缓动，先往回顿一下再冲出去
    private static float easeInBack(float t, float strength)
    {
        return (strength + 1f) * t * t * t - strength * t * t;
    }

    //回弹缓动，中途冲过头再收回
    private static float easeOutBack(float t, float strength)
    {
        float c3 = strength + 1f;
        t -= 1f;
        return 1f + c3 * t * t * t + strength * t * t;
    }
}