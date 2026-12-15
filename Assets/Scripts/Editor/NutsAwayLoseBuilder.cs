#if UNITY_EDITOR
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Builds the lose screen with the revive offer (art in Assets/UI/NutsAway/Lose and /Revive, "Level Failed!" letter
/// animation from Bouncy Breaker in Assets/UI/NutsAway/Lose/Title) inside the Lose panel's canvas group and wires
/// LosePanel. Layout = the 1126 x 2436 lose / revive mockups. Runs once automatically when the game scene is open,
/// or again from: Nuts Away / UI: Build Lose Panel.
/// </summary>
[InitializeOnLoad]
public static class NutsAwayLoseBuilder
{
    private const string Root = "Assets/UI/NutsAway";
    private const string LoseArt = Root + "/Lose";
    private const string ReviveArt = Root + "/Revive";
    private const string TitlePrefab = LoseArt + "/Title/BBreaker_LevelFailed.prefab";
    private const string FontAssetPath = Root + "/Fonts/Mikado-Black SDF.asset";
    private const float TitleScale = 0.476f;   // @2x letters, 1681 px wide at 1 -> 800 px like the mockup
    private const float DimAlpha = 0.99f;
    private const string DoneKey = "NutsAway.LoseBuilder.v1";

    static NutsAwayLoseBuilder()
    {
        EditorApplication.delayCall += TryAuto;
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
        if (Object.FindFirstObjectByType<NutsAwayLevelLoader>() == null) return;   // not the game scene
        if (Build()) EditorPrefs.SetBool(DoneKey, true);
    }

    [MenuItem("Nuts Away/UI: Build Lose Panel")]
    private static void Menu()
    {
        if (EditorApplication.isPlaying) { Debug.LogWarning("[NutsAway] Stop play mode first."); return; }
        if (Build()) EditorPrefs.SetBool(DoneKey, true);
    }

    private static bool Build()
    {
        if (!AssetDatabase.IsValidFolder(LoseArt) || !AssetDatabase.IsValidFolder(ReviveArt))
        {
            Debug.LogWarning("[NutsAway] Missing " + LoseArt + " or " + ReviveArt);
            return false;
        }
        MakeSprites(LoseArt);
        MakeSprites(ReviveArt);

        var panelScript = Object.FindFirstObjectByType<LosePanel>(FindObjectsInactive.Include);
        if (panelScript == null) { Debug.LogWarning("[NutsAway] No LosePanel in the scene"); return false; }
        var so = new SerializedObject(panelScript);
        var groupProp = so.FindProperty("mainCanvasGroup");
        var group = groupProp != null ? groupProp.objectReferenceValue as CanvasGroup : null;
        if (group == null)
        {
            foreach (var t in Object.FindObjectsByType<RectTransform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (t.name == "Lose" && t.GetComponent<CanvasGroup>() != null) { group = t.GetComponent<CanvasGroup>(); break; }
            if (group == null) { Debug.LogWarning("[NutsAway] Lose canvas group not found"); return false; }
            if (groupProp != null) groupProp.objectReferenceValue = group;
        }
        var lose = (RectTransform)group.transform;
        for (int i = lose.childCount - 1; i >= 0; i--) Object.DestroyImmediate(lose.GetChild(i).gameObject);
        group.alpha = 0f;
        group.blocksRaycasts = false;
        group.interactable = false;

        var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontAssetPath);
        var dimRt = Rect("Dim", lose, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var dim = dimRt.gameObject.AddComponent<Image>();
        dim.color = new Color(0.035f, 0.04f, 0.045f, DimAlpha);
        dim.raycastTarget = true;
        var panel = Rect("Panel", lose, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

        // ------------------------------------------------ revive offer ("Out Of Space!")
        var revive = Rect("Revive", panel, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var reviveTitle = Text("Title", revive, font, "Out Of Space!", 150f, new Vector2(1060f, 200f), new Vector2(-10f, 696f),
            new Color(1f, 0.97f, 0.86f), TextMaterial(font, "Revive Title Text", new Color(0.78f, 0.06f, 0.08f), 0.24f));
        var playOn = Framed("Play On", revive, Spr(ReviveArt, "btn_play_on_frame"), Spr(ReviveArt, "btn_play_on"),
            Half(), new Vector2(0f, -600f), new Vector2(786f, 329f));
        var price = Text("Price", (RectTransform)playOn.transform, font, "800", 110f, new Vector2(230f, 140f), new Vector2(218f, 12f),
            new Color(1f, 0.97f, 0.86f), TextMaterial(font, "Win Level Text", new Color(0.09f, 0.3f, 0.02f), 0.2f));
        price.alignment = TextAlignmentOptions.Left;

        // coin bar, top left (balance + "+")
        var bar = Img("Coin Bar", revive, Spr(ReviveArt, "coin_bar"), new Vector2(0f, 1f), new Vector2(204f, -202f), new Vector2(320f, 176f));
        bar.raycastTarget = false;
        var amount = Text("Amount", bar.rectTransform, font, "0", 64f, new Vector2(170f, 90f), new Vector2(48f, -1f),
            new Color(0.16f, 0.2f, 0.52f), null);
        var coin = Img("Coin", bar.rectTransform, Spr(ReviveArt, "coin_icon"), Half(), new Vector2(-91f, -1f), new Vector2(118f, 118f));
        coin.raycastTarget = false;
        var plusImg = Img("Plus", bar.rectTransform, Spr(ReviveArt, "btn_plus"), Half(), new Vector2(-57f, -38f), new Vector2(110f, 110f));
        var plus = plusImg.gameObject.AddComponent<Button>();
        plus.targetGraphic = plusImg;

        // ------------------------------------------------ failed ("Level Failed!")
        var failed = Rect("Failed", panel, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var failedTitle = Rect("Title", failed, Half(), Half(), new Vector2(0f, 697f), new Vector2(980f, 260f));
        Animator failedAnimator = null;
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(TitlePrefab);
        if (prefab != null)
        {
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, failedTitle);
            var rt = (RectTransform)inst.transform;
            rt.anchorMin = rt.anchorMax = Half();
            rt.pivot = Half();
            rt.anchoredPosition = Vector2.zero;
            rt.localScale = Vector3.one * TitleScale;
            foreach (var g in inst.GetComponentsInChildren<Graphic>(true)) g.raycastTarget = false;
            failedAnimator = inst.GetComponent<Animator>();
            if (failedAnimator != null) failedAnimator.updateMode = AnimatorUpdateMode.UnscaledTime;
        }
        else Debug.LogWarning("[NutsAway] Missing title prefab " + TitlePrefab);
        var heart = Img("Heart", failed, Spr(LoseArt, "icon_broken_heart"), Half(), new Vector2(0f, 64f), new Vector2(575f, 575f));
        heart.raycastTarget = false;
        var tryAgain = Framed("Try Again", failed, Spr(LoseArt, "btn_try_again_frame"), Spr(LoseArt, "btn_try_again"),
            Half(), new Vector2(0f, -585f), new Vector2(692f, 292f));

        // ------------------------------------------------ X (both views), top right
        var close = Framed("Close", panel, Spr(LoseArt, "btn_x_frame"), Spr(LoseArt, "btn_x"),
            new Vector2(0.5f, 1f), new Vector2(411f, -258f), new Vector2(230f, 230f));

        // ------------------------------------------------ wire
        void Set(string name, Object value)
        {
            var p = so.FindProperty(name);
            if (p != null) p.objectReferenceValue = value;
        }
        Set("restartButton", tryAgain);
        Set("playOnButton", playOn);
        Set("closeButton", close);
        Set("plusButton", plus);
        Set("dim", dim);
        Set("reviveView", revive);
        Set("failedView", failed);
        Set("reviveTitle", reviveTitle.rectTransform);
        Set("failedTitle", failedTitle);
        Set("failedTitleAnimator", failedAnimator);
        Set("heart", heart.rectTransform);
        Set("coinBar", bar.rectTransform);
        Set("coinText", amount);
        Set("priceText", price);
        var dimAlphaProp = so.FindProperty("dimAlpha");
        if (dimAlphaProp != null) dimAlphaProp.floatValue = DimAlpha;
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(panelScript);
        NutsAwayFeatureBuilder.BuildRevive(panelScript);   // Out Of Space title animation, slot +1, slots over the dim

        var scene = lose.gameObject.scene;
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("[NutsAway] Lose / revive panel built in '" + lose.name + "' and LosePanel wired.");
        return true;
    }

    // ------------------------------------------------------------------ helpers

    private static void MakeSprites(string folder)
    {
        foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { folder }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (!(AssetImporter.GetAtPath(path) is TextureImporter ti)) continue;
            if (ti.textureType == TextureImporterType.Sprite) continue;
            ti.textureType = TextureImporterType.Sprite;
            ti.spriteImportMode = SpriteImportMode.Single;
            ti.alphaIsTransparency = true;
            ti.mipmapEnabled = false;
            ti.maxTextureSize = 4096;
            ti.SaveAndReimport();
        }
    }

    private static Sprite Spr(string folder, string name)
    {
        string path = folder + "/" + name + ".png";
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

    private static Image Img(string name, RectTransform parent, Sprite sprite, Vector2 anchor, Vector2 pos, Vector2 size)
    {
        var rt = Rect(name, parent, anchor, anchor, pos, size);
        var img = rt.gameObject.AddComponent<Image>();
        img.sprite = sprite;
        img.preserveAspect = true;
        return img;
    }

    /// <summary>Frame (Button, tap area) with the button art on top, same size.</summary>
    private static Button Framed(string name, RectTransform parent, Sprite frame, Sprite face, Vector2 anchor, Vector2 pos, Vector2 size)
    {
        var frameImg = Img(name, parent, frame, anchor, pos, size);
        var button = frameImg.gameObject.AddComponent<Button>();
        var faceRt = Rect("Face", frameImg.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var faceImg = faceRt.gameObject.AddComponent<Image>();
        faceImg.sprite = face;
        faceImg.preserveAspect = true;
        faceImg.raycastTarget = false;
        button.targetGraphic = faceImg;
        return button;
    }

    private static TextMeshProUGUI Text(string name, RectTransform parent, TMP_FontAsset font, string text, float size,
        Vector2 box, Vector2 pos, Color color, Material material)
    {
        var rt = Rect(name, parent, Half(), Half(), pos, box);
        var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
        if (font != null) t.font = font;
        t.text = text;
        t.fontSize = size;
        t.enableAutoSizing = true;
        t.fontSizeMin = 30f;
        t.fontSizeMax = size;
        t.alignment = TextAlignmentOptions.Center;
        t.color = color;
        t.raycastTarget = false;
        if (material != null) t.fontSharedMaterial = material;
        return t;
    }

    /// <summary>Text face with a thick outline + soft drop shadow (same recipe as the level bar text).</summary>
    private static Material TextMaterial(TMP_FontAsset font, string name, Color outline, float width)
    {
        if (font == null || font.material == null) return null;
        string path = Root + "/Fonts/" + name + ".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        bool create = mat == null;
        if (!create) return mat;   // keep an existing (maybe hand-tuned) preset
        mat = new Material(font.material) { name = name };
        mat.EnableKeyword(ShaderUtilities.Keyword_Outline);
        mat.EnableKeyword(ShaderUtilities.Keyword_Underlay);
        mat.SetFloat(ShaderUtilities.ID_FaceDilate, 0.1f);
        mat.SetColor(ShaderUtilities.ID_OutlineColor, outline);
        mat.SetFloat(ShaderUtilities.ID_OutlineWidth, width);
        mat.SetColor(ShaderUtilities.ID_UnderlayColor, new Color(outline.r * 0.55f, outline.g * 0.55f, outline.b * 0.55f, 0.95f));
        mat.SetFloat(ShaderUtilities.ID_UnderlayOffsetX, 0f);
        mat.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, -0.7f);
        mat.SetFloat(ShaderUtilities.ID_UnderlayDilate, 0.4f);
        mat.SetFloat(ShaderUtilities.ID_UnderlaySoftness, 0.05f);
        AssetDatabase.CreateAsset(mat, path);
        return mat;
    }
}
#endif
