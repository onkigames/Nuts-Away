using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
#if UNITY_EDITOR
using System.IO;
using UnityEditor;
#endif

// Circle Light dolandyryjy.
// Bu skripti boş GameObject-e goş. Obýektiň ýerleşýän ýeri = ýagtylygyň merkezi
// (Follow Targets boş bolsa), obýektiň ýaşyl (Y) oky = Disc/Cylinder oky,
// gök (Z) oky = Directional Sun ugry.
[ExecuteAlways]
public class CircleLightController : MonoBehaviour
{
    public const int MaxLights = 8;

    public enum Shape { Sphere = 0, DiscCylinder = 1 }
    public enum Falloff { Smooth = 0, Linear = 1, Physical = 2, Bands = 3 }
    public enum SpecularType { Off = 0, Smooth = 1, Toon = 2 }
    public enum RangeMode { CircleZone = 0, InfiniteWorld = 1 }
    public enum DirectionMode { PointFromCenter = 0, DirectionalSun = 1 }
    public enum FollowMode { EachTargetOwnLight = 0, CenterOfAllTargets = 1 }
    public enum BakeUV { UV0 = 0, LightmapUV2 = 1 }
    public enum BakeResolution { _128 = 128, _256 = 256, _512 = 512, _1024 = 1024, _2048 = 2048 }

    [Header("Materials")]
    [Tooltip("Sahnadaky (Circle Light) shaderli ähli materiallary özi tapýar")]
    public bool autoFindMaterials = true;
    public List<Material> materials = new List<Material>();

    [Header("Follow")]
    [Tooltip("Automatically follows active scene renderers using Circle Light materials.")]
    public bool autoFindFollowTargets = true;
    [Tooltip("Optional root used to restrict automatic follow targets to part of the scene.")]
    public Transform autoFollowRoot;
    [Min(0.1f)] public float autoRefreshInterval = 0.5f;
    [Tooltip("Ýagtylyk şu obýektleri yzarlaýar. + bilen goş (iň köp 8)")]
    public List<Transform> followTargets = new List<Transform>();
    [Tooltip("Each Target Own Light = her obýektiň öz ýagtylygy; Center Of All = ähli obýektleriň ortasynda bir ýagtylyk")]
    public FollowMode followMode = FollowMode.EachTargetOwnLight;
    [Tooltip("Nyşana görä süýşme (world)")]
    public Vector3 followOffset = Vector3.zero;
    [Tooltip("0 = derrew yzarlaýar, uly bolsa haýal we ýumşak yzarlaýar (diňe Play-de)")]
    [Range(0, 1)] public float followSmoothing = 0f;
    [Tooltip("Birinji nyşan aýlananda ýagtylyk hem aýlanýar")]
    public bool followRotation = false;

    [Header("Mode")]
    [Tooltip("Realtime ýagtylygy açýar/öçürýär. Bake edilen obýektler öçürilende hem bake görnüşini saklaýar")]
    public bool enableLight = true;
    public RangeMode rangeMode = RangeMode.InfiniteWorld;
    public DirectionMode directionMode = DirectionMode.PointFromCenter;

    [Header("Shape (Circle Zone)")]
    public Shape shape = Shape.Sphere;
    public float radius = 1f;
    public Falloff falloff = Falloff.Smooth;
    [Range(0, 1)] public float softness = 0.2f;
    [Range(1, 10)] public int bands = 3;
    public bool invert = false;
    [Range(0, 1)] public float isolation = 0f;

    [Header("Diffuse")]
    [ColorUsage(false, true)] public Color color = new Color(1f, 0.9f, 0.6f);
    [Range(0, 10)] public float intensity = 1f;
    [Range(0, 1)] public float albedoTint = 1f;
    [Tooltip("Ýagtylyk çeşmesini merkezden okuň ugruna ýokary galdyrýar")]
    public float lightHeight = 0f;
    [Range(0, 1)] public float normalInfluence = 0.5f;
    public bool toonDiffuse = false;
    [Range(0, 1)] public float toonThreshold = 0.5f;
    [Range(0.001f, 1)] public float toonSmoothing = 0.1f;

