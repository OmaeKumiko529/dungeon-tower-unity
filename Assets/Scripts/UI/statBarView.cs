using UnityEngine;
using UnityEngine.UI;
using TMPro;

//数值条表现：撕纸与金缮
public class statBarView : MonoBehaviour
{
    //引用
    [SerializeField] private Image fillImage; //主填充层，必须连
    [SerializeField] private StatType statType = StatType.HP; //数值类型
    [SerializeField] private bool arcane = false; //魔法条风格
    [SerializeField] private TMP_FontAsset numberFont; //弹字字体

    //颜色
    [SerializeField] private Color paperColor = new Color(0.72f, 0.11f, 0.15f, 1f); //纸屑颜色
    [SerializeField] private Color goldColor = new Color(1f, 0.79f, 0.36f, 1f); //金缮颜色
    [SerializeField] private Color hotColor = new Color(1f, 0.96f, 0.88f, 1f); //白热切痕
    [SerializeField] private Color emberColor = new Color(1f, 0.30f, 0.12f, 1f); //余烬颜色
    [SerializeField] private Color damageNumberColor = new Color(0.62f, 0.08f, 0.12f, 1f); //扣血字色
    [SerializeField] private Color healNumberColor = new Color(1f, 0.87f, 0.56f, 1f); //回血字色
    [SerializeField] private Color ghostColor = new Color(1f, 1f, 1f, 0.30f); //残影颜色

    //纸带几何
    [SerializeField] private float slope = 0.45f; //纸带斜率
    [SerializeField] private float edgeY0 = -24f; //fill=0处纸带中心Y
    [SerializeField] private float edgeY1 = 92f; //fill=1处纸带中心Y

    //手感参数
    [SerializeField] private float damageChaseTime = 0.2f; //扣血追赶时间
    [SerializeField] private float healChaseTime = 0.35f; //回血追赶时间
    [SerializeField] private float ghostDelay = 0.12f; //残影延迟
    [SerializeField] private float ghostStiffness = 150f; //残影弹性
    [SerializeField] private float ghostDamping = 0.86f; //残影阻尼
    [SerializeField] private float tearAmp = 0.035f; //撕口毛边振幅
    [SerializeField] private float tearFreq = 26f; //毛边密度
    [SerializeField] private float tearLife = 0.55f; //撕口寿命
    [SerializeField] private float hotLife = 0.16f; //白热寿命
    [SerializeField] private float warpAmp = 10f; //受击形变振幅
    [SerializeField] private float warpLife = 0.3f; //形变寿命
    [SerializeField] private float idleAmp = 0.9f; //待机呼吸振幅
    [SerializeField] private float kintsugiLife = 0.9f; //金缮寿命
    [SerializeField] private float seamWidth = 0.012f; //金缝宽度
    [SerializeField] private float scarLife = 4f; //伤疤寿命
    [SerializeField] private float fiber = 0.15f; //纸纤维强度
    [SerializeField] private float numberSize = 42f; //弹字字号
    [SerializeField] private float numberRise = 48f; //弹字上浮速度
    [SerializeField] private float numberLife = 0.62f; //弹字寿命
    [SerializeField] private float mergeWindow = 0.2f; //连击合并窗口
    [SerializeField] private int flakeCount = 36; //纸屑池大小
    [SerializeField] private int numberCount = 6; //弹字池大小

    //弹字种类
    private enum NumberKind
    {
        Damage,
        Heal,
        Max,
    }

    //纸屑池条目
    private class PaperFlake
    {
        public RectTransform rt;
        public Image image;
        public float vx;
        public float vy;
        public float gravity;
        public float spin;
        public float life;
        public float maxLife;
        public float alpha;
    }

    //弹字池条目
    private class FloatNumber
    {
        public TextMeshProUGUI text;
        public RectTransform rt;
        public float vy;
        public float life;
        public float birth;
        public int value;
        public bool active;
    }

    //构建状态
    private bool built;
    private bool buildFailed;
    private bool fallback;
    private bool hasValue;

    //表现层引用
    private RectTransform fillRect;
    private RectTransform fxRect;
    private Image ghostImage;
    private Material runtimeMaterial;
    private Material ghostMaterial;

