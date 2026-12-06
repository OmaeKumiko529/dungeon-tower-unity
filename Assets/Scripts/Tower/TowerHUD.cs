// TowerHUD.cs
// 3D 塔层战斗切片 HUD（运行时 Canvas，不修改场景资产）
// 内容：HP 条 + 数值、WAVE n/3、敌人剩余、中央提示（波次/胜利/失败）、R 重开提示。
// 英文文案，避免依赖中文字体；字体取 Unity 内置 LegacyRuntime.ttf。
using UnityEngine;
using UnityEngine.UI;

namespace TowerCombat
{
    public class TowerHUD : MonoBehaviour
    {
        private TowerCombatRuntime m_Runtime;
        private Canvas m_Canvas;
        private Text m_HpText;
        private Image m_HpFill;
        private Text m_WaveText;
        private Text m_EnemyText;
        private Text m_CenterText;
        private Text m_HintText;
        private float m_CenterTimer;
        private Image m_DamageFlash;
        private float m_FlashAlpha;
        private int m_LastHpForFlash = -1;
        private bool m_CountdownActive;
        private float m_CountdownTime;
        private int m_LastCountdownShown = -1;

        public void Bind(TowerCombatRuntime runtime)
        {
            m_Runtime = runtime;
            BuildCanvas();
            if (m_Runtime != null)
            {
                m_Runtime.OnHealthChanged += OnHealth;
                m_Runtime.OnWaveStart += OnWaveStart;
                m_Runtime.OnEnemyCountChanged += OnEnemyCount;
                m_Runtime.OnAllWavesCleared += OnVictory;
                m_Runtime.OnPlayerDied += OnDefeat;
                OnHealth(m_Runtime.PlayerHP, m_Runtime.MaxHP);
                OnEnemyCount(0);
                SetWaveText(0);
            }
        }

        private void OnDestroy()
        {
            if (m_Runtime == null) return;
            m_Runtime.OnHealthChanged -= OnHealth;
            m_Runtime.OnWaveStart -= OnWaveStart;
            m_Runtime.OnEnemyCountChanged -= OnEnemyCount;
            m_Runtime.OnAllWavesCleared -= OnVictory;
            m_Runtime.OnPlayerDied -= OnDefeat;
        }

        private void BuildCanvas()
        {
            var canvasGo = new GameObject("TowerHUDCanvas");
            canvasGo.transform.SetParent(transform, false);
            m_Canvas = canvasGo.AddComponent<Canvas>();
            // 用 ScreenSpaceCamera：可被 capture_game_view(camera) 截图验证，
            // 同时在真实游戏画面中与 Overlay 等价（HUD 永远在最前）。
            m_Canvas.renderMode = RenderMode.ScreenSpaceCamera;
            m_Canvas.worldCamera = Camera.main;
            m_Canvas.planeDistance = 1f;
            m_Canvas.sortingOrder = 100;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();

            Font font = LoadFont();

            // 左上：HP 条
            RectTransform hpRoot = NewRect("HPRoot", canvasGo.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(32f, -32f), new Vector2(420f, 64f), new Vector2(0f, 1f));
            Image bg = NewImage("HPBack", hpRoot, new Color(0f, 0f, 0f, 0.55f));
            Fill(bg.rectTransform);
            m_HpFill = NewImage("HPFill", hpRoot, new Color(0.85f, 0.22f, 0.22f, 1f));
            Fill(m_HpFill.rectTransform);
            m_HpFill.rectTransform.anchorMin = new Vector2(0f, 0f);
            m_HpFill.rectTransform.anchorMax = new Vector2(1f, 1f);
            m_HpFill.rectTransform.offsetMin = new Vector2(3f, 3f);
            m_HpFill.rectTransform.offsetMax = new Vector2(-3f, -3f);
            m_HpText = NewText("HPText", hpRoot, font, 30, TextAnchor.MiddleCenter, Color.white);
            Fill(m_HpText.rectTransform);

            // 右上：波次 + 敌人数
            RectTransform waveRoot = NewRect("WaveRoot", canvasGo.transform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-32f, -32f), new Vector2(380f, 96f), new Vector2(1f, 1f));
            m_WaveText = NewText("WaveText", waveRoot, font, 38, TextAnchor.UpperRight, Color.white);
            Fill(m_WaveText.rectTransform);
            m_WaveText.rectTransform.offsetMax = new Vector2(0f, 0f);
            m_WaveText.rectTransform.sizeDelta = new Vector2(380f, 46f);
            m_WaveText.rectTransform.anchorMin = new Vector2(1f, 1f);
            m_WaveText.rectTransform.anchorMax = new Vector2(1f, 1f);
            m_WaveText.rectTransform.pivot = new Vector2(1f, 1f);
            m_EnemyText = NewText("EnemyText", waveRoot, font, 28, TextAnchor.UpperRight, new Color(1f, 0.85f, 0.5f));
            m_EnemyText.rectTransform.anchorMin = new Vector2(1f, 1f);
            m_EnemyText.rectTransform.anchorMax = new Vector2(1f, 1f);
            m_EnemyText.rectTransform.pivot = new Vector2(1f, 1f);
            m_EnemyText.rectTransform.anchoredPosition = new Vector2(0f, -52f);
            m_EnemyText.rectTransform.sizeDelta = new Vector2(380f, 40f);

            // 中央提示
            m_CenterText = NewText("CenterText", canvasGo.transform, font, 64, TextAnchor.MiddleCenter, Color.white);
            m_CenterText.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            m_CenterText.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            m_CenterText.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            m_CenterText.rectTransform.anchoredPosition = new Vector2(0f, 120f);
            m_CenterText.rectTransform.sizeDelta = new Vector2(1200f, 120f);
            m_CenterText.text = string.Empty;