    [Header("Specular")]
    public SpecularType specularType = SpecularType.Smooth;
    [ColorUsage(false, true)] public Color specularColor = Color.white;
    [Range(0, 10)] public float specularIntensity = 1f;
    [Range(0, 1)] public float glossiness = 0.6f;
    [Range(0, 1)] public float toonSpecSize = 0.2f;
    [Range(0.001f, 0.5f)] public float toonSpecSmoothing = 0.02f;

    [Header("Rim")]
    [ColorUsage(false, true)] public Color rimColor = Color.white;
    [Range(0, 10)] public float rimIntensity = 0f;
    [Range(0, 1)] public float rimMin = 0.5f;
    [Range(0, 1)] public float rimMax = 1f;

    [Header("Pulse")]
    public float pulseSpeed = 0f;
    [Range(0, 1)] public float pulseAmount = 0f;
    [Range(0, 1)] public float pulseAffectsRadius = 0f;

    [Header("Bake")]
    [Tooltip("Bake ediljek obýektler. + bilen goş")]
    public List<Renderer> bakeRenderers = new List<Renderer>();
    public BakeResolution bakeResolution = BakeResolution._512;
    [Tooltip("Lightmap UV2 maslahat berilýär (modeliň Import Settings-inde 'Generate Lightmap UVs' açyk bolmaly)")]
    public BakeUV bakeUV = BakeUV.LightmapUV2;
    [Tooltip("Specular we Rim hem bake edilsin. Olar şu kameradan seredilýän ýaly bake edilýär")]
    public bool bakeSpecularAndRim = true;
    [Tooltip("Specular haýsy kameradan bake edilsin. Boş bolsa Main Camera, ol hem ýok bolsa Scene kamerasy")]
    public Camera bakeCamera;
    [Tooltip("Bake ters (aşak-ýokary) çyksa şuny aç we gaýtadan bake et")]
    public bool bakeFlipY = false;
    public string bakeFolder = "Assets/CircleLightBakes";

    const string Keyword = "TCP2_CIRCLE_LIGHT";
    const string ShaderTag = "Circle Light";

    readonly Vector4[] _positions = new Vector4[MaxLights];
    readonly List<Vector3> _smoothed = new List<Vector3>();
    int _count;
    float _nextAutoRefresh;
    readonly List<Transform> _validTargets = new List<Transform>();
    readonly HashSet<Material> _foundMaterials = new HashSet<Material>();
    readonly List<Material> _materialBuffer = new List<Material>();
    readonly List<Material> _rendererMaterials = new List<Material>();
    readonly List<Transform> _targetBuffer = new List<Transform>();
    readonly List<Material> _appliedMaterials = new List<Material>();
    readonly Vector4[] _appliedPositions = new Vector4[MaxLights];
    LightSettings _appliedSettings;
    Vector3 _appliedPosition, _appliedForward, _appliedAxis;
    int _appliedCount = -1;
    bool _forceApply = true;

    // Value snapshots avoid rewriting unchanged shader settings every frame.
    struct LightSettings
    {
        public Vector4 mode, zone, surface, diffuse, specular, rim, pulse;
        public Color color, specularColor, rimColor;
        public bool SameAs(LightSettings other)
        {
            return mode.Equals(other.mode) && zone.Equals(other.zone) && surface.Equals(other.surface) &&
                diffuse.Equals(other.diffuse) && specular.Equals(other.specular) && rim.Equals(other.rim) &&
                pulse.Equals(other.pulse) && color.Equals(other.color) &&
                specularColor.Equals(other.specularColor) && rimColor.Equals(other.rimColor);
        }
    }

    // ------------------------------------------------------------------

    void OnEnable()
    {
        _forceApply = true;
        RefreshAutomaticLists();
        Tick();
    }

    void OnValidate()
    {
        // Scene queries run on the next editor update, not during serialization.
        _nextAutoRefresh = 0f;
    }

    void OnDisable()
    {
        if (materials == null) return;
        foreach (var m in materials)
            if (m != null) m.SetFloat("_CircleLightRealtimeOn", 0f);
    }

