#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 1. "Feature Intro" popup (Hidden Nuts! / Lock!) on the game canvas, wired to FeatureIntroPanel.
/// 2. Out Of Space offer: letter-animation title (OutofSpace_Animation), slot icon + "+1", "Add a new slot to keep
///    playing!" and the "Slots View" that draws the real extra slots over the dim. Non-destructive: only these
///    objects are (re)made inside the existing Lose panel.
/// Art: Assets/UI/NutsAway/Feature (from Downloads/Ui), titles: Assets/ParticleSystems/Prefabs/Game/NutsAway/Text.
/// Layout = the 1126 x 2436 mockups (new_feature, Artboard 65, revive).
/// Runs once automatically in the game scene, or again from Nuts Away / UI: Build Feature Intro + Out Of Space.
/// </summary>
[InitializeOnLoad]
public static class NutsAwayFeatureBuilder
{
    private const string Art = "Assets/UI/NutsAway/Feature";
    private const string Titles = "Assets/ParticleSystems/Prefabs/Game/NutsAway/Text/";
    private const float TitleScaleWide = 0.89f;   // Hidden Nuts! / Out Of Space! letters -> ~950 px like the mockups
    private const float TitleScaleLock = 0.77f;   // Lock! -> ~390 px
    private const string DoneKey = "NutsAway.FeatureBuilder.v1";

    static NutsAwayFeatureBuilder()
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

    [MenuItem("Nuts Away/UI: Build Feature Intro + Out Of Space")]
    private static void Menu()
    {
        if (EditorApplication.isPlaying) { Debug.LogWarning("[NutsAway] Stop play mode first."); return; }
        if (Build()) EditorPrefs.SetBool(DoneKey, true);
    }

    private static bool Build()
    {
        if (!AssetDatabase.IsValidFolder(Art)) { Debug.LogWarning("[NutsAway] Missing " + Art); return false; }
        MakeSprites(Art);
        var lose = Object.FindFirstObjectByType<LosePanel>(FindObjectsInactive.Include);
        if (lose == null) { Debug.LogWarning("[NutsAway] No LosePanel in the scene"); return false; }

        bool ok = BuildRevive(lose);
        ok &= BuildFeatureIntro(lose);

        var scene = lose.gameObject.scene;
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        return ok;
    }

    // ------------------------------------------------------------------ Out Of Space

