#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

/// <summary>
/// Puts PipeV7Cap.fbx on both ends of the pipe (SplineMeshDeformer.capMesh on Pipe.prefab).
/// Runs once automatically in edit mode, or from: Nuts Away / Pipe: Use PipeV7Cap.
/// </summary>
[InitializeOnLoad]
public static class NutsAwayPipeCapSetup
{
    private const string PrefabPath = "Assets/Prefabs/Pipe/Pipe.prefab";
    private const string CapPath = "Assets/FBX/Rod/PipeV7Cap.fbx";
    private const string DoneKey = "NutsAway.PipeCapSetup.PipeV7Cap.v1";

    static NutsAwayPipeCapSetup()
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
        if (Run()) EditorPrefs.SetBool(DoneKey, true);
    }

    [MenuItem("Nuts Away/Pipe: Use PipeV7Cap")]
    private static void Menu()
    {
        if (EditorApplication.isPlaying) { Debug.LogWarning("[NutsAway] Stop play mode first."); return; }
        if (Run()) EditorPrefs.SetBool(DoneKey, true);
    }

    private static bool Run()
    {
        if (AssetImporter.GetAtPath(CapPath) is ModelImporter importer && !importer.isReadable)
        {
            importer.isReadable = true;
            importer.SaveAndReimport();
        }
        Mesh cap = null;
        foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(CapPath))
            if (asset is Mesh m) { cap = m; break; }
        if (cap == null) { Debug.LogWarning("[NutsAway] No mesh in " + CapPath); return false; }

        var root = PrefabUtility.LoadPrefabContents(PrefabPath);
        if (root == null) { Debug.LogWarning("[NutsAway] Not found: " + PrefabPath); return false; }
        try
        {
            var deformer = root.GetComponentInChildren<SplineMeshDeformer>(true);
            if (deformer == null) { Debug.LogWarning("[NutsAway] Pipe.prefab has no SplineMeshDeformer"); return false; }
            var so = new SerializedObject(deformer);
            so.FindProperty("capMesh").objectReferenceValue = cap;
            so.FindProperty("capEnds").boolValue = true;
            so.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
        Debug.Log("[NutsAway] Pipe.prefab: both ends now use " + CapPath);
        return true;
    }
}
#endif
