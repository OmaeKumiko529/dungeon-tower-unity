using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

//把抽牌动画的 UI 覆盖层生成到 gameplay 场景里，方便在 Editor 里直接改 UI。
//只有“会运动的牌面”留在 drawCard.cs 里运行时创建（3D 舞台/透视相机/RenderTexture/卡牌 SpriteRenderer）。
//用法：Unity 菜单 Tools → 抽牌 → 把抽牌 UI 生成到场景（会先打开 gameplay.unity，并保存场景）。
public static class DrawCardSceneUIBuilder
{
    private const string ScenePath = "Assets/Scenes/gameplay.unity";
    private const string OverlayName = "drawCardOverlay";

    //生成用的默认字号与颜色
    private static readonly Color AccentColor = new Color(0.82f, 0.14f, 0.12f, 1f);

    [MenuItem("Tools/抽牌/把抽牌 UI 生成到场景", false, 20)]
    public static void BuildUI()
    {
        Scene scene = EnsureGameplayScene();
        if (!scene.IsValid()) return;

        //已经生成过就先问一下，避免重复
        GameObject existing = FindRoot(scene, OverlayName);
        if (existing != null)
        {
            bool rebuild = EditorUtility.DisplayDialog(
                "抽牌 UI",
                "场景里已经有 " + OverlayName + " 了。\n\n要删掉它重新生成吗？\n（你之前手动调过的布局会丢失）",
                "重新生成", "取消");
            if (!rebuild)
            {
                Selection.activeGameObject = existing;
                return;
            }
            Undo.DestroyObjectImmediate(existing);
        }

        //先让用户把当前场景里没保存的东西存一下，避免后面 SaveScene 时被一起写进去
        if (scene.isDirty)
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        }

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("生成抽牌 UI");
        int undoGroup = Undo.GetCurrentGroup();

        //---------- 1. 覆盖层 Canvas ----------
        GameObject canvasGO = new GameObject(OverlayName, typeof(RectTransform));
        Undo.RegisterCreatedObjectUndo(canvasGO, "Create drawCard overlay");

        Canvas canvas = canvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        //要盖在剧情 UI 上面（主 Canvas 是 0）
        canvas.sortingOrder = 500;

        CanvasScaler scaler = canvasGO.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        //抽牌界面不接收 UI 点击（卡牌交互走 3D 射线，UI 只显示）
        GraphicRaycaster raycaster = canvasGO.AddComponent<GraphicRaycaster>();
        raycaster.enabled = false;

        CanvasGroup group = canvasGO.AddComponent<CanvasGroup>();
        group.alpha = 1f; //Editor 里先显示出来方便调；运行时 Awake 会归 0，只在抽牌时淡入
        group.interactable = false;
        group.blocksRaycasts = false;

        //---------- 2. 全屏画面（显示抽牌舞台的 RenderTexture）----------
        GameObject imageGO = new GameObject("StageImage", typeof(RectTransform));
        Undo.RegisterCreatedObjectUndo(imageGO, "Create stage image");
        imageGO.transform.SetParent(canvasGO.transform, false);

        RawImage screenImage = imageGO.AddComponent<RawImage>();
        screenImage.color = new Color(0.06f, 0.06f, 0.08f, 1f); //Editor 里给个深色底方便看字；运行时会恢复成白色并贴 RT
        screenImage.raycastTarget = false;
        RectTransform imageRect = screenImage.rectTransform;
        imageRect.anchorMin = Vector2.zero;
        imageRect.anchorMax = Vector2.one;
        imageRect.offsetMin = Vector2.zero;
        imageRect.offsetMax = Vector2.zero;

