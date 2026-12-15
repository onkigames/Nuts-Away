#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Sets every dark panel background (win, lose, out of space, feature intro) to 0.99 alpha in the game scene.
/// Runs once automatically; again from Nuts Away / UI: Dark Backgrounds 0.99.
/// </summary>
[InitializeOnLoad]
public static class NutsAwayDimAlphaSetup
{
    private const float Alpha = 0.99f;
    private const string DoneKey = "NutsAway.DimAlpha.v1";

    static NutsAwayDimAlphaSetup()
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
        if (Apply()) EditorPrefs.SetBool(DoneKey, true);
    }

    [MenuItem("Nuts Away/UI: Dark Backgrounds 0.99")]
    private static void Menu()
    {
        if (EditorApplication.isPlaying) { Debug.LogWarning("[NutsAway] Stop play mode first."); return; }
        if (Apply()) EditorPrefs.SetBool(DoneKey, true);
    }

    private static bool Apply()
    {
        int n = 0;
        n += Set<WinPanel>("dimAlpha");
        n += Set<LosePanel>("dimAlpha", "reviveDimAlpha");
        n += Set<FeatureIntroPanel>("dimAlpha");
        if (n == 0) return false;
        var scene = EditorSceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("[NutsAway] Dark backgrounds set to " + Alpha + " (" + n + " panels)");
        return true;
    }

    private static int Set<T>(params string[] fields) where T : MonoBehaviour
    {
        int n = 0;
        foreach (var panel in Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var so = new SerializedObject(panel);
            foreach (var f in fields)
            {
                var p = so.FindProperty(f);
                if (p != null) p.floatValue = Alpha;
            }
            // the Image itself too (in case it is shown without the fade)
            var dimProp = so.FindProperty("dim");
            if (dimProp != null && dimProp.objectReferenceValue is Image dim && dim.color.a > 0.01f)
            {
                var c = dim.color;
                Undo.RecordObject(dim, "Dim alpha");
                dim.color = new Color(c.r, c.g, c.b, Alpha);
                EditorUtility.SetDirty(dim);
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(panel);
            n++;
        }
        return n;
    }
}
#endif