    /// <summary>Also called by the lose panel builder after a full rebuild.</summary>
    public static bool BuildRevive(LosePanel panel)
    {
        MakeSprites(Art);
        var so = new SerializedObject(panel);
        var group = so.FindProperty("mainCanvasGroup")?.objectReferenceValue as CanvasGroup;
        if (group == null) { Debug.LogWarning("[NutsAway] LosePanel has no canvas group"); return false; }
        var lose = (RectTransform)group.transform;
        var revive = Find(lose, "Revive") as RectTransform;
        var dimT = Find(lose, "Dim") as RectTransform;
        if (revive == null || dimT == null) { Debug.LogWarning("[NutsAway] Lose panel has no Revive / Dim (build the lose panel first)"); return false; }

        // title: letter animation instead of the TMP text
        var oldTitle = Find(revive, "Title");
        if (oldTitle != null) Object.DestroyImmediate(oldTitle.gameObject);
        var title = Rect("Title", revive, Half(), Half(), new Vector2(0f, 694f), new Vector2(1000f, 220f));
        var titleAnim = TitleInstance("OutofSpace_Animation", title, TitleScaleWide);

        // slot icon + "+1" + line of text
        var oldOffer = Find(revive, "Slot Offer");
        if (oldOffer != null) Object.DestroyImmediate(oldOffer.gameObject);
        var offer = Rect("Slot Offer", revive, Half(), Half(), Vector2.zero, new Vector2(1000f, 1000f));
        Img("Slot", offer, Spr("slot_icon"), Half(), new Vector2(0f, 39f), new Vector2(346f, 346f));
        Img("Plus One", offer, Spr("plus_one"), Half(), new Vector2(141f, -86f), new Vector2(132f, 150f));
        Img("Add Slot Text", offer, Spr("out_of_space_text"), Half(), new Vector2(0f, -338f), new Vector2(910f, 84f));

        // real slots over the dim (RawImage filled by LosePanel at runtime), right above the dim
        var oldView = Find(lose, "Slots View");
        if (oldView != null) Object.DestroyImmediate(oldView.gameObject);
        var view = Rect("Slots View", lose, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        view.SetSiblingIndex(dimT.GetSiblingIndex() + 1);
        var raw = view.gameObject.AddComponent<RawImage>();
        raw.raycastTarget = false;
        view.gameObject.SetActive(false);

        Set(so, "reviveTitle", title);
        Set(so, "reviveTitleAnimator", titleAnim);
        Set(so, "reviveArt", offer);
        Set(so, "slotsView", raw);
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(panel);
        Debug.Log("[NutsAway] Out Of Space offer: title animation, slot +1 art and slots-over-dim view added.");
        return true;
    }

    // ------------------------------------------------------------------ feature intro

    private static bool BuildFeatureIntro(LosePanel lose)
    {
        var canvas = lose.GetComponentInParent<Canvas>(true);
        if (canvas == null)
        {
            var group = new SerializedObject(lose).FindProperty("mainCanvasGroup")?.objectReferenceValue as CanvasGroup;
            if (group != null) canvas = group.GetComponentInParent<Canvas>(true);
        }
        if (canvas == null) { Debug.LogWarning("[NutsAway] No canvas for the feature intro"); return false; }
        var parent = (RectTransform)canvas.rootCanvas.transform;

        var old = parent.Find("Feature Intro");
        if (old != null) Object.DestroyImmediate(old.gameObject);
        var root = Rect("Feature Intro", parent, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        root.SetAsLastSibling();
        var group2 = root.gameObject.AddComponent<CanvasGroup>();
        group2.alpha = 0f;
        group2.blocksRaycasts = false;
        group2.interactable = false;

        var dimRt = Rect("Dim", root, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var dim = dimRt.gameObject.AddComponent<Image>();
        dim.color = new Color(0.008f, 0.012f, 0.035f, 0.99f);
        var tap = dimRt.gameObject.AddComponent<Button>();
        tap.transition = Selectable.Transition.None;
        tap.targetGraphic = dim;

        var content = Rect("Content", root, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var newItem = Img("New Item", content, Spr("new_item_unlocked"), Half(), new Vector2(0f, 482f), new Vector2(636f, 92f));

        var hidden = Rect("Hidden Nuts", content, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var hTitle = Rect("Title", hidden, Half(), Half(), new Vector2(0f, 682f), new Vector2(1000f, 220f));
        var hAnim = TitleInstance("HiddenNuts_Animation", hTitle, TitleScaleWide);
        var hIcon = Img("Icon", hidden, Spr("hidden_nuts_icon"), Half(), new Vector2(0f, 84f), new Vector2(536f, 536f));
        var hCard = Img("Card", hidden, Spr("hidden_colors_text"), Half(), new Vector2(0f, -442f), new Vector2(686f, 328f));

        var locks = Rect("Lock", content, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var lTitle = Rect("Title", locks, Half(), Half(), new Vector2(0f, 678f), new Vector2(600f, 220f));
        var lAnim = TitleInstance("Lock_Animation", lTitle, TitleScaleLock);
        var lIcon = Img("Icon", locks, Spr("lock_icon"), Half(), new Vector2(0f, 100f), new Vector2(536f, 536f));
        var lCard = Img("Card", locks, Spr("lock_text"), Half(), new Vector2(0f, -442f), new Vector2(686f, 328f));

        foreach (var g in content.GetComponentsInChildren<Graphic>(true)) g.raycastTarget = false;

        var panel = root.gameObject.AddComponent<FeatureIntroPanel>();
        var so = new SerializedObject(panel);
        Set(so, "group", group2);
        Set(so, "dim", dim);
        Set(so, "tapArea", tap);
        Set(so, "newItem", newItem.rectTransform);
        void Feature(string prop, string key, RectTransform r, RectTransform t, Animator a, Image icon, Image card)
        {
            var f = so.FindProperty(prop);
            f.FindPropertyRelative("prefsKey").stringValue = key;
            f.FindPropertyRelative("root").objectReferenceValue = r;
            f.FindPropertyRelative("title").objectReferenceValue = t;
            f.FindPropertyRelative("titleAnimator").objectReferenceValue = a;
            f.FindPropertyRelative("icon").objectReferenceValue = icon.rectTransform;
            f.FindPropertyRelative("card").objectReferenceValue = card.rectTransform;
        }
        Feature("hiddenNuts", "NA_Feature_HiddenNuts", hidden, hTitle, hAnim, hIcon, hCard);
        Feature("locks", "NA_Feature_Lock", locks, lTitle, lAnim, lIcon, lCard);
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(panel);
        Debug.Log("[NutsAway] Feature intro (Hidden Nuts! / Lock!) built on '" + parent.name + "'.");
        return true;
    }

    // ------------------------------------------------------------------ helpers

    private static Animator TitleInstance(string prefabName, RectTransform parent, float scale)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Titles + prefabName + ".prefab");
        if (prefab == null) { Debug.LogWarning("[NutsAway] Missing title " + Titles + prefabName); return null; }
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        var rt = (RectTransform)inst.transform;
        rt.anchorMin = rt.anchorMax = Half();
        rt.pivot = Half();
        rt.anchoredPosition = Vector2.zero;
        rt.localScale = Vector3.one * scale;
        foreach (var g in inst.GetComponentsInChildren<Graphic>(true)) g.raycastTarget = false;
        var anim = inst.GetComponent<Animator>();
        if (anim != null) anim.updateMode = AnimatorUpdateMode.UnscaledTime;
        return anim;
    }

    private static void Set(SerializedObject so, string name, Object value)
    {
        var p = so.FindProperty(name);
        if (p != null) p.objectReferenceValue = value;
        else Debug.LogWarning("[NutsAway] Field not found: " + name);
    }

    private static Transform Find(Transform root, string name)
    {
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
            if (t.name == name) return t;
        return null;
    }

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
            ti.maxTextureSize = 2048;
            ti.SaveAndReimport();
        }
    }

    private static Sprite Spr(string name)
    {
        string path = Art + "/" + name + ".png";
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
        img.raycastTarget = false;
        return img;
    }
}
#endif
