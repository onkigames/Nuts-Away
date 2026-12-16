#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Builds Canvas/Tutorial in the game scene: its own sorting layer over the game UI, a full-screen "Dim"
/// (RawImage, the nut-shaped hole is cut at runtime) and the "Hand" image, wired to NutsAwayTutorial.
/// Everything can then be edited by hand. Runs once, or again from Nuts Away / UI: Build Tutorial.
/// </summary>
[InitializeOnLoad]
public static class NutsAwayTutorialBuilder
{
    private const string HandUpPath = "Assets/Resources/Tutorial/Tutorial_Hand_01.png";
    private const string HandDownPath = "Assets/Resources/Tutorial/Tutorial_Hand_02.png";
    private const string RipplePath = "Assets/Resources/Tutorial/Tutorial_Ripple.png";
    private const string DoneKey = "NutsAway.TutorialBuilder.v1";

    static NutsAwayTutorialBuilder()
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

    [MenuItem("Nuts Away/UI: Build Tutorial")]
    private static void Menu()
    {
        if (EditorApplication.isPlaying) { Debug.LogWarning("[NutsAway] Stop play mode first."); return; }
        if (Build()) EditorPrefs.SetBool(DoneKey, true);
    }

    private static bool Build()
    {
        var loader = Object.FindFirstObjectByType<NutsAwayLevelLoader>();
        if (loader == null) { Debug.LogWarning("[NutsAway] Open the game scene first."); return false; }
        var scene = loader.gameObject.scene;

        Canvas canvas = null;
        foreach (var go in scene.GetRootGameObjects())
        {
            var c = go.GetComponent<Canvas>();
            if (c != null && c.isRootCanvas && go.name == "Canvas") { canvas = c; break; }
        }
        if (canvas == null)
            foreach (var go in scene.GetRootGameObjects())
            {
                var c = go.GetComponentInChildren<Canvas>(true);
                if (c != null && c.renderMode == RenderMode.ScreenSpaceOverlay) { canvas = c.rootCanvas; break; }
            }
        if (canvas == null) { Debug.LogWarning("[NutsAway] No UI canvas in the game scene"); return false; }

        var upSprite = ImportSprite(HandUpPath);
        var downSprite = ImportSprite(HandDownPath);
        var rippleSprite = ImportSprite(RipplePath);

        var parent = (RectTransform)canvas.transform;
        var old = parent.Find("Tutorial");
        if (old != null) Object.DestroyImmediate(old.gameObject);

        var root = NewRect("Tutorial", parent);
        Stretch(root);
        root.SetAsLastSibling();
        var sub = root.gameObject.AddComponent<Canvas>();
        sub.overrideSorting = true;
        sub.sortingOrder = 100;   // over the game UI, under the loading panel (500)

        var dimRt = NewRect("Dim", root);
        Stretch(dimRt);
        var dim = dimRt.gameObject.AddComponent<RawImage>();
        dim.color = new Color(0f, 0f, 0f, 1f);   // alpha comes from Dim Alpha on the component
        dim.raycastTarget = false;
        dimRt.gameObject.SetActive(false);

        var rippleRt = NewRect("Ripple", root);   // press effect, under the hand
        rippleRt.anchorMin = rippleRt.anchorMax = Vector2.zero;
        rippleRt.sizeDelta = new Vector2(220f, 220f);
        var rippleImg = rippleRt.gameObject.AddComponent<Image>();
        rippleImg.sprite = rippleSprite;
        rippleImg.raycastTarget = false;
        rippleRt.gameObject.SetActive(false);

        var hand = NewRect("Hand", root);
        hand.anchorMin = hand.anchorMax = Vector2.zero;
        hand.pivot = new Vector2(0.156f, 0.922f);
        hand.sizeDelta = new Vector2(270f, 270f);
        hand.anchoredPosition = new Vector2(560f, 1200f);
        var img = hand.gameObject.AddComponent<Image>();
        img.sprite = upSprite;
        img.preserveAspect = true;
        img.raycastTarget = false;
        hand.gameObject.SetActive(false);

        var tutorial = root.gameObject.AddComponent<NutsAwayTutorial>();
        var so = new SerializedObject(tutorial);
        so.FindProperty("dim").objectReferenceValue = dim;
        so.FindProperty("hand").objectReferenceValue = hand;
        so.FindProperty("handImage").objectReferenceValue = img;
        so.FindProperty("handUp").objectReferenceValue = upSprite;
        so.FindProperty("handDown").objectReferenceValue = downSprite;
        so.FindProperty("ripple").objectReferenceValue = rippleImg;
        so.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Selection.activeGameObject = root.gameObject;
        Debug.Log("[NutsAway] Tutorial built: " + canvas.name + "/Tutorial");
        return true;
    }

    private static Sprite ImportSprite(string path)
    {
        if (AssetImporter.GetAtPath(path) is TextureImporter ti &&
            (ti.textureType != TextureImporterType.Sprite || ti.mipmapEnabled || !ti.alphaIsTransparency))
        {
            ti.textureType = TextureImporterType.Sprite;
            ti.spriteImportMode = SpriteImportMode.Single;
            ti.alphaIsTransparency = true;
            ti.mipmapEnabled = false;
            ti.SaveAndReimport();
        }
        var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
        if (sprite == null) Debug.LogWarning("[NutsAway] Missing sprite " + path);
        return sprite;
    }

    private static RectTransform NewRect(string name, Transform parent)
    {
        var rt = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rt.SetParent(parent, false);
        return rt;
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
