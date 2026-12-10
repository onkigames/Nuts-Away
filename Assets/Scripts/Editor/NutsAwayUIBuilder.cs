#if UNITY_EDITOR
using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;

/// <summary>
/// Builds the gameplay UI from the art in Assets/UI/NutsAway (top bar, hard intro, settings popup) into the open
/// game scene and wires NutsAwayUI. Layout = the 1126 x 2436 mockups. Runs once automatically when the game scene
/// is open, or again from: Nuts Away / UI: Build Gameplay UI (rebuilds it).
/// </summary>
[InitializeOnLoad]
public static class NutsAwayUIBuilder
{
    private const string Root = "Assets/UI/NutsAway";
    private const string FontPath = "Assets/Resources/Fonts/Mikado-Black.ttf";
    private const string FontAssetPath = Root + "/Fonts/Mikado-Black SDF.asset";
    private const string CanvasName = "NutsAway UI";
    private const string DoneKey = "NutsAway.UIBuilder.v4";
    private static readonly Vector2 Reference = new Vector2(1126f, 2436f);

    private static TMP_FontAsset _font;

    static NutsAwayUIBuilder()
    {
        EditorApplication.delayCall += TryAuto;
        EditorApplication.playModeStateChanged += s =>
        {
            if (s == PlayModeStateChange.ExitingEditMode) EnsureWired();
        };
    }

    /// <summary>
    /// Before play: if the UI objects were moved (e.g. into another canvas) and NutsAwayUI got lost, put it back on
    /// the canvas that holds the Settings popup and wire everything by name, so the buttons keep working.
    /// </summary>
    [MenuItem("Nuts Away/UI: Rewire Buttons")]
    private static void EnsureWired()
    {
        if (Object.FindFirstObjectByType<NutsAwayLevelLoader>() == null) return;
        var ui = Object.FindFirstObjectByType<NutsAwayUI>(FindObjectsInactive.Include);
        if (ui == null)
        {
            Transform settings = null;
            foreach (var t in Object.FindObjectsByType<RectTransform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (t.name == "Settings" && t.Find("Popup") != null) { settings = t; break; }
            var canvas = settings != null ? settings.GetComponentInParent<Canvas>(true) : Object.FindFirstObjectByType<Canvas>();
            if (canvas == null) { Debug.LogWarning("[NutsAway] No canvas for NutsAwayUI"); return; }
            ui = canvas.rootCanvas.gameObject.AddComponent<NutsAwayUI>();
            Debug.Log("[NutsAway] NutsAwayUI was missing: added to '" + canvas.rootCanvas.name + "' and wired by name.");
        }
        ui.AutoBind();
        var so = new SerializedObject(ui);
        WireAssets(so, onlyEmpty: true);
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(ui);
        EditorSceneManager.MarkSceneDirty(ui.gameObject.scene);
    }

    private static void WireAssets(SerializedObject so, bool onlyEmpty)
    {
        void Set(string name, Object value)
        {
            var p = so.FindProperty(name);
            if (p != null && (!onlyEmpty || p.objectReferenceValue == null)) p.objectReferenceValue = value;
        }
        if (_font == null) _font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontAssetPath);
        if (!onlyEmpty || so.FindProperty("regular").FindPropertyRelative("levelBar").objectReferenceValue == null)
        {
            SkinProp(so, "regular", "Gameplay/level_bar", "Gameplay/btn_restart", "Gameplay/btn_pause", new Color(0.11f, 0.25f, 0.55f), Vector2.zero);
            SkinProp(so, "hard", "Gameplay/level_bar_hard", "Gameplay/btn_restart_hard", "Gameplay/btn_pause_hard", new Color(0.45f, 0.05f, 0.06f), new Vector2(0f, -16f));
            SkinProp(so, "superHard", "Gameplay/level_bar_super_hard", "Gameplay/btn_restart_super_hard", "Gameplay/btn_pause_super_hard", new Color(0.26f, 0.06f, 0.45f), new Vector2(0f, -16f));
        }
        Set("soundOn", Spr("Pause/btn_sound_on")); Set("soundOff", Spr("Pause/btn_sound_off"));
        Set("musicOn", Spr("Pause/btn_music_on")); Set("musicOff", Spr("Pause/btn_music_off"));
        Set("hapticsOn", Spr("Pause/btn_haptics_on")); Set("hapticsOff", Spr("Pause/btn_haptics_off"));
        Set("hardBack", Spr("Intro/hard_title_back")); Set("hardTitle", Spr("Intro/hard_title"));
        Set("superHardBack", Spr("Intro/super_hard_title_back")); Set("superHardTitle", Spr("Intro/super_hard_title"));
    }

