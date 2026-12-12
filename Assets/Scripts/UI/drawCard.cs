using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

//牌面表里的一张牌：cardName 是内部名字，displayName 是正文里显示的牌名，facePath 是 Resources 下的贴图路径（不带扩展名）
[Serializable]
public class cardFace
{
    public string cardName;
    public string displayName;
    public string facePath;
}

//一次抽牌的结果：names 是牌名（正文 {card} 用），cardIndices 是牌在 cardTable 里的下标，count 是张数
[Serializable]
public class drawResult
{
    public string[] names;
    public int[] cardIndices;
    public int count;
}

//抽牌系统：维护牌面表、从牌库随机抽牌，并播放一段 3D 抽牌动画。
//
//分工：
//  - UI 覆盖层全部来自场景：脚本挂在场景对象上，Inspector 里拖好 drawCardOverlay 及其子对象
//    （StageImage / Title / result / Hint）。运行时只换画面引用、改结果文字、控制 CanvasGroup 显隐，
//    不再用 new GameObject 生成任何 UI。
//  - 会运动的部分才在运行时生成：透视相机 + RenderTexture + 5 张卡牌 SpriteRenderer。
//    它们不依赖场景布局，抽完就收起来。
public class drawCard : MonoBehaviour
{
    //场景里覆盖层根对象的名字。Inspector 引用没拖时，Awake 按这个名字在场景里兜底查找
    private const string OverlayObjectName = "drawCardOverlay";

    [Header("牌面表")]
    [Tooltip("牌面贴图放在 Assets/Resources 下的路径，facePath 不写扩展名")]
    public List<cardFace> cardTable = new List<cardFace>
    {
        new cardFace { cardName = "PurityXI", displayName = "纯洁 XI", facePath = "UI/card/PurityXI" },
        new cardFace { cardName = "JusticeX", displayName = "正义 X", facePath = "UI/card/JusticeX" },
        //T3b：大阿卡纳 8 张（art 贴图在 Assets/Resources/UI/card/，缺失时 LoadFaceSprite 返回 null 自动回退白描边空卡）
        new cardFace { cardName = "Fool0", displayName = "愚者", facePath = "UI/card/Fool0" },
        new cardFace { cardName = "StrengthVIII", displayName = "力量", facePath = "UI/card/StrengthVIII" },
        new cardFace { cardName = "HermitIX", displayName = "隐者", facePath = "UI/card/HermitIX" },
        new cardFace { cardName = "WheelX", displayName = "命运之轮", facePath = "UI/card/WheelX" },
        new cardFace { cardName = "TowerXVI", displayName = "塔", facePath = "UI/card/TowerXVI" },
        new cardFace { cardName = "StarXVII", displayName = "星星", facePath = "UI/card/StarXVII" },
        new cardFace { cardName = "MoonXVIII", displayName = "月亮", facePath = "UI/card/MoonXVIII" },
        new cardFace { cardName = "JudgementXX", displayName = "审判", facePath = "UI/card/JudgementXX" },
    };

    [Header("舞台")]
    [Tooltip("卡牌专用层，不能和场景里的东西撞层（工程里 layer 8 是空的）")]
    public int cardLayer = 8;
    [Tooltip("透视相机离卡牌平面的距离")]
    public float cameraDistance = 6f;
    public float cameraFov = 40f;
    public Color backdropColor = new Color(0.045f, 0.045f, 0.055f, 1f);

    [Header("动画时间")]
    public float fadeInTime = 0.3f;
    [Tooltip("牌从屏幕上方落到展示位的时长")]
    public float dealTime = 0.55f;
    [Tooltip("相邻两张牌落下的间隔")]
    public float dealStagger = 0.15f;
    [Tooltip("点击后翻牌的时长")]
    public float flipTime = 0.35f;
    [Tooltip("全部翻开后停留多久再结束")]
    public float holdTime = 1.5f;
    public float fadeOutTime = 0.35f;
    [Tooltip("一直没点击时，多少秒后自动翻开（防止剧情卡住）")]
    public float autoFlipDelay = 10f;

    [Header("调试")]
    [Tooltip("打勾后，运行时按 F8 直接抽一张牌看动画")]
    public bool debugPreviewKey = true;

    [Header("材质")]
    [Tooltip("可选：卡牌用的 Sprite 材质。留空则运行时自动创建 Unlit 材质（抽牌舞台不依赖场景光源）")]
    public Material cardMaterialOverride;

    [Header("场景 UI 引用（drawCardOverlay 及其子对象）")]
    [Tooltip("抽牌覆盖层的 Canvas。留空时按对象名 drawCardOverlay 在场景里查找")]
    public Canvas overlayCanvas;
    [Tooltip("覆盖层的 CanvasGroup，用来控制整体淡入淡出。留空时自动取 Canvas 上的组件")]
    public CanvasGroup overlayGroup;
    [Tooltip("全屏显示抽牌舞台 RenderTexture 的 RawImage（场景里的 StageImage）")]
    public RawImage screenImage;
    [Tooltip("顶部标题（场景里的 Title）。只是引用，代码不会改它的文字")]
    public TMP_Text titleLabel;
    [Tooltip("底部结果文字（场景里的 result），显示这一次抽到的牌名")]
    public TMP_Text resultLabel;
    [Tooltip("底部操作提示（场景里的 Hint）。只是引用，代码不会改它的文字")]
    public TMP_Text hintLabel;