    void LateUpdate()
    {
        Tick();
    }

    void Tick()
    {
        if ((autoFindMaterials || autoFindFollowTargets) && Time.realtimeSinceStartup >= _nextAutoRefresh)
            RefreshAutomaticLists();
        UpdatePositions();
        ApplyAll();
    }

    [ContextMenu("Refresh Materials")]
    public void RefreshMaterials()
    {
        // Includes loaded color variants before they are assigned to a spawned nut/box.
        var found = _foundMaterials;
        found.Clear();
        foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
            if (IsCircleMaterial(m)) found.Add(m);
        _materialBuffer.Clear();
        _materialBuffer.AddRange(found);
        _materialBuffer.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
        if (materials == null) materials = new List<Material>();
        materials.Clear();
        materials.AddRange(_materialBuffer);
    }

    static readonly Dictionary<Shader, bool> _circleShaders = new Dictionary<Shader, bool>();

    static bool IsCircleMaterial(Material material)
    {
        if (material == null) return false;
        var shader = material.shader;
        if (shader == null) return false;
        bool circle;
        if (!_circleShaders.TryGetValue(shader, out circle))
        {
            circle = shader.name.Contains(ShaderTag);   // shader.name allocates: ask once per shader
            _circleShaders[shader] = circle;
        }
        return circle;
    }

    [ContextMenu("Refresh Follow Targets")]
    public void RefreshFollowTargets()
    {
        var found = _targetBuffer;
        found.Clear();
        foreach (var renderer in FindObjectsByType<Renderer>(FindObjectsSortMode.InstanceID))
        {
            if (!renderer.enabled || renderer.transform == transform) continue;
            if (autoFollowRoot != null && !renderer.transform.IsChildOf(autoFollowRoot)) continue;
            _rendererMaterials.Clear();
            renderer.GetSharedMaterials(_rendererMaterials);
            foreach (var material in _rendererMaterials)
            {
                if (!IsCircleMaterial(material)) continue;
                if (!found.Contains(renderer.transform)) found.Add(renderer.transform);
                break;
            }
        }
        bool changed = followTargets == null || followTargets.Count != found.Count;
        if (!changed)
            for (int i = 0; i < found.Count; i++)
                if (followTargets[i] != found[i]) { changed = true; break; }
        if (changed)
        {
            if (followTargets == null) followTargets = new List<Transform>();
            followTargets.Clear();
            followTargets.AddRange(found);
            _smoothed.Clear();
        }
    }

    void RefreshAutomaticLists()
    {
        if (autoFindMaterials) RefreshMaterials();
        if (autoFindFollowTargets) RefreshFollowTargets();
        _nextAutoRefresh = Time.realtimeSinceStartup + Mathf.Max(0.1f, autoRefreshInterval);
    }

    // ------------------------------------------------------------------

    List<Transform> ValidTargets()
    {
        var list = _validTargets;
        list.Clear();
        if (followTargets == null) return list;
        foreach (var t in followTargets)
        {
            if (followMode == FollowMode.EachTargetOwnLight && list.Count >= MaxLights) break;
            if (t != null && t != transform && t.gameObject.activeInHierarchy &&
                (followMode == FollowMode.CenterOfAllTargets || list.Count < MaxLights)) list.Add(t);
        }
        return list;
    }

    float SmoothFactor()
    {
        if (followSmoothing <= 0f || !Application.isPlaying) return 1f;
        return 1f - Mathf.Pow(followSmoothing, Time.deltaTime * 10f);
    }

