using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class PipeBlockedFeedbackFX : MonoBehaviour
{
    [Header("Hybrid red + TCP2 rim")]
    [SerializeField] Color flashColor = new Color(1f, .25f, .25f);
    [SerializeField] Color rimColor = new Color(1f, .50f, .40f);
    [SerializeField, Range(0,1)] float baseBlend = .4f;
    [SerializeField, Range(0,1)] float rimIntensity = .3f;
    [SerializeField, Min(0)] float attack = .055f, hold = .095f, recovery = .28f;
    [SerializeField] bool affectCaps = true;
    [Header("V1.2 - brightness protection")]
    [SerializeField] bool preserveBrightness = true;
    [SerializeField] Renderer[] additionalRenderers;
    static readonly int BaseId = Shader.PropertyToID("_BaseColor");
    static readonly int LegacyColorId = Shader.PropertyToID("_Color");
    static readonly int RimId = Shader.PropertyToID("_RimColor");
    sealed class Slot {
        public Renderer renderer; public int index; public MaterialPropertyBlock original, working;
        public bool hadIndexed; public int baseId; public bool hasBase, hasRim; public Color originalBase, originalRim, targetBase, targetRim;
    }
    readonly List<Slot> slots = new List<Slot>();
    float elapsed, startWeight, weight; bool playing;
    public static void Play(RodGenerator rod) {
        if (!rod || !rod.isActiveAndEnabled) return;
        var fx = rod.GetComponent<PipeBlockedFeedbackFX>();
        if (!fx) fx = rod.gameObject.AddComponent<PipeBlockedFeedbackFX>();
        if (fx.isActiveAndEnabled) fx.Trigger();
    }
    [ContextMenu("Preview Flash (Play Mode)")]
    public void Trigger() {
        if (!Application.isPlaying) return;
        if (!playing) { Capture(); weight = 0; }
        startWeight = weight; elapsed = 0; playing = slots.Count > 0;
    }
    void Capture() {
        slots.Clear(); var targets = new HashSet<Renderer>();
        foreach (var d in GetComponentsInChildren<SplineMeshDeformer>())
            foreach (var r in d.GetComponents<Renderer>()) targets.Add(r);
        if (affectCaps) foreach (Transform child in transform)
            if (child.name == "Cap") foreach (var r in child.GetComponentsInChildren<Renderer>()) targets.Add(r);
        if (additionalRenderers != null) foreach (var r in additionalRenderers) if (r) targets.Add(r);
        foreach (var r in targets) {
            if (!r || r.GetComponentInParent<Bead>() || r.GetComponentInParent<PipeLock>()) continue;
            var materials = r.sharedMaterials;
            for (int i=0;i<materials.Length;i++) {
                var m = materials[i]; if (!m) continue;
                var s = new Slot { renderer=r, index=i, original=new MaterialPropertyBlock(), working=new MaterialPropertyBlock() };
                r.GetPropertyBlock(s.original,i); s.hadIndexed=!s.original.isEmpty;
                if (s.hadIndexed) r.GetPropertyBlock(s.working,i); else r.GetPropertyBlock(s.working);
                // Prefer TCP2/URP base color; do not tint legacy alias twice.
                s.baseId = m.HasProperty(BaseId) ? BaseId : LegacyColorId;
                s.hasBase = m.HasProperty(s.baseId);
                s.hasRim = m.HasProperty(RimId);
                if (s.hasBase) s.originalBase = ReadShaderColor(s.working, m, s.baseId, false);
                if (s.hasRim) s.originalRim = ReadShaderColor(s.working, m, RimId, true);
                if (!s.hasBase && !s.hasRim) continue;
                if (s.hasBase) s.targetBase = BrightTarget(s.originalBase, flashColor);
                if (s.hasRim) s.targetRim = BrightTarget(s.originalRim, rimColor);
                slots.Add(s);
            }
        }
    }
    // TCP2 BaseColor is a regular Color; RimColor is an HDR Color.
    static Color ToShaderColor(Color c) {
        if (QualitySettings.activeColorSpace == ColorSpace.Linear) {
            float a = c.a; c = c.linear; c.a = a;
        }
        return c;
    }
    static Color ReadShaderColor(MaterialPropertyBlock block, Material material, int id, bool hdr) {
        if (block.HasColor(id) || block.HasVector(id)) {
            Vector4 v = block.GetVector(id);
            return new Color(v.x,v.y,v.z,v.w);
        }
        Color c = material.GetColor(id);
        return hdr ? c : ToShaderColor(c);
    }
    static float Luminance(Color c) {
        return .2126f*c.r + .7152f*c.g + .0722f*c.b;
    }
    Color BrightTarget(Color original, Color requested) {
        Color target = ToShaderColor(requested);
        target.a = original.a;
        if (preserveBrightness) {
            float l = Luminance(target);
            float floor = Luminance(original);
            if (l < floor) {
                // Lift toward white instead of clipping individual RGB channels.
                float amount = Mathf.Clamp01((floor-l)/Mathf.Max(.0001f,1f-l));
                target.r = Mathf.Lerp(target.r,1f,amount);
                target.g = Mathf.Lerp(target.g,1f,amount);
                target.b = Mathf.Lerp(target.b,1f,amount);
                // Also support an original HDR color brighter than white.
                float corrected = Luminance(target);
                if (corrected < floor && corrected > .0001f) {
                    float scale = floor/corrected;
                    target.r *= scale; target.g *= scale; target.b *= scale;
                }
            }
        }
        return target;
    }
    static void WriteShaderColor(MaterialPropertyBlock block, int id, Color c) {
        block.SetVector(id, new Vector4(c.r,c.g,c.b,c.a));
    }
    void Update() {
        if (!playing) return;
        elapsed += Time.deltaTime;
        if (elapsed < attack) { float t=elapsed/Mathf.Max(.0001f,attack); weight=Mathf.Lerp(startWeight,1,1-(1-t)*(1-t)); }
        else if (elapsed < attack+hold) weight=1;
        else if (elapsed < attack+hold+recovery) { float t=(elapsed-attack-hold)/Mathf.Max(.0001f,recovery); weight=1f-Mathf.SmoothStep(0f,1f,t); }
        else { Restore(); return; }
        foreach(var s in slots) {
            if(!s.renderer) continue;
            if (s.hasBase) {
                Color target = s.targetBase;
                WriteShaderColor(s.working, s.baseId, Color.Lerp(s.originalBase, target, weight * baseBlend));
            }
            if (s.hasRim) {
                Color target = s.targetRim;
                WriteShaderColor(s.working, RimId, Color.Lerp(s.originalRim, target, weight * rimIntensity));
            }
            s.renderer.SetPropertyBlock(s.working,s.index);
        }
    }
    void Restore() {
        foreach(var s in slots) if(s.renderer) s.renderer.SetPropertyBlock(s.hadIndexed?s.original:null,s.index);
        slots.Clear(); playing=false; weight=0;
    }
    void OnDisable() { Restore(); }
}
