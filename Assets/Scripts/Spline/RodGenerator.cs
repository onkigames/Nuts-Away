using System;
using System.Collections.Generic;
using DG.Tweening;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Splines;

[Serializable]
public class NutSpec
{
    public ColorType color = ColorType.Red;
    [Tooltip("Color stays secret until the nut becomes removable")]
    public bool hidden;
}

[Serializable]
public class LockSpec
{
    [Tooltip("The lock sits right after this nut, counted from the spline start (0 = after the first nut, -1 = before the first nut)")]
    public int afterNut;
    [Tooltip("Rescued nuts (from any pipe) needed to open it")]
    public int count = 3;
    [Tooltip("Lock position as 0-1 of the pipe length (level editor). Negative = use After Nut.")]
    public float t = -1f;
}

public enum NutLayout
{
    [Tooltip("Nuts packed against the closed end, 'spacing' apart")]
    Packed,
    [Tooltip("Nuts spread evenly over the whole pipe (level file layout)")]
    Spread
}

public class RodGenerator : MonoBehaviour
{
    [SerializeField] private int pointBendAmount=2;
  
    [SerializeField] private SplineContainer splineContainer;
    
    [SerializeField] private Bead beadPrefab;
    [SerializeField] private List<Bead> beads;
    [Tooltip("Only used when the Nuts list is empty")]
    [SerializeField] private int beadAmount;
    [SerializeField] private float spacing;
    [SerializeField] private NutLayout layout = NutLayout.Packed;
    [Tooltip("Spread layout: distance from the pipe ends to the first/last nut")]
    [SerializeField] private float spreadMargin = 0.96f;
    [Tooltip("Spread layout: optional nut positions as 0-1 of the pipe length (from the level editor). Empty = even spread.")]
    [SerializeField] private List<float> nutPositions = new List<float>();

    [Header("Level")]
    [Tooltip("Nuts in pipe order, from the spline start to the spline end")]
    [SerializeField] private List<NutSpec> nuts = new List<NutSpec>();
    [SerializeField] private List<LockSpec> locks = new List<LockSpec>();
    [Tooltip("Optional. Without it a simple ring with a number is created.")]
    [SerializeField] private PipeLock lockPrefab;

    [Header("Ends")]
    [SerializeField] private bool startOpen = true;
    [SerializeField] private bool endOpen = true;
    [SerializeField] private bool hideWhenEmpty = true; 
    [Header("Empty pipe falls (physics, no collisions)")]
    [Tooltip("When the last nut is out the pipe drops with gravity instead of scaling away")]
    [SerializeField] private bool fallWhenEmpty = true;
    [Tooltip("Gravity multiplier. Small objects fall 'fast' on screen; ~3 reads as a real metal part.")]
    [SerializeField] private float fallGravity = 3f;
    [Tooltip("The pipe tips off the board towards the camera (degrees/s around its horizontal axis)")]
    [SerializeField] private float fallTipOver = 22f;
    [Tooltip("Speed towards the camera as it comes off the board (units/s)")]
    [SerializeField] private float fallOffBoard = 0.7f;
    [Tooltip("Turn in the board plane, directed by the last nut exit (degrees/s)")]
    [SerializeField] private float fallTurn = 75f;
    [Tooltip("Sideways release towards the last nut exit (units/s)")]
    [SerializeField] private float fallDrift = 0.3f;
    [Tooltip("Seconds over which the release spin builds up")]
    [SerializeField] private float fallEaseIn = 0.18f;
    [SerializeField] private float fallLifetime = 2f;
    [Tooltip("While falling, no part of the pipe may go deeper than where it started (+ this margin, world units towards the camera). Stops it sinking into the background.")]
    [SerializeField] private float fallKeepInFront = 0f;
    [SerializeField] private float spawnStagger = 0.05f;
    [Tooltip("Level start: nuts screw on from the open end(s) instead of popping in place")]
    [SerializeField] private bool screwOnIntro = true;
    [Tooltip("Delay between nuts screwing onto the same pipe")]
    [SerializeField] private float introStagger = 0.08f;
    [Tooltip("Level start: the empty pipe pops in (scales up around its center) before the nuts come")]
    [SerializeField] private float appearDuration = 0.45f;

    [Header("Caps (closed ends)")]
    
    [SerializeField] private GameObject capPrefab;
    [SerializeField] private float capScale = 1f;
    [SerializeField] private float capOffset = 0f;
    
    public SplineContainer SplineContainer { get => splineContainer; set => splineContainer = value; }
    public float Length => _splineLength;
    public bool HasExitingBeads => _exitingBeads.Count > 0;
    // Visual separation must not change the level's original crossing/blocking rules.
    internal Vector3 DepthOffset { get; set; }
    public IReadOnlyList<Bead> Beads => beads;
    public bool IsEmpty => beads.Count == 0;
    public bool IsSpawned { get; private set; }

    private class RodLock
    {
        public float distance;
        public int count;
        public PipeLock view;
    }

    private readonly List<RodLock> _locks = new List<RodLock>();

    // physical blocking (level editor data): pipes that must be cleared before a nut can leave
    private List<RodGenerator> _exitBlockStart = new List<RodGenerator>(), _exitBlockEnd = new List<RodGenerator>();
    private List<RodGenerator>[] _pathBlockStart, _pathBlockEnd;
    private readonly Dictionary<Bead, int> _nutIndex = new Dictionary<Bead, int>();
    private readonly HashSet<Bead> _exitingBeads = new HashSet<Bead>();
    private bool _isHiding;

    // geometric blocking: any other pipe crossing this one (on screen) is a wall until it is cleared
    [Header("Crossings")]
    [Tooltip("A nut can't slide past a point where another (not yet cleared) pipe crosses this pipe, whichever pipe is on top")]
    [SerializeField] private bool blockAtCrossings = true;
    private static readonly List<RodGenerator> All = new List<RodGenerator>();
    private struct Crossing { public RodGenerator rod; public float distance; }
    private List<Crossing> _crossings;
    private CrossingGeometry _crossingGeometry;
    private static GameObject _crossingShadowPrefab;