    //最近一次抽牌结果，正文里用 {card}/{card.N}/{card.count} 取
    public drawResult LastResult { get; private set; }
    public string[] LastDrawnNames { get { return LastResult == null ? null : LastResult.names; } }

    //动画播放中为 true，storyEngine 用它屏蔽推进输入
    public bool IsBlockingInput { get; private set; }

    private const int MaxDisplayCards = 5; //最多同时摆几张（扇形展示）

    private bool isBuilt = false;
    private GameObject stageRoot;
    private GameObject cardsRoot;
    private Camera stageCamera;
    private RenderTexture stageRT;

    private Sprite solidSprite;     //纯白 1x1 Sprite，背面黑底/白边都用它加颜色
    private Texture2D solidTexture; //上面那个 Sprite 的贴图
    private Material cardMaterial;  //卡牌 SpriteRenderer 共用的材质（Unlit，不依赖场景光源）
    private bool ownsCardMaterial;  //材质是运行时创建的要负责销毁，用户自己塞的不能删
    private List<Sprite> runtimeSprites = new List<Sprite>(); //运行时临时生成的牌面 Sprite，销毁时要清掉

    private Camera mainCamera;
    private int savedMainCullingMask;
    private bool hasSavedCullingMask = false;

    //卡牌模型：一个根节点 + 一个翻面转轴 + 正面/背面/白边三个 SpriteRenderer
    private class cardView
    {
        public GameObject root;
        public Transform spinner;
        public SpriteRenderer frontRenderer;
        public SpriteRenderer backRenderer;
        public SpriteRenderer borderRenderer;
        public BoxCollider collider; //鼠标悬停/点击用的碰撞体
    }

    private cardView[] displayCards;
    private int displayCount;
    private Coroutine animRoutine;

    //交互状态：每张展示牌的翻面进度、是否已翻开、悬停放大后的缩放
    private bool[] cardFlipped;
    private float[] cardFlip;
    private float[] cardFlipTarget;
    private float[] cardScale;
    private int hoveredCard = -1;
    private float stageVisibleHeight = 4f;
    private float stageVisibleWidth = 7f;

    private float cardWidth = 1f;
    private float cardHeight = 2f;

    void Awake()
    {
        //建 3D 舞台，并把场景里的覆盖层引用接好
        EnsureBuilt();

        //不抽牌时覆盖层完全不显示，也不挡住剧情 UI
        HideOverlay();
        HideResultLabel();
    }

    void OnDisable()
    {
        //中途被禁用时不让剧情卡在阻塞状态
        StopPlayback();
        IsBlockingInput = false;
    }

    void OnDestroy()
    {
        StopPlayback();

        if (mainCamera != null && hasSavedCullingMask)
        {
            mainCamera.cullingMask = savedMainCullingMask;
            hasSavedCullingMask = false;
        }

        if (displayCards != null)
        {
            for (int i = 0; i < displayCards.Length; i++) DestroyCard(displayCards[i]);
        }

        if (runtimeSprites != null)
        {
            for (int i = 0; i < runtimeSprites.Count; i++) DestroyRuntimeObject(runtimeSprites[i]);
            runtimeSprites.Clear();
        }

        DestroyRuntimeObject(solidSprite);
        DestroyRuntimeObject(solidTexture);
        if (ownsCardMaterial) DestroyRuntimeObject(cardMaterial);
        DestroyRuntimeObject(stageRT);

        if (stageRoot != null) Destroy(stageRoot);
        //覆盖层是场景里的对象，不属于本脚本，销毁时不要动它
    }

    //抽 count 张牌：立即返回结果并开始播放动画；动画结束前 IsBlockingInput 为 true
    public drawResult Draw(int count)
    {
        return Draw(count, null);
    }

    //抽 count 张牌，fixedCards 指定抽牌结果（剧情节点 drawCards / 调试用）：
    //第 i 张固定抽 fixedCards[i] 指定的牌，写 cardName 或 displayName 都行，不区分大小写；
    //留空、写错或超过 count 的位置照常随机，指定的牌在这一轮里不会重复出现
    public drawResult Draw(int count, string[] fixedCards)
    {
        if (count < 1) count = 1;

        EnsureBuilt();

        drawResult result = RollCards(count, fixedCards);
        LastResult = result;

        //牌表为空时没有牌面可展示，直接返回结果，不播动画
        if (result.names == null || result.names.Length == 0)
        {
            IsBlockingInput = false;
            return result;
        }

        //场景里没有覆盖层（或组件被禁用）时不播动画，别让剧情卡在阻塞状态
        if (overlayCanvas == null || !isActiveAndEnabled)
        {
            IsBlockingInput = false;
            return result;
        }

        StartPlayback(result);
        return result;
    }