    private static void TryAuto()
    {
        if (EditorPrefs.GetBool(DoneKey, false)) return;
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (EditorApplication.isCompiling || EditorApplication.isUpdating) { EditorApplication.delayCall += TryAuto; return; }
        if (Object.FindFirstObjectByType<NutsAwayLevelLoader>() == null) return;   // not the game scene
        if (Build()) EditorPrefs.SetBool(DoneKey, true);
    }

    [MenuItem("Nuts Away/UI: Build Gameplay UI")]
    private static void Menu()
    {
        if (EditorApplication.isPlaying) { Debug.LogWarning("[NutsAway] Stop play mode first."); return; }
        if (Build()) EditorPrefs.SetBool(DoneKey, true);
    }

    private static bool Build()
    {
        if (!AssetDatabase.IsValidFolder(Root)) { Debug.LogWarning("[NutsAway] Missing " + Root); return false; }
        MakeSprites();
        var font = MakeFont();
        _font = font;

        var old = GameObject.Find(CanvasName);
        if (old != null) Object.DestroyImmediate(old);
        foreach (var hud in Object.FindObjectsByType<NutsAwayHud>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            hud.enabled = false;   // the old IMGUI prototype HUD
            EditorUtility.SetDirty(hud);
        }
        EnsureEventSystem();
        // the old placeholder level bar (UI/Canvas/Gameplay/LevelBar, "New Text") is replaced by the new top bar
        foreach (var t in Object.FindObjectsByType<RectTransform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (t.name == "LevelBar" && t.parent != null && t.parent.name == "Gameplay" && t.gameObject.activeSelf)
            {
                t.gameObject.SetActive(false);
                EditorUtility.SetDirty(t.gameObject);
            }

        // canvas
        var canvasGo = new GameObject(CanvasName, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 5;
        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = Reference;
        scaler.matchWidthOrHeight = 0f;   // fit width (phones are taller than wide)
        var root = (RectTransform)canvasGo.transform;
        var ui = canvasGo.AddComponent<NutsAwayUI>();

        // ---------------------------------------------------------- top bar (positions from the mockup, top anchored)
        var top = Rect("Top Bar", root, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 420f));
        var restart = Framed("Restart", top, "Gameplay/btn_frame", Spr("Gameplay/btn_restart"), TopAnchor(141f), new Vector2(137f, 137f), new Vector2(141f - Reference.x * 0.5f, -209f));
        var levelBar = Img("Level Bar", top, Spr("Gameplay/level_bar"), TopAnchor(563f), new Vector2(359f, 234f), new Vector2(0f, -193f));
        var levelText = Text("Level Text", (RectTransform)levelBar.transform, font, "Level 1", 82f, new Vector2(330f, 110f), new Vector2(0f, -6f));
        var pause = Framed("Pause", top, "Gameplay/btn_frame", Spr("Gameplay/btn_pause"), TopAnchor(985f), new Vector2(137f, 137f), new Vector2(985f - Reference.x * 0.5f, -209f));
        levelBar.raycastTarget = false;

        // ---------------------------------------------------------- hard intro banner
        var intro = Group("Hard Intro", root, new Color(0f, 0f, 0f, 0.35f));
        var banner = Rect("Banner", (RectTransform)intro.transform, Half(), Half(), Half(), Vector2.zero, new Vector2(3000f, 408f) * 0.82f);
        var introBack = Img("Back", banner, Spr("Intro/hard_title_back"), Vector2.zero, Vector2.zero, Vector2.zero, stretch: true);
        var titleRect = Rect("Title", banner, Vector2.zero, Vector2.one, Half(), Vector2.zero, Vector2.zero);
        var introTitle = Img("Image", titleRect, Spr("Intro/hard_title"), Vector2.zero, Vector2.zero, Vector2.zero, stretch: true);
        introBack.raycastTarget = introTitle.raycastTarget = false;

        // ---------------------------------------------------------- settings popup (centre of the screen)
        var settings = Group("Settings", root, new Color(0.04f, 0.05f, 0.09f, 0.85f));
        var popup = Img("Popup", (RectTransform)settings.transform, Spr("Pause/pop_up_settings"), Half(), new Vector2(1040f, 1544f), new Vector2(0f, 0f));
        var popupRect = popup.rectTransform;
        var sound = Framed("Sound", popupRect, "Pause/btn_frame_1", Spr("Pause/btn_sound_on"), Half(), new Vector2(220f, 220f), new Vector2(-266f, 246f));
        var music = Framed("Music", popupRect, "Pause/btn_frame_1", Spr("Pause/btn_music_on"), Half(), new Vector2(220f, 220f), new Vector2(0f, 246f));
        var haptics = Framed("Haptics", popupRect, "Pause/btn_frame_1", Spr("Pause/btn_haptics_on"), Half(), new Vector2(220f, 220f), new Vector2(264f, 246f));
        var resume = Framed("Resume", popupRect, "Pause/btn_resume_frame", Spr("Pause/btn_resume"), Half(), new Vector2(656f, 316f), new Vector2(0f, -200f));
        var restartLevel = Framed("Restart", popupRect, "Pause/btn_quit_frame", Spr("Pause/btn_quit"), Half(), new Vector2(656f, 276f), new Vector2(0f, -510f));
        var close = Framed("Close", popupRect, "Pause/btn_x_frame", Spr("Pause/btn_x"), Half(), new Vector2(200f, 200f), new Vector2(414f, 604f));
        popup.raycastTarget = true;   // taps on the popup don't fall through

        // ---------------------------------------------------------- wire
        var so = new SerializedObject(ui);
        void Set(string name, Object value) => so.FindProperty(name).objectReferenceValue = value;
        Set("loader", Object.FindFirstObjectByType<NutsAwayLevelLoader>());
        Set("levelBar", levelBar); Set("levelText", levelText);
        Set("restartButton", restart.GetComponentInParent<Button>()); Set("restartImage", restart);
        Set("pauseButton", pause.GetComponentInParent<Button>()); Set("pauseImage", pause);
        SkinProp(so, "regular", "Gameplay/level_bar", "Gameplay/btn_restart", "Gameplay/btn_pause", new Color(0.11f, 0.25f, 0.55f), Vector2.zero);
        SkinProp(so, "hard", "Gameplay/level_bar_hard", "Gameplay/btn_restart_hard", "Gameplay/btn_pause_hard", new Color(0.45f, 0.05f, 0.06f), new Vector2(0f, -16f));
        SkinProp(so, "superHard", "Gameplay/level_bar_super_hard", "Gameplay/btn_restart_super_hard", "Gameplay/btn_pause_super_hard", new Color(0.26f, 0.06f, 0.45f), new Vector2(0f, -16f));
        var regularMat = so.FindProperty("regular").FindPropertyRelative("textMaterial").objectReferenceValue as Material;
        if (regularMat != null) levelText.fontSharedMaterial = regularMat;
        Set("settingsGroup", settings); Set("settingsPopup", popupRect);
        Set("closeButton", close.GetComponentInParent<Button>()); Set("resumeButton", resume.GetComponentInParent<Button>());
        Set("restartLevelButton", restartLevel.GetComponentInParent<Button>());
        Set("soundButton", sound.GetComponentInParent<Button>()); Set("musicButton", music.GetComponentInParent<Button>()); Set("hapticsButton", haptics.GetComponentInParent<Button>());
        Set("soundImage", sound); Set("musicImage", music); Set("hapticsImage", haptics);
        Set("soundOn", Spr("Pause/btn_sound_on")); Set("soundOff", Spr("Pause/btn_sound_off"));
        Set("musicOn", Spr("Pause/btn_music_on")); Set("musicOff", Spr("Pause/btn_music_off"));
        Set("hapticsOn", Spr("Pause/btn_haptics_on")); Set("hapticsOff", Spr("Pause/btn_haptics_off"));
        Set("introGroup", intro); Set("introBanner", banner); Set("introTitleRect", titleRect);
        Set("introBack", introBack); Set("introTitle", introTitle);
        Set("hardBack", Spr("Intro/hard_title_back")); Set("hardTitle", Spr("Intro/hard_title"));
        Set("superHardBack", Spr("Intro/super_hard_title_back")); Set("superHardTitle", Spr("Intro/super_hard_title"));
        so.ApplyModifiedPropertiesWithoutUndo();

        intro.gameObject.SetActive(false);
        settings.gameObject.SetActive(false);

        var scene = canvasGo.scene;
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("[NutsAway] Gameplay UI built in '" + scene.name + "' (" + CanvasName + "). Old IMGUI HUD disabled.");
        return true;
    }

    // ------------------------------------------------------------------ assets

    private static void MakeSprites()
    {
        foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { Root }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (!(AssetImporter.GetAtPath(path) is TextureImporter ti)) continue;
            if (ti.textureType == TextureImporterType.Sprite && ti.spriteImportMode == SpriteImportMode.Single && !ti.mipmapEnabled) continue;
            ti.textureType = TextureImporterType.Sprite;
            ti.spriteImportMode = SpriteImportMode.Single;
            ti.alphaIsTransparency = true;
            ti.mipmapEnabled = false;
            ti.maxTextureSize = 4096;
            ti.SaveAndReimport();
        }
    }