    // GetNearestPoint(resolution: 4, iterations: 2) uses the same spline samples for
    // every query. Prepare those samples once instead of evaluating the spline
    // thousands of times. Both search passes and their tie order stay unchanged.
    private sealed class CrossingGeometry
    {
        public readonly Matrix4x4 localToWorld, worldToLocal;
        public readonly Vector3 depthOffset;
        public readonly List<Vector3> points = new List<Vector3>();
        public readonly List<float> distances = new List<float>();
        public readonly float touch;
        private readonly float3[] _coarse;
        private readonly float3[][] _refined;
        private readonly Rect[] _searchBounds;
        private readonly Vector3 _right, _up;

        public CrossingGeometry(RodGenerator rod)
        {
            var t = rod.splineContainer.transform;
            localToWorld = t.localToWorldMatrix;
            worldToLocal = t.worldToLocalMatrix;
            depthOffset = rod.DepthOffset;
            var camera = Camera.main;
            _right = camera != null ? camera.transform.right : t.right;
            _up = camera != null ? camera.transform.up : t.up;
            var deformer = rod.GetComponentInChildren<SplineMeshDeformer>();
            float tube = deformer != null && deformer.TubeRadius > 0f ? deformer.TubeRadius : 0.22f;
            touch = tube * 1.6f * Mathf.Abs(t.lossyScale.x);
            var spline = rod.splineContainer.Spline;
            float length = spline.GetLength();
            for (float d = 0f; d <= length + 0.025f; d += 0.05f)
            {
                float distance = Mathf.Min(d, length);
                float time = SplineUtility.GetNormalizedInterpolation(spline, distance, PathIndexUnit.Distance);
                points.Add((Vector3)rod.splineContainer.EvaluatePosition(time) - depthOffset);
                distances.Add(distance);
            }

            int count = SplineUtility.GetSubdivisionCount(length, 4);
            _coarse = new float3[count];
            _refined = new float3[count - 1][];
            _searchBounds = new Rect[count - 1];
            for (int i = 0; i < count; i++)
                _coarse[i] = SplineUtility.EvaluatePosition(spline, i / (count - 1f));
            for (int i = 0; i < count - 1; i++)
            {
                float start = i / (count - 1f);
                float span = (i + 1) / (count - 1f) - start;
                int fineCount = SplineUtility.GetSubdivisionCount(length * span, 4);
                var fine = new float3[fineCount];
                for (int j = 0; j < fineCount; j++)
                    fine[j] = SplineUtility.EvaluatePosition(spline, start + span * (j / (fineCount - 1f)));
                _refined[i] = fine;
                Vector2 min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
                Vector2 max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
                foreach (var p in fine)
                {
                    Vector2 projected = Project(localToWorld.MultiplyPoint3x4((Vector3)p) - depthOffset);
                    min = Vector2.Min(min, projected);
                    max = Vector2.Max(max, projected);
                }
                _searchBounds[i] = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
            }
        }

        private Vector2 Project(Vector3 point) => new Vector2(Vector3.Dot(point, _right), Vector3.Dot(point, _up));

        public bool MayTouch(Vector3 point, float radius)
        {
            Vector2 p = Project(point);
            float margin = radius + 0.0001f;
            // The final nearest point lies on one of these prepared line segments.
            // Their projected bounds can reject distant queries without changing the search.
            foreach (var bounds in _searchBounds)
                if (p.x >= bounds.xMin - margin && p.x <= bounds.xMax + margin &&
                    p.y >= bounds.yMin - margin && p.y <= bounds.yMax + margin) return true;
            return false;
        }

        private static int NearestSegment(float3[] samples, float3 query, out float3 nearest)
        {
            float best = float.PositiveInfinity;
            nearest = float.PositiveInfinity;
            int segment = 0;
            for (int i = 1; i < samples.Length; i++)
            {
                float3 point = SplineMath.PointLineNearestPoint(query, samples[i - 1], samples[i], out _);
                float distance = math.distancesq(point, query);
                if (distance < best)
                {
                    best = distance;
                    nearest = point;
                    segment = i - 1;
                }
            }
            return segment;
        }

        public Vector3 Nearest(Vector3 boardPoint)
        {
            float3 query = worldToLocal.MultiplyPoint3x4(boardPoint + depthOffset);
            int segment = NearestSegment(_coarse, query, out _);
            NearestSegment(_refined[segment], query, out float3 nearest);
            return localToWorld.MultiplyPoint3x4((Vector3)nearest) - depthOffset;
        }
    }

    /// <summary>Call after all level pipes are positioned, before any intro scales them.</summary>
    public static void PrepareCrossings(IReadOnlyList<RodGenerator> rods)
    {
        foreach (var rod in rods)
        {
            if (rod == null || rod.splineContainer == null) continue;
            rod._crossingGeometry = new CrossingGeometry(rod);
        }
        foreach (var rod in rods)
            if (rod != null) rod.BuildCrossings(rods);
    }

    internal static System.Collections.IEnumerator PrepareCrossingsInFrames(IReadOnlyList<RodGenerator> rods)
    {
        foreach (var rod in rods)
        {
            if (rod == null || rod.splineContainer == null) continue;
            rod._crossingGeometry = new CrossingGeometry(rod);
            yield return null;
        }
        foreach (var rod in rods)
        {
            if (rod == null) continue;
            rod.BuildCrossings(rods);
            yield return null;
        }
    }
    
    private Spline _spline;
    
    private float _splineLength;
    private BezierKnot _startKnot;
    private BezierKnot _endKnot;
    private GameObject _startCap;
    private GameObject _endCap;
    
    void Start()
    {
        if (!IsSpawned && !DeferAutomaticSpawn) Spawn();
    }

    internal bool DeferAutomaticSpawn { get; set; }

    private void OnEnable() { if (!All.Contains(this)) All.Add(this); _crossings = null; }
    private void OnDisable() { All.Remove(this); }