    //抽牌：fixedCards 指定前几张的结果，其余从牌库随机抽
    //随机部分同一轮内不重复，张数超过牌数就重新洗一轮接着抽（跨轮可以重复）
    private drawResult RollCards(int count, string[] fixedCards)
    {
        drawResult result = new drawResult();
        result.count = count;

        if (cardTable == null || cardTable.Count == 0)
        {
            result.names = new string[0];
            result.cardIndices = new int[0];
            return result;
        }

        int[] picks = new int[count];
        bool[] assigned = new bool[count];
        bool[] used = new bool[cardTable.Count]; //本轮已经抽走的牌，随机补位时不再重复
        int picked = 0;

        //1)先落指定的牌：按数组顺序放在前几张，写 cardName 或 displayName 都能认
        if (fixedCards != null)
        {
            int fixedCount = Mathf.Min(fixedCards.Length, count);
            for (int i = 0; i < fixedCount; i++)
            {
                string wanted = fixedCards[i];
                if (string.IsNullOrEmpty(wanted)) continue;

                int index = FindCardIndex(wanted);
                if (index < 0)
                {
                    Debug.LogWarning("drawCard: 牌面表里找不到指定的牌「" + wanted + "」，这一张改为随机", this);
                    continue;
                }
                picks[i] = index;
                assigned[i] = true;
                used[index] = true;
                picked++;
            }
        }

        //2)剩下的位随机补：一轮一轮洗牌抽，避免牌表为空时死循环
        List<int> deck = new List<int>(cardTable.Count);
        int round = 0;
        int deckPos = 0;
        while (picked < count && round < 1000)
        {
            if (deckPos >= deck.Count)
            {
                deck.Clear();
                for (int i = 0; i < cardTable.Count; i++)
                {
                    if (!used[i]) deck.Add(i);
                }

                //本轮能抽的牌都用完了（指定牌占多了或牌太少）：重新开一轮，允许跨轮重复
                if (deck.Count == 0)
                {
                    for (int i = 0; i < used.Length; i++) used[i] = false;
                    continue;
                }

                //Fisher-Yates 洗牌
                for (int i = deck.Count - 1; i > 0; i--)
                {
                    int j = UnityEngine.Random.Range(0, i + 1);
                    int tmp = deck[i];
                    deck[i] = deck[j];
                    deck[j] = tmp;
                }
                deckPos = 0;
                round++;
            }

            int randomIndex = deck[deckPos];
            deckPos++;

            //放进第一个还没定的位置
            for (int pos = 0; pos < count; pos++)
            {
                if (assigned[pos]) continue;
                picks[pos] = randomIndex;
                assigned[pos] = true;
                used[randomIndex] = true;
                picked++;
                break;
            }
        }

        //极端保护：真抽不满就补 0
        for (int pos = 0; pos < count; pos++)
        {
            if (!assigned[pos]) picks[pos] = 0;
        }

        result.cardIndices = picks;
        result.names = new string[count];
        for (int i = 0; i < count; i++)
        {
            cardFace face = cardTable[Mathf.Clamp(picks[i], 0, cardTable.Count - 1)];
            result.names[i] = string.IsNullOrEmpty(face.displayName) ? face.cardName : face.displayName;
        }
        return result;
    }

