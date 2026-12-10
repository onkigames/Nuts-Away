#if UNITY_EDITOR
using System.Linq;
using SpiralScrews;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Splines;

/// <summary>
/// Builds the Nuts Away scene: pipe prefab, board, game manager (boxes + 5 slots), level loader, HUD, camera.
/// Tools > Nuts Away > Setup Scene. Runs once automatically in Assets/Scenes/Spline.unity.
/// Safe to run again: existing objects are reused, not duplicated.
/// </summary>
[InitializeOnLoad]
public static class NutsAwaySceneSetup
{
    private const string ScenePath = "Assets/Scenes/Spline.unity";
    private const string PipePrefabPath = "Assets/Prefabs/Pipe/Pipe.prefab";
    private const string BoxPrefabPath = "Assets/Prefabs/Box/Box.prefab";
    private const string BeadPrefabPath = "Assets/Prefabs/Bead/Bead.prefab";
    private const string CapModelPath = "Assets/FBX/Box/END CUBE.fbx";
    private const string LevelsPath = "Assets/Levels/NutsAwayLevels.json";

    // layout (world units), camera looks down +Z
    private static readonly Vector3 CameraPos = new Vector3(0f, 0f, -33.53f);
    private static readonly Vector3 BoardPos = new Vector3(0f, -3f, 0f);
    private const float UnitsPerPixel = 0.035f;
    private static readonly Vector3 BoxLeft = new Vector3(-2.4f, 8.2f, 0f);
    private static readonly Vector3 BoxRight = new Vector3(2.4f, 8.2f, 0f);
    private static readonly Vector3 BoxEnter = new Vector3(10f, 8.2f, 0f);
    private static readonly Vector3 BoxExit = new Vector3(0f, 14f, 0f);
    private static readonly Vector3 SlotRowPos = new Vector3(0f, 5.2f, 0f);
    private const int SlotCount = 5;
    private const float SlotSpacing = 1.35f;

    private static string AutoKey => "NutsAwaySetupDone_" + Application.dataPath;

    static NutsAwaySceneSetup()
    {
        EditorApplication.delayCall += AutoRun;
    }

    private static void AutoRun()
    {
        if (EditorPrefs.GetBool(AutoKey, false) || EditorApplication.isPlayingOrWillChangePlaymode) return;
        var scene = SceneManager.GetActiveScene();
        if (scene.path != ScenePath) return;
        EditorPrefs.SetBool(AutoKey, true);
        if (Object.FindFirstObjectByType<NutsAwayLevelLoader>() != null) return;
        Setup();
    }