            // 底部提示
            m_HintText = NewText("HintText", canvasGo.transform, font, 26, TextAnchor.MiddleCenter, new Color(1f, 1f, 1f, 0.75f));
            m_HintText.rectTransform.anchorMin = new Vector2(0.5f, 0f);
            m_HintText.rectTransform.anchorMax = new Vector2(0.5f, 0f);
            m_HintText.rectTransform.pivot = new Vector2(0.5f, 0f);
            m_HintText.rectTransform.anchoredPosition = new Vector2(0f, 28f);
            m_HintText.rectTransform.sizeDelta = new Vector2(1200f, 40f);
            m_HintText.text = "WASD move   LMB attack   RMB dodge   R restart";

            // 全屏受击红闪（置于 Canvas 最顶，不影响布局）
            m_DamageFlash = NewImage("DamageFlash", canvasGo.transform, new Color(0.8f, 0.05f, 0.05f, 0f));
            Fill(m_DamageFlash.rectTransform);
            m_DamageFlash.raycastTarget = false;
        }

        private Font LoadFont()
        {
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null) font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            return font;
        }

        private static RectTransform NewRect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 anchoredPos, Vector2 size, Vector2 pivot)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = pivot;
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = size;
            return rt;
        }

        private static void Fill(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        private static Image NewImage(string name, Transform parent, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        private static Text NewText(string name, Transform parent, Font font, int size, TextAnchor align, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var text = go.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.alignment = align;
            text.color = color;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            return text;
        }

        // ---------------- 事件 ----------------

        private void OnHealth(int current, int max)
        {
            if (m_HpText != null) m_HpText.text = "HP " + current + " / " + max;
            if (m_HpFill != null && max > 0)
            {
                float ratio = Mathf.Clamp01((float)current / max);
                m_HpFill.rectTransform.anchorMax = new Vector2(ratio, 1f);
                m_HpFill.rectTransform.offsetMax = new Vector2(-3f, -3f);
            }
            // 受击红闪：HP 下降时闪一次（0.28s 内衰减）
            if (m_LastHpForFlash >= 0 && current < m_LastHpForFlash)
                m_FlashAlpha = 0.35f;
            m_LastHpForFlash = current;
        }

        private void OnWaveStart(int wave)
        {
            SetWaveText(wave);
            m_CountdownActive = false;
            m_LastCountdownShown = -1;
            ShowCenter("WAVE " + wave + " / " + TowerCombatRuntime.TotalWaves, 2.2f);
        }

        private void SetWaveText(int wave)
        {
            if (m_WaveText != null) m_WaveText.text = "WAVE " + Mathf.Max(wave, 0) + " / " + TowerCombatRuntime.TotalWaves;
        }

        private void OnEnemyCount(int count)
        {
            if (m_EnemyText != null) m_EnemyText.text = "ENEMIES " + count;
            // 本波清空 → 播 3s 下一波倒计时（仅波次进行中且未通关/未死亡时）
            if (count == 0 && m_Runtime != null && !m_Runtime.AllWavesCleared && !m_Runtime.PlayerDead
                && m_Runtime.CurrentWave >= 1 && m_Runtime.CurrentWave < TowerCombatRuntime.TotalWaves)
            {
                m_CountdownActive = true;
                m_CountdownTime = 3f;
                m_LastCountdownShown = -1;
            }
        }

        private void OnVictory()
        {
            ShowCenter("VICTORY", 8f);
            if (m_HintText != null) m_HintText.text = "All waves cleared!  Press R to restart";
        }

        private void OnDefeat()
        {
            ShowCenter("DEFEAT", 8f);
            if (m_HintText != null) m_HintText.text = "You died.  Press R to restart";
        }

        private void ShowCenter(string message, float seconds)
        {
            if (m_CenterText == null) return;
            m_CenterText.text = message;
            m_CenterTimer = seconds;
        }

        public void ResetView()
        {
            if (m_CenterText != null) m_CenterText.text = string.Empty;
            if (m_HintText != null) m_HintText.text = "WASD move   LMB attack   RMB dodge   R restart";
            SetWaveText(0);
            OnEnemyCount(0);
            m_CountdownActive = false;
            m_LastCountdownShown = -1;
            m_FlashAlpha = 0f;
            m_LastHpForFlash = -1;
            if (m_DamageFlash != null) m_DamageFlash.color = new Color(0.8f, 0.05f, 0.05f, 0f);
        }

        private void Update()
        {
            if (m_CenterTimer > 0f)
            {
                m_CenterTimer -= Time.deltaTime;
                if (m_CenterTimer <= 0f && m_CenterText != null) m_CenterText.text = string.Empty;
            }

            // 受击红闪衰减
            if (m_FlashAlpha > 0f && m_DamageFlash != null)
            {
                m_FlashAlpha = Mathf.Max(0f, m_FlashAlpha - Time.deltaTime * 1.25f);
                m_DamageFlash.color = new Color(0.8f, 0.05f, 0.05f, m_FlashAlpha);
            }

            // 波次间 3s 倒计时提示
            if (m_CountdownActive)
            {
                m_CountdownTime -= Time.deltaTime;
                int secs = Mathf.CeilToInt(Mathf.Max(m_CountdownTime, 0f));
                if (m_CountdownTime <= 0f)
                {
                    m_CountdownActive = false;
                    if (m_CenterText != null) m_CenterText.text = string.Empty;
                }
                else if (secs != m_LastCountdownShown && m_CenterText != null)
                {
                    m_LastCountdownShown = secs;
                    m_CenterText.text = "NEXT WAVE IN " + secs;
                    m_CenterTimer = 0f;
                }
            }
        }
    }
}