    //数值与补间
    private float targetValue;
    private float shownValue;
    private float ghostValue;
    private float ghostVelocity;
    private float ghostDelayTimer;
    private bool tweenActive;
    private float tweenFrom;
    private float tweenTime;
    private float tweenDuration;
    private NumberKind tweenKind;
    private int previousCurrent;
    private int previousMax;

    //撕裂、金缮、形变
    private float tearStrength;
    private float tearAmpNow;
    private float tearSeed;
    private float tearTime;
    private float hotAmount;
    private float warpTime;
    private float warpAmpNow;
    private float flashAmount;
    private float kintsugiAmount;
    private float kintsugiTime;
    private bool kintsugiActive;
    private float seamX;

    //伤疤槽位
    private readonly float[] scarX = new float[3];
    private readonly float[] scarAge = new float[3];
    private readonly bool[] scarAlive = new bool[3];
    private int scarCursor;

    //对象池
    private PaperFlake[] flakePool;
    private FloatNumber[] numberPool;
    private FloatNumber lastDamageNumber;
    private TMP_FontAsset cachedFont;

    //初始化一次
    void Awake()
    {
        Build();
    }

    //对外唯一入口：传当前值与上限
    public void SetValue(int current, int max)
    {
        Build();
        if (!built) return;

        float target = max > 0 ? Mathf.Clamp01((float) current / max) : 0f;

        //首次只落位，不演出
        if (!hasValue)
        {
            hasValue = true;
            targetValue = target;
            shownValue = target;
            ghostValue = target;
            previousCurrent = current;
            previousMax = max;
            PushMaterial();
            return;
        }

        int deltaCurrent = current - previousCurrent;
        int deltaMax = max - previousMax;
        previousCurrent = current;
        previousMax = max;

        //上限优先，其次演增减
        if (deltaMax != 0)
        {
            OnMaxChanged(deltaMax, target);
        }
        else if (deltaCurrent < 0)
        {
            OnDamaged(-deltaCurrent, target);
        }
        else if (deltaCurrent > 0)
        {
            OnHealed(deltaCurrent, target);
        }

        StartTween(target);
    }

    //每帧推进所有表现
    void Update()
    {
        if (!built) return;

        float dt = Time.unscaledDeltaTime;

        UpdateValue(dt);
        UpdateGhost(dt);
        UpdateTear(dt);
        UpdateKintsugi(dt);
        UpdateScars(dt);
        UpdateFlakes(dt);
        UpdateNumbers(dt);
        PushMaterial();
    }

    //主层数值追赶
    private void UpdateValue(float dt)
    {
        if (tweenActive)
        {
            tweenTime += dt;
            float k = Mathf.Clamp01(tweenTime / tweenDuration);

            //回血带回弹，扣血快速落下
            if (tweenKind == NumberKind.Heal)
            {
                shownValue = Mathf.LerpUnclamped(tweenFrom, targetValue, EaseOutBack(k, 1.15f));
            }
            else
            {
                shownValue = Mathf.Lerp(tweenFrom, targetValue, 1f - (1f - k) * (1f - k));
            }

            if (k >= 1f)
            {
                tweenActive = false;
                shownValue = targetValue;
            }
        }
        else
        {
            shownValue = targetValue;
        }

        //没有shader时退回fillAmount
        if (fallback && fillImage != null)
        {
            fillImage.fillAmount = Mathf.Clamp01(shownValue);
        }
    }

    //残影延迟追赶
    private void UpdateGhost(float dt)
    {
        if (ghostImage == null) return;

        if (ghostDelayTimer < ghostDelay)
        {
            ghostDelayTimer += dt;
        }
        else
        {
            float accel = (targetValue - ghostValue) * ghostStiffness;
            ghostVelocity += accel * dt;
            ghostVelocity *= Mathf.Pow(ghostDamping, dt * 60f);
            ghostValue += ghostVelocity * dt;

            if (Mathf.Abs(targetValue - ghostValue) < 0.0005f && Mathf.Abs(ghostVelocity) < 0.001f)
            {
                ghostValue = targetValue;
                ghostVelocity = 0f;
            }
        }

        //残影跟随：有材质走shader，否则走填充比例
        if (ghostMaterial != null)
        {
            ghostMaterial.SetFloat("_Fill", Mathf.Clamp01(ghostValue));
        }
        else
        {
            ghostImage.fillAmount = Mathf.Clamp01(ghostValue);
        }
    }

