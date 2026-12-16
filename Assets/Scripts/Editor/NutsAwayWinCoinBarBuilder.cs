#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Copies the Lose panel's "Coin Bar" (top-left coin counter) into the Win panel, so the Win screen shows the
/// coins too (WinPanel binds it by name and counts the reward into it). Runs once in the game scene,
/// or again from Nuts Away / UI: Win Coin Bar.
/// </summary>
[InitializeOnLoad]
public static class NutsAwayWinCoinBarBuilder
{
    private const string DoneKey = "NutsAway.WinCoinBar.v1";
    private const string BarName = "Coin Bar";

    static NutsAwayWinCoinBarBuilder()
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

    [MenuItem("Nuts Away/UI: Win Coin Bar")]
    private static void Menu()
    {
        if (EditorApplication.isPlaying) { Debug.LogWarning("[NutsAway] Stop play mode first."); return; }
        if (Build()) EditorPrefs.SetBool(DoneKey, true);
    }

    private static bool Build()
    {
        var win = Object.FindFirstObjectByType<WinPanel>(FindObjectsInactive.Include);
        var lose = Object.FindFirstObjectByType<LosePanel>(FindObjectsInactive.Include);
        if (win == null || lose == null) { Debug.LogWarning("[NutsAway] Win or Lose panel not found"); return false; }

        // the panels' components don't sit on the "Win" / "Lose" objects: search the whole scene by name
        var scene = win.gameObject.scene;
        Transform winRoot = null;
        RectTransform source = null;
        foreach (var go in scene.GetRootGameObjects())
            foreach (var t in go.GetComponentsInChildren<RectTransform>(true))
                if (winRoot == null && t.name == "Win" && t.Find("Panel") != null) winRoot = t;
        if (winRoot == null) winRoot = win.transform;
        foreach (var go in scene.GetRootGameObjects())
            foreach (var t in go.GetComponentsInChildren<RectTransform>(true))
                if (source == null && t.name == BarName && !t.IsChildOf(winRoot)) source = t;
        if (source == null)
        {
            var names = new System.Text.StringBuilder();
            foreach (var go in scene.GetRootGameObjects())
                foreach (var t in go.GetComponentsInChildren<Transform>(true))
                    if (t.name.IndexOf("coin", System.StringComparison.OrdinalIgnoreCase) >= 0)
                        names.Append("\n  ").Append(t.name).Append("  (parent: ").Append(t.parent != null ? t.parent.name : "-").Append(')');
            Debug.LogWarning("[NutsAway] No '" + BarName + "' found in scene '" + scene.name + "'. Objects with 'coin' in the name:" + names);
            return false;
        }

        var old = winRoot.Find(BarName);
        if (old != null) Object.DestroyImmediate(old.gameObject);

        var bar = Object.Instantiate(source.gameObject, winRoot, false);
        bar.name = BarName;
        var rt = (RectTransform)bar.transform;
        // same top-left spot as on the Lose screen
        rt.anchorMin = source.anchorMin;
        rt.anchorMax = source.anchorMax;
        rt.pivot = source.pivot;
        rt.anchoredPosition = source.anchoredPosition;
        rt.sizeDelta = source.sizeDelta;
        rt.localScale = source.localScale == Vector3.zero ? Vector3.one : source.localScale;
        rt.SetAsLastSibling();   // over the dim

        // the + is a debug coin gift that only the Lose panel handles
        var plus = Find(rt, "Plus");
        if (plus != null) Object.DestroyImmediate(plus.gameObject);

        var so = new SerializedObject(win);
        so.FindProperty("coinBar").objectReferenceValue = rt;
        var amount = Find(rt, "Amount");
        if (amount != null) so.FindProperty("coinText").objectReferenceValue = amount.GetComponent<TMPro.TMP_Text>();
        so.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("[NutsAway] Coin Bar added to the Win panel.");
        return true;
    }

    private static Transform Find(Transform root, string name)
    {
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
            if (t.name == name) return t;
        return null;
    }
}
#endif
