using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class PipeBlockedFeedbackFX : MonoBehaviour
{
    [Header("Hybrid red + TCP2 rim")]
    [SerializeField] Color flashColor = new Color(1f, .25f, .25f);
    [SerializeField] Color rimColor = new Color(1f, .50f, .40f);
    [SerializeField, Range(0,1)] float baseBlend = .85f;
    [SerializeField, Range(0,1)] float rimIntensity = .4f;
    [SerializeField, Min(0)] float attack = .055f, hold = .095f, recovery = .28f;
    [SerializeField] bool affectCaps = true;
    [SerializeField] Renderer[] additionalRenderers;
    static readonly string[] Names = {"_BaseColor", "_Color", "_MatCapColor", "_SColor", "_SpecularColor", "_RimColor"};
    sealed class Slot {
        public Renderer renderer; public int index; public MaterialPropertyBlock original, working;
        public bool hadIndexed; public Color[] colors = new Color[Names.Length]; public bool[] has = new bool[Names.Length];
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
                for(int j=0;j<Names.Length;j++) {
                    int id=Shader.PropertyToID(Names[j]); s.has[j]=m.HasProperty(id);
                    if(s.has[j]) s.colors[j]=s.working.HasColor(id)?s.working.GetColor(id):m.GetColor(id);
                }
                slots.Add(s);
            }
        }
    }
    void Update() {
        if (!playing) return;
        elapsed += Time.deltaTime;
        if (elapsed < attack) { float t=elapsed/Mathf.Max(.0001f,attack); weight=Mathf.Lerp(startWeight,1,1-(1-t)*(1-t)); }
        else if (elapsed < attack+hold) weight=1;
        else if (elapsed < attack+hold+recovery) { float t=(elapsed-attack-hold)/Mathf.Max(.0001f,recovery); weight=(1-t)*(1-t)*(1-t); }
        else { Restore(); return; }
        foreach(var s in slots) {
            if(!s.renderer) continue;
            for(int j=0;j<Names.Length;j++) {
                if(!s.has[j]) continue;
                Color c=s.colors[j]; Color target=flashColor;
                float blend=baseBlend;
                if(j==2 || j==3 || j==4) { float peak=Mathf.Max(c.r,Mathf.Max(c.g,c.b)); target=flashColor*peak; }
                if(j==5) { target=rimColor; target.a=rimIntensity; blend=1; }
                else target.a=c.a;
                s.working.SetColor(Names[j],Color.Lerp(c,target,weight*blend));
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
