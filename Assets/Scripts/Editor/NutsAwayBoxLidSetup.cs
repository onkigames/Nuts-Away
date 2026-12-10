#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

/// <summary>
/// Adds Assets/FBX/Box/Box_Lid.fbx to Assets/Prefabs/Box/Box.prefab as "Lid" (outside the BoxV2 model so it is
/// not coloured as a peg) in exactly the same frame as BoxBase, so it sits on the box opening, and assigns NutBox.lid.
/// Runs once automatically; again from Nuts Away / Box: Add Lid.
/// </summary>
[InitializeOnLoad]
public static class NutsAwayBoxLidSetup
{
    private const string BoxPrefab = "Assets/Prefabs/Box/Box.prefab";
    private const string LidPath = "Assets/FBX/Box/Box_Lid.fbx";
    private const string DoneKey = "NutsAway.BoxLid.v1";

    static NutsAwayBoxLidSetup()
    {
        EditorApplication.delayCall += TryAuto;
        EditorApplication.playModeStateChanged += s => { if (s == PlayModeStateChange.EnteredEditMode) EditorApplication.delayCall += TryAuto; };
    }

    private static void TryAuto()
    {
        if (EditorPrefs.GetBool(DoneKey, false)) return;
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (EditorApplication.isCompiling || EditorApplication.isUpdating) { EditorApplication.delayCall += TryAuto; return; }
        if (Apply()) EditorPrefs.SetBool(DoneKey, true);
    }

    [MenuItem("Nuts Away/Box: Add Lid")]
    private static void Menu()
    {
        if (EditorApplication.isPlaying) { Debug.LogWarning("[NutsAway] Stop play mode first."); return; }
        if (Apply()) EditorPrefs.SetBool(DoneKey, true);
    }

    private static bool Apply()
    {
        var lidModel = AssetDatabase.LoadAssetAtPath<GameObject>(LidPath);
        if (lidModel == null) { Debug.LogWarning("[NutsAway] Missing " + LidPath); return false; }
        if (AssetDatabase.LoadAssetAtPath<GameObject>(BoxPrefab) == null) { Debug.LogWarning("[NutsAway] Missing " + BoxPrefab); return false; }

        var root = PrefabUtility.LoadPrefabContents(BoxPrefab);
        try
        {
            var box = root.GetComponent<NutBox>();
            Transform boxBase = null;
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == "BoxBase") { boxBase = t; break; }
            if (boxBase == null || boxBase.parent == null) { Debug.LogWarning("[NutsAway] Box prefab has no BoxBase (run Box: Use BoxV2 Model first)"); return false; }
            Transform modelRoot = boxBase.parent;   // BoxV2 instance

            var old = root.transform.Find("Lid");
            if (old != null) Object.DestroyImmediate(old.gameObject);

            // container = same pose as the BoxV2 root, so BoxBase's local pose can be copied 1:1
            var container = new GameObject("Lid").transform;
            container.SetParent(root.transform, false);
            container.localPosition = modelRoot.localPosition;
            container.localRotation = modelRoot.localRotation;
            container.localScale = modelRoot.localScale;

            var inst = (GameObject)PrefabUtility.InstantiatePrefab(lidModel, container);
            inst.name = lidModel.name;
            var mf = inst.GetComponentInChildren<MeshFilter>(true);
            Transform meshT = mf != null ? mf.transform : inst.transform;
            if (meshT != inst.transform)
            {
                inst.transform.localPosition = Vector3.zero;
                inst.transform.localRotation = Quaternion.identity;
                inst.transform.localScale = Vector3.one;
            }
            meshT.localPosition = boxBase.localPosition;
            meshT.localRotation = boxBase.localRotation;
            meshT.localScale = boxBase.localScale;
            container.gameObject.SetActive(false);

            if (box != null)
            {
                var so = new SerializedObject(box);
                var prop = so.FindProperty("lid");
                if (prop != null) prop.objectReferenceValue = container;
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            PrefabUtility.SaveAsPrefabAsset(root, BoxPrefab);
            Debug.Log("[NutsAway] Box prefab: lid added (" + LidPath + ")");
            return true;
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }
}
#endif
