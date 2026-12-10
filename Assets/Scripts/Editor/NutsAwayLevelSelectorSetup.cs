#if UNITY_EDITOR
using System;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Image = UnityEngine.UI.Image;
using Button = UnityEngine.UI.Button;

// Imports Bouncy Breaker's level-cell prefab and recreates its selector layout in the game scene.
[InitializeOnLoad]
public static class NutsAwayLevelSelectorSetup
{
    private const string ScenePath = "Assets/Scenes/Spline.unity";
    private const string Folder = "Assets/UI/NutsAway/LevelSelector";
    private const string RootName = "NutsAway Level Selector";
    private static string DoneKey => "NutsAway.LevelSelector.v2." + Application.dataPath;

    static NutsAwayLevelSelectorSetup() => EditorApplication.delayCall += TryAuto;

    private static void TryAuto()
    {
        if (EditorPrefs.GetBool(DoneKey, false)) return;
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
        {
            EditorApplication.delayCall += TryAuto;
            return;
        }
        try { Install(); }
        catch (Exception error) { Debug.LogException(error); }
    }

    [MenuItem("Nuts Away/UI: Install Level Selector")]
    public static void Install()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        var scene = SceneManager.GetSceneByPath(ScenePath);
        if (!scene.isLoaded) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
        NutsAwayLevelLoader loader = null;
        NutsAwayUI gameplay = null;
        GameObject existing = null;
        foreach (var root in scene.GetRootGameObjects())
        {
            if (root.name == RootName) existing = root;
            if (loader == null) loader = root.GetComponentInChildren<NutsAwayLevelLoader>(true);
            if (gameplay == null) gameplay = root.GetComponentInChildren<NutsAwayUI>(true);
        }
        if (loader == null || gameplay == null) throw new InvalidOperationException("Nuts Away loader/UI missing in Spline scene.");
        var loaderData = new SerializedObject(loader);
        loaderData.FindProperty("maxLevels").intValue = 0; // All 26 authored layouts, including Rubber Duck V2.
        loaderData.ApplyModifiedPropertiesWithoutUndo();
        if (existing != null)
        {
            InstallSettingsButton(gameplay, existing.GetComponent<UI.LevelsPanel>());
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            EditorPrefs.SetBool(DoneKey, true);
            return;
        }