    /// <summary>Level data from code (level loader). Call before Spawn().</summary>
    public void Configure(List<NutSpec> nutSpecs, List<LockSpec> lockSpecs, bool openStart, bool openEnd, NutLayout nutLayout, float margin, IList<float> positions = null)
    {
        nutPositions = positions != null ? new List<float>(positions) : new List<float>();
        nuts = nutSpecs ?? new List<NutSpec>();
        locks = lockSpecs ?? new List<LockSpec>();
        startOpen = openStart;
        endOpen = openEnd;
        layout = nutLayout;
        spreadMargin = margin;
    }

    /// <summary>Builds nuts, locks and caps from the current spline. Runs from Start unless called earlier.</summary>
    public void Spawn()
    {
        if (IsSpawned) return;
        _spline = splineContainer.Spline;
        // Scene-authored pipes also need their full-size geometry captured before
        // the first pipe starts scaling. The level loader prepares its own group.
        if (_crossingGeometry == null) PrepareCrossings(All);
        EnsureClickSetup();
        CreateBead(); 
        CreateLocks();
        if (screwOnIntro) PlayIntro();
        RefreshCaps();
        RefreshReveals();
        IsSpawned = true;
        if (screwOnIntro) PlayAppear(AppearDelay);
    }

    /// <summary>Delay before the empty pipe pops in (the level loader staggers pipes).</summary>
    public float AppearDelay { get; set; }
    public float AppearDuration => appearDuration;

