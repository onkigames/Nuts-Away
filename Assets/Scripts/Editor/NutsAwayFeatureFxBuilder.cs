#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Adds Bouncy Breaker's item-intro glow + sparkles behind the icon of each Feature Intro page (Hidden Nuts / Lock):
/// "FX" (UIIdleLoops) / Glow (additive, 25% alpha, breathes + spins 12 s) / Sparkles (13 twinkling stars).
/// Same values as the Item Intro panel in Bouncy Breaker. Non-destructive: only "FX" is (re)made.
/// Runs once automatically in the game scene, or again from Nuts Away / UI: Feature Intro Glow + Sparkles.
/// </summary>
[InitializeOnLoad]
public static class NutsAwayFeatureFxBuilder
{
    private const string GlowPath = "Assets/UI/NutsAway/Feature/intro_glow.png";
    private const string SparklePath = "Assets/UI/NutsAway/Feature/intro_sparkle.png";
    private const string AdditivePath = "Assets/Shaders/UIAdditive.mat";
    private const string DoneKey = "NutsAway.FeatureFx.v1";
    private const string PanelsDoneKey = "NutsAway.PanelFx.v1";   // Out Of Space slot icon + win coin
    private const float IconSizeRef = 536f;   // the feature intro icons: FX is scaled to other targets by size

    // Bouncy Breaker Item Intro: Glow / Sparkle N (position relative to the icon centre, size)
    private static readonly Vector2 GlowOffset = new Vector2(-3.13f, -10.95f);
    private static readonly Vector2 GlowSize = new Vector2(703.75f, 869.52f);
    private static readonly Vector2 GlowPivot = new Vector2(0.4956f, 0.5378f);

    private static readonly Vector3[] Sparkles =
    {
        // x, y (from the icon centre), size
        new Vector3(-237.71f, -37.05f, 109.47f),
        new Vector3(157.95f, 122.46f, 109.47f),
        new Vector3(188.45f, -62.86f, 109.47f),
        new Vector3(-59.43f, 179.55f, 109.47f),
        new Vector3(119.64f, -206.73f, 82.10f),
        new Vector3(-189.23f, 9.08f, 82.10f),
        new Vector3(-53.17f, -213.77f, 82.10f),
        new Vector3(-152.48f, -182.49f, 82.10f),
        new Vector3(-182.98f, 179.55f, 46.92f),
        new Vector3(169.68f, -132.45f, 46.92f),
        new Vector3(-192.36f, 84.15f, 46.92f),
        new Vector3(-191.58f, -107.43f, 46.92f),
        new Vector3(187.67f, 34.89f, 46.92f),
    };

    static NutsAwayFeatureFxBuilder()
    {
        EditorApplication.delayCall += TryAuto;
        EditorApplication.playModeStateChanged += s =>
        {
            if (s == PlayModeStateChange.EnteredEditMode) EditorApplication.delayCall += TryAuto;
        };
    }

    private static void TryAuto()
    {
        bool feature = !EditorPrefs.GetBool(DoneKey, false), panels = !EditorPrefs.GetBool(PanelsDoneKey, false);
        if (!feature && !panels) return;
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (EditorApplication.isCompiling || EditorApplication.isUpdating) { EditorApplication.delayCall += TryAuto; return; }
        if (Object.FindFirstObjectByType<NutsAwayLevelLoader>() == null) return;   // not the game scene
        if (feature && Build()) EditorPrefs.SetBool(DoneKey, true);
        if (panels && BuildPanels()) EditorPrefs.SetBool(PanelsDoneKey, true);
    }

    [MenuItem("Nuts Away/UI: Feature Intro Glow + Sparkles")]
    private static void Menu()
    {
        if (EditorApplication.isPlaying) { Debug.LogWarning("[NutsAway] Stop play mode first."); return; }
        if (Build()) EditorPrefs.SetBool(DoneKey, true);
    }