    void UpdatePositions()
    {
        var targets = ValidTargets();
        float k = SmoothFactor();

        if (targets.Count > 0 && followRotation)
            transform.rotation = targets[0].rotation;

        if (targets.Count == 0)
        {
            _count = 0;
            _positions[0] = transform.position;
            return;
        }

        if (followMode == FollowMode.CenterOfAllTargets)
        {
            Vector3 center = Vector3.zero;
            foreach (var t in targets) center += t.position;
            center = center / targets.Count + followOffset;
            transform.position = Vector3.Lerp(transform.position, center, k);
            _count = 0;
            _positions[0] = transform.position;
            return;
        }

        // Each target has its own light
        while (_smoothed.Count < targets.Count) _smoothed.Add(targets[_smoothed.Count].position + followOffset);
        for (int i = 0; i < targets.Count; i++)
        {
            Vector3 desired = targets[i].position + followOffset;
            _smoothed[i] = Vector3.Lerp(_smoothed[i], desired, k);
            _positions[i] = _smoothed[i];
        }
        for (int i = targets.Count; i < MaxLights; i++) _positions[i] = Vector4.zero;
        _count = targets.Count;
    }

    IEnumerable<Vector3> LightPositions()
    {
        if (_count <= 0) { yield return transform.position; yield break; }
        for (int i = 0; i < _count; i++) yield return _positions[i];
    }

    // ------------------------------------------------------------------

    void ApplyAll()
    {
        if (materials == null) return;
        var settings = new LightSettings
        {
            mode = new Vector4((float)rangeMode, (float)directionMode, (float)shape, enableLight ? 1f : 0f),
            zone = new Vector4(radius, (float)falloff, softness, bands),
            surface = new Vector4(invert ? 1f : 0f, isolation, lightHeight, normalInfluence),
            diffuse = new Vector4(intensity, albedoTint, toonDiffuse ? 1f : 0f, toonThreshold),
            specular = new Vector4(toonSmoothing, (float)specularType, specularIntensity, glossiness),
            rim = new Vector4(toonSpecSize, toonSpecSmoothing, rimIntensity, rimMin),
            pulse = new Vector4(rimMax, pulseSpeed, pulseAmount, pulseAffectsRadius),
            color = color, specularColor = specularColor, rimColor = rimColor
        };
        bool fullApply = _forceApply || !settings.SameAs(_appliedSettings) || materials.Count != _appliedMaterials.Count;
        if (!fullApply)
            for (int i = 0; i < materials.Count; i++)
                if (materials[i] != _appliedMaterials[i]) { fullApply = true; break; }
        bool poseChanged = _count != _appliedCount || !transform.position.Equals(_appliedPosition) ||
            !transform.forward.Equals(_appliedForward) || !transform.up.Equals(_appliedAxis);
        if (!poseChanged)
            for (int i = 0; i < MaxLights; i++)
                if (!_positions[i].Equals(_appliedPositions[i])) { poseChanged = true; break; }
        if (!fullApply && !poseChanged) return;
        foreach (var m in materials)
        {
            if (m == null) continue;
            if (fullApply) Apply(m, enableLight);
            else ApplyPose(m);
        }
        _forceApply = false;
        _appliedSettings = settings;
        _appliedCount = _count;
        _appliedPosition = transform.position;
        _appliedForward = transform.forward;
        _appliedAxis = transform.up;
        System.Array.Copy(_positions, _appliedPositions, MaxLights);
        if (fullApply) { _appliedMaterials.Clear(); _appliedMaterials.AddRange(materials); }
    }

    void ApplyPose(Material m)
    {
        m.SetVector("_CircleLightPosition", transform.position);
        m.SetVectorArray("_CircleLightPositions", _positions);
        m.SetFloat("_CircleLightCount", _count);
        m.SetVector("_CircleLightDirection", transform.forward);
        m.SetVector("_CircleLightAxis", transform.up);
    }

