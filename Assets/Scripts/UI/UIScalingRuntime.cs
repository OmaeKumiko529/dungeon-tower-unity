using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

//Canvas 缩放运行时统一（P0-4）：不改场景序列化值，进入 Play/切场景后
//把所有 ScreenSpaceOverlay Canvas 的 CanvasScaler 统一成 ScaleWithScreenSize 1920x1080 match=0.5
//只改已经存在的 CanvasScaler（主 Canvas 是 ConstantPixelSize），不给 3D 测试场景的临时 UI 自动加组件
public static class UIScalingRuntime
{
    public const float REFERENCE_WIDTH = 1920f;
    public const float REFERENCE_HEIGHT = 1080f;
    public const float MATCH_WIDTH_OR_HEIGHT = 0.5f;

    private static bool booted;
    private static int lastChangedCount = -1;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        if (!booted)
        {
            booted = true;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        Apply();
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        Apply();
    }

    //执行一次统一，返回这次改动的 Canvas 数量
    public static int Apply()
    {
        Canvas[] canvases = Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        int changed = 0;

        foreach (Canvas canvas in canvases)
        {
            if (canvas == null || canvas.renderMode != RenderMode.ScreenSpaceOverlay) continue;

            CanvasScaler scaler = canvas.GetComponent<CanvasScaler>();
            if (scaler == null) continue;

            if (isUnified(scaler)) continue;

            string before = describe(scaler);
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(REFERENCE_WIDTH, REFERENCE_HEIGHT);
            scaler.matchWidthOrHeight = MATCH_WIDTH_OR_HEIGHT;
            changed++;

            Debug.Log($"[uiScaling] Canvas「{canvas.name}」缩放 {before} -> ScaleWithScreenSize 1920x1080 match=0.5（运行时注入，不改场景）");
        }

        lastChangedCount = changed;
        return changed;
    }

    private static bool isUnified(CanvasScaler scaler)
    {
        return scaler.uiScaleMode == CanvasScaler.ScaleMode.ScaleWithScreenSize &&
               Mathf.Approximately(scaler.referenceResolution.x, REFERENCE_WIDTH) &&
               Mathf.Approximately(scaler.referenceResolution.y, REFERENCE_HEIGHT) &&
               Mathf.Approximately(scaler.matchWidthOrHeight, MATCH_WIDTH_OR_HEIGHT);
    }

    private static string describe(CanvasScaler scaler)
    {
        return scaler.uiScaleMode == CanvasScaler.ScaleMode.ConstantPixelSize
            ? $"ConstantPixelSize(scaleFactor={scaler.scaleFactor})"
            : $"{scaler.uiScaleMode}(ref={scaler.referenceResolution.x}x{scaler.referenceResolution.y},match={scaler.matchWidthOrHeight})";
    }

    //调试/验收用：列出当前场景里全部 Canvas 的缩放状态
    public static string GetDebugReport()
    {
        StringBuilder report = new StringBuilder();
        report.AppendLine($"[uiScaling] lastChanged={lastChangedCount}");

        Canvas[] canvases = Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (Canvas canvas in canvases)
        {
            if (canvas == null) continue;

            CanvasScaler scaler = canvas.GetComponent<CanvasScaler>();
            string scalerText = scaler == null ? "无CanvasScaler" : describe(scaler);
            report.AppendLine($"  Canvas「{canvas.name}」render={canvas.renderMode} scaler={scalerText} unified={(scaler != null && isUnified(scaler))}");
        }

        return report.ToString();
    }
}