    [MenuItem("Nuts Away/UI: Glow + Sparkles (Out Of Space slot, Win coin)")]
    private static void MenuPanels()
    {
        if (EditorApplication.isPlaying) { Debug.LogWarning("[NutsAway] Stop play mode first."); return; }
        if (BuildPanels()) EditorPrefs.SetBool(PanelsDoneKey, true);
    }

    /// <summary>Glow + sparkles behind the Out Of Space slot icon and behind the win reward coin.</summary>
    private static bool BuildPanels()
    {
        var glow = LoadSprite(GlowPath);
        var sparkle = LoadSprite(SparklePath);
        var additive = AssetDatabase.LoadAssetAtPath<Material>(AdditivePath);
        if (glow == null || sparkle == null) { Debug.LogWarning("[NutsAway] Missing glow / sparkle sprites"); return false; }

        int built = 0;
        UnityEngine.SceneManagement.Scene scene = default;

        var lose = Object.FindFirstObjectByType<LosePanel>(FindObjectsInactive.Include);
        if (lose != null)
        {
            var group = new SerializedObject(lose).FindProperty("mainCanvasGroup")?.objectReferenceValue as CanvasGroup;
            var root = group != null ? group.transform : lose.transform;
            var offer = FindDeep(root, "Slot Offer");
            var slot = offer != null ? offer.Find("Slot") as RectTransform : null;
            if (slot != null) { BuildFxFor(slot, glow, sparkle, additive); built++; scene = lose.gameObject.scene; }
            else Debug.LogWarning("[NutsAway] Out Of Space: no 'Slot Offer/Slot' (build Feature Intro + Out Of Space first)");
        }

        var win = Object.FindFirstObjectByType<WinPanel>(FindObjectsInactive.Include);
        if (win != null)
        {
            var reward = new SerializedObject(win).FindProperty("coinSource")?.objectReferenceValue as RectTransform;
            if (reward == null) reward = FindDeep(win.transform.root, "Reward") as RectTransform;
            if (reward != null) { BuildFxFor(reward, glow, sparkle, additive); built++; scene = win.gameObject.scene; }
            else Debug.LogWarning("[NutsAway] Win panel: no 'Reward'");
        }

        if (built == 0) return false;
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("[NutsAway] Glow + sparkles added behind " + built + " panel icons.");
        return true;
    }

    /// <summary>FX sibling right behind the target, scaled by the target's size (feature icon 536 = 1).</summary>
    private static void BuildFxFor(RectTransform target, Sprite glow, Sprite sparkle, Material additive)
    {
        var parent = (RectTransform)target.parent;
        var old = parent.Find(target.name + " FX");
        if (old != null) Object.DestroyImmediate(old.gameObject);
        var fx = BuildFx(parent, target, glow, sparkle, additive);
        fx.name = target.name + " FX";
        float size = Mathf.Max(target.rect.width * Mathf.Abs(target.localScale.x), target.rect.height * Mathf.Abs(target.localScale.y));
        fx.localScale = Vector3.one * Mathf.Clamp(size / IconSizeRef, 0.2f, 3f);
    }

    private static Transform FindDeep(Transform root, string name)
    {
        if (root == null) return null;
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
            if (t.name == name) return t;
        return null;
    }

    private static bool Build()
    {
        var panel = Object.FindFirstObjectByType<FeatureIntroPanel>(FindObjectsInactive.Include);
        if (panel == null) { Debug.LogWarning("[NutsAway] No FeatureIntroPanel in the scene (build the feature intro first)"); return false; }

        var glow = LoadSprite(GlowPath);
        var sparkle = LoadSprite(SparklePath);
        var additive = AssetDatabase.LoadAssetAtPath<Material>(AdditivePath);
        if (glow == null || sparkle == null) { Debug.LogWarning("[NutsAway] Missing glow / sparkle sprites"); return false; }

        var so = new SerializedObject(panel);
        int built = 0;
        foreach (var prop in new[] { "hiddenNuts", "locks" })
        {
            var f = so.FindProperty(prop);
            if (f == null) continue;
            var root = f.FindPropertyRelative("root").objectReferenceValue as RectTransform;
            var icon = f.FindPropertyRelative("icon").objectReferenceValue as RectTransform;
            if (root == null || icon == null) continue;
            var fx = BuildFx(root, icon, glow, sparkle, additive);
            var fxProp = f.FindPropertyRelative("fx");
            if (fxProp != null) fxProp.objectReferenceValue = fx;
            built++;
        }
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(panel);

        var scene = panel.gameObject.scene;
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("[NutsAway] Feature intro glow + sparkles added to " + built + " pages.");
        return built > 0;
    }