    //撕口与形变衰减
    private void UpdateTear(float dt)
    {
        if (tearStrength > 0f)
        {
            tearTime += dt;
            float k = Mathf.Clamp01(tearTime / tearLife);

            if (k >= 1f)
            {
                tearStrength = 0f;
                tearAmpNow = 0f;
            }
            else
            {
                //先抖一下再收口
                float flutter = 1f + Mathf.Sin(Time.unscaledTime * 52f) * 0.25f;
                tearAmpNow = tearAmp * tearStrength * Mathf.Pow(1f - k, 2f) * flutter;
            }
        }

        hotAmount = Mathf.MoveTowards(hotAmount, 0f, dt / Mathf.Max(hotLife, 0.001f));
        flashAmount = Mathf.MoveTowards(flashAmount, 0f, dt / 0.12f);

        warpTime += dt;
        warpAmpNow = warpAmp * Mathf.Pow(Mathf.Clamp01(1f - warpTime / Mathf.Max(warpLife, 0.001f)), 2f);
    }

    //金缮缝推进
    private void UpdateKintsugi(float dt)
    {
        if (!kintsugiActive)
        {
            kintsugiAmount = 0f;
            return;
        }

        kintsugiTime += dt;
        seamX = Mathf.Clamp01(shownValue);

        //缝线追上新边界时把旧伤疤缝掉
        for (int n = 0; n < 3; n++)
        {
            if (!scarAlive[n]) continue;
            if (Mathf.Abs(scarX[n] - seamX) < 0.03f) scarAlive[n] = false;
        }

        if (kintsugiTime >= kintsugiLife)
        {
            kintsugiActive = false;
            kintsugiAmount = 0f;
            return;
        }

        //先满亮后淡出
        float hold = kintsugiLife * 0.45f;
        kintsugiAmount = kintsugiTime < hold ? 1f : 1f - Mathf.Clamp01((kintsugiTime - hold) / (kintsugiLife - hold));
    }

    //伤疤老化
    private void UpdateScars(float dt)
    {
        for (int n = 0; n < 3; n++)
        {
            if (!scarAlive[n]) continue;
            scarAge[n] += dt;
            if (scarAge[n] >= scarLife) scarAlive[n] = false;
        }
    }

    //纸屑运动
    private void UpdateFlakes(float dt)
    {
        for (int n = 0; n < flakePool.Length; n++)
        {
            PaperFlake flake = flakePool[n];
            if (!flake.rt.gameObject.activeSelf) continue;

            flake.life += dt;
            float k = flake.life / flake.maxLife;
            if (k >= 1f)
            {
                flake.rt.gameObject.SetActive(false);
                continue;
            }

            //重力与空气阻力
            flake.vy -= flake.gravity * dt;
            flake.vx *= 1f - Mathf.Min(0.9f, 2.6f * dt);

            flake.rt.anchoredPosition += new Vector2(flake.vx, flake.vy) * dt;
            flake.rt.localRotation *= Quaternion.Euler(0f, 0f, flake.spin * dt);

            Color color = flake.image.color;
            color.a = flake.alpha * (1f - Mathf.Clamp01((k - 0.6f) / 0.4f));
            flake.image.color = color;
        }
    }

    //弹字上浮与淡出
    private void UpdateNumbers(float dt)
    {
        for (int n = 0; n < numberPool.Length; n++)
        {
            FloatNumber item = numberPool[n];
            if (!item.active) continue;

            item.life += dt;
            float k = item.life / Mathf.Max(numberLife, 0.001f);
            if (k >= 1f)
            {
                item.active = false;
                item.rt.gameObject.SetActive(false);
                continue;
            }

            item.rt.anchoredPosition += new Vector2(0f, item.vy * dt);
            item.vy = Mathf.MoveTowards(item.vy, 0f, 70f * dt);

            //先弹大再收小
            float pop = k < 0.14f ? Mathf.Lerp(1.3f, 1f, k / 0.14f) : 1f;
            item.rt.localScale = Vector3.one * pop;

            Color color = item.text.color;
            color.a = 1f - Mathf.Clamp01((k - 0.55f) / 0.45f);
            item.text.color = color;
        }
    }