    /// <summary>World-space radius of one nut on this pipe (nuts are not spawned yet when the board is fitted).</summary>
    public float NutWorldRadius
    {
        get
        {
            if (beadPrefab == null) return 0f;
            float r = 0f;
            foreach (var mf in beadPrefab.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                var b = mf.sharedMesh.bounds;
                var s = mf.transform.lossyScale;
                Vector3 e = Vector3.Scale(b.extents, new Vector3(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z)));
                r = Mathf.Max(r, Mathf.Max(e.x, Mathf.Max(e.y, e.z)) + b.center.magnitude * Mathf.Abs(s.x));
            }
            return r * Mathf.Abs(transform.lossyScale.x);
        }
    }

    /// <summary>The empty pipe (screw, caps, locks) scales up around its own center with a soft overshoot.</summary>
    private void PlayAppear(float delay)
    {
        var t = transform;
        Vector3 baseScale = t.localScale;
        Vector3 basePos = t.localPosition;
        Vector3 world = GetVisualCenter();
        Vector3 center = t.parent != null ? t.parent.InverseTransformPoint(world) : world;
        center.z = basePos.z;

        void Pose(float s)
        {
            t.localScale = baseScale * s;
            t.localPosition = center + (basePos - center) * s;
        }

        t.DOKill();
        Pose(0f);
        DOVirtual.Float(0f, 1f, appearDuration, f =>
            {
                // smooth rise with one soft overshoot, no jitter
                float s = DOVirtual.EasedValue(0f, 1f, f, Ease.OutBack, 1.25f);
                Pose(Mathf.Max(0f, s));
            })
            .SetDelay(delay)
            .SetEase(Ease.Linear)
            .OnComplete(() => { t.localScale = baseScale; t.localPosition = basePos; })
            .SetLink(gameObject);
    }

    private void CreateBead()
    {
        _splineLength = _spline.GetLength();
        if (beads == null) beads = new List<Bead>();

        var specs = nuts;
        if (specs == null || specs.Count == 0)
        {
            specs = new List<NutSpec>();
            for (int i = 0; i < beadAmount; i++) specs.Add(new NutSpec { color = beadPrefab.colorType });
        }

        // packed: against the closed end (or from the start if both ends are open)
        // spread: evenly over the pipe, like the level prototype
        bool fromEnd = startOpen && !endOpen;
        int n = specs.Count;
        float margin = Mathf.Min(spreadMargin, _splineLength * 0.2f);
        float space = (_splineLength - 2f * margin) / Mathf.Max(1, n - 1);
        for (int i = 0; i < n; i++)
        {
            float dis;
            if (layout == NutLayout.Spread && nutPositions != null && nutPositions.Count == n) dis = Mathf.Clamp01(nutPositions[i]) * _splineLength;   // placed in the editor
            else if (layout == NutLayout.Spread) dis = n == 1 ? _splineLength * 0.5f : margin + i * space;
            else if (fromEnd) dis = _splineLength - spacing * 0.5f - (n - 1 - i) * spacing;
            else dis = spacing * 0.5f + i * spacing;
            if (dis < 0f || dis > _splineLength) { Debug.LogWarning(name + ": pipe too short for " + n + " nuts", this); break; }
            Bead bead = Instantiate(beadPrefab);
            bead.transform.localScale = beadPrefab.transform.localScale * Mathf.Abs(transform.lossyScale.x);   // board can be scaled to fit big levels
            bead.Init(this, dis);
            bead.SetColor(specs[i].color, specs[i].hidden);
            if (!screwOnIntro) bead.PlaySpawn(i * spawnStagger);
            beads.Add(bead);
            _nutIndex[bead] = i;
        }
    }

    /// <summary>Extra delay before this pipe's intro starts (the level loader staggers pipes).</summary>
    public float IntroDelay { get; set; }

    /// <summary>True while nuts are still screwing on at level start (taps are ignored).</summary>
    public bool IsIntroPlaying
    {
        get
        {
            foreach (var b in beads) if (b != null && b.IsEntering) return true;
            foreach (var l in _locks) if (l.view != null && l.view.IsEntering) return true;
            return false;
        }
    }

    /// <summary>
    /// Nuts enter through an open end and screw down to their places. The one that goes deepest
    /// enters first, so they never pass through each other. With both ends open each half uses its nearer end.
    /// </summary>
    private void PlayIntro()
    {
        var fromStart = new List<(float distance, Bead bead, PipeLock view)>();
        var fromEnd = new List<(float distance, Bead bead, PipeLock view)>();
        foreach (var b in beads)
        {
            bool useStart = startOpen && (!endOpen || b.Distance <= _splineLength * 0.5f);
            if (!startOpen && !endOpen) useStart = true;
            (useStart ? fromStart : fromEnd).Add((b.Distance, b, null));
        }
        foreach (var l in _locks)
        {
            bool useStart = startOpen && (!endOpen || l.distance <= _splineLength * 0.5f);
            if (!startOpen && !endOpen) useStart = true;
            (useStart ? fromStart : fromEnd).Add((l.distance, null, l.view));
        }
        fromStart.Sort((a, b) => b.distance.CompareTo(a.distance));   // deepest first
        fromEnd.Sort((a, b) => a.distance.CompareTo(b.distance));
        void Enter(List<(float distance, Bead bead, PipeLock view)> entries, int direction)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                float delay = IntroDelay + i * introStagger;
                if (entry.bead != null) entry.bead.PlayEnter(direction, delay);
                else if (entry.view != null) entry.view.PlayEnter(this, entry.distance, direction, delay);
            }
        }
        Enter(fromStart, -1);
        Enter(fromEnd, 1);
    }

    /// <summary>
    /// Pipes lying across this pipe's exits / nut paths (level editor "exit", "exitEnd", "path", "pathEnd").
    /// A nut can leave through an end only when every listed pipe is already cleared. Index = nut index in the level file.
    /// </summary>
    public void SetBlockers(List<RodGenerator> exitStart, List<RodGenerator> exitEnd, List<RodGenerator>[] pathStart, List<RodGenerator>[] pathEnd)
    {
        _exitBlockStart = exitStart ?? new List<RodGenerator>();
        _exitBlockEnd = exitEnd ?? new List<RodGenerator>();
        _pathBlockStart = pathStart;
        _pathBlockEnd = pathEnd;
        _crossings = null;
    }

    /// <summary>True when all nuts have been rescued (logically; the last ones may still be flying).</summary>
    public bool IsCleared => IsSpawned && beads.Count == 0;

    private bool Unblocked(Bead bead, int dir)
    {
        var exit = dir > 0 ? _exitBlockEnd : _exitBlockStart;
        foreach (var r in exit) if (r != null && r != this && !r.IsCleared) return false;
        if (blockAtCrossings)
            foreach (var c in Crossings())
                if (!c.rod.IsCleared && (c.distance - bead.Distance) * dir > 0f) return false;
        var paths = dir > 0 ? _pathBlockEnd : _pathBlockStart;
        if (paths != null && _nutIndex.TryGetValue(bead, out int j) && j < paths.Length && paths[j] != null)
            foreach (var r in paths[j]) if (r != null && r != this && !r.IsCleared) return false;
        return true;
    }

    /// <summary>Pipes that currently keep this nut in (for highlighting).</summary>
    public List<RodGenerator> BlockersOf(Bead bead)
    {
        var list = new List<RodGenerator>();
        int j = _nutIndex.TryGetValue(bead, out int k) ? k : -1;
        if (endOpen) { AddOpen(list, _exitBlockEnd); if (_pathBlockEnd != null && j >= 0 && j < _pathBlockEnd.Length) AddOpen(list, _pathBlockEnd[j]); }
        if (startOpen) { AddOpen(list, _exitBlockStart); if (_pathBlockStart != null && j >= 0 && j < _pathBlockStart.Length) AddOpen(list, _pathBlockStart[j]); }
        if (blockAtCrossings)
            foreach (var c in Crossings())
            {
                if (c.rod.IsCleared || list.Contains(c.rod)) continue;
                float gap = c.distance - bead.Distance;
                if ((gap > 0f && endOpen) || (gap < 0f && startOpen)) list.Add(c.rod);
            }
        return list;
    }

    private void AddOpen(List<RodGenerator> list, List<RodGenerator> src)
    {
        if (src == null) return;
        foreach (var r in src) if (r != null && r != this && !r.IsCleared && !list.Contains(r)) list.Add(r);
    }

    private void CreateLocks()
    {
        var deformer = GetComponentInChildren<SplineMeshDeformer>();
        float radius = deformer != null && deformer.TubeRadius > 0f ? deformer.TubeRadius : 0.22f;
        radius *= Mathf.Abs(splineContainer.transform.lossyScale.x);
        foreach (var spec in locks)
        {
            if (spec.count <= 0 || beads.Count == 0) continue;
            int i = Mathf.Clamp(spec.afterNut, -1, beads.Count - 1);
            float d;
            if (spec.t >= 0f) d = Mathf.Clamp01(spec.t) * _splineLength;              // placed in the level editor
            else if (i < 0) d = beads[0].Distance * 0.5f;                                   // before the first nut
            else if (i + 1 < beads.Count) d = (beads[i].Distance + beads[i + 1].Distance) * 0.5f;
            else d = Mathf.Min(beads[i].Distance + spacing * 0.5f, _splineLength);

            var view = lockPrefab != null ? Instantiate(lockPrefab, transform) : PipeLock.CreateDefault(transform);
            Evaluate(d, out var pos, out var rot);
            view.Place(pos, rot, radius);
            view.SetCount(spec.count, false);
            _locks.Add(new RodLock { distance = d, count = spec.count, view = view });
        }
    }

    public void Evaluate(float distance, out Vector3 pos, out Quaternion rot)
    {
        float clamped = Mathf.Clamp(distance, 0f, _splineLength);
        float t = SplineUtility.GetNormalizedInterpolation(_spline, clamped, PathIndexUnit.Distance);
        splineContainer.Evaluate(t, out float3 p, out float3 tan, out float3 up);
        Vector3 dir = (Vector3)tan;
        // linear knots have zero tangents: the tangent at the very ends is (0,0,0) and the nut
        // would snap to identity (facing the camera). Use the direction between nearby points instead.
        if (dir.sqrMagnitude < 1e-8f) dir = DirectionAt(clamped);
        dir.Normalize();
        pos = (Vector3)p + dir * (distance - clamped);

        // stable roll: keep "up" toward the board normal (the camera) instead of the knot up,
        // which is parallel to vertical pipes
        Vector3 upRef = -splineContainer.transform.forward;
        if (Mathf.Abs(Vector3.Dot(upRef, dir)) > 0.99f) upRef = (Vector3)up;
        if (Mathf.Abs(Vector3.Dot(upRef, dir)) > 0.99f) upRef = Vector3.up;
        rot = Quaternion.LookRotation(dir, upRef);
    }

    private Vector3 DirectionAt(float distance)
    {
        const float h = 0.02f;
        float a = Mathf.Clamp(distance - h, 0f, _splineLength);
        float b = Mathf.Clamp(distance + h, 0f, _splineLength);
        Vector3 pa = splineContainer.EvaluatePosition(SplineUtility.GetNormalizedInterpolation(_spline, a, PathIndexUnit.Distance));
        Vector3 pb = splineContainer.EvaluatePosition(SplineUtility.GetNormalizedInterpolation(_spline, b, PathIndexUnit.Distance));
        Vector3 d = pb - pa;
        return d.sqrMagnitude > 1e-10f ? d : splineContainer.transform.up;
    }

    // ------------------------------------------------------------ rules

    public void Tap(Bead bead)
    {
        if (NutsAwayLevelLoader.Instance != null && NutsAwayLevelLoader.Instance.IsLoading) return;
        if (bead.IsExiting || IsIntroPlaying) return;
        if (!NutsAwayTutorial.AllowsTap(bead)) return;   // level 1: only the highlighted nut
        NutsAwayTutorial.NotifyTap();
        if (NutsAwayGame.Instance != null) { NutsAwayGame.Instance.TryRescue(this, bead); return; }

        // no game manager in the scene: just let removable nuts fly away
        if (TryGetExitDir(bead, out int dir)) { Detach(bead); bead.Rescue(dir, null, null); }
        else BumpBlocked(bead);
    }

    [Header("Blocked tap")]
    [Tooltip("Centre-to-centre distance of two touching nuts along the pipe")]
    [SerializeField] private float nutContact = 0.8f;
    [Tooltip("Distance from a lock's centre where a nut touches it")]
    [SerializeField] private float lockContact = 0.6f;
    [Tooltip("Distance from the closed pipe end where a nut touches the End Cube")]
    [SerializeField] private float capContact = 0.6f;

    /// <summary>
    /// Wrong tap: the nut runs to whatever keeps it in (the nut in front, a lock, a crossing pipe or the
    /// blocked exit), hits it and comes back.
    /// </summary>
    public void BumpBlocked(Bead bead)
    {
        if (bead == null || bead.IsMoving || bead.IsExiting) return;
        int dir = PreferredDir(bead);
        // The nut nearest a closed end can hit that cap even while other nuts
        // remain towards the open exit. Never pass a nut or lock to reach it.
        bool canHitStartCap = _startCap != null && PathClear(bead, -1);
        bool canHitEndCap = _endCap != null && PathClear(bead, 1);
        if (canHitStartCap && canHitEndCap)
            dir = bead.Distance <= _splineLength * 0.5f ? -1 : 1;
        else if (canHitStartCap) dir = -1;
        else if (canHitEndCap) dir = 1;
        float best = float.MaxValue;
        Bead hitBead = null;
        RodLock hitLock = null;
        foreach (var other in beads)
        {
            if (other == bead) continue;
            float gap = (other.Distance - bead.Distance) * dir;
            if (gap > 0f && gap < best) { best = gap; hitBead = other; }
        }
        foreach (var l in _locks)
        {
            if (l.count <= 0) continue;
            float gap = (l.distance - bead.Distance) * dir;
            if (gap > 0f && gap < best) { best = gap; hitLock = l; hitBead = null; }
        }

        // a crossing pipe nearer than the nut / lock in front: the nut stops there, it never slides through
        float crossAhead = CrossingAhead(bead, dir, out var blockingPipe);
        if (crossAhead >= 0f && (crossAhead - bead.Distance) * dir < best) { hitBead = null; hitLock = null; }

        float target;
        System.Action onHit;
        Func<Vector3> hitPosition;
        if (hitBead != null)
        {
            target = bead.Distance + dir * Mathf.Max(0f, best - nutContact);
            var other = hitBead;
            hitPosition = () => (bead.transform.position + other.transform.position) * .5f;
            onHit = () => { if (other != null) other.Bump(dir); };
        }
        else if (hitLock != null)
        {
            target = bead.Distance + dir * Mathf.Max(0f, best - lockContact);
            var view = hitLock.view;
            float obstacleDistance = hitLock.distance;
            hitPosition = () => ContactMidpoint(bead, obstacleDistance);
            onHit = () =>
            {
                if (view == null) return;
                view.transform.DOComplete();
                view.transform.DOPunchScale(view.transform.localScale * 0.25f, 0.25f, 6, 0.6f).SetLink(view.gameObject);
            };
        }
        else
        {
            // a crossing pipe (or a blocked exit): stop where the pipes touch, else at the end
            float cross = crossAhead;
            float end = dir > 0 ? _splineLength : 0f;
            var cap = dir > 0 ? _endCap : _startCap;
            float obstacleDistance = cross >= 0f ? cross : end;
            hitPosition = () => ContactMidpoint(bead, obstacleDistance);
            float contact = cap != null ? Mathf.Max(0f, capContact - capOffset) : nutContact * 0.5f;
            target = cross >= 0f ? cross - dir * nutContact * 0.5f : end - dir * contact;
            if ((target - bead.Distance) * dir < 0f) target = bead.Distance;
            onHit = cross >= 0f && blockingPipe != null
                ? (System.Action)(() => PipeBlockedFeedbackFX.Play(blockingPipe))
                : cross < 0f && cap != null ? (System.Action)(() =>
            {
                if (cap == null) return;
                cap.transform.DOComplete();
                cap.transform.DOPunchScale(cap.transform.localScale * 0.12f, 0.2f, 5, 0.5f).SetLink(cap);
            }) : null;
        }
        bool redPipeFeedback = hitBead == null && hitLock == null && crossAhead >= 0f && blockingPipe != null;
        bead.BumpTo(target, dir, onHit, hitPosition, playHitParticles: !redPipeFeedback);
    }

    private Vector3 ContactMidpoint(Bead bead, float obstacleDistance)
    {
        Evaluate(obstacleDistance, out var obstaclePosition, out _);
        return (bead.transform.position + obstaclePosition) * .5f;
    }

    /// <summary>Crossings use the fixed board geometry, independent of intro/fall transforms.</summary>
    private List<Crossing> Crossings()
    {
        if (_crossings == null)
        {
            if (_crossingGeometry == null) PrepareCrossings(All);
            else BuildCrossings(All);
        }
        return _crossings;
    }

    private void BuildCrossings(IReadOnlyList<RodGenerator> rods)
    {
        var result = new List<Crossing>();
        _crossings = result;
        var source = _crossingGeometry;
        if (source == null) return;
        var cam = Camera.main;
        Vector3 normal = cam != null ? cam.transform.forward : splineContainer.transform.forward;
        foreach (var rod in rods)
        {
            if (rod == null || rod == this || rod._crossingGeometry == null || rod.IsCleared) continue;
            var target = rod._crossingGeometry;
            bool inRun = false;
            float best = float.MaxValue, bestD = 0f;
            for (int i = 0; i < source.points.Count; i++)
            {
                Vector3 point = source.points[i];
                float distance = float.PositiveInfinity;
                if (target.MayTouch(point, source.touch))
                {
                    Vector3 v = target.Nearest(point) - point;
                    v -= Vector3.Dot(v, normal) * normal;
                    distance = v.magnitude;
                }
                if (distance < source.touch)
                {
                    if (!inRun || distance < best) { best = distance; bestD = source.distances[i]; }
                    inRun = true;
                }
                else if (inRun)
                {
                    result.Add(new Crossing { rod = rod, distance = bestD });
                    inRun = false;
                    best = float.MaxValue;
                }
            }
            if (inRun) result.Add(new Crossing { rod = rod, distance = bestD });
        }
    }

    /// <summary>A contact shadow below the upper pipe at each distinct crossing.</summary>
    public void CreateCrossingShadows()
    {
        if (_crossingShadowPrefab == null)
            _crossingShadowPrefab = Resources.Load<GameObject>("NutsAwayPipeShadow");
        if (_crossingShadowPrefab == null || splineContainer == null) return;
        var camera = Camera.main;
        Vector3 normal = camera != null ? -camera.transform.forward : -splineContainer.transform.forward;
        var deformer = GetComponentInChildren<SplineMeshDeformer>();
        float radius = deformer != null && deformer.TubeRadius > 0f ? deformer.TubeRadius : 0.22f;
        float worldRadius = radius * Mathf.Abs(splineContainer.transform.lossyScale.x);
        var placed = new List<Vector3>();
        var shadows = new List<PipeCrossingShadow>();
        var spline = splineContainer.Spline;
        foreach (var crossing in Crossings())
        {
            var lower = crossing.rod;
            if (lower == null || Vector3.Dot(DepthOffset - lower.DepthOffset, normal) <= 0.0001f) continue;
            float t = SplineUtility.GetNormalizedInterpolation(spline, crossing.distance, PathIndexUnit.Distance);
            splineContainer.Evaluate(t, out float3 point, out float3 tangent, out _);
            Vector3 position = (Vector3)point - normal * (worldRadius + 0.01f * Mathf.Abs(transform.lossyScale.x));
            bool duplicate = false;
            for (int i = 0; i < placed.Count; i++)
                if ((placed[i] - position).sqrMagnitude < worldRadius * worldRadius)
                {
                    shadows[i].AddLowerPipe(lower);
                    duplicate = true;
                    break;
                }
            if (duplicate) continue;
            placed.Add(position);
            Vector3 along = Vector3.ProjectOnPlane((Vector3)tangent, normal);
            if (along.sqrMagnitude < 0.0001f) along = camera != null ? camera.transform.up : transform.up;
            var holder = new GameObject("Crossing shadow");
            holder.transform.SetParent(transform, false);
            // The imported FBX face points along local +Z; face it towards the camera.
            holder.transform.SetPositionAndRotation(position, Quaternion.LookRotation(normal, along));
            Instantiate(_crossingShadowPrefab, holder.transform, false);
            var shadow = holder.AddComponent<PipeCrossingShadow>();
            shadow.Initialize(this, lower);
            shadows.Add(shadow);
        }
    }

    /// <summary>First pipe distance (towards dir) where one of this nut's blocking pipes crosses this pipe; -1 = none.</summary>
    private float CrossingAhead(Bead bead, int dir, out RodGenerator blockingPipe)
    {
        blockingPipe = null;
        if (blockAtCrossings)
        {
            float nearest = -1f, gapMin = float.MaxValue;
            foreach (var c in Crossings())
            {
                if (c.rod.IsCleared) continue;
                float gap = (c.distance - bead.Distance) * dir;
                if (gap > 0f && gap < gapMin) { gapMin = gap; nearest = c.distance; blockingPipe = c.rod; }
            }
            if (nearest >= 0f) return nearest;
        }
        // Only inspect blockers on the side the nut is actually moving toward.
        var blockers = new List<RodGenerator>();
        AddOpen(blockers, dir > 0 ? _exitBlockEnd : _exitBlockStart);
        var paths = dir > 0 ? _pathBlockEnd : _pathBlockStart;
        if (paths != null && _nutIndex.TryGetValue(bead, out int index) && index < paths.Length)
            AddOpen(blockers, paths[index]);
        if (blockers.Count == 0) return -1f;
        float tube = 0.22f;
        var deformer = GetComponentInChildren<SplineMeshDeformer>();
        if (deformer != null && deformer.TubeRadius > 0f) tube = deformer.TubeRadius;
        float touchWorld = tube * 2.2f * Mathf.Abs(transform.lossyScale.x);
        const float step = 0.08f;
        for (float d = bead.Distance + dir * step; dir > 0 ? d <= _splineLength : d >= 0f; d += dir * step)
        {
            Evaluate(d, out var p, out _);
            foreach (var r in blockers)
            {
                if (r == null || r.splineContainer == null) continue;
                Vector3 local = r.splineContainer.transform.InverseTransformPoint(p - DepthOffset + r.DepthOffset);
                SplineUtility.GetNearestPoint(r.splineContainer.Spline, (float3)local, out float3 nearest, out _, 4, 2);
                Vector3 world = r.splineContainer.transform.TransformPoint((Vector3)nearest) - r.DepthOffset + DepthOffset;
                if (Vector3.Distance(world, p) < touchWorld)
                {
                    blockingPipe = r;
                    return d;
                }
            }
        }
        // An exit blocker can touch the nut beyond the last spline sample
        // (for example the neighbouring pipe's end cap). The level's exit
        // blocker data still identifies the pipe that closes this open end.
        if (dir > 0 ? endOpen : startOpen)
        {
            var exitBlockers = dir > 0 ? _exitBlockEnd : _exitBlockStart;
            foreach (var rod in exitBlockers)
            {
                if (rod == null || rod == this || rod.IsCleared) continue;
                blockingPipe = rod;
                return dir > 0 ? _splineLength : 0f;
            }
        }
        return -1f;
    }

    /// <summary>
    /// A nut can be rescued through an open end when no nut is between it and that end
    /// and no active lock is on the way. Picks the nearer end if both work.
    /// </summary>
    public bool TryGetExitDir(Bead bead, out int dir)
    {
        dir = 0;
        bool pos = endOpen && PathClear(bead, 1) && Unblocked(bead, 1);
        bool neg = startOpen && PathClear(bead, -1) && Unblocked(bead, -1);
        if (pos && neg) dir = (_splineLength - bead.Distance) <= bead.Distance ? 1 : -1;
        else if (pos) dir = 1;
        else if (neg) dir = -1;
        return dir != 0;
    }

    private bool PathClear(Bead bead, int dir)
    {
        foreach (var other in beads)
            if (other != bead && (other.Distance - bead.Distance) * dir > 0f) return false;
        foreach (var l in _locks)
            if (l.count > 0 && (l.distance - bead.Distance) * dir > 0f) return false;
        return true;
    }

    /// <summary>Direction to show a "can't" bump in.</summary>
    public int PreferredDir(Bead bead)
    {
        if (endOpen && !startOpen) return 1;
        if (startOpen && !endOpen) return -1;
        return bead.Distance > _splineLength * 0.5f ? 1 : -1;
    }

    public bool HasRemovableNut()
    {
        foreach (var b in beads) if (TryGetExitDir(b, out _)) return true;
        return false;
    }

    /// <summary>Hidden nuts show their color as soon as they can be rescued.</summary>
    public void RefreshReveals()
    {
        foreach (var b in beads)
            if (b.IsHidden && TryGetExitDir(b, out _)) b.Reveal();
    }

    /// <summary>One nut was rescued somewhere: every lock counts down.</summary>
    public void TickLocks()
    {
        foreach (var l in _locks)
        {
            if (l.count <= 0) continue;
            l.count--;
            if (l.view == null) continue;
            if (l.count > 0) l.view.SetCount(l.count, true);
            else l.view.Unlock();
        }
    }

    /// <summary>The nut leaves the pipe logically (its flight is only visual).</summary>
    public void Detach(Bead bead)
    {
        if (beads.Remove(bead)) _exitingBeads.Add(bead);
    }

    /// <summary>The nut has finished travelling along the pipe and is ready to fly away.</summary>
    public void OnBeadExited(Bead bead)
    {
        if (!_exitingBeads.Remove(bead)) return;
        if (hideWhenEmpty && beads.Count == 0 && _exitingBeads.Count == 0 && !_isHiding)
        {
            _isHiding = true;
            PipeGhostOutlineFX.Play(this);
            if (fallWhenEmpty) { StartCoroutine(Fall(bead.transform.position)); return; }
            Vector3 center = GetVisualCenter();
            Vector3 localCenter = transform.InverseTransformPoint(center);
            Vector3 initialScale = transform.localScale;
            DOVirtual.Float(1f, 0f, 0.3f, scale =>
                {
                    transform.localScale = initialScale * scale;
                    // Keep the visible center fixed even when the spline starts far from it.
                    transform.position += center - transform.TransformPoint(localCenter);
                })
                .SetTarget(transform)
                .SetEase(Ease.InBack)
                .SetDelay(0.15f)
                .SetLink(gameObject)
                .OnComplete(() => gameObject.SetActive(false));
        }
    }

    /// <summary>Drop and turn about the model centre, independently of its imported pivot.</summary>
    private System.Collections.IEnumerator Fall(Vector3 releasePosition)
    {
        yield return new WaitForSeconds(PipeGhostOutlineFX.GetFallDelay(this));
        transform.DOKill();
        foreach (var collider in GetComponentsInChildren<Collider>()) collider.enabled = false;
        // A dynamic body would add a second, pivot-dependent motion to this pose.
        var body = GetComponent<Rigidbody>();
        if (body != null) { body.isKinematic = true; body.detectCollisions = false; }

        Vector3 center = GetVisualCenter();
        Vector3 localCenter = transform.InverseTransformPoint(center);
        Quaternion rotation = transform.rotation;
        Vector3 normal = Camera.main != null ? -Camera.main.transform.forward : -splineContainer.transform.forward;
        Vector3 up = Vector3.ProjectOnPlane(Vector3.up, normal).normalized;
        Vector3 side = Vector3.Cross(up, normal).normalized;
        float sign = Vector3.Dot(releasePosition - center, side) < 0f ? -1f : 1f;
        Vector3 drift = normal * fallOffBoard + side * (sign * fallDrift);
        Vector3 gravity = Vector3.ProjectOnPlane(Physics.gravity, normal) * fallGravity;
        var points = FallBodyPoints(out float radius);
        float minDepth = float.MaxValue;
        foreach (var point in points)
            minDepth = Mathf.Min(minDepth, Vector3.Dot(transform.TransformPoint(point), normal) - radius);
        minDepth += fallKeepInFront;

        float time = 0f;
        float ease = Mathf.Max(.01f, fallEaseIn);
        while (time < fallLifetime)
        {
            yield return null;
            time += Time.deltaTime;
            // Angular speed builds up gently; gravity starts from rest.
            float turnTime = time < ease ? time * time / (2f * ease) : time - ease * .5f;
            Quaternion turn = Quaternion.AngleAxis(sign * fallTurn * turnTime, normal)
                * Quaternion.AngleAxis(fallTipOver * turnTime, side);
            ApplyFallPose(center + drift * time + gravity * (.5f * time * time), turn * rotation, localCenter);

            // Depth-only clearance prevents tilted ends from entering the background.
            float deepest = float.MaxValue;
            foreach (var point in points)
                deepest = Mathf.Min(deepest, Vector3.Dot(transform.TransformPoint(point), normal) - radius);
            if (deepest < minDepth) transform.position += normal * (minDepth - deepest);
        }
        gameObject.SetActive(false);
    }

    private void ApplyFallPose(Vector3 center, Quaternion rotation, Vector3 localCenter)
    {
        transform.rotation = rotation;
        transform.position = center - transform.TransformVector(localCenter);
    }

    /// <summary>Spline samples plus a point past each end (the caps), in this transform's local space.</summary>
    private List<Vector3> FallBodyPoints(out float worldRadius)
    {
        var pts = new List<Vector3>();
        float tube = 0.22f;
        var deformer = GetComponentInChildren<SplineMeshDeformer>();
        if (deformer != null && deformer.TubeRadius > 0f) tube = deformer.TubeRadius;
        worldRadius = tube * Mathf.Abs(transform.lossyScale.x) * 1.15f;
        if (_spline == null || _splineLength <= 0f)
        {
            pts.Add(transform.InverseTransformPoint(GetVisualCenter()));
            return pts;
        }
        int n = Mathf.Clamp(Mathf.CeilToInt(_splineLength / 0.15f), 6, 120);
        for (int i = 0; i <= n; i++)
            pts.Add(transform.InverseTransformPoint((Vector3)splineContainer.EvaluatePosition(i / (float)n)));
        // caps stick out past the spline ends
        Vector3 a = splineContainer.EvaluatePosition(0f), a2 = splineContainer.EvaluatePosition(Mathf.Min(1f, 0.02f));
        Vector3 b = splineContainer.EvaluatePosition(1f), b2 = splineContainer.EvaluatePosition(Mathf.Max(0f, 0.98f));
        float capLen = worldRadius * 1.6f;
        if ((a - a2).sqrMagnitude > 1e-8f) pts.Add(transform.InverseTransformPoint(a + (a - a2).normalized * capLen));
        if ((b - b2).sqrMagnitude > 1e-8f) pts.Add(transform.InverseTransformPoint(b + (b - b2).normalized * capLen));
        return pts;
    }

    private Vector3 GetVisualCenter()
    {
        bool hasBounds = false;
        Bounds bounds = default;
        foreach (var renderer in GetComponentsInChildren<Renderer>())
        {
            if (!renderer.enabled) continue;
            if (renderer.GetComponentInParent<PipeCrossingShadow>() != null) continue;
            if (!hasBounds) { bounds = renderer.bounds; hasBounds = true; }
            else bounds.Encapsulate(renderer.bounds);
        }
        return hasBounds ? bounds.center : transform.position;
    }

    public void Remove(Bead bead) => Detach(bead);

    private void OnDestroy()
    {
        if (beads == null) return;
        foreach (var b in beads)
            if (b != null) Destroy(b.gameObject);
        beads.Clear();
        _nutIndex.Clear();
    }

    // ------------------------------------------------------------ caps

    public void RefreshCaps()
    {
        _startCap = PlaceCap(_startCap, !startOpen, 0f, -1);
        _endCap = PlaceCap(_endCap, !endOpen, _splineLength, 1);
    }

    private GameObject PlaceCap(GameObject cap, bool needed, float distance, int dir)
    {
        if (!needed || capPrefab == null)
        {
            if (cap != null) Destroy(cap);
            return null;
        }
        if (cap == null) cap = CreateCap();

        Evaluate(distance, out var pos, out var rot);
        Vector3 outward = rot * Vector3.forward * dir;
        cap.transform.SetPositionAndRotation(pos + outward * capOffset, Quaternion.LookRotation(outward, rot * Vector3.up));
        cap.transform.localScale = Vector3.one * capScale;
        return cap;
    }

    private GameObject CreateCap()
    {
        var holder = new GameObject("Cap");
        var model = Instantiate(capPrefab, holder.transform);
        var renderers = model.GetComponentsInChildren<Renderer>();
        if (renderers.Length > 0)
        {
            var b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
            model.transform.position -= b.center;     // holder is still at the origin here
        }
        holder.transform.SetParent(transform, true);
        return holder;
    }

    private static void EnsureClickSetup()
    {
        var cam = Camera.main;
        if (cam != null && cam.GetComponent<PhysicsRaycaster>() == null) cam.gameObject.AddComponent<PhysicsRaycaster>();
        if (EventSystem.current == null && UnityEngine.Object.FindFirstObjectByType<EventSystem>() == null)
            new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
    }

    public void SetSpline()
    {
        _spline =splineContainer.Spline;
        _spline.Add(_startKnot);
        _spline.Insert(1, _endKnot);
    }
    
    public void SetKnots(Vector3 startPos, Vector3 endPos)
    {
        _startKnot.TangentOut = new float3(0, pointBendAmount, 1);
        _endKnot.TangentIn = new float3(0, pointBendAmount, -1);
        _spline.SetKnot(0,_startKnot);
        _spline.SetKnot(1,_endKnot);
        _spline.SetTangentMode(0, mode: TangentMode.Mirrored,BezierTangent.Out);
        _spline.SetTangentMode(1, mode: TangentMode.Mirrored,BezierTangent.In);
       
        _splineLength = _spline.GetLength();
        RefreshCaps();
        
    }
}