    private static RectTransform BuildFx(RectTransform root, RectTransform icon, Sprite glow, Sprite sparkle, Material additive)
    {
        var old = root.Find("FX");
        if (old != null) Object.DestroyImmediate(old.gameObject);

        var fx = NewRect("FX", root);
        fx.anchorMin = icon.anchorMin;
        fx.anchorMax = icon.anchorMax;
        fx.pivot = new Vector2(0.5f, 0.5f);
        // centre of the icon, whatever its pivot / anchors
        fx.position = icon.TransformPoint(icon.rect.center);
        fx.sizeDelta = Vector2.zero;
        fx.SetSiblingIndex(icon.GetSiblingIndex());   // behind the icon

        var glowRt = NewRect("Glow", fx);
        glowRt.anchorMin = glowRt.anchorMax = new Vector2(0.5f, 0.5f);
        glowRt.pivot = GlowPivot;
        glowRt.anchoredPosition = GlowOffset;
        glowRt.sizeDelta = GlowSize;
        var glowImg = glowRt.gameObject.AddComponent<Image>();
        glowImg.sprite = glow;
        glowImg.material = additive;
        glowImg.color = new Color(1f, 1f, 1f, 0.2509804f);
        glowImg.raycastTarget = false;

        var group = NewRect("Sparkles", fx);
        group.anchorMin = group.anchorMax = new Vector2(0.5f, 0.5f);
        group.anchoredPosition = Vector2.zero;
        group.sizeDelta = Vector2.zero;
        var stars = new List<RectTransform>();
        for (int i = 0; i < Sparkles.Length; i++)
        {
            var s = NewRect("Sparkle " + (i + 1), group);
            s.anchorMin = s.anchorMax = new Vector2(0.5f, 0.5f);
            s.anchoredPosition = new Vector2(Sparkles[i].x, Sparkles[i].y);
            s.sizeDelta = Vector2.one * Sparkles[i].z;
            var img = s.gameObject.AddComponent<Image>();
            img.sprite = sparkle;
            img.raycastTarget = false;
            stars.Add(s);
        }

        var loops = fx.gameObject.AddComponent<UIIdleLoops>();
        var lso = new SerializedObject(loops);
        lso.FindProperty("Pulse").arraySize = 0;
        SetArray(lso.FindProperty("Glow"), new List<RectTransform> { glowRt });
        lso.FindProperty("GlowScale").floatValue = 1.06f;
        lso.FindProperty("GlowDuration").floatValue = 1.2f;
        lso.FindProperty("GlowSpinSeconds").floatValue = 12f;
        SetArray(lso.FindProperty("Sparkles"), stars);
        lso.FindProperty("SparkleDuration").vector2Value = new Vector2(0.5f, 0.9f);
        lso.ApplyModifiedPropertiesWithoutUndo();
        return fx;
    }

    private static void SetArray(SerializedProperty p, List<RectTransform> items)
    {
        p.arraySize = items.Count;
        for (int i = 0; i < items.Count; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = items[i];
    }

    private static RectTransform NewRect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = parent.gameObject.layer;
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        return rt;
    }

    private static Sprite LoadSprite(string path)
    {
        var imp = AssetImporter.GetAtPath(path) as TextureImporter;
        if (imp != null && imp.textureType != TextureImporterType.Sprite)
        {
            imp.textureType = TextureImporterType.Sprite;
            imp.spriteImportMode = SpriteImportMode.Single;
            imp.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }
}
#endif