        var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/UI/NutsAway/Fonts/Mikado-Black SDF.asset");
        if (font == null) throw new InvalidOperationException("Mikado Black font is missing.");
        var cellPath = Folder + "/Level Cell.prefab";
        var cellRoot = PrefabUtility.LoadPrefabContents(cellPath);
        try
        {
            if (cellRoot.GetComponent<UI.LevelCellUI>() == null) throw new InvalidOperationException("Imported level-cell script is missing.");
            foreach (var label in cellRoot.GetComponentsInChildren<TMP_Text>(true))
            {
                var data = new SerializedObject(label);
                data.FindProperty("m_fontAsset").objectReferenceValue = font;
                data.FindProperty("m_sharedMaterial").objectReferenceValue = font.material;
                data.ApplyModifiedPropertiesWithoutUndo();
                label.raycastTarget = false;
            }
            foreach (var t in cellRoot.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 5;
            if (cellRoot.GetComponent<ButtonPressFx>() == null) cellRoot.AddComponent<ButtonPressFx>();
            PrefabUtility.SaveAsPrefabAsset(cellRoot, cellPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(cellRoot); }
        var cell = AssetDatabase.LoadAssetAtPath<GameObject>(cellPath).GetComponent<UI.LevelCellUI>();

        var rootObject = new GameObject(RootName, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        SceneManager.MoveGameObjectToScene(rootObject, scene);
        Undo.RegisterCreatedObjectUndo(rootObject, "Install Nuts Away level selector");
        var canvas = rootObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 200;
        var scaler = rootObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1126f, 2436f);
        scaler.matchWidthOrHeight = 0.5f;
        var controller = rootObject.AddComponent<UI.LevelsPanel>();
        var panel = Rect("Levels Panel", rootObject.transform);
        Stretch(panel);
        var background = panel.gameObject.AddComponent<Image>();
        background.color = new Color(0.05882353f, 0.05490196f, 0.09411765f, 0.99f);
        var group = panel.gameObject.AddComponent<CanvasGroup>();
        group.alpha = 0f;
        group.interactable = group.blocksRaycasts = false;

        var title = Label("Levels", panel, font, "Levels", 90f);
        title.anchorMin = title.anchorMax = new Vector2(0.5f, 1f);
        title.anchoredPosition = new Vector2(0f, -140f);
        title.sizeDelta = new Vector2(660.5867f, 153.6317f);

        var scrollRect = Rect("Scroll View", panel);
        Stretch(scrollRect);
        scrollRect.anchoredPosition = new Vector2(0f, 139.44238f);
        scrollRect.sizeDelta = new Vector2(-163.0151f, -993.0205f);
        var scroll = scrollRect.gameObject.AddComponent<ScrollRect>();
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        var viewport = Rect("Viewport", scrollRect);
        Stretch(viewport);
        viewport.gameObject.AddComponent<Image>().color = Color.clear;
        viewport.gameObject.AddComponent<RectMask2D>();
        var content = Rect("Content", viewport);
        content.anchorMin = new Vector2(0f, 1f);
        content.anchorMax = new Vector2(1f, 1f);
        content.pivot = new Vector2(0f, 1f);
        content.sizeDelta = Vector2.zero;
        var grid = content.gameObject.AddComponent<GridLayoutGroup>();
        grid.cellSize = new Vector2(140f, 140f);
        grid.spacing = Vector2.zero;
        grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        grid.constraintCount = 6;
        grid.childAlignment = TextAnchor.UpperCenter;
        var fitter = content.gameObject.AddComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        scroll.viewport = viewport;
        scroll.content = content;

        var continueButton = ArtButton("Continue", panel, "Continue", new Vector2(0f, -1032f));
        var restartButton = ArtButton("Restart", panel, "Restart", new Vector2(0f, -755f));
        UnityEventTools.AddPersistentListener(continueButton.onClick, controller.Close);
        UnityEventTools.AddPersistentListener(restartButton.onClick, controller.Restart);
        var controllerData = new SerializedObject(controller);
        controllerData.FindProperty("Panel").objectReferenceValue = group;
        controllerData.FindProperty("LevelCell").objectReferenceValue = cell;
        controllerData.FindProperty("LevelsParent").objectReferenceValue = content;
        controllerData.FindProperty("scrollView").objectReferenceValue = scroll;
        controllerData.FindProperty("loader").objectReferenceValue = loader;
        controllerData.ApplyModifiedPropertiesWithoutUndo();

        var gameplayData = new SerializedObject(gameplay);
        var levelBar = gameplayData.FindProperty("levelBar").objectReferenceValue as Image;
        if (levelBar == null) throw new InvalidOperationException("Gameplay level bar is missing.");
        Undo.RecordObject(levelBar.gameObject, "Enable level selection from level bar");
        levelBar.raycastTarget = true;
        var open = levelBar.GetComponent<Button>();
        if (open == null) open = Undo.AddComponent<Button>(levelBar.gameObject);
        open.targetGraphic = levelBar;
        UnityEventTools.AddPersistentListener(open.onClick, controller.Open);
        EditorUtility.SetDirty(open);
        EditorUtility.SetDirty(levelBar);
        InstallSettingsButton(gameplay, controller);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        EditorPrefs.SetBool(DoneKey, true);
        Directory.CreateDirectory(".codex");
        File.WriteAllText(".codex/level-selector-install.json", "{\"installed\":true,\"scene\":\"" + ScenePath + "\",\"source\":\"Bouncy Breaker\",\"entry\":\"Level Bar\",\"columns\":6,\"cell\":\"140x140\"}");
        Debug.Log("[NutsAway] Bouncy Breaker level selector installed. Click the level bar to choose levels 1–26.");
    }

    private static RectTransform Rect(string name, Transform parent)
    {
        var result = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        result.SetParent(parent, false);
        result.gameObject.layer = 5;
        return result;
    }

    private static void InstallSettingsButton(NutsAwayUI gameplay, UI.LevelsPanel controller)
    {
        var data = new SerializedObject(gameplay);
        var popup = data.FindProperty("settingsPopup").objectReferenceValue as RectTransform;
        var resume = data.FindProperty("resumeButton").objectReferenceValue as Button;
        var restart = data.FindProperty("restartLevelButton").objectReferenceValue as Button;
        if (popup == null || resume == null || restart == null || controller == null)
            throw new InvalidOperationException("Settings references are missing.");
        var levelsTransform = popup.Find("Levels");
        Button levels;
        if (levelsTransform == null)
        {
            levels = UnityEngine.Object.Instantiate(restart, popup);
            levels.name = "Levels";
            Undo.RegisterCreatedObjectUndo(levels.gameObject, "Add settings Levels button");
            // Reuse the settings frame; its old art contains a different action label.
            for (int i = levels.transform.childCount - 1; i >= 0; i--)
                UnityEngine.Object.DestroyImmediate(levels.transform.GetChild(i).gameObject);
            levels.onClick = new Button.ButtonClickedEvent();
            var label = Label("Label", (RectTransform)levels.transform,
                AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/UI/NutsAway/Fonts/Mikado-Black SDF.asset"), "Levels", 76f);
            Stretch(label);
            label.offsetMin = new Vector2(35f, 20f);
            label.offsetMax = new Vector2(-35f, -20f);
            var levelText = data.FindProperty("levelText").objectReferenceValue as TMP_Text;
            if (levelText != null) label.GetComponent<TMP_Text>().fontSharedMaterial = levelText.fontSharedMaterial;
        }
        else levels = levelsTransform.GetComponent<Button>();
        SetButtonRect(resume, -95f, 260f);
        SetButtonRect(restart, -355f, 230f);
        SetButtonRect(levels, -600f, 210f);
        data.FindProperty("levelsButton").objectReferenceValue = levels;
        data.FindProperty("levelsPanel").objectReferenceValue = controller;
        data.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(gameplay);

        // Settings is the entry point; remove the former level-bar shortcut.
        var bar = data.FindProperty("levelBar").objectReferenceValue as Image;
        var shortcut = bar != null ? bar.GetComponent<Button>() : null;
        if (shortcut != null)
        {
            for (int i = shortcut.onClick.GetPersistentEventCount() - 1; i >= 0; i--)
                if (shortcut.onClick.GetPersistentTarget(i) == controller && shortcut.onClick.GetPersistentMethodName(i) == "Open")
                    UnityEventTools.RemovePersistentListener(shortcut.onClick, i);
            EditorUtility.SetDirty(shortcut);
        }
        if (bar != null) { bar.raycastTarget = false; EditorUtility.SetDirty(bar); }
    }

    private static void SetButtonRect(Button button, float y, float height)
    {
        var rect = (RectTransform)button.transform;
        Undo.RecordObject(rect, "Arrange settings buttons");
        rect.anchoredPosition = new Vector2(0f, y);
        rect.sizeDelta = new Vector2(656f, height);
        EditorUtility.SetDirty(rect);
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.sizeDelta = Vector2.zero;
        rect.anchoredPosition = Vector2.zero;
    }

    private static RectTransform Label(string name, Transform parent, TMP_FontAsset font, string text, float size)
    {
        var rect = Rect(name, parent);
        var label = rect.gameObject.AddComponent<TextMeshProUGUI>();
        label.font = font;
        label.text = text;
        label.fontSize = size;
        label.alignment = TextAlignmentOptions.Center;
        label.color = Color.white;
        label.raycastTarget = false;
        return rect;
    }

    private static Button ArtButton(string name, Transform parent, string art, Vector2 position)
    {
        var rect = Rect(name, parent);
        rect.sizeDelta = new Vector2(500f, 252f);
        rect.anchoredPosition = position;
        var image = rect.gameObject.AddComponent<Image>();
        image.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(Folder + "/Art/" + art + ".png");
        image.preserveAspect = true;
        if (image.sprite == null) throw new InvalidOperationException("Imported selector button art missing: " + art);
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        rect.gameObject.AddComponent<ButtonPressFx>();
        return button;
    }
}
#endif
