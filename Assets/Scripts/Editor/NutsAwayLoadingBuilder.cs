#if UNITY_EDITOR
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Builds the loading panel on top of every UI (own sorting order): "loading bg" covering the screen and a
/// "Loading..." label, wired to NutsAwayLoadingPanel. Runs once in the game scene, or again from
/// Nuts Away / UI: Build Loading Panel.
/// </summary>
[InitializeOnLoad]
public static class NutsAwayLoadingBuilder
{
    private const string BgPath = "Assets/Scripts/Materials/loading bg.png";
    private const string FontPath = "Assets/UI/NutsAway/Fonts/Mikado-Black SDF.asset";
    private const string TextMaterialPath = "Assets/UI/NutsAway/Fonts/Level Text regular.mat";
    private const int SortingOrder = 500;
    private const string DoneKey = "NutsAway.LoadingBuilder.v1";

    static NutsAwayLoadingBuilder()
    {
        EditorApplication.delayCall += TryAuto;
        EditorApplication.playModeStateChanged += s => { if (s == PlayModeStateChange.EnteredEditMode) EditorApplication.delayCall += TryAuto; };
    }

    private static void TryAuto()
    {
        if (EditorPrefs.GetBool(DoneKey, false)) return;
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (EditorApplication.isCompiling || EditorApplication.isUpdating) { EditorApplication.delayCall += TryAuto; return; }
        if (Object.FindFirstObjectByType<NutsAwayLevelLoader>() == null) return;   // not the game scene
        if (Build()) EditorPrefs.SetBool(DoneKey, true);
    }

    [MenuItem("Nuts Away/UI: Build Loading Panel")]
    private static void Menu()
    {
        if (EditorApplication.isPlaying) { Debug.LogWarning("[NutsAway] Stop play mode first."); return; }
        if (Build()) EditorPrefs.SetBool(DoneKey, true);
    }

    private static bool Build()
    {
        var lose = Object.FindFirstObjectByType<LosePanel>(FindObjectsInactive.Include);
        Canvas canvas = lose != null ? lose.GetComponentInParent<Canvas>(true) : null;
        if (canvas == null)
            foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (c.isRootCanvas && c.name == "Canvas") { canvas = c; break; }
        if (canvas == null) { Debug.LogWarning("[NutsAway] No game canvas for the loading panel"); return false; }
        var parent = (RectTransform)canvas.rootCanvas.transform;

        if (AssetImporter.GetAtPath(BgPath) is TextureImporter ti && ti.textureType != TextureImporterType.Sprite)
        {
            ti.textureType = TextureImporterType.Sprite;
            ti.spriteImportMode = SpriteImportMode.Single;
            ti.SaveAndReimport();
        }
        var bgSprite = AssetDatabase.LoadAssetAtPath<Sprite>(BgPath);
        if (bgSprite == null) Debug.LogWarning("[NutsAway] Missing " + BgPath);

        var old = parent.Find("Loading Panel");
        if (old != null) Object.DestroyImmediate(old.gameObject);

        var root = new GameObject("Loading Panel", typeof(RectTransform)).GetComponent<RectTransform>();
        root.SetParent(parent, false);
        Stretch(root);
        root.SetAsLastSibling();
        var sub = root.gameObject.AddComponent<Canvas>();
        sub.overrideSorting = true;
        sub.sortingOrder = SortingOrder;   // over the game UI and the level selector
        root.gameObject.AddComponent<GraphicRaycaster>();
        var group = root.gameObject.AddComponent<CanvasGroup>();

        // solid backing (in case the bg aspect leaves a gap) + the bg covering the screen
        var back = new GameObject("Back", typeof(RectTransform)).GetComponent<RectTransform>();
        back.SetParent(root, false);
        Stretch(back);
        var backImg = back.gameObject.AddComponent<Image>();
        backImg.color = new Color(0.32f, 0.36f, 0.95f, 1f);

        var bg = new GameObject("Bg", typeof(RectTransform)).GetComponent<RectTransform>();
        bg.SetParent(root, false);
        Stretch(bg);
        var bgImg = bg.gameObject.AddComponent<Image>();
        bgImg.sprite = bgSprite;
        bgImg.raycastTarget = false;
        var fit = bg.gameObject.AddComponent<AspectRatioFitter>();
        fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
        fit.aspectRatio = bgSprite != null ? bgSprite.rect.width / bgSprite.rect.height : 0.8f;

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
        label.alignment = TextAlignmentOptions.Left;   // the dots don't shift the word
        label.margin = new Vector4(170f, 0f, 0f, 0f);
        label.color = new Color(1f, 0.97f, 0.86f);
        label.raycastTarget = false;

        var panel = root.gameObject.AddComponent<NutsAwayLoadingPanel>();
        var so = new SerializedObject(panel);
        so.FindProperty("group").objectReferenceValue = group;
        so.FindProperty("label").objectReferenceValue = label;
        so.ApplyModifiedPropertiesWithoutUndo();

        var scene = root.gameObject.scene;
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("[NutsAway] Loading panel built on '" + parent.name + "'.");
        return true;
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
