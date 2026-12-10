#if UNITY_EDITOR
using SpiralScrews;
using UnityEditor;
using UnityEngine;
using UnityEngine.Splines;

/// <summary>
/// Switches Pipe.prefab from the procedural SpiralScrew to the PipeNewV2.fbx tube piece,
/// bent along the spline by SplineMeshDeformer. Runs once automatically (edit mode),
/// or again from the menu: Nuts Away / Pipe: Use PipeNewV2 Mesh.
/// </summary>
[InitializeOnLoad]
public static class NutsAwayPipeMeshSetup
{
    private const string PrefabPath = "Assets/Prefabs/Pipe/Pipe.prefab";
    private const string FbxPath = "Assets/FBX/Rod/PipeNewV2.fbx";
    private const string DoneKey = "NutsAway.PipeMeshSetup.PipeNewV2.v2";

    static NutsAwayPipeMeshSetup()
    {
        EditorApplication.delayCall += TryAuto;
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.EnteredEditMode) EditorApplication.delayCall += TryAuto;
        };
    }

    private static void TryAuto()
    {
        if (EditorPrefs.GetBool(DoneKey, false)) return;
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;   // retried when edit mode comes back
        if (EditorApplication.isCompiling || EditorApplication.isUpdating) { EditorApplication.delayCall += TryAuto; return; }
        if (Run()) EditorPrefs.SetBool(DoneKey, true);
    }

    [MenuItem("Nuts Away/Pipe: Use PipeNewV2 Mesh")]
    private static void Menu()
    {
        if (EditorApplication.isPlaying) { Debug.LogWarning("[NutsAway] Stop play mode first."); return; }
        if (Run()) EditorPrefs.SetBool(DoneKey, true);
    }

    private static bool Run()
    {
        var importer = AssetImporter.GetAtPath(FbxPath) as ModelImporter;
        if (importer == null) { Debug.LogWarning("[NutsAway] Not found: " + FbxPath); return false; }
        if (!importer.isReadable)
        {
            importer.isReadable = true;   // the deformer reads the vertices
            importer.SaveAndReimport();
        }

        Mesh mesh = null;
        foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(FbxPath))
            if (asset is Mesh m) { mesh = m; break; }
        if (mesh == null) { Debug.LogWarning("[NutsAway] No mesh inside " + FbxPath); return false; }

        var root = PrefabUtility.LoadPrefabContents(PrefabPath);
        if (root == null) { Debug.LogWarning("[NutsAway] Not found: " + PrefabPath); return false; }
        try
        {
            foreach (var screw in root.GetComponentsInChildren<SpiralScrew>(true))
                Object.DestroyImmediate(screw, true);

            var deformer = root.GetComponent<SplineMeshDeformer>();
            if (deformer == null) deformer = root.AddComponent<SplineMeshDeformer>();

            var so = new SerializedObject(deformer);
            so.FindProperty("splineContainer").objectReferenceValue = root.GetComponent<SplineContainer>();
            so.FindProperty("splineIndex").intValue = 0;
            so.FindProperty("sourceMesh").objectReferenceValue = mesh;
            so.FindProperty("lengthAxis").enumValueIndex = (int)SplineMeshDeformer.Axis.Z;   // short, wide piece: Auto would pick the width
            so.FindProperty("pieceLength").floatValue = 0.1493f;   // thread pitch of the piece (one turn); the mesh itself is 0.3 long
            so.FindProperty("scale").floatValue = 1f;
            so.FindProperty("capEnds").boolValue = true;
            so.ApplyModifiedPropertiesWithoutUndo();

            // keep the pipe's current material on every sub-mesh of the new piece
            var renderer = root.GetComponent<MeshRenderer>();
            if (renderer != null && renderer.sharedMaterial != null && renderer.sharedMaterials.Length < mesh.subMeshCount)
            {
                var mats = new Material[mesh.subMeshCount];
                for (int i = 0; i < mats.Length; i++) mats[i] = renderer.sharedMaterial;
                renderer.sharedMaterials = mats;
            }

            var filter = root.GetComponent<MeshFilter>();
            if (filter != null) filter.sharedMesh = null;   // generated at runtime

            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
        Debug.Log("[NutsAway] Pipe.prefab now uses " + FbxPath + " bent along the spline (SpiralScrew removed).");
        return true;
    }
}
#endif
