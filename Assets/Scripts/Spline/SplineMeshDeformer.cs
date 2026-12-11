using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Splines;

/// <summary>
/// Bends a straight tube piece (e.g. "Spline metal spiral tube.fbx") along a spline.
/// The piece is repeated end to end and stretched slightly so a whole number of pieces fits the spline.
/// Uses parallel-transport frames, so the tube never twists or flips on vertical / curved parts.
/// The source mesh needs Read/Write enabled in its import settings.
/// </summary>
[ExecuteAlways]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class SplineMeshDeformer : MonoBehaviour
{
    [SerializeField] private SplineContainer splineContainer;
    [SerializeField] private int splineIndex;
    [Tooltip("Straight tube piece. Its longest axis is used as the length.")]
    [SerializeField] private Mesh sourceMesh;
    public enum Axis { Auto, X, Y, Z, NegX, NegY, NegZ }
    [Tooltip("Length axis of the piece in the mesh. Auto = longest bound (wrong for short, wide pieces like PipeNewV2 -> use Z).")]
    [SerializeField] private Axis lengthAxis = Axis.Auto;
    [Tooltip("Length of one repeat in mesh units. 0 = the mesh bounds along the length axis.")]
    [SerializeField] private float pieceLength = 0f;
    [Tooltip("Scales the piece: thickness and spiral pitch together.")]
    [SerializeField] private float scale = 1f;
    [Tooltip("Spline sampling step for the bend (smaller = smoother, slower).")]
    [SerializeField, Range(0.005f, 0.1f)] private float sampleStep = 0.02f;

    [Header("Tight bends")]
    [Tooltip("Off = the thread runs everywhere, also through tight bends")]
    [SerializeField] private bool smoothTightBends = false;
    [Tooltip("Where the spline bends tighter than this (in tube radii) the thread starts to flatten into a smooth elbow")]
    [SerializeField] private float smoothBendFrom = 2.4f;
    [Tooltip("At this bend radius (tube radii) the elbow is fully smooth, no thread")]
    [SerializeField] private float smoothBendFull = 1.4f;
    [Tooltip("Radius of the smooth elbow relative to the outer tube radius")]
    [SerializeField, Range(0.6f, 1.1f)] private float smoothElbowRadius = 0.9f;

    [Header("End caps (fill the open tube ends)")]
    [SerializeField] private bool capEnds = true;
    [Tooltip("Model used as the cap on both ends (e.g. PipeV7Cap: one thread turn + dome). Same length axis as the piece. Empty = procedural dome.")]
    [SerializeField] private Mesh capMesh;
    [Tooltip("Cap thickness relative to the tube: 1 = the cap is exactly as thick as the pipe")]
    [SerializeField, Min(0.1f)] private float capToTube = 1f;
    [Tooltip("0 = flat disc, 1 = half sphere")]
    [SerializeField, Range(0f, 1f)] private float capRoundness = 1f;
    [Tooltip("Cap radius relative to the tube's outer radius")]
    [SerializeField, Range(0.5f, 1.2f)] private float capRadius = 0.92f;
    [Tooltip("How deep the cap base sits inside the tube (hides the seam)")]
    [SerializeField] private float capInset = 0.03f;
    [Tooltip("Which material (sub-mesh) the caps use")]
    [SerializeField] private int capSubmesh = 0;
    [SerializeField, Range(8, 48)] private int capSides = 24;
    [SerializeField, Range(1, 12)] private int capRings = 6;

    private Mesh _mesh;
    private bool _dirty = true;
    // A level factory can configure the spline before doing its explicit rebuild.
    internal static bool DeferInitialRebuild { get; set; }

    private readonly List<Vector3> _lutPos = new List<Vector3>();
    private readonly List<Vector3> _lutTan = new List<Vector3>();
    private readonly List<Vector3> _lutNor = new List<Vector3>();
    private readonly List<float> _lutDist = new List<float>();
    private readonly List<float> _lutBend = new List<float>();   // curvature (1 / radius), smoothed

    public SplineContainer SplineContainer { get => splineContainer; set { splineContainer = value; _dirty = true; } }
    public int SplineIndex { get => splineIndex; set { splineIndex = value; _dirty = true; } }

    /// <summary>Outer tube radius in this object's units (for minimum bend radius).</summary>
    public float TubeRadius
    {
        get
        {
            if (sourceMesh == null) return 0f;
            var size = sourceMesh.bounds.size;
            int a = LengthAxisIndex(size);
            return 0.5f * Mathf.Max(size[(a + 1) % 3], size[(a + 2) % 3]) * scale;
        }
    }

    private int LengthAxisIndex(Vector3 size)
    {
        switch (lengthAxis)
        {
            case Axis.X: case Axis.NegX: return 0;
            case Axis.Y: case Axis.NegY: return 1;
            case Axis.Z: case Axis.NegZ: return 2;
            default: return size.x >= size.y && size.x >= size.z ? 0 : (size.y >= size.z ? 1 : 2);
        }
    }

    private void OnEnable()
    {
        Spline.Changed += OnSplineChanged;
        _dirty = true;
        // Only defer while the loader instantiates a pipe. Standalone pipes still
        // build immediately, before their Start/appear animation changes the scale.
        if (!DeferInitialRebuild) Rebuild();
    }

    private void OnDisable()
    {
        Spline.Changed -= OnSplineChanged;
    }

    private void OnValidate()
    {
        _dirty = true;
#if UNITY_EDITOR
        if ((sourceMesh != null && !sourceMesh.isReadable) || (capMesh != null && !capMesh.isReadable))
            UnityEditor.EditorApplication.delayCall += MakeReadable;
#endif
    }

#if UNITY_EDITOR
    /// <summary>A newly assigned model is usually not Read/Write: turn it on so the deformer can read it.</summary>
    private void MakeReadable()
    {
        if (this == null) return;
        foreach (var m in new[] { sourceMesh, capMesh })
        {
            if (m == null || m.isReadable) continue;
            string path = UnityEditor.AssetDatabase.GetAssetPath(m);
            if (UnityEditor.AssetImporter.GetAtPath(path) is UnityEditor.ModelImporter importer && !importer.isReadable)
            {
                importer.isReadable = true;
                importer.SaveAndReimport();
                Debug.Log("[SplineMeshDeformer] Read/Write enabled on " + path, this);
            }
        }
        _dirty = true;
        if (!Application.isPlaying) Rebuild();
    }
#endif

    private void OnDestroy()
    {
        ReleaseGeneratedMesh();
    }

    private void ReleaseGeneratedMesh()
    {
        if (_mesh == null) return;
        if (Application.isPlaying) Destroy(_mesh);
        else DestroyImmediate(_mesh);
        _mesh = null;
    }

    public string GetBakeKey()
    {
        var key = new PipeMeshBakeKey();
        key.Add(sourceMesh); key.Add(capMesh);
        key.Add((int)lengthAxis); key.Add(pieceLength); key.Add(scale); key.Add(sampleStep);
        key.Add(smoothTightBends); key.Add(smoothBendFrom); key.Add(smoothBendFull); key.Add(smoothElbowRadius);
        key.Add(capEnds); key.Add(capToTube); key.Add(capRoundness); key.Add(capRadius); key.Add(capInset);
        key.Add(capSubmesh); key.Add(capSides); key.Add(capRings);
        key.Add(PipeMeshBakeKey.Between(splineContainer.transform, transform));
        var spline = splineContainer.Splines[splineIndex];
        key.Add(spline.Closed); key.Add(spline.Count);
        foreach (var knot in spline)
        {
            key.Add((Vector3)knot.Position); key.Add((Vector3)knot.TangentIn); key.Add((Vector3)knot.TangentOut);
            key.Add((Vector4)knot.Rotation.value);
        }
        return key.ToString();
    }

    private void OnSplineChanged(Spline spline, int knotIndex, SplineModification modification)
    {
        if (splineContainer != null && splineIndex < splineContainer.Splines.Count && splineContainer.Splines[splineIndex] == spline)
            _dirty = true;
    }

    private void Update()
    {
        if (_dirty) Rebuild();
    }

    [ContextMenu("Rebuild")]
    public void Rebuild()
    {
        _dirty = false;
        if (splineContainer == null || sourceMesh == null || splineIndex >= splineContainer.Splines.Count) return;
        if (!sourceMesh.isReadable)
        {
            Debug.LogError("[SplineMeshDeformer] '" + sourceMesh.name + "' is not Read/Write: enable it in the model import settings (the old mesh stays visible).", this);
#if UNITY_EDITOR
            UnityEditor.EditorApplication.delayCall += MakeReadable;
#endif
            return;
        }

        if (Application.isPlaying && (capMesh == null || capMesh.isReadable))
        {
            var baked = Resources.Load<Mesh>(PipeMeshBakeKey.ResourceFolder + "/" + GetBakeKey());
            if (baked != null)
            {
                ReleaseGeneratedMesh();
                GetComponent<MeshFilter>().sharedMesh = baked;
                return;
            }
        }

        if (_mesh == null)
        {
            _mesh = new Mesh { name = "Bent " + sourceMesh.name, hideFlags = HideFlags.DontSave };
            _mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            GetComponent<MeshFilter>().sharedMesh = _mesh;
        }
        _mesh.Clear();

        var spline = splineContainer.Splines[splineIndex];
        float length = spline.GetLength();
        if (length < 1e-4f) return;
        BuildLut(spline);
        length = _lutDist[_lutDist.Count - 1];

        // piece axes: a = length (longest bound), b/c = cross section (cyclic order keeps faces facing out)
        var bounds = sourceMesh.bounds;
        var size = bounds.size;
        int a = LengthAxisIndex(size);
        int b = (a + 1) % 3, c = (a + 2) % 3;
        float pieceLength = (this.pieceLength > 0f ? this.pieceLength : size[a]) * scale;
        // Negative axis = the piece runs the other way. Flip the length axis and one cross axis
        // together (a 180 degree turn, not a mirror) so the faces keep pointing outwards.
        bool neg = lengthAxis == Axis.NegX || lengthAxis == Axis.NegY || lengthAxis == Axis.NegZ;
        float sa = neg ? -1f : 1f, sb = neg ? -1f : 1f;
        float minA = neg ? -bounds.max[a] : bounds.min[a];

        // Model cap (e.g. PipeV7Cap = thread turn + collar + dome). The dome base sits on the spline end (the dome
        // sticks out like the old round caps). The tube runs one pitch into the cap's thread band, so the cap's
        // slanted thread edge never leaves a gap; the cap is turned so both threads line up.
        bool useCapMesh = capEnds && capMesh != null && capMesh.isReadable;
        if (capEnds && capMesh != null && !capMesh.isReadable)
        {
            Debug.LogError("[SplineMeshDeformer] Cap '" + capMesh.name + "' is not Read/Write.", this);
#if UNITY_EDITOR
            UnityEditor.EditorApplication.delayCall += MakeReadable;
#endif
        }
        float pm = pieceLength / scale;                // one repeat (pitch) in mesh units
        float capSa = 1f, capMin = 0f, capCut = 0f;
        float s0, u;                                   // along = s0 + (v - minA + k * pm) * u
        float capSpan = 0f, tubeEnd = length;
        int firstPiece, count;
        if (useCapMesh)
        {
            capSa = CapDomeAtMax(capMesh, a) ? 1f : -1f;   // the cap's own direction, whatever the tube axis is
            MeasureCap(capMesh, a, b, c, capSa, capSa, out capMin, out capCut);
            // fit the cap's thickness to the tube (the cap model is a bit thicker than the tube piece)
            float capOuter = CapOuterRadius(capMesh, a, b, c);
            float fitScale = capOuter > 1e-5f ? TubeRadius / capOuter * capToTube : scale;
            float span = Mathf.Min((capCut - capMin) * fitScale, length * 0.35f);
            float t0 = Mathf.Clamp(span - pieceLength, 0f, length * 0.3f);
            float tubeLength = Mathf.Max(1e-4f, length - 2f * t0);
            int fit = Mathf.Max(1, Mathf.RoundToInt(tubeLength / pieceLength));
            u = scale * tubeLength / (fit * pieceLength);
            s0 = t0;
            firstPiece = -Mathf.CeilToInt(size[a] / pm);
            count = fit - firstPiece + 1;
            capSpan = span;
            tubeEnd = length - t0;
        }
        else
        {
            // Pieces repeat every pieceLength (for a helical thread: one pitch). One extra piece before the start
            // and after the end fills the slanted thread ends; everything outside the spline is pressed flat
            // onto the end plane, so both ends are closed and square.
            int fit = Mathf.Max(1, Mathf.RoundToInt(length / pieceLength));
            u = scale * length / (fit * pieceLength);
            s0 = 0f;
            firstPiece = -Mathf.CeilToInt(size[a] / pm);
            count = fit - firstPiece + 1;
        }

        var srcV = sourceMesh.vertices;
        float outerR = 0f;
        foreach (var v in srcV)
        {
            float db = v[b] - bounds.center[b], dc = v[c] - bounds.center[c];
            outerR = Mathf.Max(outerR, Mathf.Sqrt(db * db + dc * dc));
        }
        outerR *= scale;
        SmoothBend(outerR);
        float elbowR = outerR * smoothElbowRadius;
        var srcN = sourceMesh.normals;
        var srcT = sourceMesh.tangents;
        var srcUV = new List<Vector2>();
        sourceMesh.GetUVs(0, srcUV);
        bool hasN = srcN != null && srcN.Length == srcV.Length;
        bool hasT = srcT != null && srcT.Length == srcV.Length;
        bool hasUV = srcUV.Count == srcV.Length;

        int vc = srcV.Length;
        var verts = new List<Vector3>(vc * count);
        var norms = new List<Vector3>(hasN ? vc * count : 0);
        var tans = new List<Vector4>(hasT ? vc * count : 0);
        var uvs = new List<Vector2>(hasUV ? vc * count : 0);

        // deform in container space, then express in this object's local space
        Matrix4x4 toLocal = PipeMeshBakeKey.Between(splineContainer.transform, transform);

        for (int k = 0; k < count; k++)
        {
            for (int i = 0; i < vc; i++)
            {
                var v = srcV[i];
                v[a] *= sa; v[b] *= sb;
                float along = Mathf.Clamp(s0 + (v[a] - minA + (k + firstPiece) * pm) * u, s0, tubeEnd);
                Sample(along, out var p, out var t, out var n);
                var bn = Vector3.Cross(t, n);

                // tight bend: blend the thread into a plain round elbow so it doesn't crumple on the inside
                float flat = SmoothAmount(BendAt(along) * outerR);
                Vector3 radial = n * ((v[b] - bounds.center[b] * sb) * scale) + bn * ((v[c] - bounds.center[c]) * scale);
                float rLen = radial.magnitude;
                if (flat > 0f && rLen > 1e-5f) radial *= Mathf.Lerp(rLen, elbowR, flat) / rLen;
                var pos = p + radial;
                verts.Add(toLocal.MultiplyPoint3x4(pos));

                if (hasN)
                {
                    var sn = srcN[i];
                    sn[a] *= sa; sn[b] *= sb;
                    var nn = t * sn[a] + n * sn[b] + bn * sn[c];
                    if (flat > 0f && rLen > 1e-5f) nn = Vector3.Slerp(nn.normalized, radial / radial.magnitude, flat);
                    norms.Add(toLocal.MultiplyVector(nn).normalized);
                }
                if (hasT)
                {
                    var st = srcT[i];
                    st[a] *= sa; st[b] *= sb;
                    var tv = toLocal.MultiplyVector(t * st[a] + n * st[b] + bn * st[c]).normalized;
                    tans.Add(new Vector4(tv.x, tv.y, tv.z, st.w));
                }
                if (hasUV) uvs.Add(srcUV[i]);
            }
        }

        var subTris = new List<int>[sourceMesh.subMeshCount];
        for (int s = 0; s < sourceMesh.subMeshCount; s++)
        {
            var src = sourceMesh.GetTriangles(s);
            var tris = new List<int>(src.Length * count);
            for (int k = 0; k < count; k++)
            {
                int offset = k * vc;
                for (int i = 0; i < src.Length; i++) tris.Add(src[i] + offset);
            }
            subTris[s] = tris;
        }

        if (useCapMesh)
        {
            // turn each cap around the tube axis so its thread continues the tube's thread
            FitHelix(srcV, a, b, c, sa, sb, bounds.center, pm, float.MinValue, float.MaxValue, out float sT, out float phiT);
            FitHelix(capMesh.vertices, a, b, c, capSa, capSa, capMesh.bounds.center, pm, capMin,
                capCut - 0.1f * (capCut - capMin), out float sC, out float phiC);   // skip the flat top ring
            float k2 = sT * 2f * Mathf.PI / pm;
            // match the crest angle half a pitch inside each cap (where tube and cap overlap)
            float endAt = length - capSpan, startAt = capSpan;
            float A = endAt + 0.5f * pieceLength;
            float capUnit = capSpan / Mathf.Max(1e-5f, capCut - capMin);   // = scale * capSize unless the pipe is very short
            float vT = minA + (A - s0) / u, vC = capMin + (A - endAt) / capUnit;
            float psiEnd = k2 * vT + phiT - (k2 * vC + phiC);
            A = startAt - 0.5f * pieceLength;
            vT = minA + (A - s0) / u; vC = capMin + (startAt - A) / capUnit;
            float psiStart = k2 * vT + phiT - Mathf.PI + k2 * vC + phiC;
            var capTris = subTris[Mathf.Clamp(capSubmesh, 0, subTris.Length - 1)];
            float unit = capUnit;
            AddMeshCap(capMesh, a, b, c, capSa, capSa, capMin, endAt, +1, psiEnd, unit, length, toLocal, verts, norms, tans, uvs, capTris, hasN, hasT, hasUV);
            AddMeshCap(capMesh, a, b, c, capSa, capSa, capMin, startAt, -1, psiStart, unit, length, toLocal, verts, norms, tans, uvs, capTris, hasN, hasT, hasUV);
        }
        else if (capEnds)
        {
            // outer radius of the piece around its length axis
            float outer = 0f;
            foreach (var v in srcV)
            {
                float db = v[b] - bounds.center[b], dc = v[c] - bounds.center[c];
                outer = Mathf.Max(outer, Mathf.Sqrt(db * db + dc * dc));
            }
            float radius = outer * scale * capRadius;
            var capTris = subTris[Mathf.Clamp(capSubmesh, 0, subTris.Length - 1)];

            Sample(0f, out var p0, out var t0, out var n0);
            AddCap(p0, -t0, n0, radius, toLocal, verts, norms, tans, uvs, capTris, hasN, hasT, hasUV);
            Sample(length, out var p1, out var t1, out var n1);
            AddCap(p1, t1, n1, radius, toLocal, verts, norms, tans, uvs, capTris, hasN, hasT, hasUV);
        }

        _mesh.SetVertices(verts);
        if (hasN) _mesh.SetNormals(norms);
        if (hasT) _mesh.SetTangents(tans);
        if (hasUV) _mesh.SetUVs(0, uvs);
        _mesh.subMeshCount = subTris.Length;
        for (int s = 0; s < subTris.Length; s++) _mesh.SetTriangles(subTris[s], s);
        if (!hasN) _mesh.RecalculateNormals();
        _mesh.RecalculateBounds();
    }

    private static float CapOuterRadius(Mesh mesh, int a, int b, int c)
    {
        var center = mesh.bounds.center;
        float outer = 0f;
        foreach (var v in mesh.vertices)
            outer = Mathf.Max(outer, Mathf.Sqrt(Mathf.Pow(v[b] - center[b], 2f) + Mathf.Pow(v[c] - center[c], 2f)));
        return outer;
    }

    /// <summary>True when the dome (the narrow end) is at the max of the length axis.</summary>
    private static bool CapDomeAtMax(Mesh mesh, int a)
    {
        var verts = mesh.vertices;
        var bounds = mesh.bounds;
        int b = (a + 1) % 3, c = (a + 2) % 3;
        float lo = bounds.min[a], hi = bounds.max[a], edge = (hi - lo) * 0.08f;
        float rLo = 0f, rHi = 0f; int nLo = 0, nHi = 0;
        foreach (var v in verts)
        {
            float r = Mathf.Sqrt(Mathf.Pow(v[b] - bounds.center[b], 2f) + Mathf.Pow(v[c] - bounds.center[c], 2f));
            if (v[a] <= lo + edge) { rLo += r; nLo++; }
            if (v[a] >= hi - edge) { rHi += r; nHi++; }
        }
        return (nHi > 0 ? rHi / nHi : 0f) <= (nLo > 0 ? rLo / nLo : 0f);
    }

    /// <summary>Thread band of the cap: from its start to where the dome begins (radius drops below 90 %).</summary>
    private static void MeasureCap(Mesh mesh, int a, int b, int c, float sa, float sb, out float min, out float cut)
    {
        var verts = mesh.vertices;
        var center = mesh.bounds.center;
        min = float.MaxValue;
        float outer = 0f;
        foreach (var v0 in verts)
        {
            var v = v0; v[a] *= sa; v[b] *= sb;
            min = Mathf.Min(min, v[a]);
            float db = v[b] - center[b] * sb, dc = v[c] - center[c];
            outer = Mathf.Max(outer, Mathf.Sqrt(db * db + dc * dc));
        }
        cut = min;
        foreach (var v0 in verts)
        {
            var v = v0; v[a] *= sa; v[b] *= sb;
            float db = v[b] - center[b] * sb, dc = v[c] - center[c];
            if (Mathf.Sqrt(db * db + dc * dc) >= outer * 0.9f) cut = Mathf.Max(cut, v[a]);
        }
    }

    /// <summary>
    /// Fits the thread as a helix: angle = s * 2pi * v / pitch + phi, using the crest vertices (outermost).
    /// s = +1 / -1 (handedness).
    /// </summary>
    private static void FitHelix(Vector3[] verts, int a, int b, int c, float sa, float sb, Vector3 center, float pitch,
        float vMin, float vMax, out float s, out float phi)
    {
        s = 1f; phi = 0f;
        if (pitch <= 1e-6f) return;
        float outer = 0f;
        foreach (var v0 in verts)
        {
            var v = v0; v[a] *= sa; v[b] *= sb;
            if (v[a] < vMin || v[a] > vMax) continue;
            float db = v[b] - center[b] * sb, dc = v[c] - center[c];
            outer = Mathf.Max(outer, Mathf.Sqrt(db * db + dc * dc));
        }
        float best = -1f;
        foreach (float sign in new[] { 1f, -1f })
        {
            float sx = 0f, sy = 0f; int n = 0;
            foreach (var v0 in verts)
            {
                var v = v0; v[a] *= sa; v[b] *= sb;
                if (v[a] < vMin || v[a] > vMax) continue;
                float db = v[b] - center[b] * sb, dc = v[c] - center[c];
                if (Mathf.Sqrt(db * db + dc * dc) < outer * 0.97f) continue;
                float ang = Mathf.Atan2(dc, db) - sign * 2f * Mathf.PI * v[a] / pitch;
                sx += Mathf.Cos(ang); sy += Mathf.Sin(ang); n++;
            }
            if (n == 0) continue;
            float r = Mathf.Sqrt(sx * sx + sy * sy) / n;
            if (r > best) { best = r; s = sign; phi = Mathf.Atan2(sy, sx); }
        }
    }

    /// <summary>
    /// Adds the cap model at a tube end. dir +1: band starts at 'at' and the dome points past the spline end.
    /// dir -1: the same, turned around for the start. psi = turn around the tube axis (thread match).
    /// </summary>
    private void AddMeshCap(Mesh cap, int a, int b, int c, float sa, float sb, float capMin, float at, int dir, float psi,
        float unit, float length, Matrix4x4 toLocal, List<Vector3> verts, List<Vector3> norms, List<Vector4> tans, List<Vector2> uvs,
        List<int> tris, bool hasN, bool hasT, bool hasUV)
    {
        var cv = cap.vertices;
        var cn = cap.normals;
        var ct = cap.tangents;
        var cuv = new List<Vector2>();
        cap.GetUVs(0, cuv);
        var center = cap.bounds.center;
        bool capN = cn != null && cn.Length == cv.Length;
        bool capT = ct != null && ct.Length == cv.Length;
        bool capUV = cuv.Count == cv.Length;
        float cos = Mathf.Cos(psi), sin = Mathf.Sin(psi);
        int first = verts.Count;

        for (int i = 0; i < cv.Length; i++)
        {
            var v = cv[i]; v[a] *= sa; v[b] *= sb;
            float along = at + dir * (v[a] - capMin) * unit;
            SampleExtended(along, length, out var p, out var t, out var n);
            var bn = Vector3.Cross(t, n);
            float rb = (v[b] - center[b] * sb) * unit, rc = (v[c] - center[c]) * unit;
            if (dir < 0) rb = -rb;                                   // 180 degree turn (a and b flipped)
            float qb = rb * cos - rc * sin, qc = rb * sin + rc * cos;
            verts.Add(toLocal.MultiplyPoint3x4(p + n * qb + bn * qc));

            if (hasN)
            {
                Vector3 sn = capN ? cn[i] : Vector3.zero;
                sn[a] *= sa; sn[b] *= sb;
                float na = dir * sn[a], nb = dir < 0 ? -sn[b] : sn[b], nc = sn[c];
                float mb = nb * cos - nc * sin, mc = nb * sin + nc * cos;
                norms.Add(toLocal.MultiplyVector(t * na + n * mb + bn * mc).normalized);
            }
            if (hasT)
            {
                Vector4 st = capT ? ct[i] : new Vector4(1f, 0f, 0f, 1f);
                st[a] *= sa; st[b] *= sb;
                float ta = dir * st[a], tb = dir < 0 ? -st[b] : st[b], tc = st[c];
                float mb = tb * cos - tc * sin, mc = tb * sin + tc * cos;
                var tv = toLocal.MultiplyVector(t * ta + n * mb + bn * mc).normalized;
                tans.Add(new Vector4(tv.x, tv.y, tv.z, st.w));
            }
            if (hasUV) uvs.Add(capUV ? cuv[i] : Vector2.zero);
        }
        for (int sm = 0; sm < cap.subMeshCount; sm++)
        {
            var src = cap.GetTriangles(sm);
            for (int i = 0; i < src.Length; i++) tris.Add(src[i] + first);
        }
    }

    /// <summary>Like Sample, but continues straight along the end tangent beyond both ends (for the domes).</summary>
    private void SampleExtended(float d, float length, out Vector3 pos, out Vector3 tan, out Vector3 nor)
    {
        if (d < 0f) { Sample(0f, out pos, out tan, out nor); pos += tan * d; return; }
        if (d > length) { Sample(length, out pos, out tan, out nor); pos += tan * (d - length); return; }
        Sample(d, out pos, out tan, out nor);
    }

    /// <summary>Dome (or flat disc) closing a tube end. Base sits slightly inside the tube.</summary>
    private void AddCap(Vector3 end, Vector3 outward, Vector3 normal, float radius, Matrix4x4 toLocal,
        List<Vector3> verts, List<Vector3> norms, List<Vector4> tans, List<Vector2> uvs, List<int> tris,
        bool hasN, bool hasT, bool hasUV)
    {
        var side = Vector3.Cross(outward, normal).normalized;
        var basePos = end - outward * capInset;
        int first = verts.Count;
        int ringCount = Mathf.Max(1, capRings);
        var localNormals = new List<Vector3>();

        // rings from the rim towards the top, then the pole
        for (int j = 0; j < ringCount; j++)
        {
            float phi = j / (float)ringCount * Mathf.PI * 0.5f;
            float r = radius * Mathf.Cos(phi);
            float h = radius * Mathf.Sin(phi) * capRoundness;
            for (int s = 0; s < capSides; s++)
            {
                float a = s / (float)capSides * Mathf.PI * 2f;
                var radial = normal * Mathf.Cos(a) + side * Mathf.Sin(a);
                var n = (radial * Mathf.Cos(phi) * capRoundness + outward * (Mathf.Sin(phi) * capRoundness + 1f - capRoundness)).normalized;
                AddCapVertex(basePos + radial * r + outward * h, n, Vector3.Cross(outward, radial),
                    new Vector2(0.5f + 0.5f * Mathf.Cos(a) * Mathf.Cos(phi), 0.5f + 0.5f * Mathf.Sin(a) * Mathf.Cos(phi)),
                    toLocal, verts, norms, tans, uvs, hasN, hasT, hasUV, localNormals);
            }
        }
        int pole = verts.Count;
        AddCapVertex(basePos + outward * (radius * capRoundness), outward, side, new Vector2(0.5f, 0.5f),
            toLocal, verts, norms, tans, uvs, hasN, hasT, hasUV, localNormals);

        for (int j = 0; j < ringCount; j++)
        {
            for (int s = 0; s < capSides; s++)
            {
                int s1 = (s + 1) % capSides;
                int a0 = first + j * capSides + s, a1 = first + j * capSides + s1;
                if (j == ringCount - 1)
                {
                    AddCapTri(a0, a1, pole, first, verts, localNormals, tris);
                }
                else
                {
                    int b0 = a0 + capSides, b1 = a1 + capSides;
                    AddCapTri(a0, a1, b1, first, verts, localNormals, tris);
                    AddCapTri(a0, b1, b0, first, verts, localNormals, tris);
                }
            }
        }
    }

    private static void AddCapVertex(Vector3 pos, Vector3 normal, Vector3 tangent, Vector2 uv, Matrix4x4 toLocal,
        List<Vector3> verts, List<Vector3> norms, List<Vector4> tans, List<Vector2> uvs,
        bool hasN, bool hasT, bool hasUV, List<Vector3> localNormals)
    {
        verts.Add(toLocal.MultiplyPoint3x4(pos));
        var n = toLocal.MultiplyVector(normal).normalized;
        localNormals.Add(n);
        if (hasN) norms.Add(n);
        if (hasT)
        {
            var t = toLocal.MultiplyVector(tangent).normalized;
            tans.Add(new Vector4(t.x, t.y, t.z, 1f));
        }
        if (hasUV) uvs.Add(uv);
    }

    /// <summary>Adds a triangle facing the same way as its vertex normals (winding fixed automatically).</summary>
    private static void AddCapTri(int i0, int i1, int i2, int first, List<Vector3> verts, List<Vector3> localNormals, List<int> tris)
    {
        var face = Vector3.Cross(verts[i1] - verts[i0], verts[i2] - verts[i0]);
        var avg = localNormals[i0 - first] + localNormals[i1 - first] + localNormals[i2 - first];
        if (Vector3.Dot(face, avg) < 0f) { tris.Add(i0); tris.Add(i2); tris.Add(i1); }
        else { tris.Add(i0); tris.Add(i1); tris.Add(i2); }
    }

    // ---- spline lookup table: position / tangent / normal by distance

    private void BuildLut(Spline spline)
    {
        _lutPos.Clear(); _lutTan.Clear(); _lutNor.Clear(); _lutDist.Clear(); _lutBend.Clear();
        float approx = spline.GetLength();
        int steps = Mathf.Clamp(Mathf.CeilToInt(approx / sampleStep), 32, 20000);

        Vector3 prevP = Vector3.zero, prevT = Vector3.forward, n = Vector3.up;
        float dist = 0f;
        for (int i = 0; i <= steps; i++)
        {
            float t = i / (float)steps;
            Vector3 p = (Vector3)spline.EvaluatePosition(t);
            Vector3 tan = ((Vector3)spline.EvaluateTangent(t)).normalized;
            if (tan.sqrMagnitude < 1e-8f) tan = prevT;

            if (i == 0)
            {
                var reference = Mathf.Abs(Vector3.Dot(tan, Vector3.up)) > 0.95f ? Vector3.forward : Vector3.up;
                n = (reference - tan * Vector3.Dot(reference, tan)).normalized;
            }
            else
            {
                dist += Vector3.Distance(prevP, p);
                n = Quaternion.FromToRotation(prevT, tan) * n;          // parallel transport
                n = (n - tan * Vector3.Dot(n, tan)).normalized;
            }

            _lutPos.Add(p);
            _lutTan.Add(tan);
            _lutNor.Add(n);
            _lutDist.Add(dist);
            float ds = i == 0 ? 0f : Vector3.Distance(prevP, p);
            _lutBend.Add(i == 0 || ds < 1e-6f ? 0f : Vector3.Angle(prevT, tan) * Mathf.Deg2Rad / ds);
            prevP = p;
            prevT = tan;
        }
    }

    private float SmoothAmount(float bendTimesRadius)
    {
        // bendTimesRadius = tube radius / bend radius
        float from = 1f / Mathf.Max(0.01f, smoothBendFrom), full = 1f / Mathf.Max(0.01f, smoothBendFull);
        if (!smoothTightBends || full <= from) return 0f;
        return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, full, bendTimesRadius));
    }

    /// <summary>Spreads the curvature over about one tube diameter, so the elbow blends in and out softly.</summary>
    private void SmoothBend(float tubeRadius)
    {
        int count = _lutBend.Count;
        if (count < 3) return;
        var raw = _lutBend.ToArray();
        float window = Mathf.Max(tubeRadius * 1.5f, 1e-4f);
        for (int i = 0; i < count; i++)
        {
            // running maximum-ish: max of the raw curvature inside +-window (keeps short sharp turns)
            float best = 0f;
            for (int k = i; k >= 0 && _lutDist[i] - _lutDist[k] <= window; k--) best = Mathf.Max(best, raw[k]);
            for (int k = i + 1; k < count && _lutDist[k] - _lutDist[i] <= window; k++) best = Mathf.Max(best, raw[k]);
            _lutBend[i] = best;
        }
    }

    private float BendAt(float d)
    {
        int last = _lutDist.Count - 1;
        if (last < 0) return 0f;
        if (d <= 0f) return _lutBend[0];
        if (d >= _lutDist[last]) return _lutBend[last];
        int lo = 0, hi = last;
        while (hi - lo > 1)
        {
            int mid = (lo + hi) >> 1;
            if (_lutDist[mid] <= d) lo = mid; else hi = mid;
        }
        float seg = _lutDist[hi] - _lutDist[lo];
        return Mathf.Lerp(_lutBend[lo], _lutBend[hi], seg > 0f ? (d - _lutDist[lo]) / seg : 0f);
    }

    private void Sample(float d, out Vector3 pos, out Vector3 tan, out Vector3 nor)
    {
        int last = _lutDist.Count - 1;
        if (d <= 0f) { pos = _lutPos[0]; tan = _lutTan[0]; nor = _lutNor[0]; return; }
        if (d >= _lutDist[last]) { pos = _lutPos[last]; tan = _lutTan[last]; nor = _lutNor[last]; return; }

        int lo = 0, hi = last;
        while (hi - lo > 1)
        {
            int mid = (lo + hi) >> 1;
            if (_lutDist[mid] <= d) lo = mid; else hi = mid;
        }
        float seg = _lutDist[hi] - _lutDist[lo];
        float f = seg > 0f ? (d - _lutDist[lo]) / seg : 0f;
        pos = Vector3.Lerp(_lutPos[lo], _lutPos[hi], f);
        tan = Vector3.Lerp(_lutTan[lo], _lutTan[hi], f).normalized;
        nor = Vector3.Lerp(_lutNor[lo], _lutNor[hi], f);
        nor = (nor - tan * Vector3.Dot(nor, tan)).normalized;
    }
}