    //按 cardName 或 displayName 找牌在牌面表里的下标，找不到返回 -1（不区分大小写）
    private int FindCardIndex(string name)
    {
        if (cardTable == null) return -1;
        string wanted = name.Trim();
        for (int i = 0; i < cardTable.Count; i++)
        {
            cardFace face = cardTable[i];
            if (face == null) continue;
            if (string.Equals(face.cardName, wanted, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(face.displayName, wanted, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }
        return -1;
    }

    //把抽到的牌交给舞台：换贴图、算展示位、重置交互状态
    private void StartPlayback(drawResult result)
    {
        EnsureStageReady();

        displayCount = Mathf.Clamp(result.count, 1, MaxDisplayCards);

        //按抽到的下标取牌表里的 facePath
        for (int i = 0; i < displayCount; i++)
        {
            cardView card = displayCards[i];
            int index = Mathf.Clamp(result.cardIndices[i], 0, cardTable.Count - 1);
            Sprite face = LoadFaceSprite(cardTable[index].facePath);
            card.frontRenderer.sprite = face;
            card.frontRenderer.enabled = face != null;
            card.root.SetActive(true);
            card.root.transform.localScale = Vector3.one;
        }
        //没用到的展示牌收起来
        for (int i = displayCount; i < displayCards.Length; i++) displayCards[i].root.SetActive(false);

        //只改结果文字的内容，其他文字（标题/提示）完全按场景里的样子，代码不碰
        SetText(resultLabel, BuildResultText(result));
        ShowResultLabel();

        //展示位的尺寸/位置（画面尺寸变了要重建RT）
        LayoutStage(result.count);

        //全部从屏幕上方开始，牌面朝下
        for (int i = 0; i < displayCount; i++)
        {
            cardView card = displayCards[i];
            card.root.transform.localPosition = GetDropStartPosition(i);
            card.root.transform.localRotation = Quaternion.Euler(GetSlotEuler(i));
            ApplySpinner(card, 0f);
            cardFlipped[i] = false;
            cardFlip[i] = 0f;
            cardFlipTarget[i] = 0f;
            cardScale[i] = 1f;
        }
        hoveredCard = -1;

        IsBlockingInput = true;

        if (animRoutine != null) StopCoroutine(animRoutine);
        animRoutine = StartCoroutine(PlayAnim());
    }

    private string BuildResultText(drawResult result)
    {
        if (result == null || result.names == null || result.names.Length == 0) return "";
        string text = "「" + string.Join("、", result.names) + "」";
        if (result.count > MaxDisplayCards) text += "  共 " + result.count + " 张";
        return text;
    }

    //动画：淡入 → 牌从上方落下 → 等玩家点击翻开 → 停留 1.5s → 淡出结束
    private IEnumerator PlayAnim()
    {
        float t = 0f;

        //1) 淡入 + 展示牌逐张从屏幕上方非线性地落到展示位
        float dropTotal = fadeInTime + Mathf.Max(0, displayCount - 1) * dealStagger + dealTime + 0.1f;
        while (t < dropTotal)
        {
            t += Time.unscaledDeltaTime;
            overlayGroup.alpha = Mathf.Clamp01(t / Mathf.Max(0.01f, fadeInTime));

            for (int i = 0; i < displayCount; i++)
            {
                float progress = Mathf.Clamp01((t - i * dealStagger) / Mathf.Max(0.01f, dealTime));
                float ease = EaseOutBack(progress, 1.35f);
                Vector3 pos = Vector3.Lerp(GetDropStartPosition(i), GetSlotPosition(i), ease);
                Vector3 slotEuler = GetSlotEuler(i);
                Vector3 startEuler = slotEuler + new Vector3(-10f, 0f, 0f);
                Vector3 euler = Vector3.Lerp(startEuler, slotEuler, ease);
                ApplyDealProgress(displayCards[i], 0f, pos, euler);
            }
            yield return null;
        }

        //精确落位，准备交互
        for (int i = 0; i < displayCount; i++)
        {
            cardView card = displayCards[i];
            card.root.transform.localPosition = GetSlotPosition(i);
            card.root.transform.localRotation = Quaternion.Euler(GetSlotEuler(i));
            card.root.transform.localScale = Vector3.one;
            ApplySpinner(card, 0f);
            cardScale[i] = 1f;
        }

        //2) 等玩家点击：鼠标悬停放大、点击翻面；一直不点就自动翻开，避免剧情卡住
        //提示文字（hintLabel）是场景里排好的，代码不改它的内容和透明度
        float waitTime = 0f;
        while (!AllCardsFlipped())
        {
            float dt = Time.unscaledDeltaTime;
            waitTime += dt;

            if (waitTime > autoFlipDelay)
            {
                for (int i = 0; i < displayCount; i++) StartCardFlip(i);
            }

            UpdateCardInteraction(dt);

            //翻面动画推进
            for (int i = 0; i < displayCount; i++)
            {
                if (cardFlip[i] < cardFlipTarget[i])
                {
                    cardFlip[i] = Mathf.Min(cardFlipTarget[i], cardFlip[i] + dt / Mathf.Max(0.01f, flipTime));
                    ApplySpinner(displayCards[i], cardFlip[i]);
                    if (cardFlip[i] >= 1f) cardFlipped[i] = true;
                }
            }
            yield return null;
        }

        //3) 全部翻开：牌名淡入，停留 holdTime
        float hold = 0f;
        while (hold < holdTime)
        {
            float dt = Time.unscaledDeltaTime;
            hold += dt;

            UpdateCardInteraction(dt);
            SetTextAlpha(resultLabel, Mathf.Clamp01(hold / 0.25f));
            yield return null;
        }

        //4) 淡出，结束
        float fade = 0f;
        while (fade < fadeOutTime)
        {
            fade += Time.unscaledDeltaTime;
            overlayGroup.alpha = 1f - Mathf.Clamp01(fade / Mathf.Max(0.01f, fadeOutTime));
            yield return null;
        }

        //收尾：归位、关舞台
        FinishPlayback();
    }

    //一张展示牌从屏幕上方开始的位置（在相机视野外，掉下来时滑入画面）
    private Vector3 GetDropStartPosition(int index)
    {
        Vector3 slot = GetSlotPosition(index);
        return new Vector3(slot.x, stageVisibleHeight * 0.5f + cardHeight * 0.75f, slot.z - 0.4f);
    }

    //鼠标悬停放大 + 点击翻开
    private void UpdateCardInteraction(float dt)
    {
        hoveredCard = HitTestCard();

        for (int i = 0; i < displayCount; i++)
        {
            float target = (i == hoveredCard) ? 1.08f : 1f;
            cardScale[i] = Mathf.Lerp(cardScale[i], target, 1f - Mathf.Exp(-14f * dt));
            displayCards[i].root.transform.localScale = Vector3.one * cardScale[i];
        }

        if (hoveredCard >= 0 && Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
        {
            StartCardFlip(hoveredCard);
        }
    }

    private void StartCardFlip(int index)
    {
        if (index < 0 || index >= displayCount) return;
        if (cardFlipped[index]) return;
        cardFlipTarget[index] = 1f;
    }

    private bool AllCardsFlipped()
    {
        for (int i = 0; i < displayCount; i++)
        {
            if (!cardFlipped[i]) return false;
        }
        return true;
    }

    //用鼠标射线检测悬停在哪张牌上（舞台相机 + 卡牌层的 BoxCollider）
    private int HitTestCard()
    {
        if (stageCamera == null || Mouse.current == null) return -1;

        Vector2 mouse = Mouse.current.position.ReadValue();
        float vx = mouse.x / Mathf.Max(1f, Screen.width);
        float vy = mouse.y / Mathf.Max(1f, Screen.height);
        if (vx < 0f || vx > 1f || vy < 0f || vy > 1f) return -1;

        //RenderTexture 尺寸和屏幕一致，屏幕坐标可以直接当 viewport 坐标用
        Ray ray = stageCamera.ViewportPointToRay(new Vector3(vx, vy, 0f));
        if (!Physics.Raycast(ray, out RaycastHit hit, 100f, 1 << cardLayer, QueryTriggerInteraction.Ignore)) return -1;

        for (int i = 0; i < displayCount; i++)
        {
            if (displayCards[i].root != null && hit.collider != null && hit.collider.gameObject == displayCards[i].root) return i;
        }
        return -1;
    }

    //非线性回弹缓动：0→1，末尾轻微冲过头再回来
    private static float EaseOutBack(float t, float strength)
    {
        t = Mathf.Clamp01(t);
        float c = strength + 1f;
        float p = t - 1f;
        return 1f + c * p * p * p + strength * p * p;
    }

    private void FinishPlayback()
    {
        if (displayCards != null)
        {
            for (int i = 0; i < displayCards.Length; i++)
            {
                Transform root = displayCards[i].root.transform;
                root.localPosition = GetSlotPosition(i);
                root.localRotation = Quaternion.Euler(GetSlotEuler(i));
                root.localScale = Vector3.one;
                cardScale[i] = 1f;
                ApplySpinner(displayCards[i], 0f);
            }
        }

        //只把结果文字收起来，其他文字保持场景里的样子
        HideResultLabel();
        StopPlayback();

        IsBlockingInput = false;
    }

    //关掉舞台和覆盖层，下次抽牌再打开
    private void StopPlayback()
    {
        if (animRoutine != null)
        {
            StopCoroutine(animRoutine);
            animRoutine = null;
        }

        HideOverlay();
        if (stageCamera != null) stageCamera.enabled = false;
        if (cardsRoot != null) cardsRoot.SetActive(false);
    }

    //一张展示牌在飞行途中的状态：flip 0=背面朝外，1=正面朝外
    private void ApplyDealProgress(cardView card, float flip, Vector3 pos, Vector3 euler)
    {
        if (card == null || card.root == null) return;

        if (!card.root.activeSelf) card.root.SetActive(true);
        card.root.transform.localPosition = pos;
        card.root.transform.localRotation = Quaternion.Euler(euler);
        ApplySpinner(card, flip);
    }

    private void ApplySpinner(cardView card, float flip)
    {
        if (card.spinner == null) return;
        //翻面：绕Y轴从180°转到0°
        card.spinner.localRotation = Quaternion.Euler(0f, Mathf.Lerp(180f, 0f, flip), 0f);
    }

    //---------- 场景覆盖层 ----------

    //覆盖层完全由场景提供：这里只解析引用，缺引用时按名字兜底查找，绝不创建
    private void ResolveOverlayReferences()
    {
        if (overlayCanvas == null)
        {
            Canvas[] canvases = FindObjectsByType<Canvas>(FindObjectsInactive.Include);
            for (int i = 0; i < canvases.Length; i++)
            {
                if (canvases[i] != null && canvases[i].gameObject.name == OverlayObjectName)
                {
                    overlayCanvas = canvases[i];
                    break;
                }
            }
        }

        if (overlayCanvas == null)
        {
            Debug.LogError("drawCard: 场景里找不到 " + OverlayObjectName +
                           "（Canvas）。抽牌只返回结果，不播放动画。请把场景里的覆盖层拖到 drawCard 的引用上。");
            return;
        }

        if (overlayGroup == null)
        {
            overlayGroup = overlayCanvas.GetComponent<CanvasGroup>();
            if (overlayGroup == null) overlayGroup = overlayCanvas.gameObject.AddComponent<CanvasGroup>();
        }

        Transform root = overlayCanvas.transform;
        if (screenImage == null) screenImage = FindChildComponent<RawImage>(root, "StageImage");
        if (titleLabel == null) titleLabel = FindChildComponent<TMP_Text>(root, "Title");
        if (resultLabel == null) resultLabel = FindChildComponent<TMP_Text>(root, "result");
        if (hintLabel == null) hintLabel = FindChildComponent<TMP_Text>(root, "Hint");

        overlayGroup.alpha = 0f;
        overlayGroup.interactable = false;
        overlayGroup.blocksRaycasts = false;
    }

    //把舞台 RenderTexture 接到场景里的全屏 RawImage 上
    private void BindStageImage()
    {
        if (screenImage == null) return;
        screenImage.texture = stageRT;
        //场景里通常给一个深色占位底方便在 Editor 里看排版；运行时要恢复成白色，否则画面会被压暗
        screenImage.color = Color.white;
    }

    //覆盖层隐藏：alpha 归零并关掉整个对象，连布局/渲染都不参与
    private void HideOverlay()
    {
        if (overlayGroup != null) overlayGroup.alpha = 0f;
        if (overlayCanvas != null && overlayCanvas.gameObject.activeSelf)
        {
            overlayCanvas.gameObject.SetActive(false);
        }
    }

    //结果文字（牌名）平时不显示：抽牌开始时归零，全部翻开后才淡入
    private void HideResultLabel()
    {
        if (resultLabel == null) return;
        SetTextAlpha(resultLabel, 0f);
    }

    private void ShowResultLabel()
    {
        if (resultLabel == null) return;
        if (!resultLabel.gameObject.activeSelf) resultLabel.gameObject.SetActive(true);
        SetTextAlpha(resultLabel, 0f);
    }

    //在覆盖层下面按名字找子对象（Find 走的是 Transform 层级，覆盖层隐藏着也能找到）
    private static T FindChildComponent<T>(Transform root, string childName) where T : Component
    {
        Transform child = FindDescendant(root, childName);
        return child != null ? child.GetComponent<T>() : null;
    }

    private static Transform FindDescendant(Transform root, string name)
    {
        if (root == null) return null;

        for (int i = 0; i < root.childCount; i++)
        {
            Transform child = root.GetChild(i);
            if (child.name == name) return child;

            Transform found = FindDescendant(child, name);
            if (found != null) return found;
        }
        return null;
    }

    //---------- 3D 舞台构建 ----------

    //构建3D舞台（只建一次）：透视相机 + RenderTexture + 卡牌容器
    private void EnsureBuilt()
    {
        if (isBuilt) return;
        isBuilt = true;

        cardLayer = Mathf.Clamp(cardLayer, 0, 31);

        //透视相机 + RenderTexture
        stageRoot = new GameObject("drawCardStage");
        stageRoot.layer = cardLayer;

        stageRT = new RenderTexture(StageWidth(), StageHeight(), 24, RenderTextureFormat.ARGB32);
        stageRT.name = "drawCardRT";
        stageRT.antiAliasing = 1;

        GameObject cameraGO = new GameObject("drawCardCamera");
        cameraGO.layer = cardLayer;
        cameraGO.transform.SetParent(stageRoot.transform, false);
        cameraGO.transform.localPosition = new Vector3(0f, 0f, -cameraDistance);
        cameraGO.transform.localRotation = Quaternion.identity;

        stageCamera = cameraGO.AddComponent<Camera>();
        stageCamera.clearFlags = CameraClearFlags.SolidColor;
        stageCamera.backgroundColor = backdropColor;
        stageCamera.cullingMask = 1 << cardLayer;
        stageCamera.nearClipPlane = 0.1f;
        stageCamera.farClipPlane = 60f;
        stageCamera.fieldOfView = cameraFov;
        stageCamera.orthographic = false;
        stageCamera.targetTexture = stageRT;
        stageCamera.aspect = (float)stageRT.width / Mathf.Max(1, stageRT.height);
        stageCamera.enabled = false;

        //主相机别把卡牌层也渲出来，退出时恢复
        mainCamera = Camera.main;
        if (mainCamera != null)
        {
            savedMainCullingMask = mainCamera.cullingMask;
            hasSavedCullingMask = true;
            mainCamera.cullingMask &= ~(1 << cardLayer);
        }

        //背面用的纯色 Sprite：工程用的是 URP 2D Renderer，SpriteRenderer 一定能画出来
        solidTexture = new Texture2D(4, 4, TextureFormat.RGBA32, false);
        solidTexture.name = "drawCardSolid";
        Color[] solidPixels = new Color[16];
        for (int i = 0; i < solidPixels.Length; i++) solidPixels[i] = Color.white;
        solidTexture.SetPixels(solidPixels);
        solidTexture.Apply();
        solidSprite = Sprite.Create(solidTexture, new Rect(0f, 0f, 4f, 4f), new Vector2(0.5f, 0.5f), 4f);
        solidSprite.name = "drawCardSolidSprite";

        //卡牌材质：URP 2D Renderer 给 SpriteRenderer 的默认材质是 Lit（Sprite-Lit-Default），
        //而抽牌舞台是独立相机 + RenderTexture，拿不到场景 2D 光源，Lit 材质会把整张牌画黑。
        //所以这里显式用 Unlit 的 Sprite 材质，画面不依赖任何光源。
        if (cardMaterialOverride != null)
        {
            cardMaterial = cardMaterialOverride;
            ownsCardMaterial = false;
        }
        else
        {
            cardMaterial = CreateUnlitSpriteMaterial();
            ownsCardMaterial = true;
        }

        //卡牌容器
        cardsRoot = new GameObject("drawCardCards");
        cardsRoot.layer = cardLayer;
        cardsRoot.transform.SetParent(stageRoot.transform, false);

        //展示牌与交互状态
        displayCards = new cardView[MaxDisplayCards];
        cardFlipped = new bool[MaxDisplayCards];
        cardFlip = new float[MaxDisplayCards];
        cardFlipTarget = new float[MaxDisplayCards];
        cardScale = new float[MaxDisplayCards];
        for (int i = 0; i < displayCards.Length; i++)
        {
            displayCards[i] = CreateCardView(cardsRoot.transform, "DisplayCard_" + i);
            //抽出来的牌要盖在牌堆上面，编号大的再盖住编号小的
            SetCardSortingOrder(displayCards[i], 10 + i * 2);
            displayCards[i].root.SetActive(false);
        }
        cardsRoot.SetActive(true);

        //覆盖层引用：只在场景里找，不创建
        ResolveOverlayReferences();
        BindStageImage();
    }

    //给一张牌三个面片设同一个 sortingOrder：
    //同一张牌内部靠 z 偏移 + 2D 透明排序决定正/背面谁在前，牌与牌之间靠 sortingOrder 决定层级
    private static void SetCardSortingOrder(cardView card, int order)
    {
        if (card == null) return;
        if (card.frontRenderer != null) card.frontRenderer.sortingOrder = order;
        if (card.backRenderer != null) card.backRenderer.sortingOrder = order;
        if (card.borderRenderer != null) card.borderRenderer.sortingOrder = order;
    }

    //一个卡牌模型：正面牌面 / 背面纯黑 / 背面一圈白边，三个都是 SpriteRenderer
    private cardView CreateCardView(Transform parent, string name)
    {
        cardView card = new cardView();

        card.root = new GameObject(name);
        card.root.layer = cardLayer;
        card.root.transform.SetParent(parent, false);

        GameObject spinnerGO = new GameObject("Spinner");
        spinnerGO.layer = cardLayer;
        spinnerGO.transform.SetParent(card.root.transform, false);
        card.spinner = spinnerGO.transform;

        //正面牌面：朝相机（局部-Z），稍微靠前
        card.frontRenderer = CreateSpriteRenderer(spinnerGO.transform, "Face", new Vector3(0f, 0f, -0.012f));
        //背面白边：比牌大一圈，位于背面里层
        card.borderRenderer = CreateSpriteRenderer(spinnerGO.transform, "BackBorder", new Vector3(0f, 0f, 0.006f));
        card.borderRenderer.sprite = solidSprite;
        card.borderRenderer.color = new Color(0.92f, 0.92f, 0.9f, 1f);
        //背面黑底：在背面最外层，翻过来时盖住正面
        card.backRenderer = CreateSpriteRenderer(spinnerGO.transform, "BackBlack", new Vector3(0f, 0f, 0.012f));
        card.backRenderer.sprite = solidSprite;
        card.backRenderer.color = new Color(0.025f, 0.025f, 0.03f, 1f);

        //给鼠标射线检测用的碰撞体（尺寸在 LayoutStage 里按牌面大小设置）
        card.collider = card.root.AddComponent<BoxCollider>();

        return card;
    }

    private SpriteRenderer CreateSpriteRenderer(Transform parent, string name, Vector3 localPos)
    {
        GameObject go = new GameObject(name);
        go.layer = cardLayer;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;

        SpriteRenderer renderer = go.AddComponent<SpriteRenderer>();
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        if (cardMaterial != null) renderer.sharedMaterial = cardMaterial;
        return renderer;
    }

    //运行时创建一个不依赖场景光源的 Sprite 材质：URP 2D 的 Unlit Sprite shader 优先，退回内置无光照 shader
    private Material CreateUnlitSpriteMaterial()
    {
        Shader shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
        if (shader == null) shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("Unlit/Texture");
        if (shader == null)
        {
            Debug.LogWarning("drawCard: 找不到可用的 Sprite Unlit shader，卡牌可能发黑");
            return null;
        }
        Material material = new Material(shader);
        material.name = "drawCardSpriteUnlit";
        material.hideFlags = HideFlags.DontSave;
        return material;
    }

    //按屏幕比例算扇形位置：牌大时自动缩小，抽得多也排得下
    private void LayoutStage(int totalCount)
    {
        int rtWidth = StageWidth();
        int rtHeight = StageHeight();

        //分辨率变了就重建 RenderTexture
        if (stageRT == null || stageRT.width != rtWidth || stageRT.height != rtHeight)
        {
            DestroyRuntimeObject(stageRT);
            stageRT = new RenderTexture(rtWidth, rtHeight, 24, RenderTextureFormat.ARGB32);
            stageRT.name = "drawCardRT";
            stageRT.antiAliasing = 1;
            if (stageCamera != null)
            {
                stageCamera.targetTexture = stageRT;
                stageCamera.aspect = (float)rtWidth / Mathf.Max(1, rtHeight);
            }
            BindStageImage();
        }

        //记下当前相机能看到的世界尺寸，落牌起点就靠它算
        stageVisibleHeight = 2f * cameraDistance * Mathf.Tan(cameraFov * 0.5f * Mathf.Deg2Rad);
        stageVisibleWidth = stageVisibleHeight * ((float)rtWidth / Mathf.Max(1, rtHeight));
        float visibleHeight = stageVisibleHeight;
        float visibleWidth = stageVisibleWidth;

        float baseHeight = visibleHeight * 0.58f;
        float baseWidth = baseHeight * (1400f / 2400f);
        float maxTotalWidth = visibleWidth * 0.82f;
        int shown = Mathf.Clamp(displayCount, 1, MaxDisplayCards);
        float neededWidth = shown * baseWidth * 1.12f;
        float scale = neededWidth > maxTotalWidth ? maxTotalWidth / neededWidth : 1f;

        cardHeight = baseHeight * scale;
        cardWidth = cardHeight * (1400f / 2400f);

        //展示位
        for (int i = 0; i < displayCards.Length; i++)
        {
            cardView card = displayCards[i];
            float center = i - (shown - 1) * 0.5f;
            float half = Mathf.Max(1f, (shown - 1) * 0.5f);
            Vector3 pos = new Vector3(center * cardWidth * 1.12f,
                                      -0.1f + (1f - Mathf.Abs(center) / half) * 0.12f,
                                      -Mathf.Abs(center) * 0.12f);
            Vector3 euler = new Vector3(0f, center * 6f, -center * 4f);

            card.root.transform.localPosition = pos;
            card.root.transform.localRotation = Quaternion.Euler(euler);
            ApplySpinner(card, 0f);

            //三个面片的尺寸
            FitSpriteRenderer(card.frontRenderer, cardWidth, cardHeight);
            FitSpriteRenderer(card.backRenderer, cardWidth, cardHeight);
            FitSpriteRenderer(card.borderRenderer, cardWidth * 1.03f, cardHeight * 1.03f);

            //鼠标射线检测的碰撞体跟牌面一样大（稍微给点厚度）
            if (card.collider != null)
            {
                card.collider.center = Vector3.zero;
                card.collider.size = new Vector3(cardWidth, cardHeight, 0.02f);
            }
        }
    }

    private Vector3 GetSlotPosition(int index)
    {
        int shown = Mathf.Clamp(displayCount, 1, MaxDisplayCards);
        float center = index - (shown - 1) * 0.5f;
        float half = Mathf.Max(1f, (shown - 1) * 0.5f);
        return new Vector3(center * cardWidth * 1.12f,
                           -0.1f + (1f - Mathf.Abs(center) / half) * 0.12f,
                           -Mathf.Abs(center) * 0.12f);
    }

    private Vector3 GetSlotEuler(int index)
    {
        int shown = Mathf.Clamp(displayCount, 1, MaxDisplayCards);
        float center = index - (shown - 1) * 0.5f;
        return new Vector3(0f, center * 6f, -center * 4f);
    }

    //把 SpriteRenderer 缩放到目标世界尺寸（Sprite 自带 bounds，按 bounds 换算缩放）
    private static void FitSpriteRenderer(SpriteRenderer renderer, float width, float height)
    {
        if (renderer == null) return;
        Sprite sprite = renderer.sprite;
        if (sprite == null) return;
        Vector3 size = sprite.bounds.size;
        renderer.transform.localScale = new Vector3(
            size.x > 0.0001f ? width / size.x : width,
            size.y > 0.0001f ? height / size.y : height,
            1f);
    }

    //抽牌开始时打开舞台和场景覆盖层
    private void EnsureStageReady()
    {
        EnsureBuilt();

        if (overlayCanvas != null)
        {
            overlayCanvas.gameObject.SetActive(true);
        }
        if (overlayGroup != null) overlayGroup.alpha = 0f;

        if (stageCamera != null) stageCamera.enabled = true;
        if (cardsRoot != null) cardsRoot.SetActive(true);

        BindStageImage();
    }

    //加载一张牌面 Sprite：优先用导入好的 Sprite，没有再拿贴图现做一张
    private Sprite LoadFaceSprite(string facePath)
    {
        if (string.IsNullOrEmpty(facePath)) return null;

        Sprite sprite = Resources.Load<Sprite>(facePath);
        if (sprite != null) return sprite;

        Texture2D texture = Resources.Load<Texture2D>(facePath);
        if (texture != null)
        {
            sprite = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f), 100f);
            sprite.name = facePath;
            runtimeSprites.Add(sprite);
            return sprite;
        }

        Debug.LogWarning("drawCard: 找不到牌面 Resources/" + facePath);
        return null;
    }

    private void SetText(TMP_Text text, string content)
    {
        if (text != null) text.text = content;
    }

    private void SetTextAlpha(TMP_Text text, float alpha)
    {
        if (text == null) return;
        Color color = text.color;
        color.a = alpha;
        text.color = color;
    }

    //舞台RenderTexture按当前窗口大小走
    private int StageWidth()
    {
        return Screen.width > 0 ? Screen.width : 1920;
    }

    private int StageHeight()
    {
        return Screen.height > 0 ? Screen.height : 1080;
    }

    private static void DestroyRuntimeObject(UnityEngine.Object obj)
    {
        if (obj == null) return;
        if (Application.isPlaying) Destroy(obj); else DestroyImmediate(obj);
    }

    private void DestroyCard(cardView card)
    {
        if (card == null) return;
        if (card.root != null) Destroy(card.root);
    }

    void Update()
    {
        //F8 调试：不进剧情也能抽一张看看动画
        if (debugPreviewKey && !IsBlockingInput && Keyboard.current != null && Keyboard.current.f8Key.wasPressedThisFrame)
        {
            Draw(1);
        }
    }
}
