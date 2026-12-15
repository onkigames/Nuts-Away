using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class PipeBlockedFeedbackFX : MonoBehaviour
{
    [Header("Hybrid red + TCP2 rim")]
    [SerializeField] Color flashColor = new Color(1f, .25f, .25f);
    [SerializeField] Color rimColor = new Color(1f, .50f, .40f);
    [SerializeField, Range(0,1)] float baseBlend = .25f;
    [SerializeField, Range(0,1)] float rimIntensity = .2f;
    [SerializeField, Min(0)] float attack = .055f, hold = .095f, recovery = .28f;
    [SerializeField] bool affectCaps = true;
    [SerializeField] Renderer[] additionalRenderers;
    static readonly int BaseId = Shader.PropertyToID("_BaseColor");
    static readonly int LegacyColorId = Shader.PropertyToID("_Color");
    static readonly int RimId = Shader.PropertyToID("_RimColor");
    sealed class Slot {
        public Renderer renderer; public int index; public MaterialPropertyBlock original, working;
        public bool hadIndexed; public int baseId; public bool hasBase, hasRim; public Color originalBase, originalRim;
    }
    readonly List<Slot> slots = new List<Slot>();
    float elapsed, startWeight, weight; bool playing;
    public static void Play(RodGenerator rod) {
        if (!rod || !rod.isActiveAndEnabled) return;
        NutsAwaySfx.Play(NutsAwaySfx.Sfx.Wrong);   // red flash = wrong tap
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
                if (s.hasBase) s.originalBase = ReadColor(s.working, m, s.baseId);
                if (s.hasRim) s.originalRim = ReadColor(s.working, m, RimId);
                if (!s.hasBase && !s.hasRim) continue;
                slots.Add(s);
            }
        }
    }
    static Color ReadColor(MaterialPropertyBlock block, Material material, int id) {
        return block.HasColor(id) ? block.GetColor(id) : material.GetColor(id);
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
                Color target = flashColor;
                target.a = s.originalBase.a;
                s.working.SetColor(s.baseId, Color.Lerp(s.originalBase, target, weight * baseBlend));
            }
            if (s.hasRim) {
                Color target = rimColor;
                target.a = s.originalRim.a;
                s.working.SetColor(RimId, Color.Lerp(s.originalRim, target, weight * rimIntensity));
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