        //---------- 3. 文字 ----------
        //标题「抽 牌」
        TextMeshProUGUI title = CreateText(canvasGO.transform, "Title", "抽 牌", 96f, TextAlignmentOptions.Center, Color.white,
            new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -96f), new Vector2(1200f, 130f), 2f);

        //标题下红色斜条
        GameObject accentGO = new GameObject("Accent", typeof(RectTransform));
        Undo.RegisterCreatedObjectUndo(accentGO, "Create accent bar");
        accentGO.transform.SetParent(canvasGO.transform, false);
        Image accent = accentGO.AddComponent<Image>();
        accent.color = AccentColor;
        accent.raycastTarget = false;
        RectTransform accentRect = accent.rectTransform;
        accentRect.anchorMin = new Vector2(0.5f, 1f);
        accentRect.anchorMax = new Vector2(0.5f, 1f);
        accentRect.pivot = new Vector2(0.5f, 1f);
        accentRect.anchoredPosition = new Vector2(0f, -222f);
        accentRect.sizeDelta = new Vector2(300f, 10f);
        accentRect.localRotation = Quaternion.Euler(0f, 0f, -2f);

        //「DRAW × N」
        TextMeshProUGUI subtitle = CreateText(canvasGO.transform, "Subtitle", "DRAW × 1", 40f, TextAlignmentOptions.Center, AccentColor,
            new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -240f), new Vector2(800f, 60f), 0f);

        //底部结果（牌名）
        TextMeshProUGUI result = CreateText(canvasGO.transform, "result", "「纯洁 XI」", 52f, TextAlignmentOptions.Center, Color.white,
            new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 140f), new Vector2(1500f, 130f), 0f);

        //底部操作提示
        TextMeshProUGUI hint = CreateText(canvasGO.transform, "Hint", "移动鼠标 · 点击翻开", 38f, TextAlignmentOptions.Center,
            new Color(1f, 1f, 1f, 0.75f),
            new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 52f), new Vector2(1200f, 60f), 0f);

        //---------- 4. 找到（或创建）场景里的 drawCard 组件并挂引用 ----------
        drawCard card = FindDrawCard();
        if (card == null)
        {
            GameObject systemsRoot = FindRoot(scene, "gameObject");
            if (systemsRoot == null) systemsRoot = new GameObject("drawCardSystem");
            card = Undo.AddComponent<drawCard>(systemsRoot);
        }

        SerializedObject so = new SerializedObject(card);
        so.FindProperty("overlayCanvas").objectReferenceValue = canvas;
        so.FindProperty("overlayGroup").objectReferenceValue = group;
        so.FindProperty("screenImage").objectReferenceValue = screenImage;
        so.FindProperty("titleLabel").objectReferenceValue = title;
        so.FindProperty("resultLabel").objectReferenceValue = result;
        so.FindProperty("hintLabel").objectReferenceValue = hint;
        so.ApplyModifiedProperties();

        Selection.activeGameObject = canvasGO;

        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene))
        {
            Debug.LogWarning("drawCard: 场景保存失败，请检查是否处于播放模式或文件被占用。");
        }

        Undo.CollapseUndoOperations(undoGroup);
        Debug.Log("drawCard: 抽牌 UI 已生成到场景 " + OverlayName + "，并挂到 drawCard 上。现在可以自由调整这些 UI 了。");
    }

    [MenuItem("Tools/抽牌/删除场景抽牌 UI", false, 21)]
    public static void RemoveUI()
    {
        Scene scene = EnsureGameplayScene();
        if (!scene.IsValid()) return;

        GameObject existing = FindRoot(scene, OverlayName);
        if (existing == null)
        {
            EditorUtility.DisplayDialog("抽牌 UI", "场景里没有 " + OverlayName + "。", "好");
            return;
        }

        Undo.DestroyObjectImmediate(existing);

        drawCard card = FindDrawCard();
        if (card != null)
        {
            SerializedObject so = new SerializedObject(card);
            string[] props = { "overlayCanvas", "overlayGroup", "screenImage", "titleLabel", "resultLabel", "hintLabel" };
            for (int i = 0; i < props.Length; i++)
            {
                SerializedProperty prop = so.FindProperty(props[i]);
                if (prop != null) prop.objectReferenceValue = null;
            }
            so.ApplyModifiedProperties();
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("drawCard: 已删除场景里的抽牌 UI。drawCard 只使用场景里挂好的覆盖层，不会再运行时自动创建。");
    }

    //场景里已经有 drawCardOverlay 时，用这个菜单把 drawCard 组件挂到场景对象上，
    //并把覆盖层及其子对象（StageImage / Title / result / Hint）拖到对应引用上。
    //不会重建或改动任何 UI，只接线，适合在手动调过覆盖层布局之后使用。
    [MenuItem("Tools/抽牌/把 drawCard 挂到场景并接好引用", false, 22)]
    public static void AttachAndWire()
    {
        Scene scene = EnsureGameplayScene();
        if (!scene.IsValid()) return;

        GameObject overlay = FindRoot(scene, OverlayName);
        if (overlay == null)
        {
            Debug.LogError("drawCard: 场景里没有 " + OverlayName + "，先用 Tools/抽牌/把抽牌 UI 生成到场景。");
            return;
        }

        Canvas canvas = overlay.GetComponent<Canvas>();
        CanvasGroup group = overlay.GetComponent<CanvasGroup>();
        if (canvas == null)
        {
            Debug.LogError("drawCard: " + OverlayName + " 上没有 Canvas 组件。");
            return;
        }
        if (group == null) group = overlay.AddComponent<CanvasGroup>();

        RawImage screen = FindDescendantComponent<RawImage>(overlay.transform, "StageImage");
        TextMeshProUGUI title = FindDescendantComponent<TextMeshProUGUI>(overlay.transform, "Title");
        TextMeshProUGUI result = FindDescendantComponent<TextMeshProUGUI>(overlay.transform, "result");
        TextMeshProUGUI hint = FindDescendantComponent<TextMeshProUGUI>(overlay.transform, "Hint");

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("挂载 drawCard");
        int undoGroup = Undo.GetCurrentGroup();

        //组件本身：优先复用它，没有就挂到场景的 systems 根（gameObject）上
        drawCard card = FindDrawCard();
        if (card == null)
        {
            GameObject systemsRoot = FindRoot(scene, "gameObject");
            if (systemsRoot == null)
            {
                systemsRoot = new GameObject("drawCardSystem");
                Undo.RegisterCreatedObjectUndo(systemsRoot, "Create drawCard system");
                SceneManager.MoveGameObjectToScene(systemsRoot, scene);
            }
            card = Undo.AddComponent<drawCard>(systemsRoot);
        }

        //接线：只填引用，不碰 UI 的布局和文字
        SerializedObject so = new SerializedObject(card);
        SetObjectReference(so, "overlayCanvas", canvas);
        SetObjectReference(so, "overlayGroup", group);
        SetObjectReference(so, "screenImage", screen);
        SetObjectReference(so, "titleLabel", title);
        SetObjectReference(so, "resultLabel", result);
        SetObjectReference(so, "hintLabel", hint);
        so.ApplyModifiedProperties();

        //storyEngine 也指向同一个组件，Inspector 里能直接看到
        storyEngine engine = Object.FindAnyObjectByType<storyEngine>(FindObjectsInactive.Include);
        if (engine != null)
        {
            SerializedObject engineSO = new SerializedObject(engine);
            SetObjectReference(engineSO, "drawCard", card);
            engineSO.ApplyModifiedProperties();
        }

        Selection.activeGameObject = overlay;
        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene))
        {
            Debug.LogWarning("drawCard: 场景保存失败，请检查是否处于播放模式或文件被占用。");
        }

        Undo.CollapseUndoOperations(undoGroup);
        Debug.Log("drawCard: 已挂到场景对象上并接好引用（" + OverlayName +
                  " → StageImage/Title/result/Hint）。覆盖层的显隐和文字由 drawCard 运行时接管。");
    }

    //---------- 工具方法 ----------

    //保证当前打开的是 gameplay.unity；不是就先保存当前场景再打开
    private static Scene EnsureGameplayScene()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (scene.path == ScenePath) return scene;

        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
        {
            return default(Scene);
        }
        return EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
    }

    private static GameObject FindRoot(Scene scene, string name)
    {
        GameObject[] roots = scene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            if (roots[i] != null && roots[i].name == name) return roots[i];
        }
        return null;
    }

    private static drawCard FindDrawCard()
    {
        drawCard[] cards = Object.FindObjectsByType<drawCard>(FindObjectsInactive.Include);
        return cards.Length > 0 ? cards[0] : null;
    }

    private static TextMeshProUGUI CreateText(Transform parent, string name, string content, float size,
        TextAlignmentOptions align, Color color,
        Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 anchoredPos, Vector2 sizeDelta, float zRotation)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        Undo.RegisterCreatedObjectUndo(go, "Create " + name);
        go.transform.SetParent(parent, false);

        TextMeshProUGUI text = go.AddComponent<TextMeshProUGUI>();
        text.text = content;
        text.fontSize = size;
        text.alignment = align;
        text.color = color;
        text.raycastTarget = false;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.enableAutoSizing = true;
        text.fontSizeMin = size * 0.45f;
        text.fontSizeMax = size;

        TMP_FontAsset font = LoadFont();
        if (font != null) text.font = font;

        RectTransform rect = text.rectTransform;
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.pivot = pivot;
        rect.anchoredPosition = anchoredPos;
        rect.sizeDelta = sizeDelta;
        rect.localRotation = Quaternion.Euler(0f, 0f, zRotation);

        return text;
    }

    private static TMP_FontAsset LoadFont()
    {
        TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/Resources/Fonts/SourceHanSerifSC-Heavy SDF.asset");
        if (font != null) return font;
        font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/Resources/Fonts/OptionLabel SDF.asset");
        if (font != null) return font;
        return TMP_Settings.defaultFontAsset;
    }

    //给 SerializedObject 的一个对象引用字段赋值（字段不存在就跳过，避免改字段名后菜单直接报错）
    private static void SetObjectReference(SerializedObject so, string propertyName, Object value)
    {
        SerializedProperty prop = so.FindProperty(propertyName);
        if (prop == null)
        {
            Debug.LogWarning("drawCard: SerializedObject 上找不到字段 " + propertyName);
            return;
        }
        prop.objectReferenceValue = value;
    }

    //在层级下面按名字找组件（覆盖层在场景里可能是隐藏的，Transform 递归查找不受影响）
    private static T FindDescendantComponent<T>(Transform root, string childName) where T : Component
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

}
