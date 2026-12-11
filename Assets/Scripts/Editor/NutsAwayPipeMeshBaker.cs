using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

[InitializeOnLoad]
public sealed class NutsAwayPipeMeshBaker : IPreprocessBuildWithReport
{
    private const string Folder = "Assets/Resources/" + PipeMeshBakeKey.ResourceFolder;
    private const string ManifestPath = "Assets/Scripts/Editor/NutsAwayPipeMeshBakeManifest.json";

    [Serializable]
    private sealed class Manifest
    {
        public string signature;
        public List<string> meshes = new List<string>();
    }

    [Serializable]
    private struct TransformSettings
    {
        public Vector3 position, scale;
        public Quaternion rotation;
    }

    static NutsAwayPipeMeshBaker()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state != PlayModeStateChange.ExitingEditMode) return;
            try { EnsureBaked(); }
            catch (Exception error)
            {
                EditorApplication.isPlaying = false;
                Debug.LogException(error);
            }
        };
    }

    public int callbackOrder => 0;

    public void OnPreprocessBuild(BuildReport report)
    {
        var opened = new List<Scene>();
        try
        {
            foreach (var entry in EditorBuildSettings.scenes)
            {
                if (!entry.enabled || SceneManager.GetSceneByPath(entry.path).isLoaded) continue;
                opened.Add(EditorSceneManager.OpenScene(entry.path, OpenSceneMode.Additive));
            }
            EnsureBaked();
        }
        finally
        {
            foreach (var scene in opened) EditorSceneManager.CloseScene(scene, true);
        }
    }

    [MenuItem("Nuts Away/Bake Pipe Meshes")]
    public static void BakeMenu() => EnsureBaked(true);

    public static int EnsureBaked(bool force = false)
    {
        if (Application.isPlaying) throw new InvalidOperationException("Bake pipe meshes outside Play Mode.");
        var loaders = Object.FindObjectsByType<NutsAwayLevelLoader>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        if (loaders.Length == 0) return 0;
        Array.Sort(loaders, (a, b) => string.CompareOrdinal(a.gameObject.scene.path, b.gameObject.scene.path));
        var stamp = new StringBuilder("pipe-mesh-bake-v1;");
        foreach (var loader in loaders)
        {
            // Includes unsaved Inspector changes to loader settings and references.
            stamp.Append(loader.gameObject.scene.path);
            stamp.Append(JsonUtility.ToJson(loader));
            var settings = new SerializedObject(loader);
            var levels = settings.FindProperty("levelsJson").objectReferenceValue as TextAsset;
            if (levels != null) stamp.Append(levels.text);
            var prefab = settings.FindProperty("pipePrefab").objectReferenceValue as RodGenerator;
            if (prefab == null) continue;
            foreach (var transform in prefab.GetComponentsInChildren<Transform>(true))
                stamp.Append(JsonUtility.ToJson(new TransformSettings {
                    position = transform.localPosition, rotation = transform.localRotation, scale = transform.localScale }));
            foreach (var deformer in prefab.GetComponentsInChildren<SplineMeshDeformer>(true))
            {
                stamp.Append(JsonUtility.ToJson(deformer));
                var meshSettings = new SerializedObject(deformer);
                foreach (string field in new[] { "sourceMesh", "capMesh" })
                {
                    var mesh = meshSettings.FindProperty(field).objectReferenceValue;
                    if (mesh != null) stamp.Append(AssetDatabase.GetAssetDependencyHash(AssetDatabase.GetAssetPath(mesh)));
                }
            }
            foreach (var screw in prefab.GetComponentsInChildren<SpiralScrews.SpiralScrew>(true))
                stamp.Append(JsonUtility.ToJson(screw));
        }
        foreach (var path in new[] {
            "Assets/Scripts/Spline/SplineMeshDeformer.cs", "Assets/Scripts/Spline/PipeMeshBakeKey.cs",
            "Assets/Scripts/Game/NutsAwayLevelLoader.cs", "Assets/Scripts/Editor/NutsAwayPipeMeshBaker.cs" })
            stamp.Append(AssetDatabase.GetAssetDependencyHash(path));
        string signature = Hash128.Compute(stamp.ToString()).ToString();
        var previous = File.Exists(ManifestPath) ? JsonUtility.FromJson<Manifest>(File.ReadAllText(ManifestPath)) : null;
        if (!force && previous != null && previous.signature == signature && previous.meshes.TrueForAll(File.Exists))
            return previous.meshes.Count;

        Directory.CreateDirectory(Folder);
        AssetDatabase.Refresh();
        PipeMeshBakeKey.ResetSourceHashes();
        var manifest = new Manifest { signature = signature };
        var unique = new HashSet<string>();
        foreach (var loader in loaders)
            loader.BakePipeMeshes(deformer =>
            {
                string path = Folder + "/" + deformer.GetBakeKey() + ".asset";
                if (!unique.Add(path)) return;
                manifest.meshes.Add(path);
                var generated = deformer.GetComponent<MeshFilter>().sharedMesh;
                if (generated == null) throw new InvalidOperationException("Pipe mesh generation failed.");
                var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (existing != null)
                {
                    // Also refresh when generator code changes but geometry inputs
                    // keep the same key. Preserve the generated asset's GUID.
                    EditorUtility.CopySerialized(generated, existing);
                    existing.name = "Baked pipe";
                    existing.hideFlags = HideFlags.None;
                    EditorUtility.SetDirty(existing);
                    return;
                }
                var mesh = Object.Instantiate(generated);
                mesh.name = "Baked pipe";
                mesh.hideFlags = HideFlags.None;
                AssetDatabase.CreateAsset(mesh, path);
            });
        manifest.meshes.Sort(StringComparer.Ordinal);
        AssetDatabase.SaveAssets();
        File.WriteAllText(ManifestPath, JsonUtility.ToJson(manifest, true));
        AssetDatabase.ImportAsset(ManifestPath);
        // Only retire assets owned by the preceding generated manifest.
        if (previous != null)
            foreach (string path in previous.meshes)
                if (path.StartsWith(Folder + "/", StringComparison.Ordinal) && !unique.Contains(path))
                    AssetDatabase.DeleteAsset(path);
        Debug.Log("[NutsAway] Prepared " + manifest.meshes.Count + " pipe meshes for Play Mode and builds.");
        return manifest.meshes.Count;
    }
}