    private static TMP_FontAsset MakeFont()
    {
        var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontAssetPath);
        if (existing != null) return existing;
        var font = AssetDatabase.LoadAssetAtPath<Font>(FontPath);
        if (font == null) { Debug.LogWarning("[NutsAway] Missing font " + FontPath + " (TMP default font used)"); return null; }
        var asset = TMP_FontAsset.CreateFontAsset(font, 90, 9, GlyphRenderMode.SDFAA, 1024, 1024);
        asset.name = "Mikado-Black SDF";
        AssetDatabase.CreateAsset(asset, FontAssetPath);
        if (asset.atlasTextures != null && asset.atlasTextures.Length > 0 && asset.atlasTextures[0] != null)
        {
            asset.atlasTextures[0].name = "Mikado-Black SDF Atlas";
            AssetDatabase.AddObjectToAsset(asset.atlasTextures[0], asset);
        }
        if (asset.material != null)
        {
            asset.material.name = "Mikado-Black SDF Material";
            AssetDatabase.AddObjectToAsset(asset.material, asset);
        }
        AssetDatabase.SaveAssets();
        return asset;
    }

    /// <summary>White text with a dark outline and a soft drop shadow, like the mockup.</summary>
    private static Material TextMaterial(TMP_FontAsset font, string name, Color outline)
    {
        if (font == null || font.material == null) return null;
        string path = Root + "/Fonts/" + name + ".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        bool create = mat == null;
        if (create) mat = new Material(font.material);
        else mat.CopyPropertiesFromMaterial(font.material);
        mat.name = name;
        mat.EnableKeyword(ShaderUtilities.Keyword_Outline);
        mat.EnableKeyword(ShaderUtilities.Keyword_Underlay);
        mat.SetFloat(ShaderUtilities.ID_FaceDilate, 0.1f);
        mat.SetColor(ShaderUtilities.ID_OutlineColor, outline);
        mat.SetFloat(ShaderUtilities.ID_OutlineWidth, 0.17f);
        mat.SetColor(ShaderUtilities.ID_UnderlayColor, new Color(outline.r * 0.6f, outline.g * 0.6f, outline.b * 0.6f, 0.9f));
        mat.SetFloat(ShaderUtilities.ID_UnderlayOffsetX, 0f);
        mat.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, -0.65f);
        mat.SetFloat(ShaderUtilities.ID_UnderlayDilate, 0.35f);
        mat.SetFloat(ShaderUtilities.ID_UnderlaySoftness, 0.1f);
        if (create) AssetDatabase.CreateAsset(mat, path);
        else EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Sprite Spr(string relative)
    {
        string path = Root + "/" + relative + ".png";
        var s = AssetDatabase.LoadAssetAtPath<Sprite>(path);
        if (s == null) Debug.LogWarning("[NutsAway] Missing sprite " + path);
        return s;
    }

    private static void EnsureEventSystem()
    {
        if (Object.FindFirstObjectByType<EventSystem>() != null) return;
        var es = new GameObject("EventSystem", typeof(EventSystem));
#if ENABLE_INPUT_SYSTEM
        es.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
#else
        es.AddComponent<StandaloneInputModule>();
#endif
    }

    private static void SkinProp(SerializedObject so, string name, string bar, string restart, string pause, Color outline, Vector2 offset)
    {
        var p = so.FindProperty(name);
        p.FindPropertyRelative("textMaterial").objectReferenceValue = TextMaterial(_font, "Level Text " + name, outline);
        p.FindPropertyRelative("levelBar").objectReferenceValue = Spr(bar);
        p.FindPropertyRelative("restart").objectReferenceValue = Spr(restart);
        p.FindPropertyRelative("pause").objectReferenceValue = Spr(pause);
        p.FindPropertyRelative("textOutline").colorValue = outline;
        p.FindPropertyRelative("textOffset").vector2Value = offset;
    }

    // ------------------------------------------------------------------ building blocks

    private static Vector2 Half() => new Vector2(0.5f, 0.5f);
    private static Vector2 TopAnchor(float x) => new Vector2(0.5f, 1f);

    private static RectTransform Rect(string name, RectTransform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 pos, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = pivot;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        return rt;
    }

    private static Image Img(string name, RectTransform parent, Sprite sprite, Vector2 anchor, Vector2 size, Vector2 pos, bool stretch = false)
    {
        var rt = stretch
            ? Rect(name, parent, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero)
            : Rect(name, parent, anchor, anchor, new Vector2(0.5f, 0.5f), pos, size);
        var img = rt.gameObject.AddComponent<Image>();
        img.sprite = sprite;
        img.preserveAspect = !stretch;
        return img;
    }

    private static TextMeshProUGUI Text(string name, RectTransform parent, TMP_FontAsset font, string text, float size, Vector2 box, Vector2 pos)
    {
        var rt = Rect(name, parent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), pos, box);
        var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
        if (font != null) t.font = font;
        t.text = text;
        t.fontSize = size;
        t.enableAutoSizing = true;
        t.fontSizeMin = 30f;
        t.fontSizeMax = size;
        t.alignment = TextAlignmentOptions.Center;
        t.color = Color.white;
        t.raycastTarget = false;
        return t;
    }

    /// <summary>Frame image (with the Button, bigger tap area) and the button art on top, both the same size.</summary>
    private static Image Framed(string name, RectTransform parent, string frame, Sprite art, Vector2 anchor, Vector2 size, Vector2 pos)
    {
        var frameImg = Img(name, parent, Spr(frame), anchor, size, pos);
        var button = frameImg.gameObject.AddComponent<Button>();
        var artImg = Img("Art", frameImg.rectTransform, art, Vector2.zero, Vector2.zero, Vector2.zero, stretch: true);
        artImg.preserveAspect = true;
        artImg.raycastTarget = false;
        button.targetGraphic = artImg;
        return artImg;
    }

    /// <summary>Full-screen layer with a dim background that blocks taps.</summary>
    private static CanvasGroup Group(string name, RectTransform parent, Color dim)
    {
        var rt = Rect(name, parent, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        var img = rt.gameObject.AddComponent<Image>();
        img.color = dim;
        img.raycastTarget = true;
        var group = rt.gameObject.AddComponent<CanvasGroup>();
        group.alpha = 0f;
        group.blocksRaycasts = false;
        group.interactable = false;
        return group;
    }
}
#endif
