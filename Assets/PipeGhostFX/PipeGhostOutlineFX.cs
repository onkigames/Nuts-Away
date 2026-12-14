using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class PipeGhostOutlineFX : MonoBehaviour
{
    [Header("Ghost outline — world units")]
    [Min(.01f)] public float dashLength = .10f;
    [Min(.01f)] public float dashGap = .10f;
    [Min(.005f)] public float lineWidth = .035f;
    [Min(1f)] public float radiusMultiplier = 1.10f;
    [Min(.1f)] public float duration = 1.5f;
    [Min(0f)] public float depthBehind = .04f;
    public Color ghostColor = new Color(.863f, .906f, 1f, 1f);
    private Mesh mesh;
    private Material material;
    private float elapsed;
    private bool playing;
    private static Shader ghostShader;
    private GameObject preparedGhost;
    private Vector3 preparedLocalPosition, preparedRelativeScale;
    private Quaternion preparedLocalRotation;
    private RodGenerator sourceRod;

    private System.Collections.IEnumerator Start()
    {
        // Source pipes prepare themselves once their intro has restored their
        // full scale. Detached ghosts have no RodGenerator and only animate.
        var rod = GetComponent<RodGenerator>();
        if (!rod) yield break;
        while (rod && (!rod.IsSpawned || rod.IsIntroPlaying)) yield return null;
        if (rod && !rod.IsEmpty) Prepare(rod);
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
        go.SetActive(true);
    }

    /// <summary>Prepare before the intro, instead of generating a mesh on the last nut's landing frame.</summary>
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
        fx.sourceRod = rod;
        fx.Build(rod, ghostShader);
        preparedGhost = go;
        preparedLocalPosition = rod.transform.InverseTransformPoint(go.transform.position);
        preparedLocalRotation = Quaternion.Inverse(rod.transform.rotation) * go.transform.rotation;
        Vector3 scale = rod.transform.lossyScale;
        preparedRelativeScale = new Vector3(1f / Mathf.Max(.0001f, Mathf.Abs(scale.x)),
            1f / Mathf.Max(.0001f, Mathf.Abs(scale.y)), 1f / Mathf.Max(.0001f, Mathf.Abs(scale.z)));
    }

    private void Build(RodGenerator rod, Shader shader)
    {
        var normal = -rod.SplineContainer.transform.forward;
        var deformer = rod.GetComponentInChildren<SplineMeshDeformer>();
        float radius = (deformer && deformer.TubeRadius > 0f ? deformer.TubeRadius : .22f)
            * Mathf.Abs(rod.SplineContainer.transform.lossyScale.x) * Mathf.Max(1f, radiusMultiplier);
        rod.Evaluate(0, out var origin, out _);
        transform.position = origin - normal * depthBehind;
        int n = Mathf.Clamp(Mathf.CeilToInt(rod.Length / .035f), 8, 2048);
        var centers = new Vector3[n+1]; var sides = new Vector3[n+1]; var dirs = new Vector3[n+1];
        for (int i=0; i<=n; i++)
        {
            rod.Evaluate(rod.Length * i / n, out var p, out var rot);
            centers[i] = p - origin;
            dirs[i] = Vector3.ProjectOnPlane(rot * Vector3.forward, normal).normalized;
            if (dirs[i].sqrMagnitude < .001f) dirs[i] = i > 0 ? dirs[i-1] : rod.SplineContainer.transform.right;
            sides[i] = Vector3.Cross(normal, dirs[i]).normalized;
        }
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
    private MeshFilter GetOrAddFilter() => gameObject.AddComponent<MeshFilter>();
    private void Update()
    {
        if(!playing) return;
        if(!sourceRod) { Destroy(gameObject); return; }
        elapsed+=Time.deltaTime;
        float t=Mathf.Clamp01(elapsed/Mathf.Max(.1f,duration));
        float appear=Mathf.SmoothStep(0,1,t/.06f);
        float fade=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.65f,1f,t));
        material.SetFloat("_Opacity",appear*fade);
        material.SetFloat("_Shrink",Mathf.Lerp(1f,.35f,1-fade));
        if(t>=1) Destroy(gameObject);
    }
    private void OnDestroy() {
        if(preparedGhost) Destroy(preparedGhost);
        if(mesh) Destroy(mesh);
        if(material) Destroy(material);
    }
}
