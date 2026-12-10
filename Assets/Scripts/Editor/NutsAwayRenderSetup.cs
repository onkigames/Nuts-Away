#if UNITY_EDITOR
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// 1) Uses the Mobile quality level / Mobile_RPAsset everywhere (editor + all platforms).
/// 2) Adds a "TCP2 Outline" Render Objects feature (LightMode "Outline") to Mobile_Renderer,
///    URP only draws the Toony Colors Pro outline pass through it.
/// 3) Materials that have Outline turned on get the matching "(Outline)" shader, the others keep the outline pass off.
/// Runs once automatically in edit mode, or from: Nuts Away / Rendering: Mobile + TCP2 Outline.
/// </summary>
[InitializeOnLoad]
public static class NutsAwayRenderSetup
{
    private const string MobileAsset = "Assets/Settings/Mobile_RPAsset.asset";
    private const string PcAsset = "Assets/Settings/PC_RPAsset.asset";
    private const string DoneKey = "NutsAway.RenderSetup.MobileOutline.v2";
    private const string OutlinePass = "Outline";

    static NutsAwayRenderSetup()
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

    [MenuItem("Nuts Away/Rendering: Mobile + TCP2 Outline")]
    private static void Menu()
    {
        if (EditorApplication.isPlaying) { Debug.LogWarning("[NutsAway] Stop play mode first."); return; }
        if (Run()) EditorPrefs.SetBool(DoneKey, true);
    }

    private static bool Run()
    {
        bool ok = UseMobileQuality();
        // every renderer the pipeline assets really use (ReferenceLook/... in this project)
        foreach (var data in UsedRenderers()) ok &= AddOutlineFeature(data);
        FixMaterials();
        AssetDatabase.SaveAssets();
        return ok;
    }

    // ------------------------------------------------------------------ quality

    private static bool UseMobileQuality()
    {
        var mobile = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>(MobileAsset);
        if (mobile == null) { Debug.LogWarning("[NutsAway] Not found: " + MobileAsset); return false; }

        int index = System.Array.IndexOf(QualitySettings.names, "Mobile");
        if (index < 0) { Debug.LogWarning("[NutsAway] No 'Mobile' quality level"); return false; }

        var qualityAsset = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset").FirstOrDefault();
        if (qualityAsset != null)
        {
            var so = new SerializedObject(qualityAsset);
            var perPlatform = so.FindProperty("m_PerPlatformDefaultQuality");
            if (perPlatform != null && perPlatform.isArray)
                for (int i = 0; i < perPlatform.arraySize; i++)
                {
                    var value = perPlatform.GetArrayElementAtIndex(i).FindPropertyRelative("second");
                    if (value != null) value.intValue = index;
                }
            var current = so.FindProperty("m_CurrentQuality");
            if (current != null) current.intValue = index;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        QualitySettings.SetQualityLevel(index, true);
        GraphicsSettings.defaultRenderPipeline = mobile;   // the default (no quality override) is mobile too
        Debug.Log("[NutsAway] Rendering uses the Mobile quality level (" + MobileAsset + ") on every platform.");
        return true;
    }

    // ------------------------------------------------------------------ outline feature

    private static System.Collections.Generic.List<UniversalRendererData> UsedRenderers()
    {
        var list = new System.Collections.Generic.List<UniversalRendererData>();
        foreach (var path in new[] { MobileAsset, PcAsset })
        {
            var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(path);
            if (asset == null) continue;
            var renderers = new SerializedObject(asset).FindProperty("m_RendererDataList");
            for (int i = 0; renderers != null && i < renderers.arraySize; i++)
                if (renderers.GetArrayElementAtIndex(i).objectReferenceValue is UniversalRendererData d && !list.Contains(d))
                    list.Add(d);
        }
        return list;
    }

    private static bool AddOutlineFeature(UniversalRendererData data)
    {
        if (data == null) return false;

        foreach (var f in data.rendererFeatures)
            if (f is RenderObjects ro && ro.settings.filterSettings.PassNames != null &&
                ro.settings.filterSettings.PassNames.Contains(OutlinePass))
            {
                ro.SetActive(true);
                return true;   // already there
            }

        var feature = ScriptableObject.CreateInstance<RenderObjects>();
        feature.name = "TCP2 Outline";
        feature.settings.passTag = "TCP2 Outline";
        feature.settings.Event = RenderPassEvent.AfterRenderingOpaques;
        feature.settings.filterSettings.RenderQueueType = RenderQueueType.Opaque;
        feature.settings.filterSettings.LayerMask = ~0;
        feature.settings.filterSettings.PassNames = new[] { OutlinePass };
        AssetDatabase.AddObjectToAsset(feature, data);
        AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out _, out long localId);

        var so = new SerializedObject(data);
        var features = so.FindProperty("m_RendererFeatures");
        var map = so.FindProperty("m_RendererFeatureMap");
        features.arraySize++;
        features.GetArrayElementAtIndex(features.arraySize - 1).objectReferenceValue = feature;
        map.arraySize++;
        map.GetArrayElementAtIndex(map.arraySize - 1).longValue = localId;
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(data);
        Debug.Log("[NutsAway] Added 'TCP2 Outline' (Render Objects, LightMode Outline) to " + AssetDatabase.GetAssetPath(data));
        return true;
    }

    // ------------------------------------------------------------------ materials

    private static void FixMaterials()
    {
        // The Toony Colors inspector only swaps the shader when Outline is toggled, it never turns the pass
        // back on. So the "Outline" pass must stay enabled on every material (shaders without outline have no
        // such pass, so this changes nothing for them). v1 of this script disabled it: undo that here.
        int changed = 0;
        foreach (var guid in AssetDatabase.FindAssets("t:Material", new[] { "Assets" }))
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
            if (mat == null || mat.shader == null || !mat.shader.name.StartsWith("Toony Colors Pro 2/Hybrid")) continue;
            bool dirty = false;
            if (mat.HasProperty("_UseOutline") && mat.GetFloat("_UseOutline") > 0f && !mat.shader.name.Contains("Outline"))
            {
                var outline = Shader.Find(mat.shader.name + " (Outline)") ?? Shader.Find(mat.shader.name + " Outline");
                if (outline != null) { mat.shader = outline; dirty = true; }
            }
            if (!mat.GetShaderPassEnabled(OutlinePass)) { mat.SetShaderPassEnabled(OutlinePass, true); dirty = true; }
            if (dirty) { EditorUtility.SetDirty(mat); changed++; }
        }
        if (changed > 0) Debug.Log("[NutsAway] Outline pass re-enabled / shader fixed on " + changed + " Toony Colors materials.");
    }
}
#endif
