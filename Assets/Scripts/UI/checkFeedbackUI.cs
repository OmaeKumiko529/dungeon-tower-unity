using TMPro;
using UnityEngine;
using UnityEngine.UI;

//判定可见反馈（P0-3）：玩家按回车结算判定时，在屏幕下方显示一帧
//「判定：1d20 = 13  vs 圣洁 12  ->  艰难成功」，约 2 秒后淡出
//纯运行时创建，不改场景/预制体；不挂 GraphicRaycaster，raycastTarget 全部关闭，不挡输入
public class checkFeedbackUI : MonoBehaviour
{
    //显示时长与淡出时长（秒）
    private const float DISPLAY_SECONDS = 2.0f;
    private const float FADE_SECONDS = 0.45f;

    //整体开关，默认开
    public static bool Enabled = true;

    private static checkFeedbackUI instance;

    private CanvasGroup group;
    private TextMeshProUGUI line;
    private RectTransform panel;
    private float hideTime;
    private bool showing;

    //五档配色：大成功/成功/艰难成功/失败/大失败
    private static readonly Color[] TIER_COLORS =
    {
        new Color(1f, 0.84f, 0.28f, 1f),
        new Color(0.52f, 0.92f, 0.48f, 1f),
        new Color(1f, 0.66f, 0.24f, 1f),
        new Color(0.92f, 0.48f, 0.40f, 1f),
        new Color(0.86f, 0.20f, 0.16f, 1f),
    };

    private static readonly string[] TIER_NAMES = { "大成功", "成功", "艰难成功", "失败", "大失败" };

    //剧情结算判定后调用：roll 是判定用的投骰配置（只有一次骰值），rollValue 是骰值
    public static void ShowCheckResult(StoryRoll roll, int rollValue, string againstName, int target, int tierIndex)
    {
        if (!Enabled) return;

        checkFeedbackUI ui = ensureInstance();
        if (ui == null) return;

        string dice = FormatRoll(roll, rollValue);
        string tier = TIER_NAMES[Mathf.Clamp(tierIndex, 0, TIER_NAMES.Length - 1)];
        Color color = TIER_COLORS[Mathf.Clamp(tierIndex, 0, TIER_COLORS.Length - 1)];
        string targetText = string.IsNullOrWhiteSpace(againstName) ? target.ToString() : $"{againstName} {target}";
        ui.show($"判定：{dice}  vs  {targetText}  ->  {tier}", color, DISPLAY_SECONDS);
    }

    //纯投骰节点（没有 check）的可见提示
    public static void ShowRoll(StoryRoll roll, int rollValue)
    {
        if (!Enabled) return;

        checkFeedbackUI ui = ensureInstance();
        if (ui == null) return;

        ui.show($"投骰：{FormatRoll(roll, rollValue)}", new Color(0.92f, 0.92f, 0.92f, 1f), DISPLAY_SECONDS * 0.75f);
    }

    //运行时开关（调试/验收用）
    public static void SetEnabled(bool enabled)
    {
        Enabled = enabled;
        if (!enabled && instance != null) instance.hideImmediate();
        Debug.Log($"[checkFeedback] 判定反馈已{(enabled ? "开启" : "关闭")}");
    }

    //调试/验收用：当前是否在显示、显示内容、开关状态
    public static string GetDebugReport()
    {
        if (instance == null) return $"[checkFeedback] enabled={Enabled} instance=null";
        return $"[checkFeedback] enabled={Enabled} showing={instance.showing} text={(instance.line != null ? instance.line.text : "")}";
    }

    //1d20 这类骰值格式：单个骰且骰值等于面数时简化成 1dN=X
    private static string FormatRoll(StoryRoll roll, int rollValue)
    {
        if (roll == null || roll.q <= 0 || roll.d <= 0) return rollValue.ToString();
        return $"{roll.q}d{roll.d} = {rollValue}";
    }

    private static checkFeedbackUI ensureInstance()
    {
        if (instance != null) return instance;

        GameObject go = new GameObject("checkFeedbackUI");
        instance = go.AddComponent<checkFeedbackUI>();
        return instance;
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        buildPanel();
        hideImmediate();
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
    }

    //建一个独立的 Overlay 画布，排在 UI 最上层，不接输入
    private void buildPanel()
    {
        //注意：UI 物件必须一开始就带 RectTransform（不能事后 AddComponent<RectTransform>，
        //那样会与已有 Transform 冲突导致返回 null）
        GameObject canvasGo = new GameObject("checkFeedbackCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));
        canvasGo.transform.SetParent(transform, false);

        Canvas canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 60;

        CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        group = canvasGo.GetComponent<CanvasGroup>();
        group.alpha = 0f;
        group.blocksRaycasts = false;
        group.interactable = false;

        GameObject panelGo = new GameObject("panel", typeof(RectTransform), typeof(Image));
        panel = panelGo.GetComponent<RectTransform>();
        panel.SetParent(canvasGo.transform, false);
        panel.anchorMin = new Vector2(0.5f, 0f);
        panel.anchorMax = new Vector2(0.5f, 0f);
        panel.pivot = new Vector2(0.5f, 0f);
        panel.anchoredPosition = new Vector2(0f, 210f);
        panel.sizeDelta = new Vector2(980f, 74f);

        Image background = panelGo.GetComponent<Image>();
        background.color = new Color(0.04f, 0.04f, 0.04f, 0.82f);
        background.raycastTarget = false;

        GameObject textGo = new GameObject("line", typeof(RectTransform), typeof(TextMeshProUGUI));
        RectTransform textRect = textGo.GetComponent<RectTransform>();
        textRect.SetParent(panel, false);
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = new Vector2(18f, 6f);
        textRect.offsetMax = new Vector2(-18f, -6f);

        line = textGo.GetComponent<TextMeshProUGUI>();
        line.font = Resources.Load<TMP_FontAsset>("Fonts/SourceHanSerifSC-Bold SDF");
        if (line.font == null) line.font = TMP_Settings.defaultFontAsset;
        line.fontSize = 34f;
        line.alignment = TextAlignmentOptions.Center;
        line.raycastTarget = false;
        line.color = Color.white;
        line.enableWordWrapping = false;
        line.text = "";
    }

    private void show(string text, Color color, float seconds)
    {
        if (line == null) return;

        line.text = text;
        line.color = color;
        group.alpha = 1f;
        panel.localScale = Vector3.one;
        hideTime = Time.unscaledTime + seconds;
        showing = true;
    }

    private void hideImmediate()
    {
        showing = false;
        if (group != null) group.alpha = 0f;
    }

    private void Update()
    {
        if (!showing || group == null) return;

        float left = hideTime - Time.unscaledTime;
        if (left <= 0f)
        {
            hideImmediate();
        }
        else if (left < FADE_SECONDS)
        {
            //最后 0.45 秒淡出，同时轻微缩小一点，不抢正文视线
            float t = Mathf.Clamp01(left / FADE_SECONDS);
            group.alpha = t;
            panel.localScale = Vector3.Lerp(new Vector3(0.98f, 0.98f, 1f), Vector3.one, t);
        }
    }
}