    //扣血：撕裂、白热、纸屑、弹字
    private void OnDamaged(int amount, float target)
    {
        tearTime = 0f;
        tearSeed = Random.value * 100f;
        tearStrength = Mathf.Min(tearStrength + 1f, 3f);
        tearAmpNow = tearAmp * tearStrength;
        hotAmount = 1f;
        warpTime = 0f;
        kintsugiActive = false;

        AddScar(target);
        SpawnDamageNumber(amount);

        //魔法条溅光尘，纸带条撕纸屑
        if (arcane)
        {
            SpawnMotes(12, EdgePoint(shownValue));
        }
        else
        {
            SpawnFlakes(10, false, EdgePoint(shownValue));
        }
    }

    //回血：金缮推进、金粒、弹字
    private void OnHealed(int amount, float target)
    {
        kintsugiActive = true;
        kintsugiTime = 0f;
        seamX = Mathf.Clamp01(shownValue);

        SpawnHealNumber(amount, target);

        //魔法条飘光尘，纸带条洒金粒
        if (arcane)
        {
            SpawnMotes(8, EdgePoint(target));
        }
        else
        {
            SpawnFlakes(8, true, EdgePoint(target));
        }
    }

    //上限变化：白闪、上限弹字，方向决定撕还是缝
    private void OnMaxChanged(int deltaMax, float target)
    {
        flashAmount = 0.6f;
        SpawnMaxNumber(deltaMax, target);

        if (deltaMax < 0)
        {
            tearTime = 0f;
            tearSeed = Random.value * 100f;
            tearStrength = Mathf.Min(tearStrength + 1f, 3f);
            tearAmpNow = tearAmp * tearStrength;
            hotAmount = 1f;
            warpTime = 0f;
            AddScar(target);

            //魔法条溅光尘，纸带条撕纸屑
            if (arcane)
            {
                SpawnMotes(10, EdgePoint(shownValue));
            }
            else
            {
                SpawnFlakes(8, false, EdgePoint(shownValue));
            }
        }
        else
        {
            kintsugiActive = true;
            kintsugiTime = 0f;
            seamX = Mathf.Clamp01(target);

            //魔法条飘光尘，纸带条洒金粒
            if (arcane)
            {
                SpawnMotes(6, EdgePoint(target));
            }
            else
            {
                SpawnFlakes(6, true, EdgePoint(target));
            }
        }
    }

    //开始补间
    private void StartTween(float target)
    {
        if (!tweenActive && Mathf.Abs(target - targetValue) < 0.00001f) return;

        tweenActive = true;
        tweenFrom = shownValue;
        tweenTime = 0f;
        targetValue = target;

        //涨是回血节奏，跌是受击节奏
        if (target > shownValue)
        {
            tweenKind = NumberKind.Heal;
            tweenDuration = Mathf.Max(healChaseTime, 0.001f);
        }
        else
        {
            tweenKind = NumberKind.Damage;
            tweenDuration = Mathf.Max(damageChaseTime, 0.001f);
        }

        ghostDelayTimer = 0f;
    }

    //登记一道伤疤
    private void AddScar(float value)
    {
        int slot = scarCursor;
        scarCursor = (scarCursor + 1) % 3;

        scarX[slot] = Mathf.Clamp01(value);
        scarAge[slot] = 0f;
        scarAlive[slot] = true;
    }

    //弹字：扣血
    private void SpawnDamageNumber(int amount)
    {
        //窗口内合并成一次连击
        if (lastDamageNumber != null && lastDamageNumber.active &&
            Time.unscaledTime - lastDamageNumber.birth < mergeWindow)
        {
            lastDamageNumber.value += amount;
            lastDamageNumber.text.text = "-" + lastDamageNumber.value;
            lastDamageNumber.birth = Time.unscaledTime;
            lastDamageNumber.life = 0f;
            lastDamageNumber.rt.localScale = Vector3.one * 1.18f;
            return;
        }

        FloatNumber item = GetFreeNumber();
        if (item == null) return;

        item.value = amount;
        item.text.color = damageNumberColor;
        item.text.text = "-" + amount;
        ShowNumber(item, EdgePoint(shownValue) + new Vector2(14f, 26f));
        lastDamageNumber = item;
    }

