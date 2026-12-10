// SpiralScrew.cs  (v2 - matched to "Spline_metal_spiral_tube.fbx")
// Procedural threaded spiral rod that follows a Unity Spline, with closed rounded ends.
// Requires the Unity "Splines" package (com.unity.splines 2.x), Unity 2022.3+.
//
// The thread shape is measured from the reference FBX: wide flat bands with a narrow
// groove between them (groove = 38% of the pitch, flat floor, rounded shoulders).
// The mesh rows follow the helix itself (like the FBX), so the groove edges stay crisp
// with few polygons and the thread is continuous through every bend.
//
// Setup: add to the GameObject that has the SplineContainer, give the MeshRenderer a
// metal material, and edit the spline. Keep this object's scale at (1,1,1).

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Splines;
using Unity.Mathematics;

namespace SpiralScrews
{
    public enum CapStyle
    {
        None,    // open tube, thread cut straight
        Flat,    // flat disc with a hard edge
        Rounded  // closed rounded tip like the reference picture (superellipse dome)
    }

    [ExecuteAlways]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class SpiralScrew : MonoBehaviour
    {
        // Groove wall shape measured from the reference FBX:
        // position across the wall (0 = floor edge, 1 = band edge) -> height (0 = floor, 1 = band top).
        static readonly float[] WallT = { 0f, 0.589f, 0.774f, 1f };
        static readonly float[] WallH = { 0f, 0.5f, 0.84f, 1f };

        [Header("Path")]
        [Tooltip("Spline that defines the shape. Usually on this same GameObject.")]
        public SplineContainer splineContainer;
        [Min(0)] public int splineIndex = 0;

        [Header("Size")]
        [Tooltip("Scales radius, thread depth, pitch and end lengths together, keeping the model's proportions.")]
        [Min(0.001f)] public float size = 1f;
        [Tooltip("Outer radius (top of the bands). Reference model: 0.2175")]
        [Min(0.001f)] public float radius = 0.2175f;
        [Range(8, 128)] public int radialSegments = 48;

        [Header("Thread")]
        [Tooltip("Groove depth. Reference model: 0.0136")]
        [Min(0f)] public float threadDepth = 0.0136f;
        [Tooltip("Distance between bands along the rod. Reference model: 0.21")]
        [Min(0.005f)] public float pitch = 0.21f;
        [Range(1, 4)] public int threadStarts = 1;
        [Tooltip("Groove width as a fraction of the pitch. Reference model: 0.382")]
        [Range(0.05f, 0.95f)] public float grooveWidth = 0.382f;
        [Tooltip("Flat part of the groove floor, as a fraction of the groove width. Reference model: 0.35")]
        [Range(0f, 0.9f)] public float grooveFloor = 0.35f;
        [Tooltip("Off = right-handed thread (normal screw).")]
        public bool leftHanded = false;
        [Tooltip("Extra mesh rows across each flat band. More = smoother on tight bends.")]
        [Range(1, 16)] public int bandRows = 4;

        [Header("Closed ends")]
        public CapStyle startCap = CapStyle.Rounded;
        public CapStyle endCap = CapStyle.Rounded;
        [Tooltip("Smooth band with no groove right before a capped end.")]
        [Min(0f)] public float plainEndLength = 0.05f;
        [Tooltip("Length over which the groove gets shallower and closes before the plain band.")]
        [Min(0.001f)] public float threadFadeLength = 0.1f;
        [Tooltip("Height of the rounded tip, as a fraction of the radius.")]
        [Range(0.05f, 1.5f)] public float capHeight = 0.45f;
        [Tooltip("2 = round dome, higher = flatter top with a rounded edge (like the picture).")]
        [Range(2f, 8f)] public float capSquareness = 3f;
        [Range(2, 32)] public int capSegments = 10;

        [Header("Output")]
        public bool generateCollider = false;
        [Min(1000)] public int maxVertices = 500000;

        /// <summary>Length of the threaded body in this object's local units.</summary>
        public float Length { get; private set; }
        public Mesh Mesh => _mesh;

        // Effective (size-scaled) values.
        float R => radius * size;
        float Depth => Mathf.Min(threadDepth * size, R * 0.9f);
        float Pitch => pitch * size;
        float Plain => plainEndLength * size;
        float Fade => threadFadeLength * size;

        Mesh _mesh;
        bool _dirty = true;
        Matrix4x4 _lastRelative;

        // Sampled centreline (local space).
        Vector3[] _pos = new Vector3[0];
        Vector3[] _tan = new Vector3[0];
        Vector3[] _nor = new Vector3[0];
        float[] _dist = new float[0];
        int _samples;

        readonly List<Vector3> _verts = new List<Vector3>();
        readonly List<Vector2> _uvs = new List<Vector2>();
        readonly List<int> _tris = new List<int>();
        readonly List<(int ring, Vector3 normal)> _poles = new List<(int, Vector3)>();
        readonly List<float> _tplPhase = new List<float>();
        readonly List<float> _tplHeight = new List<float>();
        int _ringCount;

        // ------------------------------------------------------------------ lifecycle

        void Reset()
        {
            splineContainer = GetComponent<SplineContainer>();
        }

        void OnEnable()
        {
            Spline.Changed += OnSplineChanged;
            _dirty = true;
            Rebuild();
        }

        void OnDisable()
        {
            Spline.Changed -= OnSplineChanged;
        }

        void OnDestroy()
        {
            if (_mesh == null) return;
            if (Application.isPlaying) Destroy(_mesh);
            else DestroyImmediate(_mesh);
        }

        void OnValidate()
        {
            MarkDirty();
        }

        void OnSplineChanged(Spline spline, int knotIndex, SplineModification modification)
        {
            if (splineContainer != null &&
                splineIndex < splineContainer.Splines.Count &&
                splineContainer.Splines[splineIndex] == spline)
            {
                MarkDirty();
            }
        }

        void LateUpdate()
        {
            if (splineContainer != null && RelativeMatrix() != _lastRelative)
                _dirty = true;
            if (_dirty) Rebuild();
        }

        public void MarkDirty()
        {
            _dirty = true;
#if UNITY_EDITOR
            if (!Application.isPlaying)
                UnityEditor.EditorApplication.QueuePlayerLoopUpdate();
#endif
        }

        /// <summary>Rebuilds now if anything changed. Call before reading poses.</summary>
        public void EnsureUpToDate()
        {
            if (_dirty) Rebuild();
        }

        [ContextMenu("Preset: Match Reference FBX")]
        void PresetReference()
        {
            radius = 0.2175f; threadDepth = 0.0136f; pitch = 0.21f; threadStarts = 1;
            grooveWidth = 0.382f; grooveFloor = 0.35f; leftHanded = false;
            startCap = CapStyle.Rounded; endCap = CapStyle.Rounded;
            plainEndLength = 0.05f; threadFadeLength = 0.1f; capHeight = 0.45f; capSquareness = 3f;
            MarkDirty();
        }

        Matrix4x4 RelativeMatrix()
        {
            return transform.worldToLocalMatrix * splineContainer.transform.localToWorldMatrix;
        }

        // ------------------------------------------------------------------ build

        [ContextMenu("Rebuild Now")]
        public void Rebuild()
        {
            _dirty = false;

            if (_mesh == null)
            {
                _mesh = new Mesh { name = "SpiralScrew", hideFlags = HideFlags.DontSave };
                _mesh.indexFormat = IndexFormat.UInt32;
                _mesh.MarkDynamic();
            }
            GetComponent<MeshFilter>().sharedMesh = _mesh;
            _mesh.Clear();
            Length = 0f;
            _samples = 0;

            if (splineContainer == null || splineIndex >= splineContainer.Splines.Count) return;
            Spline spline = splineContainer.Splines[splineIndex];
            if (spline == null || spline.Count < 2) return;

            Matrix4x4 toLocal = RelativeMatrix();
            _lastRelative = toLocal;

            SampleCenterline(spline, toLocal);
            if (_samples < 2 || Length <= 1e-5f) return;

            BuildMesh(spline.Closed);
        }

        void SampleCenterline(Spline spline, Matrix4x4 toLocal)
        {
            float approxLength = SplineUtility.CalculateLength(spline, (float4x4)toLocal);
            float step = Mathf.Min(Pitch / 12f, R / 3f);
            int count = Mathf.Clamp(Mathf.CeilToInt(approxLength / step) + 1, 2, 50000);

            if (_pos.Length != count)
            {
                _pos = new Vector3[count];
                _tan = new Vector3[count];
                _nor = new Vector3[count];
                _dist = new float[count];
            }
            _samples = count;

            Vector3 firstUp = Vector3.up;
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)(count - 1);
                spline.Evaluate(t, out float3 p, out float3 tg, out float3 up);
                _pos[i] = toLocal.MultiplyPoint3x4(p);
                _tan[i] = toLocal.MultiplyVector(tg);
                if (i == 0) firstUp = toLocal.MultiplyVector(up);
                _dist[i] = i == 0 ? 0f : _dist[i - 1] + Vector3.Distance(_pos[i], _pos[i - 1]);
            }
            Length = _dist[count - 1];