    void Apply(Material m, bool realtimeOn)
    {
        m.EnableKeyword(Keyword);
        m.SetFloat("_UseCircleLight", 1f);
        m.SetFloat("_CircleLightRealtimeOn", realtimeOn ? 1f : 0f);

        ApplyPose(m);

        m.SetFloat("_CircleLightRangeMode", (float)rangeMode);
        m.SetFloat("_CircleLightDirMode", (float)directionMode);
        m.SetFloat("_CircleLightShape", (float)shape);
        m.SetFloat("_CircleLightRadius", radius);
        m.SetFloat("_CircleLightFalloff", (float)falloff);
        m.SetFloat("_CircleLightSoftness", softness);
        m.SetFloat("_CircleLightBands", bands);
        m.SetFloat("_CircleLightInvert", invert ? 1f : 0f);
        m.SetFloat("_CircleLightIsolation", isolation);

        m.SetColor("_CircleLightColor", color);
        m.SetFloat("_CircleLightIntensity", intensity);
        m.SetFloat("_CircleLightAlbedo", albedoTint);
        m.SetFloat("_CircleLightHeight", lightHeight);
        m.SetFloat("_CircleLightNormalInfluence", normalInfluence);
        m.SetFloat("_CircleLightToonDiffuse", toonDiffuse ? 1f : 0f);
        m.SetFloat("_CircleLightRampThreshold", toonThreshold);
        m.SetFloat("_CircleLightRampSmoothing", toonSmoothing);

        m.SetFloat("_CircleLightSpecType", (float)specularType);
        m.SetColor("_CircleLightSpecColor", specularColor);
        m.SetFloat("_CircleLightSpecIntensity", specularIntensity);
        m.SetFloat("_CircleLightSpecGloss", glossiness);
        m.SetFloat("_CircleLightSpecToonSize", toonSpecSize);
        m.SetFloat("_CircleLightSpecToonSmoothing", toonSpecSmoothing);

        m.SetColor("_CircleLightRimColor", rimColor);
        m.SetFloat("_CircleLightRimIntensity", rimIntensity);
        m.SetFloat("_CircleLightRimMin", rimMin);
        m.SetFloat("_CircleLightRimMax", rimMax);

        m.SetFloat("_CircleLightPulseSpeed", pulseSpeed);
        m.SetFloat("_CircleLightPulseAmount", pulseAmount);
        m.SetFloat("_CircleLightPulseRadius", pulseAffectsRadius);
    }

    // ------------------------------------------------------------------

    void OnDrawGizmos()
    {
        var c = color; c.a = 1f;
        Gizmos.color = c;
        foreach (var p in LightPositions())
        {
            Vector3 lightPos = p + transform.up * lightHeight;
            Gizmos.DrawSphere(lightPos, Mathf.Max(radius * 0.03f, 0.02f));
            if (directionMode == DirectionMode.DirectionalSun)
                Gizmos.DrawLine(lightPos, lightPos + transform.forward * Mathf.Max(radius, 1f));
            if (rangeMode == RangeMode.InfiniteWorld) continue;
#if UNITY_EDITOR
            Handles.color = c;
            if (shape == Shape.DiscCylinder) Handles.DrawWireDisc(p, transform.up, radius);
            else Gizmos.DrawWireSphere(p, radius);
#else
            Gizmos.DrawWireSphere(p, radius);
#endif
        }
    }

    // ------------------------------------------------------------------
    // BAKE
    // ------------------------------------------------------------------

#if UNITY_EDITOR
    Vector3 GetBakeViewPosition()
    {
        Camera cam = bakeCamera != null ? bakeCamera : Camera.main;
        Transform t = cam != null ? cam.transform : null;
        bool ortho = cam != null && cam.orthographic;
        if (t == null && SceneView.lastActiveSceneView != null)
        {
            t = SceneView.lastActiveSceneView.camera.transform;
            ortho = SceneView.lastActiveSceneView.orthographic;
        }
        if (t == null) return transform.position + Vector3.up * 10f;
        // orthographic camera: every pixel looks in the same direction
        return ortho ? t.position - t.forward * 100000f : t.position;
    }