    //弹字：回血
    private void SpawnHealNumber(int amount, float target)
    {
        FloatNumber item = GetFreeNumber();
        if (item == null) return;

        item.value = amount;
        item.text.color = healNumberColor;
        item.text.text = "+" + amount;
        ShowNumber(item, EdgePoint(target) + new Vector2(14f, 26f));
    }

    //弹字：上限
    private void SpawnMaxNumber(int deltaMax, float target)
    {
        FloatNumber item = GetFreeNumber();
        if (item == null) return;

        item.value = deltaMax;
        item.text.color = deltaMax > 0 ? healNumberColor : damageNumberColor;
        item.text.text = deltaMax > 0 ? "上限+" + deltaMax : "上限" + deltaMax;
        ShowNumber(item, EdgePoint(target) + new Vector2(14f, 30f));
    }

    //激活一枚弹字
    private void ShowNumber(FloatNumber item, Vector2 position)
    {
        item.rt.gameObject.SetActive(true);
        item.rt.anchoredPosition = position;
        item.rt.localScale = Vector3.one * 1.3f;
        item.birth = Time.unscaledTime;
        item.life = 0f;
        item.vy = numberRise;
        item.active = true;
    }

    //喷纸屑或金粒
    private void SpawnFlakes(int count, bool gold, Vector2 origin)
    {
        for (int n = 0; n < count; n++)
        {
            PaperFlake flake = GetFreeFlake();
            if (flake == null) return;

            flake.rt.gameObject.SetActive(true);
            flake.rt.anchoredPosition = origin + new Vector2(Random.Range(-6f, 6f), Random.Range(-8f, 8f));
            flake.rt.localRotation = Quaternion.Euler(0f, 0f, Random.Range(-30f, 30f));

            //金粒轻飘，纸屑受重力
            if (gold)
            {
                //金粒更小
                flake.rt.sizeDelta = new Vector2(Random.Range(1.2f, 2.6f), Random.Range(1.2f, 2.6f));
                flake.vx = Random.Range(-60f, 60f);
                flake.vy = Random.Range(80f, 200f);
                flake.gravity = 260f;
                flake.spin = Random.Range(-160f, 160f);
                flake.image.color = goldColor;
            }
            else
            {
                //纸屑细片
                flake.rt.sizeDelta = new Vector2(Random.Range(2f, 5f), Random.Range(1f, 2.5f));
                flake.vx = Random.Range(-320f, 40f);
                flake.vy = Random.Range(80f, 300f);
                flake.gravity = 1300f;
                flake.spin = Random.Range(-420f, 420f);
                flake.image.color = paperColor;
            }

            flake.maxLife = gold ? Random.Range(0.35f, 0.6f) : Random.Range(0.28f, 0.62f);
            flake.life = 0f;
            flake.alpha = flake.image.color.a;
        }
    }

    //喷魔法光尘：上浮的细长光丝
    private void SpawnMotes(int count, Vector2 origin)
    {
        for (int n = 0; n < count; n++)
        {
            PaperFlake flake = GetFreeFlake();
            if (flake == null) return;

            flake.rt.gameObject.SetActive(true);
            flake.rt.anchoredPosition = origin + new Vector2(Random.Range(-8f, 8f), Random.Range(-6f, 6f));
            flake.rt.localRotation = Quaternion.Euler(0f, 0f, Random.Range(-30f, 30f));
            //光丝细长，和纸屑区分
            flake.rt.sizeDelta = new Vector2(Random.Range(1f, 2f), Random.Range(6f, 14f));

            flake.vx = Random.Range(-40f, 40f);
            flake.vy = Random.Range(40f, 120f);
            flake.gravity = -80f;
            flake.spin = Random.Range(-50f, 50f);
            flake.image.color = Color.Lerp(hotColor, goldColor, Random.value);
            flake.maxLife = Random.Range(0.4f, 0.8f);
            flake.life = 0f;
            flake.alpha = flake.image.color.a;
        }
    }

    //取空纸屑
    private PaperFlake GetFreeFlake()
    {
        for (int n = 0; n < flakePool.Length; n++)
        {
            if (!flakePool[n].rt.gameObject.activeSelf) return flakePool[n];
        }

        return null;
    }

    //取空弹字
    private FloatNumber GetFreeNumber()
    {
        for (int n = 0; n < numberPool.Length; n++)
        {
            if (!numberPool[n].active) return numberPool[n];
        }

        return null;
    }