            // Fix zero-length tangents (collapsed handles) from neighbouring points.
            for (int i = 0; i < count; i++)
            {
                if (_tan[i].sqrMagnitude < 1e-12f)
                {
                    Vector3 d = i < count - 1 ? _pos[i + 1] - _pos[i] : _pos[i] - _pos[i - 1];
                    _tan[i] = d.sqrMagnitude > 1e-12f ? d : (i > 0 ? _tan[i - 1] : Vector3.forward);
                }
                _tan[i].Normalize();
            }

            // Rotation-minimising frames (parallel transport) so the thread never twists.
            Vector3 n0 = Vector3.ProjectOnPlane(firstUp, _tan[0]);
            if (n0.sqrMagnitude < 1e-8f)
                n0 = Vector3.ProjectOnPlane(Mathf.Abs(_tan[0].y) < 0.99f ? Vector3.up : Vector3.right, _tan[0]);
            _nor[0] = n0.normalized;

            for (int i = 1; i < count; i++)
            {
                Quaternion q = Quaternion.FromToRotation(_tan[i - 1], _tan[i]);
                Vector3 n = Vector3.ProjectOnPlane(q * _nor[i - 1], _tan[i]);
                _nor[i] = n.sqrMagnitude > 1e-8f ? n.normalized : _nor[i - 1];
            }
        }

        // One period of the thread profile: phase 0 = groove centre, rising wall, flat band, falling wall.
        void BuildTemplate()
        {
            _tplPhase.Clear();
            _tplHeight.Clear();
            float g = grooveWidth;
            float floorHalf = 0.5f * g * grooveFloor;
            float wall = 0.5f * g - floorHalf;

            _tplPhase.Add(0f); _tplHeight.Add(0f);
            for (int k = 0; k < WallT.Length; k++)
            {
                float p = floorHalf + WallT[k] * wall;
                if (p <= _tplPhase[_tplPhase.Count - 1] + 1e-5f) continue;
                _tplPhase.Add(p); _tplHeight.Add(WallH[k]);
            }
            float a = 0.5f * g, b = 1f - 0.5f * g;
            for (int k = 1; k < bandRows; k++)
            {
                _tplPhase.Add(Mathf.Lerp(a, b, k / (float)bandRows)); _tplHeight.Add(1f);
            }
            for (int k = WallT.Length - 1; k >= 0; k--)
            {
                float p = 1f - (floorHalf + WallT[k] * wall);
                if (p >= 1f - 1e-5f || p <= _tplPhase[_tplPhase.Count - 1] + 1e-5f) continue;
                _tplPhase.Add(p); _tplHeight.Add(WallH[k]);
            }
        }

        // Profile height (0 = groove floor, 1 = band top) at any phase.
        float EvalProfile(float phase)
        {
            phase -= Mathf.Floor(phase);
            int n = _tplPhase.Count;
            for (int i = 0; i < n; i++)
            {
                float p1 = i + 1 < n ? _tplPhase[i + 1] : 1f;
                if (phase <= p1)
                {
                    float h1 = i + 1 < n ? _tplHeight[i + 1] : _tplHeight[0];
                    float span = p1 - _tplPhase[i];
                    float t = span > 1e-6f ? (phase - _tplPhase[i]) / span : 0f;
                    return Mathf.Lerp(_tplHeight[i], h1, t);
                }
            }
            return _tplHeight[0];
        }

        static float Smooth01(float x)
        {
            if (x <= 0f) return 0f;
            if (x >= 1f) return 1f;
            return x * x * (3f - 2f * x);
        }

        void BuildMesh(bool closed)
        {
            _verts.Clear();
            _uvs.Clear();
            _tris.Clear();
            _poles.Clear();
            _ringCount = 0;
            BuildTemplate();

            bool capStart = !closed && startCap != CapStyle.None;
            bool capEnd = !closed && endCap != CapStyle.None;
            float r0 = R, depth = Depth, p = Pitch, plain = Plain, fade = Fade;
            float lead = p * threadStarts;
            float sign = leftHanded ? 1f : -1f;   // how s moves along a thread line as the angle grows
            float vScale = 1f / (2f * Mathf.PI * r0);
            int segs = radialSegments;
            int T = _tplPhase.Count;

            // Helical rows: row base positions, from the last row fully at s=0 to the first fully at s=L.
            var rowBase = new List<float>();
            var rowTpl = new List<int>();
            int mStart = Mathf.FloorToInt(-lead / p) - 2;
            int mEnd = Mathf.CeilToInt((Length + lead) / p) + 2;
            int first = -1, last = -1;
            for (int m = mStart; m <= mEnd; m++)
            {
                for (int j = 0; j < T; j++)
                {
                    float sb = (m + _tplPhase[j]) * p;
                    float lo = Mathf.Min(sb, sb + sign * lead), hi = Mathf.Max(sb, sb + sign * lead);
                    if (hi <= 0f) first = rowBase.Count;
                    if (lo >= Length && last < 0) last = rowBase.Count;
                    rowBase.Add(sb); rowTpl.Add(j);
                }
            }
            if (first < 0) first = 0;
            if (last < 0) last = rowBase.Count - 1;

            int capRings = capSegments;
            long estimate = (long)(last - first + 1 + 2 * capRings) * (segs + 1);
            if (estimate > maxVertices)
            {
                Debug.LogWarning($"SpiralScrew: mesh would need {estimate} vertices (limit {maxVertices}). " +
                                 "Increase pitch, lower radialSegments/bandRows, or raise maxVertices.", this);
                return;
            }

            PoseAt(0f, out Vector3 pS, out Vector3 tS, out Vector3 nS);
            PoseAt(Length, out Vector3 pE, out Vector3 tE, out Vector3 nE);
            Vector3 bS = Vector3.Cross(tS, nS), bE = Vector3.Cross(tE, nE);

            // Start cap rings, from the tip toward the body.
            if (capStart && startCap == CapStyle.Rounded)
            {
                for (int k = capRings; k >= 1; k--)
                {
                    CapPoint(k, r0, out float off, out float rr);
                    AddPlainRing(pS - tS * off, nS, bS, rr, -off * vScale);
                    if (k == capRings) _poles.Add((_ringCount - 1, -tS));
                }
            }

            // Threaded body.
            for (int k = first; k <= last; k++)
            {
                float sb = rowBase[k];
                float hRow = _tplHeight[rowTpl[k]];
                for (int j = 0; j <= segs; j++)
                {
                    float u = j / (float)segs;
                    float sRaw = sb + sign * u * lead;
                    float s = Mathf.Clamp(sRaw, 0f, Length);
                    float h = s == sRaw ? hRow : EvalProfile(s / p - sign * u * threadStarts);

                    float f = 1f;
                    if (capStart) f *= Smooth01((s - plain) / fade);
                    if (capEnd) f *= Smooth01((Length - s - plain) / fade);
                    float rr = r0 - depth * (1f - h) * f;

                    PoseAt(s, out Vector3 c, out Vector3 t, out Vector3 n);
                    Vector3 b = Vector3.Cross(t, n);
                    float ang = u * Mathf.PI * 2f;
                    _verts.Add(c + (n * Mathf.Cos(ang) + b * Mathf.Sin(ang)) * rr);
                    _uvs.Add(new Vector2(u, s * vScale));
                }
                _ringCount++;
            }

            // End cap rings, from the body toward the tip.
            if (capEnd && endCap == CapStyle.Rounded)
            {
                for (int k = 1; k <= capRings; k++)
                {
                    CapPoint(k, r0, out float off, out float rr);
                    AddPlainRing(pE + tE * off, nE, bE, rr, (Length + off) * vScale);
                    if (k == capRings) _poles.Add((_ringCount - 1, tE));
                }
            }

            ConnectRings();
            int stripVerts = _verts.Count;

            if (capStart && startCap == CapStyle.Flat) AddDisc(pS, nS, bS, r0, true);
            if (capEnd && endCap == CapStyle.Flat) AddDisc(pE, nE, bE, r0, false);

            _mesh.SetVertices(_verts);
            _mesh.SetUVs(0, _uvs);
            _mesh.SetTriangles(_tris, 0);
            _mesh.SetNormals(ComputeNormals(stripVerts, r0));
            _mesh.RecalculateTangents();
            _mesh.RecalculateBounds();

            UpdateCollider();
        }

        // Superellipse profile of the rounded tip: k = 1..capSegments, last one is the pole.
        void CapPoint(int k, float r0, out float off, out float rr)
        {
            float a = k / (float)capSegments * Mathf.PI * 0.5f;
            float e = 2f / capSquareness;
            float cx = Mathf.Pow(Mathf.Max(0f, Mathf.Cos(a)), e);
            float sy = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(a)), e);
            rr = k == capSegments ? 0f : r0 * cx;
            off = r0 * capHeight * (k == capSegments ? 1f : sy);
        }

        void AddPlainRing(Vector3 center, Vector3 n, Vector3 b, float rr, float v)
        {
            for (int j = 0; j <= radialSegments; j++)
            {
                float u = j / (float)radialSegments;
                float ang = u * Mathf.PI * 2f;
                _verts.Add(center + (n * Mathf.Cos(ang) + b * Mathf.Sin(ang)) * rr);
                _uvs.Add(new Vector2(u, v));
            }
            _ringCount++;
        }

        void ConnectRings()
        {
            int stride = radialSegments + 1;
            for (int i = 0; i < _ringCount - 1; i++)
            {
                int r0 = i * stride;
                int r1 = (i + 1) * stride;
                for (int j = 0; j < radialSegments; j++)
                {
                    int a = r0 + j, a1 = a + 1, c = r1 + j, d = c + 1;
                    _tris.Add(a); _tris.Add(a1); _tris.Add(c);
                    _tris.Add(a1); _tris.Add(d); _tris.Add(c);
                }
            }
        }

        void AddDisc(Vector3 c, Vector3 n, Vector3 b, float r, bool reverse)
        {
            int center = _verts.Count;
            _verts.Add(c);
            _uvs.Add(new Vector2(0.5f, 0.5f));
            int start = _verts.Count;
            for (int j = 0; j <= radialSegments; j++)
            {
                float ang = j / (float)radialSegments * Mathf.PI * 2f;
                float cs = Mathf.Cos(ang), sn = Mathf.Sin(ang);
                _verts.Add(c + (n * cs + b * sn) * r);
                _uvs.Add(new Vector2(0.5f + 0.5f * cs, 0.5f + 0.5f * sn));
            }
            for (int j = 0; j < radialSegments; j++)
            {
                if (reverse) { _tris.Add(center); _tris.Add(start + j + 1); _tris.Add(start + j); }
                else         { _tris.Add(center); _tris.Add(start + j);     _tris.Add(start + j + 1); }
            }
        }

        // Smooth normals, welded by position over the tube strip (seam, clamped ends, cap joints).
        // Degenerate triangles near the ends have zero area and add nothing.
        Vector3[] ComputeNormals(int stripVerts, float r0)
        {
            int count = _verts.Count;
            var acc = new Vector3[count];
            for (int i = 0; i < _tris.Count; i += 3)
            {
                int i0 = _tris[i], i1 = _tris[i + 1], i2 = _tris[i + 2];
                Vector3 fn = Vector3.Cross(_verts[i1] - _verts[i0], _verts[i2] - _verts[i0]);
                acc[i0] += fn; acc[i1] += fn; acc[i2] += fn;
            }

            float inv = 1f / Mathf.Max(r0 * 1e-4f, 1e-6f);
            var sums = new Dictionary<Vector3Int, Vector3>(stripVerts);
            var keys = new Vector3Int[stripVerts];
            for (int i = 0; i < stripVerts; i++)
            {
                Vector3Int key = Vector3Int.RoundToInt(_verts[i] * inv);
                keys[i] = key;
                sums.TryGetValue(key, out Vector3 sum);
                sums[key] = sum + acc[i];
            }

            var normals = new Vector3[count];
            for (int i = 0; i < count; i++)
            {
                Vector3 nrm = i < stripVerts ? sums[keys[i]] : acc[i];
                normals[i] = nrm.sqrMagnitude > 1e-20f ? nrm.normalized : Vector3.up;
            }

            int stride = radialSegments + 1;
            foreach (var (ring, normal) in _poles)
                for (int j = 0; j <= radialSegments; j++)
                    normals[ring * stride + j] = normal;
            return normals;
        }

        void UpdateCollider()
        {
            var mc = GetComponent<MeshCollider>();
            if (!generateCollider)
            {
                if (mc != null) mc.sharedMesh = null;
                return;
            }
            if (mc == null) mc = gameObject.AddComponent<MeshCollider>();
            mc.sharedMesh = null;
            mc.sharedMesh = _mesh;
        }

        // ------------------------------------------------------------------ queries

        // Local-space centreline point, tangent and twist-free normal at distance s.
        void PoseAt(float s, out Vector3 p, out Vector3 t, out Vector3 n)
        {
            float d = Mathf.Clamp(s, 0f, Length);
            int lo = 0, hi = _samples - 1;
            while (hi - lo > 1)
            {
                int mid = (lo + hi) >> 1;
                if (_dist[mid] <= d) lo = mid; else hi = mid;
            }
            float seg = _dist[hi] - _dist[lo];
            float k = seg > 1e-7f ? (d - _dist[lo]) / seg : 0f;
            p = Vector3.Lerp(_pos[lo], _pos[hi], k);
            t = Vector3.Lerp(_tan[lo], _tan[hi], k).normalized;
            n = Vector3.ProjectOnPlane(Vector3.Lerp(_nor[lo], _nor[hi], k), t).normalized;
        }

        /// <summary>
        /// World-space position and rotation at a distance along the screw body.
        /// Rotation's forward (Z) follows the screw axis, up (Y) follows the twist-free frame.
        /// </summary>
        public bool TryGetPose(float distance, out Vector3 position, out Quaternion rotation)
        {
            EnsureUpToDate();
            position = transform.position;
            rotation = transform.rotation;
            if (_samples < 2) return false;

            PoseAt(distance, out Vector3 p, out Vector3 t, out Vector3 n);
            position = transform.TransformPoint(p);
            rotation = transform.rotation * Quaternion.LookRotation(t, n);
            return true;
        }

        /// <summary>Thread lead (axial advance per full turn) in local units, size included.</summary>
        public float Lead => Pitch * threadStarts;
    }
}
