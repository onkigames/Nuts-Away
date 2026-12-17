using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class PipeGhostOutlineFX : MonoBehaviour
{
    [Header("Ghost outline вЂ” world units")]
    [Min(.01f)] public float dashLength = .30f;
    [Min(.01f)] public float dashGap = .15f;
    [Min(.005f)] public float lineWidth = .055f;
    [Min(1f)] public float radiusMultiplier = 1.15f;
    [Min(.1f)] public float duration = .75f;
    [Min(0f)] public float depthBehind = .04f;
    public Color ghostColor = new Color(.863f, .906f, 1f, 1f);
    [Header("Expanding glow вЂ” inner soft fade")]
    public bool enableGlowWave = true;
    [Min(1f)] public float startRadiusMultiplier = 1.25f;
    [Min(1f)] public float endRadiusMultiplier = 6f;
    [Min(.01f)] public float glowDuration = .48f;
    [Min(.005f)] public float glowWidth = .22f;
    [Range(0f,1f)] public float glowIntensity = 1f;
    [Range(.01f,1f)] public float innerSoftness = 1f;
    [Range(.01f,1f)] public float outerSoftness = .25f;
    [Min(0f)] public float startDelay = .035f;
    [Range(0f,.95f)] public float glowFadeStart = .05f;
    [Range(1f,3f)] public float glowFadePower = 2.85f;
    public Color glowColor = new Color(.898f,.922f,1f,1f);
    [Header("V4 вЂ” distance field (mobile)")]
    [Range(128,512)] public int sdfMaxResolution = 384;
    [Min(.005f)] public float sdfWorldTexel = .018f;
    [Header("V3 вЂ” completion pulse")]
    public bool enableWhiteFlash = true;
    [Min(.01f)] public float whiteFlashDuration = .2f;
    [Range(0f,1f)] public float whiteFlashIntensity = 1f;
    public Color whiteFlashColor = Color.white;
    [Min(0f)] public float fallStartDelay = .05f;
    private readonly List<GameObject> flashObjects = new List<GameObject>();
    private Material flashMaterial;

    [ContextMenu("Apply V4 Glow Preset (keep dashed settings)")]
    private void ApplyV3Preset()
    {
        enableGlowWave = true; startRadiusMultiplier = 1.25f; endRadiusMultiplier = 6f;
        glowDuration = .48f; glowWidth = .22f; glowIntensity = 1f;
        innerSoftness = 1f; outerSoftness = .25f; startDelay = .035f;
        glowFadeStart = .05f; glowFadePower = 2.85f;
        glowColor = new Color(.898f,.922f,1f,1f);
        enableWhiteFlash = true; whiteFlashDuration = .2f; whiteFlashIntensity = 1f;
        whiteFlashColor = Color.white; fallStartDelay = .05f;
#if UNITY_EDITOR
        UnityEditor.EditorUtility.SetDirty(this);
        UnityEditor.PrefabUtility.RecordPrefabInstancePropertyModifications(this);
#endif
    }
    public static float GetFallDelay(RodGenerator rod)
    {
        var settings = rod ? rod.GetComponent<PipeGhostOutlineFX>() : null;
        return settings ? Mathf.Max(0f, settings.fallStartDelay) : .05f;
    }
    private Mesh glowMesh;
    private Material glowMaterial;
    private MeshRenderer glowRenderer;
    private Mesh mesh;
    private Material material;
    private float elapsed;
    private bool playing;

    private static Shader ghostShader;
    private GameObject preparedGhost;
    private Vector3 preparedLocalPosition, preparedRelativeScale;
    private Quaternion preparedLocalRotation;
    private RodGenerator sourceRod;
    private static int lastPreparedFrame = -1, lastSampledFrame = -1;
    private Sample[] pendingSamples, precomputedSamples;   // pipe samples taken once, reused by Build
    private struct Sample { public Vector3 Position; public Quaternion Rotation; }
    private PipeGhostDistanceField.Data pendingField;      // computed off the main thread for this pipe
    private PipeGhostDistanceField.Data precomputedField;  // handed to the ghost that builds the glow

    private System.Collections.IEnumerator Start()
    {
        // Source pipes prepare themselves once their intro has restored their
        // full scale. Detached ghosts have no RodGenerator and only animate.
        var rod = GetComponent<RodGenerator>();
        if (!rod) yield break;
        while (rod && (!rod.IsSpawned || rod.IsIntroPlaying)) yield return null;
        while (rod && NutsAwayBoardZoom.IntroZooming) yield return null;   // sample the pipe at its final size
        // The glow's distance field is the heavy part: compute it on a worker thread, then only upload it here.
        // Pipes finish their intro together: sample one pipe per frame, not all of them in the same frame.
        while (rod && lastSampledFrame == Time.frameCount) yield return null;
        lastSampledFrame = Time.frameCount;
        if (rod && !rod.IsEmpty && enableGlowWave && rod.SplineContainer && rod.Length > .001f)
        {
            Vector3 scaleAtStart = rod.transform.lossyScale;
            Vector2[] path; float maxRadius;
            if (GlowPath(rod, out path, out maxRadius))
            {
                float texel = sdfWorldTexel; int res = sdfMaxResolution;
                var task = System.Threading.Tasks.Task.Run(() => PipeGhostDistanceField.Compute(path, maxRadius, texel, res));
                while (!task.IsCompleted) yield return null;
                if (rod && !task.IsFaulted && (rod.transform.lossyScale - scaleAtStart).sqrMagnitude < 1e-8f)
                    pendingField = task.Result;
                else pendingSamples = null;   // the board moved meanwhile: Build samples again
            }
        }
        while (rod && lastPreparedFrame == Time.frameCount) yield return null;
        if (rod && !rod.IsEmpty) { lastPreparedFrame = Time.frameCount; Prepare(rod); }
        pendingField = null;
        pendingSamples = null;
    }

    public static void Play(RodGenerator rod)
    {
        if (!rod || !rod.SplineContainer || rod.Length <= .001f) return;
        var settings = rod.GetComponent<PipeGhostOutlineFX>();
        if (!settings) settings = rod.gameObject.AddComponent<PipeGhostOutlineFX>();
        if (!settings.isActiveAndEnabled) return;
        settings.Prepare(rod);
        var go = settings.preparedGhost;
        if (!go) return;
        // The cached contour follows any board zoom since setup, then stays
        // detached while the actual pipe falls away.
        go.transform.SetPositionAndRotation(rod.transform.TransformPoint(settings.preparedLocalPosition),
            rod.transform.rotation * settings.preparedLocalRotation);
        go.transform.localScale = Vector3.Scale(rod.transform.lossyScale, settings.preparedRelativeScale);
        settings.preparedGhost = null;
        go.name = "Pipe Ghost (detached)";
        var fx = go.GetComponent<PipeGhostOutlineFX>();
        foreach (var flash in fx.flashObjects) if (flash) flash.SetActive(true);
        go.SetActive(true);
    }

    /// <summary>Cache after the intro so completion only activates prepared effects.</summary>
    public void Prepare(RodGenerator rod)
    {
        if (preparedGhost || playing || !rod || !rod.SplineContainer || rod.Length <= .001f) return;
        if (!ghostShader) ghostShader = Resources.Load<Shader>("PipeGhostUnlit");
        if (!ghostShader) { Debug.LogWarning("PipeGhostUnlit shader missing", rod); return; }
        var go = new GameObject("Pipe Ghost (prepared)");
        go.SetActive(false);
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, rod.gameObject.scene);
        int backgroundLayer = LayerMask.NameToLayer("BackgroundUI");
        if (backgroundLayer >= 0) go.layer = backgroundLayer;
        var fx = go.AddComponent<PipeGhostOutlineFX>();
        fx.dashLength = dashLength; fx.dashGap = dashGap;
        fx.lineWidth = lineWidth; fx.radiusMultiplier = radiusMultiplier;
        fx.duration = duration; fx.depthBehind = depthBehind;
        fx.ghostColor = ghostColor;
        fx.enableGlowWave = enableGlowWave;
        fx.startRadiusMultiplier = startRadiusMultiplier;
        fx.endRadiusMultiplier = endRadiusMultiplier;
        fx.glowDuration = glowDuration;
        fx.glowWidth = glowWidth;
        fx.glowIntensity = glowIntensity;
        fx.innerSoftness = innerSoftness;
        fx.outerSoftness = outerSoftness;
        fx.startDelay = startDelay;
        fx.glowFadeStart = glowFadeStart;
        fx.glowFadePower = glowFadePower;
        fx.glowColor = glowColor;
        fx.sdfMaxResolution = sdfMaxResolution;
        fx.sdfWorldTexel = sdfWorldTexel;
        fx.enableWhiteFlash = enableWhiteFlash;
        fx.whiteFlashDuration = whiteFlashDuration;
        fx.whiteFlashIntensity = whiteFlashIntensity;
        fx.whiteFlashColor = whiteFlashColor;
        fx.sourceRod = rod;
        fx.precomputedField = pendingField;
        fx.precomputedSamples = pendingSamples;
        pendingField = null;
        pendingSamples = null;
        fx.Build(rod, ghostShader);
        if (fx.enableWhiteFlash) fx.BuildFlash(rod);
        preparedGhost = go;
        preparedLocalPosition = rod.transform.InverseTransformPoint(go.transform.position);
        preparedLocalRotation = Quaternion.Inverse(rod.transform.rotation) * go.transform.rotation;
        Vector3 scale = rod.transform.lossyScale;
        preparedRelativeScale = new Vector3(1f / Mathf.Max(.0001f, Mathf.Abs(scale.x)),
            1f / Mathf.Max(.0001f, Mathf.Abs(scale.y)), 1f / Mathf.Max(.0001f, Mathf.Abs(scale.z)));
    }

    /// <summary>Same 2D path and radius Build/BuildGlow use, so the field can be computed ahead of time.</summary>
    private bool GlowPath(RodGenerator rod, out Vector2[] path, out float maxRadius)
    {
        path = null; maxRadius = 0f;
        var normal = -rod.SplineContainer.transform.forward;
        var right = rod.SplineContainer.transform.right;
        var deformer = rod.GetComponentInChildren<SplineMeshDeformer>();
        float baseRadius = (deformer && deformer.TubeRadius > 0f ? deformer.TubeRadius : .22f)
            * Mathf.Abs(rod.SplineContainer.transform.lossyScale.x);
        maxRadius = baseRadius * Mathf.Max(startRadiusMultiplier, endRadiusMultiplier);
        Vector3 x = Vector3.ProjectOnPlane(right, normal).normalized;
        Vector3 y = Vector3.Cross(normal, x).normalized;
        if (x.sqrMagnitude < .5f || y.sqrMagnitude < .5f) return false;
        rod.Evaluate(0, out var origin, out _);
        int n = Mathf.Clamp(Mathf.CeilToInt(rod.Length / .035f), 8, 2048);
        path = new Vector2[n + 1];
        var samples = new Sample[n + 1];
        for (int i = 0; i <= n; i++)
        {
            rod.Evaluate(rod.Length * i / n, out var p, out var r);
            samples[i] = new Sample { Position = p, Rotation = r };
            Vector3 c = p - origin;
            path[i] = new Vector2(Vector3.Dot(c, x), Vector3.Dot(c, y));
        }
        pendingSamples = samples;
        return true;
    }

    private void Build(RodGenerator rod, Shader shader)
    {
        var normal = -rod.SplineContainer.transform.forward;
        var deformer = rod.GetComponentInChildren<SplineMeshDeformer>();
        float baseRadius = (deformer && deformer.TubeRadius > 0f ? deformer.TubeRadius : .22f)
            * Mathf.Abs(rod.SplineContainer.transform.lossyScale.x);
        float radius = baseRadius * Mathf.Max(1f, radiusMultiplier);
        rod.Evaluate(0, out var origin, out _);
        transform.position = origin - normal * depthBehind;
        int n = Mathf.Clamp(Mathf.CeilToInt(rod.Length / .035f), 8, 2048);
        var centers = new Vector3[n+1]; var sides = new Vector3[n+1]; var dirs = new Vector3[n+1];
        var cached = precomputedSamples != null && precomputedSamples.Length == n + 1 ? precomputedSamples : null;
        precomputedSamples = null;
        for (int i=0; i<=n; i++)
        {
            Vector3 p; Quaternion rot;
            if (cached != null) { p = cached[i].Position; rot = cached[i].Rotation; }
            else rod.Evaluate(rod.Length * i / n, out p, out rot);
            centers[i] = p - origin;
            dirs[i] = Vector3.ProjectOnPlane(rot * Vector3.forward, normal).normalized;
            if (dirs[i].sqrMagnitude < .001f) dirs[i] = i > 0 ? dirs[i-1] : rod.SplineContainer.transform.right;
            sides[i] = Vector3.Cross(normal, dirs[i]).normalized;
        }
        if (enableGlowWave) BuildGlow(centers, baseRadius, normal, rod.SplineContainer.transform.right);
        var contour = new List<Vector3>(2*n+30);
        for (int i=0; i<=n; i++) contour.Add(centers[i]+sides[i]*radius);
        const int capSteps=16;
        for (int j=1; j<=capSteps; j++)
        {
            float a=Mathf.PI*j/capSteps;
            contour.Add(centers[n]+radius*(sides[n]*Mathf.Cos(a)+dirs[n]*Mathf.Sin(a)));
        }
        for (int i=n-1; i>=0; i--) contour.Add(centers[i]-sides[i]*radius);
        for (int j=1; j<capSteps; j++)
        {
            float a=Mathf.PI*j/capSteps;
            contour.Add(centers[0]+radius*(-sides[0]*Mathf.Cos(a)-dirs[0]*Mathf.Sin(a)));
        }
        int count=contour.Count;
        var vertices=new Vector3[(count+1)*2]; var uv=new Vector2[vertices.Length];
        var indices=new int[count*6]; float distance=0;
        float half=Mathf.Max(.005f,lineWidth)*.5f;
        for(int i=0;i<=count;i++)
        {
            int k=i%count; var p=contour[k];
            if(i>0) distance+=Vector3.Distance(contour[(i-1)%count],p);
            var tangent=(contour[(k+1)%count]-contour[(k+count-1)%count]).normalized;
            var side=Vector3.Cross(normal,tangent).normalized;
            vertices[i*2]=p-side*half; vertices[i*2+1]=p+side*half;
            uv[i*2]=new Vector2(distance,-half); uv[i*2+1]=new Vector2(distance,half);
            if(i==count) continue;
            int v=i*2, t=i*6;
            indices[t]=v; indices[t+1]=v+1; indices[t+2]=v+2;
            indices[t+3]=v+1; indices[t+4]=v+3; indices[t+5]=v+2;
        }
        mesh=new Mesh { name="Pipe Ghost Contour" }; mesh.vertices=vertices; mesh.uv=uv; mesh.triangles=indices; mesh.RecalculateBounds();
        mesh.UploadMeshData(true);
        GetOrAddFilter().sharedMesh=mesh;
        var renderer=gameObject.AddComponent<MeshRenderer>();
        renderer.sortingOrder = -998; // Background is -1000; gameplay and fake shadows draw above the ghost.
        renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off; renderer.receiveShadows=false;
        material=new Material(shader);
        float period=distance/Mathf.Max(1,Mathf.RoundToInt(distance/Mathf.Max(.02f,dashLength+dashGap)));
        material.SetFloat("_Period",period);
        material.SetFloat("_Dash",period*dashLength/Mathf.Max(.02f,dashLength+dashGap));
        material.SetFloat("_HalfWidth",half);
        material.SetColor("_Tint",ghostColor); material.SetFloat("_Opacity",0f);
        material.SetFloat("_Shrink",1f);
        renderer.sharedMaterial=material; playing=true;
    }
    // An independent, short-lived overlay avoids modifying TCP2 or the red feedback MPBs.
    private void BuildFlash(RodGenerator rod)
    {
        var shader = Resources.Load<Shader>("PipeGhostWhiteFlash");
        if (!shader) { Debug.LogWarning("PipeGhostWhiteFlash shader missing", rod); return; }
        flashMaterial = new Material(shader);
        flashMaterial.SetColor("_Tint", whiteFlashColor);
        flashMaterial.SetFloat("_Opacity", whiteFlashIntensity);
        var targets = new HashSet<MeshRenderer>();
        foreach (var d in rod.GetComponentsInChildren<SplineMeshDeformer>())
            foreach (var r in d.GetComponents<MeshRenderer>()) targets.Add(r);
        foreach (Transform child in rod.transform)
            if (child.name == "Cap")
                foreach (var r in child.GetComponentsInChildren<MeshRenderer>()) targets.Add(r);
        foreach (var r in targets)
        {
            if (!r || !r.enabled || !r.gameObject.activeInHierarchy || r.GetComponentInParent<Bead>() || r.GetComponentInParent<PipeLock>()) continue;
            var filter = r.GetComponent<MeshFilter>();
            if (!filter || !filter.sharedMesh) continue;
            var go = new GameObject("Completion White Flash");
            go.SetActive(false);
            int flashLayer = LayerMask.NameToLayer("CollectedNut");
            go.layer = flashLayer >= 0 ? flashLayer : r.gameObject.layer;
            go.transform.SetParent(r.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
            var overlay = go.AddComponent<MeshRenderer>();
            overlay.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            overlay.receiveShadows = false;
            var mats = new Material[filter.sharedMesh.subMeshCount];
            for (int i=0; i<mats.Length; i++) mats[i] = flashMaterial;
            overlay.sharedMaterials = mats;
            flashObjects.Add(go);
        }
    }
    private void ClearFlash()
    {
        foreach (var go in flashObjects) if (go) { go.SetActive(false); Destroy(go); }
        flashObjects.Clear();
        if (flashMaterial) { Destroy(flashMaterial); flashMaterial = null; }
    }
    private Texture2D glowField;
    private void BuildGlow(Vector3[] centers, float radius, Vector3 normal, Vector3 right)
    {
        var shader = Resources.Load<Shader>("PipeGhostGlow");
        if (!shader) { Debug.LogWarning("PipeGhostGlow shader missing", this); return; }
        float maxRadius = radius * Mathf.Max(startRadiusMultiplier, endRadiusMultiplier);
        Vector3 x = Vector3.ProjectOnPlane(right, normal).normalized;
        Vector3 y = Vector3.Cross(normal, x).normalized;
        if (x.sqrMagnitude < .5f || y.sqrMagnitude < .5f) return;
        var path = new Vector2[centers.Length];
        for (int i=0; i<path.Length; i++) path[i] = new Vector2(Vector3.Dot(centers[i],x),Vector3.Dot(centers[i],y));
        var field = precomputedField != null && precomputedField.Pixels != null
            ? PipeGhostDistanceField.CreateTexture(precomputedField)
            : PipeGhostDistanceField.Build(path, maxRadius, sdfWorldTexel, sdfMaxResolution);
        precomputedField = null;
        glowField = field.Texture;
        Vector2 lo = field.Min, hi = field.Max;
        glowMesh = new Mesh { name="Pipe SDF Quad" };
        glowMesh.vertices = new[] {x*lo.x+y*lo.y, x*hi.x+y*lo.y, x*lo.x+y*hi.y, x*hi.x+y*hi.y};
        glowMesh.uv = new[] {Vector2.zero,Vector2.right,Vector2.up,Vector2.one};
        glowMesh.triangles = new[] {0,1,2,2,1,3};
        glowMesh.RecalculateBounds();
        glowMesh.UploadMeshData(true);
        var child = new GameObject("Expanding SDF Glow");
        child.layer = gameObject.layer;
        child.transform.SetParent(transform,false); child.transform.localPosition=normal*.001f;
        child.AddComponent<MeshFilter>().sharedMesh=glowMesh;
        glowRenderer=child.AddComponent<MeshRenderer>();
        glowRenderer.sortingOrder = -999;
        glowRenderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off; glowRenderer.receiveShadows=false;
        glowRenderer.lightProbeUsage=UnityEngine.Rendering.LightProbeUsage.Off;
        glowRenderer.reflectionProbeUsage=UnityEngine.Rendering.ReflectionProbeUsage.Off;
        glowMaterial=new Material(shader); glowRenderer.sharedMaterial=glowMaterial;
        glowMaterial.SetTexture("_DistanceTex",glowField);
        glowMaterial.SetFloat("_DistanceRange",field.Range);
        glowMaterial.SetColor("_Tint",glowColor); glowMaterial.SetFloat("_Opacity",0);
        glowMaterial.SetFloat("_Radius",radius*startRadiusMultiplier); glowMaterial.SetFloat("_Width",glowWidth);
        glowMaterial.SetFloat("_Inner",innerSoftness); glowMaterial.SetFloat("_Outer",outerSoftness);
        glowBaseRadius=radius;
    }
    private float glowBaseRadius;
    private MeshFilter GetOrAddFilter() => gameObject.AddComponent<MeshFilter>();
    private void Update()
    {
        if(!playing) return;
        if(!sourceRod) { Destroy(gameObject); return; }
        elapsed+=Time.deltaTime;
        if (flashMaterial)
        {
            float f = Mathf.Clamp01(elapsed / Mathf.Max(.01f, whiteFlashDuration));
            if (f >= 1f) ClearFlash();
            else flashMaterial.SetFloat("_Opacity", whiteFlashIntensity * (1f - Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.25f,1f,f))));
        }
        float t=Mathf.Clamp01(elapsed/Mathf.Max(.1f,duration));
        float appear=Mathf.SmoothStep(0,1,t/.06f);
        float fade=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.65f,1f,t));
        material.SetFloat("_Opacity",appear*fade);
        material.SetFloat("_Shrink",Mathf.Lerp(1f,.35f,1-fade));
        if (glowMaterial)
        {
            float g=Mathf.Clamp01((elapsed-startDelay)/Mathf.Max(.01f,glowDuration));
            float expansion=1-Mathf.Pow(1-g,2);
            float r=glowBaseRadius*Mathf.Lerp(startRadiusMultiplier,endRadiusMultiplier,expansion);
            glowMaterial.SetFloat("_Radius",r);
            glowMaterial.SetFloat("_Width",Mathf.Min(r*.95f,glowWidth*Mathf.Lerp(1f,1.4f,g)));
            float attack=Mathf.SmoothStep(0,1,g/.045f);
            float decay=Mathf.Pow(1f-Mathf.InverseLerp(glowFadeStart,1f,g),glowFadePower);
            glowMaterial.SetFloat("_Opacity",glowIntensity*attack*decay);
            if(g>=1) glowRenderer.enabled=false;
        }
        if(t>=1 && !flashMaterial && (!glowMaterial || elapsed>=startDelay+glowDuration)) Destroy(gameObject);
    }
    private void OnDestroy() { if(preparedGhost) Destroy(preparedGhost); ClearFlash(); if(mesh) Destroy(mesh); if(material) Destroy(material); if(glowMesh) Destroy(glowMesh); if(glowField) Destroy(glowField); if(glowMaterial) Destroy(glowMaterial); }
}
