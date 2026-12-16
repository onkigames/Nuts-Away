#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using SDK;
using SDK.Firebase;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Builds Assets/Scenes/Init.unity (SDK init + loading screen) and puts it first in Build Settings,
/// before the game scene. Runs once automatically, or again from Nuts Away / Scenes: Build Init Scene.
/// The open scene is not touched: Init is created as an additive scene, saved and closed.
/// </summary>
[InitializeOnLoad]
public static class NutsAwayInitSceneBuilder
{
    private const string ScenePath = "Assets/Scenes/Init.unity";
    private const string GameScenePath = "Assets/Scenes/Spline.unity";
    private const string SettingsPath = "Assets/Resources/SDKSettings.asset";
    private const string BgPath = "Assets/Scripts/Materials/loading bg.png";
    private const string FontPath = "Assets/UI/NutsAway/Fonts/Mikado-Black SDF.asset";
    private const string TextMaterialPath = "Assets/UI/NutsAway/Fonts/Level Text regular.mat";
    private const string DoneKey = "NutsAway.InitScene.v1";
    private static readonly Color BackColor = new Color(0.32f, 0.36f, 0.95f, 1f);

    static NutsAwayInitSceneBuilder()
    {
        EditorApplication.delayCall += TryAuto;
    }

    private static void TryAuto()
    {
        if (EditorPrefs.GetBool(DoneKey, false)) return;
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (EditorApplication.isCompiling || EditorApplication.isUpdating) { EditorApplication.delayCall += TryAuto; return; }
        if (Build()) EditorPrefs.SetBool(DoneKey, true);
    }

    [MenuItem("Nuts Away/Scenes: Build Init Scene")]
    private static void Menu()
    {
        if (EditorApplication.isPlaying) { Debug.LogWarning("[NutsAway] Stop play mode first."); return; }
        if (Build()) EditorPrefs.SetBool(DoneKey, true);
    }

    private static bool Build()
    {
        if (SceneManager.GetSceneByPath(ScenePath).isLoaded)
        {
            Debug.LogWarning("[NutsAway] Close Init.unity before rebuilding it.");
            return false;
        }

        var settings = AssetDatabase.LoadAssetAtPath<SDKSettings>(SettingsPath);
        if (settings == null) Debug.LogWarning("[NutsAway] Missing " + SettingsPath + " (InitializationManager will load it from Resources)");

        var previousActive = SceneManager.GetActiveScene();
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        SceneManager.SetActiveScene(scene);

        // camera: same colour as the loading screen, nothing else to draw
        var camGo = new GameObject("Main Camera");
        camGo.tag = "MainCamera";
        var cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = BackColor;
        cam.cullingMask = 0;
        cam.orthographic = true;
        camGo.AddComponent<AudioListener>();

        // SDKs (each on its own object, as the runtime bootstrap does; they move to DontDestroyOnLoad)
        new GameObject("FirebaseManager").AddComponent<FirebaseManager>();
        new GameObject("SdkAnalytics").AddComponent<SdkAnalytics>();
        var init = new GameObject("SDK Initialization").AddComponent<InitializationManager>();
        var so = new SerializedObject(init);
        so.FindProperty("Settings").objectReferenceValue = settings;
        so.FindProperty("IsInInitScene").boolValue = true;
        so.ApplyModifiedPropertiesWithoutUndo();

        // loading screen
        var label = BuildLoadingCanvas();

        var loader = new GameObject("Init Scene Loader").AddComponent<NutsAwayInitScene>();
        var lso = new SerializedObject(loader);
        lso.FindProperty("label").objectReferenceValue = label;
        lso.FindProperty("gameScene").stringValue = Path.GetFileNameWithoutExtension(GameScenePath);
        lso.ApplyModifiedPropertiesWithoutUndo();

        Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
        bool saved = EditorSceneManager.SaveScene(scene, ScenePath);
        if (previousActive.IsValid() && previousActive.isLoaded) SceneManager.SetActiveScene(previousActive);
        EditorSceneManager.CloseScene(scene, true);
        if (!saved) { Debug.LogError("[NutsAway] Could not save " + ScenePath); return false; }

        AddToBuildSettings();
        Debug.Log("[NutsAway] Init scene built: " + ScenePath + " (first in Build Settings)");
        return true;
    }

    private static TMP_Text BuildLoadingCanvas()
    {
        var canvasGo = new GameObject("Canvas", typeof(RectTransform));
        var canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1125f, 2436f);
        scaler.matchWidthOrHeight = 0.5f;
        var root = (RectTransform)canvasGo.transform;

        var back = new GameObject("Back", typeof(RectTransform)).GetComponent<RectTransform>();
        back.SetParent(root, false);
        Stretch(back);
        var backImg = back.gameObject.AddComponent<Image>();
        backImg.color = BackColor;
        backImg.raycastTarget = false;

        var bgSprite = AssetDatabase.LoadAssetAtPath<Sprite>(BgPath);
        if (bgSprite == null) Debug.LogWarning("[NutsAway] Missing sprite " + BgPath);
        var bg = new GameObject("Bg", typeof(RectTransform)).GetComponent<RectTransform>();
        bg.SetParent(root, false);
        Stretch(bg);
        var bgImg = bg.gameObject.AddComponent<Image>();
        bgImg.sprite = bgSprite;
        bgImg.raycastTarget = false;
        var fit = bg.gameObject.AddComponent<AspectRatioFitter>();
        fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
        fit.aspectRatio = bgSprite != null ? bgSprite.rect.width / bgSprite.rect.height : 0.8f;

        // same label as the game's Loading Panel, so the hand-over doesn't jump
        var labelRt = new GameObject("Label", typeof(RectTransform)).GetComponent<RectTransform>();
        labelRt.SetParent(root, false);
        labelRt.anchorMin = labelRt.anchorMax = new Vector2(0.5f, 0.5f);
        labelRt.pivot = new Vector2(0.5f, 0.5f);
        labelRt.anchoredPosition = Vector2.zero;
        labelRt.sizeDelta = new Vector2(700f, 160f);
        var label = labelRt.gameObject.AddComponent<TextMeshProUGUI>();
        var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
        if (font != null) label.font = font;
        var mat = AssetDatabase.LoadAssetAtPath<Material>(TextMaterialPath);
        if (mat != null) label.fontSharedMaterial = mat;
        label.text = "Loading";
        label.fontSize = 96f;
        label.alignment = TextAlignmentOptions.Left;
        label.margin = new Vector4(170f, 0f, 0f, 0f);
        label.color = new Color(1f, 0.97f, 0.86f);
        label.raycastTarget = false;
        return label;
    }

    private static void AddToBuildSettings()
    {
        var list = new List<EditorBuildSettingsScene> { new EditorBuildSettingsScene(ScenePath, true) };
        bool hasGame = false;
        foreach (var s in EditorBuildSettings.scenes)
        {
            if (s.path == ScenePath) continue;
            if (s.path == GameScenePath) hasGame = true;
            list.Add(s);
        }
        if (!hasGame) list.Add(new EditorBuildSettingsScene(GameScenePath, true));
        EditorBuildSettings.scenes = list.ToArray();
    }

    private static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = Vector2.zero;
    }
}
#endif