    public void Bake()
    {
        var shader = Shader.Find("Hidden/TCP2/CircleLightBake");
        if (shader == null)
        {
            Debug.LogError("CircleLight: 'CircleLightBake.shader' tapylmady. Ony proýekte goş.");
            return;
        }

        Tick();
        var bakeMat = new Material(shader);
        Apply(bakeMat, true);
        bakeMat.SetFloat("_CircleLightPulseAmount", 0f);   // no animation in baked result
        bakeMat.SetFloat("_CircleLightBakedUV", (float)bakeUV);
        bakeMat.SetFloat("_CircleLightFlipY", bakeFlipY ? 1f : 0f);
        bakeMat.SetFloat("_CircleLightBakeSpec", bakeSpecularAndRim ? 1f : 0f);
        bakeMat.SetVector("_CircleLightBakeViewPos", GetBakeViewPosition());

        if (!AssetDatabase.IsValidFolder(bakeFolder))
        {
            Directory.CreateDirectory(bakeFolder);
            AssetDatabase.Refresh();
        }

        int res = (int)bakeResolution;
        int done = 0;
        try
        {
            for (int ri = 0; ri < bakeRenderers.Count; ri++)
            {
                var r = bakeRenderers[ri];
                if (r == null) continue;
                EditorUtility.DisplayProgressBar("Circle Light Bake", r.name, (float)ri / bakeRenderers.Count);

                var mf = r.GetComponent<MeshFilter>();
                var mesh = mf != null ? mf.sharedMesh : null;
                if (mesh == null)
                {
                    Debug.LogWarning("CircleLight Bake: '" + r.name + "' MeshFilter/Mesh ýok, geçildi.", r);
                    continue;
                }
                if (bakeUV == BakeUV.LightmapUV2 && !mesh.HasVertexAttribute(VertexAttribute.TexCoord1))
                {
                    Debug.LogWarning("CircleLight Bake: '" + r.name + "' modelinde UV2 ýok. Modeliň Import Settings-inde " +
                                     "'Generate Lightmap UVs' aç ýa-da Bake UV = UV0 saýla.", r);
                    continue;
                }

                var tex = RenderBake(r, mesh, bakeMat, res);
                Dilate(tex, 8);

                var existing = r.GetComponent<CircleLightBaked>();
                string path = existing != null && existing.bakedMap != null
                    ? AssetDatabase.GetAssetPath(existing.bakedMap)
                    : AssetDatabase.GenerateUniqueAssetPath(bakeFolder + "/" + Sanitize(r.name) + "_CircleLight.exr");

                File.WriteAllBytes(path, tex.EncodeToEXR(Texture2D.EXRFlags.CompressZIP));
                DestroyImmediate(tex);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);

                var ti = AssetImporter.GetAtPath(path) as TextureImporter;
                if (ti != null)
                {
                    ti.sRGBTexture = false;
                    ti.mipmapEnabled = false;
                    ti.wrapMode = TextureWrapMode.Clamp;
                    ti.textureCompression = TextureImporterCompression.Uncompressed;
                    ti.SaveAndReimport();
                }

                var baked = existing != null ? existing : Undo.AddComponent<CircleLightBaked>(r.gameObject);
                baked.bakedMap = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                baked.uvChannel = (int)bakeUV;
                baked.includesSpecular = bakeSpecularAndRim;
                baked.Apply();
                EditorUtility.SetDirty(baked);
                done++;
            }
        }
        finally
        {
            EditorUtility.ClearProgressBar();
            DestroyImmediate(bakeMat);
        }
        Debug.Log("CircleLight Bake: " + done + " obýekt bake edildi -> " + bakeFolder);
    }

    Texture2D RenderBake(Renderer r, Mesh mesh, Material bakeMat, int res)
    {
        var rt = RenderTexture.GetTemporary(res, res, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
        var cmd = new CommandBuffer { name = "CircleLightBake" };
        cmd.SetRenderTarget(rt);
        cmd.ClearRenderTarget(true, true, new Color(0, 0, 0, -1));   // alpha -1 = empty texel

        var mats = r.sharedMaterials;
        var mpb = new MaterialPropertyBlock();
        for (int sub = 0; sub < mesh.subMeshCount; sub++)
        {
            mpb.Clear();
            var src = mats.Length > 0 ? mats[Mathf.Min(sub, mats.Length - 1)] : null;
            if (src != null && src.HasProperty("_BaseMap") && src.GetTexture("_BaseMap") != null)
            {
                mpb.SetTexture("_BaseMap", src.GetTexture("_BaseMap"));
                var st = src.GetTextureScale("_BaseMap");
                var of = src.GetTextureOffset("_BaseMap");
                mpb.SetVector("_BaseMap_ST", new Vector4(st.x, st.y, of.x, of.y));
            }
            else
            {
                mpb.SetTexture("_BaseMap", Texture2D.whiteTexture);
                mpb.SetVector("_BaseMap_ST", new Vector4(1, 1, 0, 0));
            }
            mpb.SetColor("_BaseColor", src != null && src.HasProperty("_BaseColor") ? src.GetColor("_BaseColor") : Color.white);
            cmd.DrawMesh(mesh, r.localToWorldMatrix, bakeMat, sub, 0, mpb);
        }
        Graphics.ExecuteCommandBuffer(cmd);
        cmd.Release();

        var prev = RenderTexture.active;
        RenderTexture.active = rt;
        var tex = new Texture2D(res, res, TextureFormat.RGBAFloat, false, true);
        tex.ReadPixels(new Rect(0, 0, res, res), 0, 0);
        tex.Apply();
        RenderTexture.active = prev;
        RenderTexture.ReleaseTemporary(rt);
        return tex;
    }

    // Fills empty texels around UV islands so there are no dark seams
    static void Dilate(Texture2D tex, int passes)
    {
        int w = tex.width, h = tex.height;
        var px = tex.GetPixels();
        for (int p = 0; p < passes; p++)
        {
            var copy = (Color[])px.Clone();
            bool changed = false;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = y * w + x;
                if (px[i].a > -0.5f) continue;
                Color sum = Color.clear; int n = 0;
                for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int nx = x + dx, ny = y + dy;
                    if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                    var c = px[ny * w + nx];
                    if (c.a > -0.5f) { sum += c; n++; }
                }
                if (n > 0) { copy[i] = sum / n; changed = true; }
            }
            px = copy;
            if (!changed) break;
        }
        for (int i = 0; i < px.Length; i++)
            if (px[i].a < -0.5f) px[i] = new Color(0, 0, 0, 1);
        tex.SetPixels(px);
        tex.Apply();
    }

    static string Sanitize(string s)
    {
        foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
        return s.Replace(' ', '_').Replace('(', '_').Replace(')', '_');
    }

    public void ClearBakes()
    {
        foreach (var r in bakeRenderers)
        {
            if (r == null) continue;
            var b = r.GetComponent<CircleLightBaked>();
            if (b != null) Undo.DestroyObjectImmediate(b);
        }
    }
