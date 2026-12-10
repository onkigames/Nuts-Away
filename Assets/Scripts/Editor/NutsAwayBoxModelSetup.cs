#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

/// <summary>
/// Box prefab model = Assets/FBX/Box/BoxV2.fbx at rotation (180, -90, 110); its 3 pipes at y -0.61, rotation (-89.98, 0, 0). Replaces the old model instance in
/// Assets/Prefabs/Box/Box.prefab and points NutBox.colorRenderer at the new BoxBase mesh.
/// Runs once automatically; again from Nuts Away / Box: Use BoxV2 Model.
/// </summary>
[InitializeOnLoad]
public static class NutsAwayBoxModelSetup
{
    private const string BoxPrefab = "Assets/Prefabs/Box/Box.prefab";
    private const string ModelPath = "Assets/FBX/Box/BoxV2.fbx";
    private static readonly Vector3 ModelEuler = new Vector3(180f, -90f, 110f);
    private static readonly Vector3 ModelPosition = new Vector3(0.0017805f, 0.0232334f, -0.1516147f);
    private static readonly Vector3 PipeEuler = new Vector3(-89.98f, 0f, 0f);
    private const float PipeY = -0.61f;
    private const string DoneKey = "NutsAway.BoxModel.v2";

    static NutsAwayBoxModelSetup()
    {
        EditorApplication.delayCall += TryAuto;
    }

    private static void TryAuto()
    {
        if (EditorPrefs.GetBool(DoneKey, false)) return;
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (EditorApplication.isCompiling || EditorApplication.isUpdating) { EditorApplication.delayCall += TryAuto; return; }
        if (Apply()) EditorPrefs.SetBool(DoneKey, true);
    }

    [MenuItem("Nuts Away/Box: Use BoxV2 Model")]
    private static void Menu()
    {
        if (EditorApplication.isPlaying) { Debug.LogWarning("[NutsAway] Stop play mode first."); return; }
        if (Apply()) EditorPrefs.SetBool(DoneKey, true);
    }

    private static bool Apply()
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
        if (model == null) { Debug.LogWarning("[NutsAway] Missing " + ModelPath); return false; }
        if (AssetDatabase.LoadAssetAtPath<GameObject>(BoxPrefab) == null) { Debug.LogWarning("[NutsAway] Missing " + BoxPrefab); return false; }

        var root = PrefabUtility.LoadPrefabContents(BoxPrefab);
        try
        {
            var box = root.GetComponent<NutBox>();
            // remove the old model: every nested model instance directly under the root
            for (int i = root.transform.childCount - 1; i >= 0; i--)
            {
                var child = root.transform.GetChild(i).gameObject;
                if (PrefabUtility.IsAnyPrefabInstanceRoot(child) && child.GetComponentInChildren<MeshRenderer>(true) != null)
                    Object.DestroyImmediate(child);
            }

            var inst = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
            inst.name = model.name;
            inst.transform.SetSiblingIndex(0);
            inst.transform.localPosition = ModelPosition;
            inst.transform.localRotation = Quaternion.Euler(ModelEuler);
            inst.transform.localScale = Vector3.one;
            // the 3 pipes (pegs)
            foreach (var t in inst.GetComponentsInChildren<Transform>(true))
            {
                if (!t.name.StartsWith("BoxPipe")) continue;
                var p = t.localPosition;
                t.localPosition = new Vector3(p.x, PipeY, p.z);
                t.localRotation = Quaternion.Euler(PipeEuler);
            }

            if (box != null)
            {
                MeshRenderer colorRenderer = null;
                foreach (var r in inst.GetComponentsInChildren<MeshRenderer>(true))
                    if (r.name == "BoxBase") { colorRenderer = r; break; }
                if (colorRenderer == null) colorRenderer = inst.GetComponentInChildren<MeshRenderer>(true);
                var so = new SerializedObject(box);
                var prop = so.FindProperty("colorRenderer");
                if (prop != null) prop.objectReferenceValue = colorRenderer;
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            PrefabUtility.SaveAsPrefabAsset(root, BoxPrefab);
            Debug.Log("[NutsAway] Box prefab now uses " + ModelPath + " (rotation " + ModelEuler + ", pipes y " + PipeY + " rot " + PipeEuler + ")");
            return true;
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }
}
#endif
