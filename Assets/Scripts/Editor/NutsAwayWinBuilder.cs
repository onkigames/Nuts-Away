#if UNITY_EDITOR
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Builds the win screen (art in Assets/UI/NutsAway/Win, "Completed!" title animation from Bouncy Breaker in
/// Assets/UI/NutsAway/Win/Title) inside the Win panel's canvas group and wires WinPanel.
/// Layout = the 1126 x 2436 win mockup. Runs once automatically when the game scene is open, or again from:
/// Nuts Away / UI: Build Win Panel.
/// </summary>
[InitializeOnLoad]
public static class NutsAwayWinBuilder
{
    private const string Root = "Assets/UI/NutsAway";
    private const string WinArt = Root + "/Win";
    private const string TitlePrefab = WinArt + "/Title/BBreaker_Completed.prefab";
    private const string FontAssetPath = Root + "/Fonts/Mikado-Black SDF.asset";
    private const float TitleScale = 0.5f;
    private const float DimAlpha = 0.97f;   // linear color space: 0.9 still lets ~half the brightness through
    private const string DoneKey = "NutsAway.WinBuilder.v2";

    static NutsAwayWinBuilder()
    {
        EditorApplication.delayCall += TryAuto;
        // if the scripts were reloaded while playing, build as soon as play mode stops
        EditorApplication.playModeStateChanged += s =>
        {
            if (s == PlayModeStateChange.EnteredEditMode) EditorApplication.delayCall += TryAuto;
        };
    }

    private static void TryAuto()
    {
        if (EditorPrefs.GetBool(DoneKey, false)) return;
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (EditorApplication.isCompiling || EditorApplication.isUpdating) { EditorApplication.delayCall += TryAuto; return; }
        if (Object.FindFirstObjectByType<NutsAwayLevelLoader>() == null) { Debug.Log("[NutsAway] Win panel: open the game scene, then Nuts Away / UI: Build Win Panel"); return; }
        if (Build()) EditorPrefs.SetBool(DoneKey, true);
    }

    [MenuItem("Nuts Away/UI: Build Win Panel")]
    private static void Menu()
    {
        if (EditorApplication.isPlaying) { Debug.LogWarning("[NutsAway] Stop play mode first."); return; }
        if (Build()) EditorPrefs.SetBool(DoneKey, true);
    }

    private static bool Build()
    {
        if (!AssetDatabase.IsValidFolder(WinArt)) { Debug.LogWarning("[NutsAway] Missing " + WinArt); return false; }
        MakeSprites();

        var panelScript = Object.FindFirstObjectByType<WinPanel>(FindObjectsInactive.Include);
        if (panelScript == null) { Debug.LogWarning("[NutsAway] No WinPanel in the scene"); return false; }
        var so = new SerializedObject(panelScript);
        var groupProp = so.FindProperty("mainCanvasGroup");
        var group = groupProp != null ? groupProp.objectReferenceValue as CanvasGroup : null;
        if (group == null)
        {
            foreach (var t in Object.FindObjectsByType<RectTransform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (t.name == "Win" && t.GetComponent<CanvasGroup>() != null) { group = t.GetComponent<CanvasGroup>(); break; }
            if (group == null) { Debug.LogWarning("[NutsAway] Win canvas group not found"); return false; }
            groupProp.objectReferenceValue = group;
        }
        var win = (RectTransform)group.transform;
        for (int i = win.childCount - 1; i >= 0; i--) Object.DestroyImmediate(win.GetChild(i).gameObject);
        group.alpha = 0f;
        group.blocksRaycasts = false;
        group.interactable = false;

        // dim behind everything (Bouncy Breaker win background, a little see-through like the mockup)
        var dimRt = Rect("Dim", win, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var dim = dimRt.gameObject.AddComponent<Image>();
        dim.color = new Color(0.035f, 0.04f, 0.045f, DimAlpha);
        dim.raycastTarget = true;

        var panel = Rect("Panel", win, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        panel.gameObject.AddComponent<CanvasGroup>();

        // "Completed!" letters (Bouncy Breaker BBreaker_Completed: Animator plays the letter pop)
        var title = Rect("Title", panel, Half(), Half(), new Vector2(0f, 606f), new Vector2(980f, 260f));
        Animator titleAnimator = null;
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(TitlePrefab);
        if (prefab != null)
        {
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, title);
            var rt = (RectTransform)inst.transform;
            rt.anchorMin = rt.anchorMax = Half();
            rt.pivot = Half();
            rt.anchoredPosition = Vector2.zero;
            rt.localScale = Vector3.one * TitleScale;   // letters are @2x art (1566 px wide at 1) -> 783 px like the mockup
            foreach (var g in inst.GetComponentsInChildren<Graphic>(true)) g.raycastTarget = false;
            titleAnimator = inst.GetComponent<Animator>();
            if (titleAnimator != null) titleAnimator.updateMode = AnimatorUpdateMode.UnscaledTime;
        }
        else Debug.LogWarning("[NutsAway] Missing title prefab " + TitlePrefab);

        // reward: coin stack + amount
        var reward = Img("Reward", panel, Spr("reward_icon"), new Vector2(0f, 140f), new Vector2(475f, 475f));
        reward.raycastTarget = false;
        var amount = Img("Amount", reward.rectTransform, Spr("reward_15"), new Vector2(146f, -121f), new Vector2(162f, 162f));
        amount.raycastTarget = false;

        // buttons (frame = tap area, face = art), side by side like the mockup
        var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontAssetPath);
        var next = Framed("Next", panel, Spr("btn_level"), new Vector2(-270f, -585f));
        var label = new GameObject("Label", typeof(RectTransform)).GetComponent<RectTransform>();
        label.SetParent(next.transform, false);
        label.anchorMin = label.anchorMax = label.pivot = Half();
        label.anchoredPosition = new Vector2(0f, 8f);
        label.sizeDelta = new Vector2(420f, 150f);
        var text = label.gameObject.AddComponent<TextMeshProUGUI>();
        if (font != null) text.font = font;
        text.text = "Level 2";
        text.fontSize = 96f;
        text.enableAutoSizing = true;
        text.fontSizeMin = 40f;
        text.fontSizeMax = 96f;
        text.alignment = TextAlignmentOptions.Center;
        text.color = new Color(1f, 0.97f, 0.86f);
        text.raycastTarget = false;
        var mat = TextMaterial(font, "Win Level Text", new Color(0.09f, 0.3f, 0.02f));
        if (mat != null) text.fontSharedMaterial = mat;
        var doubleReward = Framed("DoubleReward", panel, Spr("btn_claim_2x"), new Vector2(270f, -585f));

        // wire
        void Set(string name, Object value)
        {
            var p = so.FindProperty(name);
            if (p != null) p.objectReferenceValue = value;
        }
        Set("nextButton", next);
        Set("doubleButton", doubleReward);
        Set("dim", dim);
        Set("panel", panel);
        Set("titleAnimator", titleAnimator);
        Set("coinSource", reward.rectTransform);
        Set("amountImage", amount);
        Set("nextLabel", text);
        Set("coinSprite", Spr("reward_icon"));
        foreach (var t in Object.FindObjectsByType<RectTransform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (t.name == "Level Bar" && t.GetComponentInParent<Canvas>(true) != null) { Set("coinTarget", t); break; }
        var dimAlphaProp = so.FindProperty("dimAlpha");
        if (dimAlphaProp != null) dimAlphaProp.floatValue = DimAlpha;
        var sprites = so.FindProperty("rewardSprites");
        if (sprites != null)
        {
            sprites.arraySize = 3;
            sprites.GetArrayElementAtIndex(0).objectReferenceValue = Spr("reward_15");
            sprites.GetArrayElementAtIndex(1).objectReferenceValue = Spr("reward_30");
            sprites.GetArrayElementAtIndex(2).objectReferenceValue = Spr("reward_75");
        }
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(panelScript);

        var scene = win.gameObject.scene;
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("[NutsAway] Win panel built in '" + win.name + "' and WinPanel wired.");
        return true;
    }

    // ------------------------------------------------------------------ helpers

    private static void MakeSprites()
    {
        foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { WinArt }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (!(AssetImporter.GetAtPath(path) is TextureImporter ti)) continue;
            if (ti.textureType == TextureImporterType.Sprite) continue;   // the title letters already come as sprites
            ti.textureType = TextureImporterType.Sprite;
            ti.spriteImportMode = SpriteImportMode.Single;
            ti.alphaIsTransparency = true;
            ti.mipmapEnabled = false;
            ti.maxTextureSize = 4096;
            ti.SaveAndReimport();
        }
    }

    private static Sprite Spr(string name)
    {
        string path = WinArt + "/" + name + ".png";
        var s = AssetDatabase.LoadAssetAtPath<Sprite>(path);
        if (s == null) Debug.LogWarning("[NutsAway] Missing sprite " + path);
        return s;
    }

    private static Vector2 Half() => new Vector2(0.5f, 0.5f);

    private static RectTransform Rect(string name, RectTransform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 pos, Vector2 size)
    {
        var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = Half();
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        return rt;
    }

    private static Image Img(string name, RectTransform parent, Sprite sprite, Vector2 pos, Vector2 size)
    {
        var rt = Rect(name, parent, Half(), Half(), pos, size);
        var img = rt.gameObject.AddComponent<Image>();
        img.sprite = sprite;
        img.preserveAspect = true;
        return img;
    }

    /// <summary>btn_frame_2 (Button, tap area) with the button art on top, same size (580 x 300 art, 0.966 = mockup).</summary>
    private static Button Framed(string name, RectTransform parent, Sprite face, Vector2 pos)
    {
        var frame = Img(name, parent, Spr("btn_frame_2"), pos, new Vector2(560f, 290f));
        var button = frame.gameObject.AddComponent<Button>();
        var faceRt = Rect("Face", frame.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var faceImg = faceRt.gameObject.AddComponent<Image>();
        faceImg.sprite = face;
        faceImg.preserveAspect = true;
        faceImg.raycastTarget = false;
        button.targetGraphic = faceImg;
        return button;
    }

    /// <summary>Cream text with a dark outline + soft drop shadow (same recipe as the level bar text).</summary>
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
        mat.SetFloat(ShaderUtilities.ID_OutlineWidth, 0.2f);
        mat.SetColor(ShaderUtilities.ID_UnderlayColor, new Color(outline.r * 0.6f, outline.g * 0.6f, outline.b * 0.6f, 0.9f));
        mat.SetFloat(ShaderUtilities.ID_UnderlayOffsetX, 0f);
        mat.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, -0.7f);
        mat.SetFloat(ShaderUtilities.ID_UnderlayDilate, 0.4f);
        mat.SetFloat(ShaderUtilities.ID_UnderlaySoftness, 0.05f);
        if (create) AssetDatabase.CreateAsset(mat, path);
        else EditorUtility.SetDirty(mat);
        return mat;
    }
}
#endif