    [MenuItem("Tools/Nuts Away/Setup Scene")]
    public static void Setup()
    {
        var scene = SceneManager.GetActiveScene();
        var pipePrefab = EnsurePipePrefab();
        var boxPrefab = AssetDatabase.LoadAssetAtPath<NutBox>(BoxPrefabPath);
        var levels = AssetDatabase.LoadAssetAtPath<TextAsset>(LevelsPath);

        // hand-made test pipes: keep them, but off (the loader builds the pipes now)
        foreach (var rod in Object.FindObjectsByType<RodGenerator>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (rod.gameObject.scene.IsValid()) rod.gameObject.SetActive(false);

        // camera
        var cam = Camera.main;
        if (cam != null)
        {
            cam.transform.SetPositionAndRotation(CameraPos, Quaternion.identity);
            cam.orthographic = false;
            cam.fieldOfView = 34.9f;
        }

        // board
        var board = FindOrCreate("Board", null);
        board.position = BoardPos;
        board.rotation = Quaternion.identity;

        // game
        var gameTf = FindOrCreate("NutsAwayGame", null);
        var game = gameTf.GetComponent<NutsAwayGame>();
        if (game == null) game = gameTf.gameObject.AddComponent<NutsAwayGame>();
        var left = FindOrCreate("Box Point L", gameTf); left.position = BoxLeft;
        var right = FindOrCreate("Box Point R", gameTf); right.position = BoxRight;
        var enter = FindOrCreate("Box Enter", gameTf); enter.position = BoxEnter;
        var exit = FindOrCreate("Box Exit", gameTf); exit.position = BoxExit;
        var row = FindOrCreate("Slot Row", gameTf); row.position = SlotRowPos;
        var slots = new Transform[SlotCount];
        for (int i = 0; i < SlotCount; i++)
        {
            var s = FindOrCreate("Slot " + i, row);
            s.localPosition = new Vector3((i - (SlotCount - 1) * 0.5f) * SlotSpacing, 0f, 0f);
            EnsureSlotMarker(s);
            slots[i] = s;
        }

        var so = new SerializedObject(game);
        so.FindProperty("boxPrefab").objectReferenceValue = boxPrefab;
        SetArray(so.FindProperty("activeBoxPoints"), left, right);
        so.FindProperty("boxEnterPoint").objectReferenceValue = enter;
        so.FindProperty("boxExitPoint").objectReferenceValue = exit;
        so.FindProperty("autoBoxQueue").boolValue = false;
        var extraSlots = so.FindProperty("extraSlots");
        extraSlots.arraySize = slots.Length;
        for (int i = 0; i < slots.Length; i++)
        {
            var extraSlot = slots[i].GetComponent<ExtraSlot>();
            if (extraSlot == null) extraSlot = slots[i].gameObject.AddComponent<ExtraSlot>();
            extraSlots.GetArrayElementAtIndex(i).objectReferenceValue = extraSlot;
        }
        so.FindProperty("slotRow").objectReferenceValue = row;
        so.FindProperty("slotCount").intValue = SlotCount;
        so.FindProperty("rods").ClearArray();
        so.ApplyModifiedPropertiesWithoutUndo();

        // loader + hud
        var loaderTf = FindOrCreate("LevelLoader", null);
        var loader = loaderTf.GetComponent<NutsAwayLevelLoader>();
        if (loader == null) loader = loaderTf.gameObject.AddComponent<NutsAwayLevelLoader>();
        if (loaderTf.GetComponent<NutsAwayHud>() == null) loaderTf.gameObject.AddComponent<NutsAwayHud>();
        var lo = new SerializedObject(loader);
        lo.FindProperty("levelsJson").objectReferenceValue = levels;
        lo.FindProperty("pipePrefab").objectReferenceValue = pipePrefab;
        lo.FindProperty("boardRoot").objectReferenceValue = board;
        lo.FindProperty("game").objectReferenceValue = game;
        lo.FindProperty("unitsPerPixel").floatValue = UnitsPerPixel;
        lo.FindProperty("maxLevels").intValue = 0;
        lo.ApplyModifiedPropertiesWithoutUndo();

        if (boxPrefab == null) Debug.LogWarning("[NutsAway] " + BoxPrefabPath + " has no NutBox component");
        if (levels == null) Debug.LogWarning("[NutsAway] Level JSON missing: " + LevelsPath);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Selection.activeTransform = loaderTf;
        Debug.Log("[NutsAway] Scene ready. Press Play.");
    }

    // ------------------------------------------------------------ pipe prefab

    private static RodGenerator EnsurePipePrefab()
    {
        var existing = AssetDatabase.LoadAssetAtPath<RodGenerator>(PipePrefabPath);
        if (existing != null) return existing;

        if (!AssetDatabase.IsValidFolder("Assets/Prefabs/Pipe")) AssetDatabase.CreateFolder("Assets/Prefabs", "Pipe");

        // The hand-made test rod supplies materials, screw settings, bead and cap prefabs.
        var template = Object.FindObjectsByType<RodGenerator>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .FirstOrDefault(r => r.gameObject.scene.IsValid());

        var go = new GameObject("Pipe");
        var container = go.AddComponent<SplineContainer>();
        if (container.Splines.Count == 0) container.AddSpline();
        go.AddComponent<MeshFilter>();
        var mr = go.AddComponent<MeshRenderer>();
        var screw = go.AddComponent<SpiralScrew>();
        var rod = go.AddComponent<RodGenerator>();

        if (template != null)
        {
            var tRenderer = template.GetComponent<MeshRenderer>();
            if (tRenderer != null) mr.sharedMaterials = tRenderer.sharedMaterials;
            var tScrew = template.GetComponent<SpiralScrew>();
            if (tScrew != null) EditorUtility.CopySerialized(tScrew, screw);
            EditorUtility.CopySerialized(template, rod);
        }

        screw.splineContainer = container;
        screw.splineIndex = 0;

        var r = new SerializedObject(rod);
        r.FindProperty("splineContainer").objectReferenceValue = container;
        r.FindProperty("beads").ClearArray();
        r.FindProperty("nuts").ClearArray();
        r.FindProperty("locks").ClearArray();
        r.FindProperty("startOpen").boolValue = true;
        r.FindProperty("endOpen").boolValue = false;
        r.FindProperty("hideWhenEmpty").boolValue = true;
        r.FindProperty("layout").enumValueIndex = (int)NutLayout.Spread;
        if (r.FindProperty("beadPrefab").objectReferenceValue == null)
            r.FindProperty("beadPrefab").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Bead>(BeadPrefabPath);
        if (r.FindProperty("capPrefab").objectReferenceValue == null)
            r.FindProperty("capPrefab").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(CapModelPath);
        r.ApplyModifiedPropertiesWithoutUndo();

        go.GetComponent<MeshFilter>().sharedMesh = null;   // generated at runtime
        var prefab = PrefabUtility.SaveAsPrefabAsset(go, PipePrefabPath);
        Object.DestroyImmediate(go);
        return prefab.GetComponent<RodGenerator>();
    }

    // ------------------------------------------------------------ helpers

    private static Transform FindOrCreate(string name, Transform parent)
    {
        Transform t = null;
        if (parent != null) t = parent.Find(name);
        else
        {
            foreach (var root in SceneManager.GetActiveScene().GetRootGameObjects())
                if (root.name == name) { t = root.transform; break; }
        }
        if (t != null) return t;
        t = new GameObject(name).transform;
        if (parent != null) t.SetParent(parent, false);
        return t;
    }

    private static void EnsureSlotMarker(Transform slot)
    {
        if (slot.Find("Marker") != null) return;
        var marker = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        marker.name = "Marker";
        Object.DestroyImmediate(marker.GetComponent<Collider>());
        marker.transform.SetParent(slot, false);
        marker.transform.localPosition = new Vector3(0f, 0f, 0.6f);
        marker.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        marker.transform.localScale = new Vector3(1.15f, 0.05f, 1.15f);
        var renderer = marker.GetComponent<MeshRenderer>();
        var block = new MaterialPropertyBlock();
        block.SetColor("_BaseColor", new Color(0.79f, 0.73f, 0.87f));
        renderer.SetPropertyBlock(block);
    }

    private static void SetArray(SerializedProperty prop, params Transform[] items)
    {
        prop.arraySize = items.Length;
        for (int i = 0; i < items.Length; i++) prop.GetArrayElementAtIndex(i).objectReferenceValue = items[i];
    }
}
#endif
