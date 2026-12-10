#if UNITY_EDITOR
using System.IO;
using TMPro;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Builds Assets/Prefabs/Lock/PipeLock.prefab from the Bus Sort Jam padlock (Assets/FBX/Lock/Lock.fbx + Lock.controller):
/// gold / dark URP Lit materials, model centred and sized to the pipe, count text in front, PipeLock wired up.
/// Then assigns it as lockPrefab on every RodGenerator (prefabs + open scenes).
/// Runs once automatically; again from Nuts Away / Lock: Build Padlock Prefab.
/// </summary>
[InitializeOnLoad]
public static class NutsAwayLockSetup
{
    private const string Folder = "Assets/FBX/Lock";
    private const string ModelPath = Folder + "/Lock.fbx";
    private const string ControllerPath = Folder + "/Lock.controller";
    private const string GoldPath = Folder + "/LockGold.mat";
    private const string DarkPath = Folder + "/LockDark.mat";
    private const string PrefabPath = "Assets/Prefabs/Lock/PipeLock.prefab";
    private const float ModelHeight = 1.15f;   // pipe-local units (the old ring was 0.75 wide)
    private const string DoneKey = "NutsAway.PadLock.v1";

    static NutsAwayLockSetup()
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

    [MenuItem("Nuts Away/Lock: Build Padlock Prefab")]
    private static void Menu()
    {
        if (EditorApplication.isPlaying) { Debug.LogWarning("[NutsAway] Stop play mode first."); return; }
        if (Apply()) EditorPrefs.SetBool(DoneKey, true);
    }

    private static Material Mat(string path, Color color)
    {
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat != null) return mat;
        var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        mat = new Material(shader);
        mat.SetColor("_BaseColor", color);
        mat.SetColor("_Color", color);
        mat.SetFloat("_Smoothness", 0.55f);
        mat.SetFloat("_Metallic", 0.15f);
        AssetDatabase.CreateAsset(mat, path);
        return mat;
    }

    private static bool Apply()
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
        if (model == null) { Debug.LogWarning("[NutsAway] Missing " + ModelPath); return false; }
        var controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(ControllerPath);
        var gold = Mat(GoldPath, new Color(1f, 0.80f, 0.27f));
        var dark = Mat(DarkPath, new Color(0.24f, 0.24f, 0.27f));

        var root = new GameObject("PipeLock");
        try
        {
            var pivot = new GameObject("Pivot").transform;
            pivot.SetParent(root.transform, false);

            var inst = (GameObject)PrefabUtility.InstantiatePrefab(model, pivot);
            inst.name = "Padlock";
            var animator = inst.GetComponent<Animator>();
            if (animator == null) animator = inst.AddComponent<Animator>();
            animator.runtimeAnimatorController = controller;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            animator.applyRootMotion = false;

            Renderer bodyRenderer = null;
            float biggest = -1f;
            foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    string n = mats[i] != null ? mats[i].name : "";
                    mats[i] = n.Contains("Lock2") ? dark : gold;   // Lock2 = dark keyhole, Lock1/Lock3 = gold
                }
                r.sharedMaterials = mats;
                if (r is SkinnedMeshRenderer smr) smr.updateWhenOffscreen = true;
                float v = r.bounds.size.sqrMagnitude;
                if (v > biggest) { biggest = v; bodyRenderer = r; }
            }

            // size + centre on the pipe
            Bounds b = Bounds(inst);
            float h = Mathf.Max(1e-4f, b.size.y);
            inst.transform.localScale *= ModelHeight / h;
            b = Bounds(inst);
            inst.transform.position -= b.center;
            b = Bounds(inst);

            // number on the front (+Z faces the camera), on the body
            Vector3 front = bodyRenderer != null ? bodyRenderer.bounds.center : b.center;
            var textGo = new GameObject("Count");
            textGo.transform.SetParent(pivot, false);
            textGo.transform.localPosition = new Vector3(front.x, front.y - b.size.y * 0.08f, b.max.z + 0.03f);
            textGo.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            var text = textGo.AddComponent<TextMeshPro>();
            text.font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/UI/NutsAway/Fonts/Mikado-Black SDF.asset");
            text.alignment = TextAlignmentOptions.Center;
            text.fontSize = 5.5f;
            text.fontStyle = FontStyles.Bold;
            text.color = Color.white;
            text.text = "3";
            text.rectTransform.sizeDelta = new Vector2(1.5f, 1f);

            var pl = root.AddComponent<PipeLock>();
            var so = new SerializedObject(pl);
            so.FindProperty("countText").objectReferenceValue = text;
            so.FindProperty("body").objectReferenceValue = inst.transform;
            so.FindProperty("pivot").objectReferenceValue = pivot;
            so.FindProperty("animator").objectReferenceValue = animator;
            so.ApplyModifiedPropertiesWithoutUndo();

            Directory.CreateDirectory(Path.GetDirectoryName(PrefabPath));
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            AssignToRods(prefab.GetComponent<PipeLock>());
            Debug.Log("[NutsAway] Padlock lock prefab built: " + PrefabPath);
            return true;
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    private static Bounds Bounds(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>(true);
        if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
        var b = rs[0].bounds;
        for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
        return b;
    }

    private static void AssignToRods(PipeLock lockPrefab)
    {
        int count = 0;
        foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (path == PrefabPath) continue;
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (go == null || go.GetComponentInChildren<RodGenerator>(true) == null) continue;
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                bool changed = false;
                foreach (var rod in root.GetComponentsInChildren<RodGenerator>(true))
                    changed |= Set(rod, lockPrefab);
                if (changed) { PrefabUtility.SaveAsPrefabAsset(root, path); count++; }
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        foreach (var rod in Object.FindObjectsByType<RodGenerator>(FindObjectsInactive.Include))
            if (!EditorUtility.IsPersistent(rod) && Set(rod, lockPrefab))
            {
                EditorUtility.SetDirty(rod);
                UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(rod.gameObject.scene);
                count++;
            }
        UnityEditor.SceneManagement.EditorSceneManager.SaveOpenScenes();
        Debug.Log("[NutsAway] Padlock assigned to " + count + " pipe prefab(s)/scene object(s)");
    }

    private static bool Set(RodGenerator rod, PipeLock lockPrefab)
    {
        var so = new SerializedObject(rod);
        var prop = so.FindProperty("lockPrefab");
        if (prop == null || prop.objectReferenceValue == lockPrefab) return false;
        prop.objectReferenceValue = lockPrefab;
        so.ApplyModifiedPropertiesWithoutUndo();
        return true;
    }
}
#endif