#endif
}

#if UNITY_EDITOR
[CustomEditor(typeof(CircleLightController))]
public class CircleLightControllerEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        var c = (CircleLightController)target;

        EditorGUILayout.Space(10);
        EditorGUILayout.LabelField("Tools", EditorStyles.boldLabel);

        if (GUILayout.Button("Add Selected Objects to Follow Targets"))
        {
            Undo.RecordObject(c, "Add Follow Targets");
            foreach (var go in Selection.gameObjects)
                if (go != c.gameObject && !c.followTargets.Contains(go.transform))
                    c.followTargets.Add(go.transform);
            EditorUtility.SetDirty(c);
        }

        if (GUILayout.Button("Add Selected Objects to Bake List (with children)"))
        {
            Undo.RecordObject(c, "Add Bake Renderers");
            foreach (var go in Selection.gameObjects)
                foreach (var r in go.GetComponentsInChildren<MeshRenderer>())
                    if (!c.bakeRenderers.Contains(r)) c.bakeRenderers.Add(r);
            EditorUtility.SetDirty(c);
        }

        if (GUILayout.Button("Refresh Materials")) c.RefreshMaterials();
        if (GUILayout.Button("Refresh Follow Targets")) c.RefreshFollowTargets();

        EditorGUILayout.Space(4);
        GUI.backgroundColor = new Color(1f, 0.85f, 0.4f);
        if (GUILayout.Button("BAKE Circle Light", GUILayout.Height(30))) c.Bake();
        GUI.backgroundColor = Color.white;
        if (GUILayout.Button("Clear Bakes")) c.ClearBakes();
    }
}
#endif
