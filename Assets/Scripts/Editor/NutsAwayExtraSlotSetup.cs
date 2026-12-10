#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Slot model = Assets/FBX/Extra Slot/ExtraSlotV1.prefab:
/// puts it on NutsAwayGame.extraSlotPrefab (the slot Play On adds) and replaces the marker of every temporary slot
/// with an instance of it (once; again from Nuts Away / Rebuild Slot Models).</summary>
[InitializeOnLoad]
public static class NutsAwayExtraSlotSetup
{
    private const string PrefabPath = "Assets/FBX/Extra Slot/Slot 0.prefab";
    private const string SlotsKey = "NutsAway.SlotModels.v2";

    static NutsAwayExtraSlotSetup()
    {
        EditorApplication.delayCall += TryAuto;
        EditorApplication.playModeStateChanged += s =>
        {
            if (s == PlayModeStateChange.EnteredEditMode) EditorApplication.delayCall += TryAuto;
        };
    }

    private static void TryAuto()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (EditorApplication.isCompiling || EditorApplication.isUpdating) { EditorApplication.delayCall += TryAuto; return; }
        Assign(false);
        if (!EditorPrefs.GetBool(SlotsKey, false) && RebuildSlots()) EditorPrefs.SetBool(SlotsKey, true);
    }

    [MenuItem("Nuts Away/Rebuild Slot Models")]
    private static void RebuildMenu()
    {
        if (EditorApplication.isPlaying) { Debug.LogWarning("[NutsAway] Stop play mode first."); return; }
        if (RebuildSlots()) EditorPrefs.SetBool(SlotsKey, true);
    }

    /// <summary>Every temporary slot: old marker out, ExtraSlotV1 prefab instance in (with the prefab's local pose).</summary>
    private static bool RebuildSlots()
    {
        var game = Object.FindFirstObjectByType<NutsAwayGame>(FindObjectsInactive.Include);
        if (game == null) return false;
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (prefab == null) { Debug.LogWarning("[NutsAway] Missing " + PrefabPath); return false; }
        var so = new SerializedObject(game);
        var slots = so.FindProperty("extraSlots");
        if (slots == null) return false;
        if (slots.arraySize == 0 || slots.GetArrayElementAtIndex(0).objectReferenceValue == null)
        {
            // slots were deleted: make them again under the slot row (same layout the game uses at runtime)
            var row = so.FindProperty("slotRow").objectReferenceValue as Transform;
            if (row == null) { Debug.LogWarning("[NutsAway] NutsAwayGame has no Slot Row"); return false; }
            int n = Mathf.Max(1, so.FindProperty("slotCount").intValue);
            float spacing = so.FindProperty("slotSpacing").floatValue;
            for (int c = row.childCount - 1; c >= 0; c--) Object.DestroyImmediate(row.GetChild(c).gameObject);
            slots.arraySize = n;
            for (int i = 0; i < n; i++)
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                instance.name = "Slot " + i;
                var t = instance.transform;
                t.SetParent(row, false);
                t.localPosition = new Vector3((i - (n - 1) * 0.5f) * spacing, 0f, 0f);
                slots.GetArrayElementAtIndex(i).objectReferenceValue = instance.GetComponent<ExtraSlot>();
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        int count = 0;
        for (int i = 0; i < slots.arraySize; i++)
        {
            var component = slots.GetArrayElementAtIndex(i).objectReferenceValue as ExtraSlot;
            if (component == null) continue;
            var slot = component.transform;
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, slot.parent);
            inst.name = slot.name;
            inst.transform.localPosition = slot.localPosition;
            inst.transform.localRotation = slot.localRotation;
            inst.transform.localScale = slot.localScale;
            slots.GetArrayElementAtIndex(i).objectReferenceValue = inst.GetComponent<ExtraSlot>();
            Object.DestroyImmediate(slot.gameObject);
            count++;
        }
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorSceneManager.MarkSceneDirty(game.gameObject.scene);
        EditorSceneManager.SaveScene(game.gameObject.scene);
        Debug.Log("[NutsAway] " + count + " slots now use " + PrefabPath);
        return true;
    }

    [MenuItem("Nuts Away/Assign Extra Slot Model")]
    private static void Menu()
    {
        if (EditorApplication.isPlaying) { Debug.LogWarning("[NutsAway] Stop play mode first."); return; }
        Assign(true);
    }

    private static void Assign(bool force)
    {
        var game = Object.FindFirstObjectByType<NutsAwayGame>(FindObjectsInactive.Include);
        if (game == null) return;
        var so = new SerializedObject(game);
        var prop = so.FindProperty("extraSlotPrefab");
        if (prop == null || (!force && prop.objectReferenceValue is ExtraSlot)) return;
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (prefab == null) { Debug.LogWarning("[NutsAway] Missing " + PrefabPath); return; }
        prop.objectReferenceValue = prefab.GetComponent<ExtraSlot>();
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(game);
        EditorSceneManager.MarkSceneDirty(game.gameObject.scene);
        EditorSceneManager.SaveScene(game.gameObject.scene);
        Debug.Log("[NutsAway] Extra slot model set to " + PrefabPath);
    }
}
#endif