    //纸带上某比例处的局部坐标
    private Vector2 EdgePoint(float value)
    {
        float width = fillRect != null ? fillRect.rect.width : 0f;
        float k = Mathf.Clamp01(value);
        float x = Mathf.Lerp(-width * 0.5f, width * 0.5f, k);
        float y = Mathf.Lerp(edgeY0, edgeY1, k);

        return new Vector2(x, y);
    }

    //写shader参数
    private void PushMaterial()
    {
        if (runtimeMaterial == null) return;

        runtimeMaterial.SetFloat("_Fill", Mathf.Clamp01(shownValue));
        runtimeMaterial.SetFloat("_Slope", slope);
        runtimeMaterial.SetFloat("_TearSeed", tearSeed);
        runtimeMaterial.SetFloat("_TearPhase", Time.unscaledTime * 4.5f);
        runtimeMaterial.SetFloat("_TearAmp", tearAmpNow);
        runtimeMaterial.SetFloat("_TearFreq", tearFreq);
        runtimeMaterial.SetFloat("_HotEdge", Mathf.Clamp01(hotAmount));
        runtimeMaterial.SetFloat("_Heat", Mathf.Clamp01(tearAmpNow / Mathf.Max(tearAmp, 0.0001f)));
        runtimeMaterial.SetFloat("_Kintsugi", Mathf.Clamp01(kintsugiAmount));
        runtimeMaterial.SetFloat("_SeamX", Mathf.Clamp01(seamX));
        runtimeMaterial.SetFloat("_SeamWidth", seamWidth);
        runtimeMaterial.SetFloat("_WarpAmp", warpAmpNow + idleAmp);
        runtimeMaterial.SetFloat("_WarpPhase", Time.unscaledTime * 14f);
        runtimeMaterial.SetFloat("_Flash", Mathf.Clamp01(flashAmount));
        runtimeMaterial.SetFloat("_Fiber", fiber);

        PushScar(0, "_Scar0X", "_Scar0A");
        PushScar(1, "_Scar1X", "_Scar1A");
        PushScar(2, "_Scar2X", "_Scar2A");
    }

    //写单道伤疤
    private void PushScar(int index, string xName, string ageName)
    {
        bool alive = scarAlive[index];
        float factor = alive ? Mathf.Clamp01(1f - scarAge[index] / Mathf.Max(scarLife, 0.001f)) : 0f;

        runtimeMaterial.SetFloat(xName, alive ? scarX[index] : -1f);
        runtimeMaterial.SetFloat(ageName, factor);
    }

    //搭表现层：材质、残影、特效根、对象池
    private void Build()
    {
        if (built || buildFailed) return;

        if (fillImage == null)
        {
            buildFailed = true;
            Debug.LogError($"statBarView.fillImage还没有在Inspector里指定:{statType}");
            return;
        }

        built = true;
        fillRect = fillImage.rectTransform;

        //找shader，魔法条走星尘版，找不到就退回fillAmount
        string shaderPath = arcane ? "Shaders/StatBarMana" : "Shaders/StatBarPaper";
        Shader shader = Resources.Load<Shader>(shaderPath);
        if (shader == null && arcane) shader = Resources.Load<Shader>("Shaders/StatBarPaper");
        if (shader == null)
        {
            fallback = true;
            fillImage.type = Image.Type.Filled;
            fillImage.fillMethod = Image.FillMethod.Horizontal;
            Debug.LogWarning($"statBarView没有找到{shaderPath}，退回基础表现:{statType}");
        }
        else
        {
            runtimeMaterial = new Material(shader);
            runtimeMaterial.SetColor("_Color", Color.white);
            runtimeMaterial.SetColor("_HotColor", hotColor);
            runtimeMaterial.SetColor("_HeatColor", emberColor);
            runtimeMaterial.SetColor("_GoldColor", goldColor);

            fillImage.type = Image.Type.Simple;
            fillImage.material = runtimeMaterial;
            fillImage.SetMaterialDirty();
        }

        BuildGhost();
        BuildFxRoot();
        BuildFlakePool();
        BuildNumberPool();
        PushMaterial();
    }

    //残影层：压在主层后面
    private void BuildGhost()
    {
        GameObject go = new GameObject("statBarGhost", typeof(RectTransform));
        Image image = go.AddComponent<Image>();
        RectTransform rt = (RectTransform) go.transform;

        rt.SetParent(fillRect.parent, false);
        CopyRect(fillRect, rt);

        image.sprite = fillImage.sprite;
        image.color = ghostColor;
        image.raycastTarget = false;
        //残影跟随主层长宽比
        image.preserveAspect = fillImage.preserveAspect;

        //有shader时残影走同一条裁切线
        if (runtimeMaterial != null)
        {
            ghostMaterial = new Material(runtimeMaterial.shader);
            ghostMaterial.SetFloat("_Slope", slope);
            ghostMaterial.SetColor("_Color", Color.white);
            image.type = Image.Type.Simple;
            image.material = ghostMaterial;
        }
        else
        {
            //没shader时退回横向填充
            image.type = Image.Type.Filled;
            image.fillMethod = Image.FillMethod.Horizontal;
            image.fillAmount = 1f;
        }

        //插到主层前面
        rt.SetSiblingIndex(fillRect.GetSiblingIndex());
        ghostImage = image;
    }

    //特效根：与主层同尺寸，放纸屑和弹字
    private void BuildFxRoot()
    {
        GameObject go = new GameObject("statBarFx", typeof(RectTransform));
        RectTransform rt = (RectTransform) go.transform;

        rt.SetParent(fillRect.parent, false);
        CopyRect(fillRect, rt);
        rt.SetSiblingIndex(fillRect.GetSiblingIndex() + 1);

        fxRect = rt;
    }

    //纸屑池
    private void BuildFlakePool()
    {
        int size = Mathf.Max(flakeCount, 1);
        flakePool = new PaperFlake[size];

        for (int n = 0; n < size; n++)
        {
            GameObject go = new GameObject("flake", typeof(RectTransform));
            Image image = go.AddComponent<Image>();
            RectTransform rt = (RectTransform) go.transform;

            rt.SetParent(fxRect, false);
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);

            image.raycastTarget = false;
            go.SetActive(false);

            PaperFlake flake = new PaperFlake();
            flake.rt = rt;
            flake.image = image;
            flakePool[n] = flake;
        }
    }

    //弹字池
    private void BuildNumberPool()
    {
        int size = Mathf.Max(numberCount, 1);
        numberPool = new FloatNumber[size];

        TMP_FontAsset font = ResolveFont();

        for (int n = 0; n < size; n++)
        {
            GameObject go = new GameObject("number", typeof(RectTransform));
            TextMeshProUGUI text = go.AddComponent<TextMeshProUGUI>();
            RectTransform rt = (RectTransform) go.transform;

            rt.SetParent(fxRect, false);
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);

            text.raycastTarget = false;
            text.fontSize = numberSize;
            text.alignment = TextAlignmentOptions.Center;
            if (font != null) text.font = font;

            go.SetActive(false);

            FloatNumber item = new FloatNumber();
            item.text = text;
            item.rt = rt;
            numberPool[n] = item;
        }
    }

    //找弹字字体：优先Inspector，其次Resources
    private TMP_FontAsset ResolveFont()
    {
        if (cachedFont != null) return cachedFont;

        cachedFont = numberFont;
        if (cachedFont == null)
        {
            cachedFont = Resources.Load<TMP_FontAsset>("Fonts/SourceHanSerifSC-Heavy SDF");
        }

        if (cachedFont == null)
        {
            Debug.LogWarning($"statBarView没有找到弹字字体:{statType}");
        }

        return cachedFont;
    }

    //复制矩形的anchors与尺寸
    private static void CopyRect(RectTransform from, RectTransform to)
    {
        to.anchorMin = from.anchorMin;
        to.anchorMax = from.anchorMax;
        to.pivot = from.pivot;
        to.sizeDelta = from.sizeDelta;
        to.anchoredPosition = from.anchoredPosition;
        to.localScale = Vector3.one;
        to.localRotation = Quaternion.identity;
    }

    //回血过冲缓动
    private static float EaseOutBack(float k, float back)
    {
        float p = k - 1f;
        return 1f + (back + 1f) * p * p * p + back * p * p;
    }

    //销毁运行时材质
    void OnDestroy()
    {
        if (runtimeMaterial != null) Destroy(runtimeMaterial);
        if (ghostMaterial != null) Destroy(ghostMaterial);
    }
}
