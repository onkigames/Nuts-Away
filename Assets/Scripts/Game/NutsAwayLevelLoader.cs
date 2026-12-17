using System;
using System.Collections.Generic;
using SpiralScrews;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Splines;


public partial class NutsAwayLevelLoader : MonoBehaviour
{
    public static NutsAwayLevelLoader Instance;
    [Header("Data")]
    [SerializeField] private TextAsset levelsJson;
    [Tooltip("Only the first N levels of the file are playable (0 = all)")]
    [SerializeField] private int maxLevels = 0;
     int levelIndex=>Data.Level;
    [SerializeField] private bool loadOnStart = true;

    [Header("Scene")]
    [Tooltip("Pipe prefab: RodGenerator + SplineContainer + SpiralScrew")]
    [SerializeField] private RodGenerator pipePrefab;
    [Tooltip("Pipes are created under this transform (board center = its position)")]
    [SerializeField] private Transform boardRoot;
    [Tooltip("Empty = NutsAwayGame.Instance")]
    [SerializeField] private NutsAwayGame game;

    [Header("SVG -> world")]
    [Tooltip("World units per SVG pixel. Keeps the pipe thickness the designer used (pipe radius 19 px).")]
    [SerializeField] private float unitsPerPixel = 0.04f;
    [Tooltip("SVG point that lands on the board root (old levels without a viewBox)")]
    [SerializeField] private Vector2 boardCenterPx = new Vector2(180f, 217.5f);
    [Tooltip("Big levels are scaled down (board root scale) to fit this area in px at Units Per Pixel. 0 = no fit.")]
    [SerializeField] private Vector2 fitAreaPx = new Vector2(280f, 340f);
    [Tooltip("Curve sampling step in px")]
    [SerializeField] private float curveStepPx = 4f;
    [Tooltip("Sharp corners (H/V paths) are rounded with this radius in px (0 = sharp)")]
    [SerializeField] private float cornerRadiusPx = 12f;
    [Tooltip("Rule for short segments between two corners: each corner first gets at least this bend radius (tube radii), the rest of the segment is shared by need")]
    [SerializeField] private float minBendRadii = 1.3f;
    [Tooltip("Level start: delay between pipes popping in")]
    [SerializeField] private float pipeIntroStagger = 0.05f;
    [Tooltip("Level start: pause after the last pipe appeared, before the nuts start screwing on")]
    [SerializeField] private float nutsAfterPipesDelay = 0.1f;
    [Tooltip("Level start: delay between pipes for the nuts")]
    [SerializeField] private float nutPipeStagger = 0.03f;
    [Tooltip("Distance from the pipe ends to the first/last nut in px (prototype: 24)")]
    [SerializeField] private float nutMarginPx = 24f;

    [Header("Colors (file color index -> ColorType)")]
    [SerializeField] private ColorType[] colorMap =
    {
        ColorType.LightBlue,
        ColorType.Green,
        ColorType.Pink,
        ColorType.Orange,
        ColorType.Purple,
        ColorType.Red,
        ColorType.Yellow,
        ColorType.Blue,
    };

    // designer palette order: Cyan, Green, Pink, Orange, Purple, Red, Yellow, Blue
    private static readonly ColorType[] DefaultColors =
    {
        ColorType.LightBlue, ColorType.Green, ColorType.Pink, ColorType.Orange,
        ColorType.Purple, ColorType.Red, ColorType.Yellow, ColorType.Blue,
    };

   

    [Serializable] public class LockData { public int at; public int count; public float t = -1f; }   // t = 0-1 along the pipe (level editor), at = first locked nut (old format)

    [Serializable]
    public class PipeData
    {
        public int id;
        public string name;
        public string d;
        public string opening = "start";   // "start" | "end" | "both"
        public int[] nuts;
        public int[] hidden;
        public float[] pos;   // nut positions 0-1 along the path
        public LockData[] locks;
        // physical blocking: indices of pipes that must be cleared first
        public int[] exit, exitEnd;
        public int[][] path, pathEnd;   // per nut
    }

    [Serializable]
    public class LevelData
    {
        public int id;
        public string name;
        public string lesson;
        public string difficulty;   // "" / "hard" / "superhard" (level file)
        public Rect viewBox;   // width 0 = not set
        public PipeData[] pipes;
        public int[] queue;
        public int totalNuts;
    }

    private class LevelPack
    {
        public string[] colors;
        public LevelData[] levels;
    }
    public int LevelIndex => levelIndex;
    public bool LoadsOnStart => loadOnStart;
    public bool IsLoading { get; private set; }
    private int _loadVersion;
    public int LevelCount => _pack == null ? 0 : (maxLevels > 0 ? Mathf.Min(maxLevels, _pack.levels.Length) : _pack.levels.Length);
    public LevelData CurrentLevel { get; private set; }
    public IReadOnlyList<LevelData> AuthoredLevels => EnsurePack() ? _pack.levels : Array.Empty<LevelData>();
    private NutsAwayLevelSizes _levelSizes;
#if UNITY_EDITOR
    private int _previewSizeLayout = -1;
    private float _previewSizeMultiplier = 1f;

    public void PreviewLevelSize(int levelNumber, float multiplier)
    {
        if (!Application.isPlaying || !EnsurePack() || LevelCount <= 0) return;
        _previewSizeLayout = _pack.levels[ResolveLevelIndex(levelNumber, LevelCount)].id;
        _previewSizeMultiplier = NutsAwayLevelSizes.ValidMultiplier(multiplier);
        Load(levelNumber);
    }

    public void ClearLevelSizePreview() => _previewSizeLayout = -1;
#endif
    /// <summary>Scale the board got to fit this level (1 = not shrunk). Boxes and slots are not scaled by it.</summary>
    public float BoardFit { get; private set; } = 1f;
    public Transform BoardRoot => boardRoot != null ? boardRoot : transform;
    public float BoardZoom => GetComponent<NutsAwayBoardZoom>() != null ? GetComponent<NutsAwayBoardZoom>().Zoom : 1f;
    public IReadOnlyList<RodGenerator> Pipes => _pipes;
    public event Action<LevelData> LevelLoaded;

    [NonSerialized] private LevelPack _pack;   // runtime only: Unity must not create an empty one
    private readonly List<RodGenerator> _pipes = new List<RodGenerator>();

    private void Awake()
    {
        Instance = this;
        IsLoading = loadOnStart;
        Data.Init();
        if (GetComponent<NutsAwayBoardZoom>() == null) gameObject.AddComponent<NutsAwayBoardZoom>();
    }

    private void Update()
    {
        
         if(Input.GetKeyDown(KeyCode.N))Next();
        if(Input.GetKeyDown(KeyCode.B))Previous();
    }

    private System.Collections.IEnumerator Start()
    {
        IsLoading = loadOnStart;
        int startupVersion = _loadVersion;
        try
        {
            // Let the first UI frame render before startup work begins.
            yield return null;
            if (syncOnlineLevels) yield return SyncOnlineLevels();
            // CurrentLevel can survive a Play restart when Domain/Scene Reload
            // are disabled. Only an actual Load during this startup supersedes it.
            if (syncOnlineLevels && startupVersion == _loadVersion) _pack = null;
            if (loadOnStart && startupVersion == _loadVersion)
            {
                int version = ++_loadVersion;
                yield return BuildLevel(levelIndex, true, version);
            }
        }
        finally { IsLoading = false; }
        if (syncOnlineLevels) StartCoroutine(PollOnlineLevels());
    }

    private bool EnsurePack()
    {
        if (_pack != null && _pack.levels != null && _pack.levels.Length > 0) return true;
        if (Application.isPlaying && syncOnlineLevels && TryLoadOnlinePack()) return true;
        if (levelsJson == null) { Debug.LogError("[NutsAway] No level JSON assigned", this); return false; }
        try { _pack = ParsePack(levelsJson.text); }
        catch (Exception e) { Debug.LogError("[NutsAway] Level JSON: " + e.Message, this); _pack = null; }
        if (_pack == null || _pack.levels == null || _pack.levels.Length == 0)
        {
            Debug.LogError("[NutsAway] Level JSON has no levels", this);
            _pack = null;
            return false;
        }
        return true;
    }
    

    /// <summary>True once the level shown now was won and the saved level already moved on.</summary>
    public bool LevelCompleted { get; private set; }

    /// <summary>
    /// Called the moment the level is won (before the Win panel): the next level is saved right away,
    /// so closing the game on the Win screen doesn't replay the same level.
    /// </summary>
    public void CompleteLevel()
    {
        if (LevelCompleted) return;
        LevelCompleted = true;
        Data.Level++;
        Data.Save();
        PlayerPrefs.Save();
    }

    public void Next()
    {
        if (!LevelCompleted) Data.Level++;   // already saved on win
        Data.Save();
        PlayerPrefs.Save();
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    public void Previous()
    {
        Data.Level--;
        Data.Save();
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        //Load(levelIndex );
    }

    public void Reload()
    {
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        //Load(levelIndex);
    }

    public void SelectLevel(int level)
    {
        if (!EnsurePack()) return;
        Data.Level = Mathf.Clamp(level, 1, LevelCount);
        Data.Save();
        Time.timeScale = 1f;
        Reload();
    }

    [ContextMenu("Reload level")]
    private void ReloadFromMenu() => Reload();

    // Play the pack once, then repeat levels 9..last while the displayed number keeps increasing.
    private static int ResolveLevelIndex(int levelNumber, int count)
    {
        levelNumber = Mathf.Max(1, levelNumber);
        if (levelNumber <= count) return levelNumber - 1;
        int loopStart = count >= 9 ? 8 : 0;
        return loopStart + (levelNumber - count - 1) % (count - loopStart);
    }

    public void Load(int index)
    {
        int version = ++_loadVersion;
        IsLoading = true;
        var build = BuildLevel(index, false, version);
        try { while (build.MoveNext()) { } }
        finally { (build as IDisposable)?.Dispose(); IsLoading = false; }
    }

    private System.Collections.IEnumerator BuildLevel(int index, bool spreadWork, int version)
    {
        if (!EnsurePack()) yield break;
        GetComponent<NutsAwayBoardZoom>()?.ResetZoom();
        if (pipePrefab == null) { Debug.LogError("[NutsAway] Pipe prefab missing", this); yield break; }

      
        int total = _pack.levels.Length;
        int count = maxLevels > 0 ? Mathf.Min(maxLevels, total) : total;
        if (count <= 0)
        {
            Debug.LogError("[NutsAway] No playable levels: json=" + (levelsJson != null ? levelsJson.name : "null") +
                           " levels=" + total + " maxLevels=" + maxLevels, this);
            yield break;
        }
        Data.Level = Mathf.Max(1, index);
        int zeroBased = ResolveLevelIndex(Data.Level, count);
        var level = _pack.levels[zeroBased];
        CurrentLevel = level;

        var g = game != null ? game : NutsAwayGame.Instance;
        if (g != null) g.ClearLevel();
        ClearPipes();

        var root = boardRoot != null ? boardRoot : transform;
        if (!_rootScaleSaved) { _rootScale = root.localScale; _rootScaleSaved = true; }
        _center = boardCenterPx;
        float fit = 1f;
        if (level.viewBox.width > 0f)
        {
            _center = level.viewBox.center;
            if (fitAreaPx.x > 0f && fitAreaPx.y > 0f)
                fit = Mathf.Min(1f, fitAreaPx.x / level.viewBox.width, fitAreaPx.y / level.viewBox.height);
        }
        if (_levelSizes == null) _levelSizes = Resources.Load<NutsAwayLevelSizes>(NutsAwayLevelSizes.ResourceName);
        float levelSize = _levelSizes != null ? _levelSizes.GetMultiplier(level.id) : 1f;
#if UNITY_EDITOR
        if (_previewSizeLayout == level.id) levelSize = _previewSizeMultiplier;
#endif
        fit *= levelSize;
        root.localScale = _rootScale * fit;
        BoardFit = fit;

        var byIndex = new RodGenerator[level.pipes.Length];
        var loadingRenderers = new List<Renderer>();
        void HideWhileBuilding(RodGenerator rod)
        {
            if (!spreadWork || rod == null) return;
            foreach (var renderer in rod.GetComponentsInChildren<Renderer>())
                if (renderer.enabled) { loadingRenderers.Add(renderer); renderer.enabled = false; }
        }
        for (int p = 0; p < level.pipes.Length; p++)
        {
            var rod = BuildPipe(level.pipes[p], root, p);
            byIndex[p] = rod;
            if (rod != null) _pipes.Add(rod);
            HideWhileBuilding(rod);
            if (spreadWork)
            {
                yield return null;
                if (version != _loadVersion) yield break;
            }
        }
        SeparateCrossingPipes(root);
        if (spreadWork)
        {
            yield return null;
            if (version != _loadVersion) yield break;
        }
        for (int p = 0; p < level.pipes.Length; p++)
        {
            if (byIndex[p] == null) continue;
            var d = level.pipes[p];
            byIndex[p].SetBlockers(Rods(d.exit, byIndex), Rods(d.exitEnd, byIndex), Rods(d.path, byIndex), Rods(d.pathEnd, byIndex));
        }
        if (spreadWork)
        {
            var preparation = RodGenerator.PrepareCrossingsInFrames(_pipes);
            while (preparation.MoveNext())
            {
                yield return preparation.Current;
                if (version != _loadVersion) yield break;
            }
        }
        else RodGenerator.PrepareCrossings(_pipes);
        foreach (var rod in _pipes)
        {
            rod.CreateCrossingShadows();
            HideWhileBuilding(rod);
            if (spreadWork)
            {
                yield return null;
                if (version != _loadVersion) yield break;
            }
        }
        GetComponent<NutsAwayBoardZoom>()?.PreFit();   // final size before anything is visible: no scale snap later
        // 1) empty pipes pop in one after another, 2) then the nuts screw on
        float pipesDone = 0f;
        for (int p = 0; p < _pipes.Count; p++)
            pipesDone = Mathf.Max(pipesDone, p * pipeIntroStagger + _pipes[p].AppearDuration);
        // One pipe per frame (its nuts and locks are instantiated in Spawn): spawning every pipe in the same
        // frame was one big hitch right when the intro starts. Delays subtract the frames already spent,
        // so the stagger looks the same. A pipe's renderers turn on only once it has spawned (scale 0).
        float spawnStart = Time.time;
        for (int p = 0; p < _pipes.Count; p++)               // after the blockers are known (hidden nuts reveal on spawn)
        {
            float late = Time.time - spawnStart;
            _pipes[p].AppearDelay = Mathf.Max(0f, p * pipeIntroStagger - late);
            _pipes[p].IntroDelay = Mathf.Max(0f, pipesDone * 0.8f + nutsAfterPipesDelay + p * nutPipeStagger - late);
            _pipes[p].Spawn();
            var pipeTransform = _pipes[p].transform;
            foreach (var renderer in loadingRenderers)
                if (renderer != null && renderer.transform.IsChildOf(pipeTransform)) renderer.enabled = true;
            // During a level swipe the board must be moved off screen in the same frame it appears:
            // spawn every pipe at once there (the first levels are small), else one pipe sat in the middle.
            if (spreadWork && !NutsAwayLevelSwipe.Busy && p < _pipes.Count - 1)
            {
                yield return null;
                if (version != _loadVersion) yield break;
            }
        }
        foreach (var renderer in loadingRenderers) if (renderer != null) renderer.enabled = true;   // anything left over
        foreach (var rod in _pipes) rod.RefreshReveals(); // every pipe now has its nuts

        var queue = new List<ColorType>();
        foreach (int c in level.queue) queue.Add(ToColor(c));

        if (g != null) g.BeginLevel(new List<RodGenerator>(_pipes), queue);
        //else Debug.LogWarning("[NutsAway] No NutsAwayGame in the scene, pipes only", this);

        //Debug.Log("[NutsAway] Level " + Data.Level + " (layout " + level.id + ") · " + level.name + " — " + level.lesson, this);
        LevelLoaded?.Invoke(level);
    }

   

    private Vector2 _center;
    private Vector3 _rootScale = Vector3.one;
    private bool _rootScaleSaved;

    private static List<RodGenerator> Rods(int[] ids, RodGenerator[] byIndex)
    {
        var list = new List<RodGenerator>();
        if (ids != null) foreach (int i in ids) if (i >= 0 && i < byIndex.Length && byIndex[i] != null) list.Add(byIndex[i]);
        return list;
    }

    private static List<RodGenerator>[] Rods(int[][] ids, RodGenerator[] byIndex)
    {
        if (ids == null) return null;
        var arr = new List<RodGenerator>[ids.Length];
        for (int j = 0; j < ids.Length; j++) arr[j] = Rods(ids[j], byIndex);
        return arr;
    }

    private float PipeRadius()
    {
        float radius = 0.22f;
        var screw = pipePrefab.GetComponentInChildren<SpiralScrew>();
        var mesh = pipePrefab.GetComponentInChildren<SplineMeshDeformer>();
        if (screw != null) radius = screw.radius * screw.size * Mathf.Abs(screw.transform.lossyScale.x);
        if (mesh != null) radius = Mathf.Max(radius, mesh.TubeRadius * Mathf.Abs(mesh.transform.lossyScale.x));
        return Mathf.Max(0.01f, radius);
    }

    private void SeparateCrossingPipes(Transform root)
    {
        var camera = Camera.main;
        Vector3 normal = camera != null ? -camera.transform.forward : -root.forward;
        Vector3 right = camera != null ? camera.transform.right : root.right;
        Vector3 up = camera != null ? camera.transform.up : root.up;
        float radius = PipeRadius();
        float worldRadius = radius * Mathf.Max(Mathf.Abs(root.lossyScale.x), Mathf.Abs(root.lossyScale.y));
        float clearance = worldRadius * 2.2f;
        // Sample densely enough to detect crossings even when no knot lies at the intersection.
        float touchSquared = Mathf.Pow(worldRadius * 2.5f, 2f);
        float cellSize = worldRadius * 2.5f;
        var paths = new List<Vector2[]>();
        var grids = new List<Dictionary<Vector2Int, List<Vector2>>>();
        var ranges = new List<(Vector2 min, Vector2 max)>();
        foreach (var rod in _pipes)
        {
            var spline = rod.SplineContainer;
            int count = Mathf.Clamp(Mathf.CeilToInt(spline.Spline.GetLength() / (radius * 0.5f)), 8, 512);
            var samples = new Vector2[count + 1];
            Vector2 min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            Vector2 max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            for (int i = 0; i <= count; i++)
            {
                Vector3 world = spline.EvaluatePosition(i / (float)count);
                var p = new Vector2(Vector3.Dot(world, right), Vector3.Dot(world, up));
                samples[i] = p;
                min = Vector2.Min(min, p);
                max = Vector2.Max(max, p);
            }
            paths.Add(samples);
            grids.Add(null);
            ranges.Add((min, max));
        }
        bool Crosses(int a, int b)
        {
            var x = ranges[a];
            var y = ranges[b];
            float touch = worldRadius * 2.5f;
            if (x.max.x + touch < y.min.x || y.max.x + touch < x.min.x
                || x.max.y + touch < y.min.y || y.max.y + touch < x.min.y) return false;
            // Keep the same distance test, but only visit samples in nearby cells.
            // Build each grid on demand: disjoint pipe bounds need no sample search.
            var grid = grids[b];
            if (grid == null)
            {
                grid = new Dictionary<Vector2Int, List<Vector2>>();
                foreach (var q in paths[b])
                {
                    var cell = new Vector2Int(Mathf.FloorToInt(q.x / cellSize), Mathf.FloorToInt(q.y / cellSize));
                    if (!grid.TryGetValue(cell, out var bucket)) grid[cell] = bucket = new List<Vector2>();
                    bucket.Add(q);
                }
                grids[b] = grid;
            }
            foreach (var p in paths[a])
            {
                int cx = Mathf.FloorToInt(p.x / cellSize), cy = Mathf.FloorToInt(p.y / cellSize);
                for (int dx = -1; dx <= 1; dx++)
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        if (!grid.TryGetValue(new Vector2Int(cx + dx, cy + dy), out var bucket)) continue;
                        foreach (var q in bucket)
                            if ((p - q).sqrMagnitude <= touchSquared) return true;
                    }
            }
            return false;
        }
        var layers = new int[_pipes.Count];
        for (int i = 0; i < _pipes.Count; i++)
        {
            var occupied = new bool[_pipes.Count];
            for (int j = 0; j < i; j++)
                if (Crosses(i, j)) occupied[layers[j]] = true;
            int layer = 0;
            while (occupied[layer]) layer++;
            layers[i] = layer;
            // Moving along the view direction preserves the crossings on screen.
            _pipes[i].DepthOffset = normal * (layer * clearance);
            _pipes[i].transform.position += _pipes[i].DepthOffset;
        }
    }

    private RodGenerator BuildPipe(PipeData data, Transform root, int order)
    {
        List<Vector2> px;
        try { px = SvgPath.Sample(data.d, curveStepPx); }
        catch (Exception e) { Debug.LogError("[NutsAway] Pipe " + data.id + ": " + e.Message, this); return null; }
        float tubeRadius = 0f;   // world units
        var screwTemplate = pipePrefab.GetComponentInChildren<SpiralScrew>();
        if (screwTemplate != null) tubeRadius = screwTemplate.radius * screwTemplate.size;
        var meshTemplate = pipePrefab.GetComponentInChildren<SplineMeshDeformer>();
        if (meshTemplate != null) tubeRadius = Mathf.Max(tubeRadius, meshTemplate.TubeRadius);
        float tubeRadiusPx = tubeRadius / Mathf.Max(unitsPerPixel, 0.0001f);
        if (cornerRadiusPx > 0f)
        {
            // Leave enough room on the inside of a turn for the thread, rather than folding it.
            float bendRadius = Mathf.Max(cornerRadiusPx, tubeRadiusPx * 2.5f);
            // Tiny hooks drawn as short curves (e.g. "Q98 140 112 140") become one sharp corner first,
            // so the whole turn is rounded with the bend radius instead of keeping the tight hook.
            px = Simplify(px, 0.8f);                 // curve samples -> few points (keeps the shape within 0.8 px)
            px = MergeTightTurns(px, bendRadius);
            px = RoundCorners(px, bendRadius, curveStepPx, null, 0f,
                tubeRadiusPx * minBendRadii);
            px = Dedupe(px, 0.05f);
        }
        if (px.Count < 2) { Debug.LogError("[NutsAway] Pipe " + data.id + " has no length", this); return null; }

        RodGenerator rod;
        bool previousDefer = SplineMeshDeformer.DeferInitialRebuild;
        SplineMeshDeformer.DeferInitialRebuild = true;
        try { rod = Instantiate(pipePrefab, root); }
        finally { SplineMeshDeformer.DeferInitialRebuild = previousDefer; }
        // The loader must finish every pipe's blockers before Start can spawn nuts.
        rod.DeferAutomaticSpawn = true;
        rod.name = "Pipe " + (order + 1) + (string.IsNullOrEmpty(data.name) ? "" : " · " + data.name);
        rod.transform.localPosition = Vector3.zero;
        rod.transform.localRotation = Quaternion.identity;
        rod.transform.localScale = Vector3.one;

        var container = rod.SplineContainer != null ? rod.SplineContainer : rod.GetComponentInChildren<SplineContainer>();
        if (container == null) { Debug.LogError("[NutsAway] Pipe prefab has no SplineContainer", rod); Destroy(rod.gameObject); return null; }
        rod.SplineContainer = container;

        var spline = container.Spline;
        spline.Clear();
        var positions = new List<Vector3>(px.Count);
        var rootToContainer = PipeMeshBakeKey.Between(root, container.transform);
        foreach (var p in px)
        {
            positions.Add(rootToContainer.MultiplyPoint3x4(ToBoard(p)));
        }
        for (int i = 0; i < positions.Count; i++)
        {
            Vector3 previous = positions[Mathf.Max(0, i - 1)];
            Vector3 current = positions[i];
            Vector3 next = positions[Mathf.Min(positions.Count - 1, i + 1)];
            Vector3 direction = (next - previous).normalized;
            // Shared tangent direction keeps the swept surface continuous at sampled path joins.
            var knot = new BezierKnot((float3)current)
            {
                TangentIn = (float3)(-direction * Vector3.Distance(previous, current) / 3f),
                TangentOut = (float3)(direction * Vector3.Distance(current, next) / 3f)
            };
            spline.Add(knot, TangentMode.Broken);
        }
        spline.Closed = false;

        var nuts = new List<NutSpec>();
        for (int j = 0; j < data.nuts.Length; j++)
            nuts.Add(new NutSpec { color = ToColor(data.nuts[j]), hidden = Contains(data.hidden, j) });

        var locks = new List<LockSpec>();
        if (data.locks != null)
            foreach (var l in data.locks)
                locks.Add(new LockSpec { afterNut = l.at - 1, count = l.count, t = l.t });   // at = first locked nut

        string open = string.IsNullOrEmpty(data.opening) ? "start" : data.opening;
        bool openStart = open == "start" || open == "both";
        bool openEnd = open == "end" || open == "both";
        rod.Configure(nuts, locks, openStart, openEnd, NutLayout.Spread, nutMarginPx * unitsPerPixel, data.pos);

        foreach (var screw in rod.GetComponentsInChildren<SpiralScrew>())
        {
            screw.splineContainer = container;
            screw.splineIndex = 0;
            screw.Rebuild();
        }
        foreach (var bent in rod.GetComponentsInChildren<SplineMeshDeformer>())   // PipeNewV2 tube bent along the spline
        {
            bent.SplineContainer = container;
            bent.SplineIndex = 0;
            bent.Rebuild();
        }
        return rod;
    }

#if UNITY_EDITOR
    /// <summary>Prepare all authored layouts without spawning nuts or changing the scene's level.</summary>
    public void BakePipeMeshes(Action<SplineMeshDeformer> save)
    {
        _pack = null; // Level JSON may have been edited since the preceding bake.
        if (!EnsurePack() || pipePrefab == null) return;
        var previousCenter = _center;
        var root = new GameObject("[Pipe mesh baking]") { hideFlags = HideFlags.HideAndDontSave };
        try
        {
            foreach (var level in _pack.levels)
            {
                _center = level.viewBox.width > 0f ? level.viewBox.center : boardCenterPx;
                for (int i = 0; i < level.pipes.Length; i++)
                {
                    var rod = BuildPipe(level.pipes[i], root.transform, i);
                    if (rod == null) continue;
                    try
                    {
                        foreach (var deformer in rod.GetComponentsInChildren<SplineMeshDeformer>()) save(deformer);
                    }
                    finally { DestroyImmediate(rod.gameObject); }
                }
            }
        }
        finally
        {
            _center = previousCenter;
            DestroyImmediate(root);
        }
    }
#endif

    /// <summary>
    /// Replaces runs of points that turn more sharply than the bend radius allows (average radius below it)
    /// by one corner point where the incoming and outgoing directions meet.
    /// </summary>
    private static List<Vector2> MergeTightTurns(List<Vector2> pts, float radius)
    {
        int n = pts.Count;
        if (n < 4) return pts;
        var result = new List<Vector2> { pts[0] };
        int i = 1;
        while (i < n - 1)
        {
            Vector2 dirIn = (pts[i] - pts[i - 1]).normalized;
            int best = -1;
            Vector2 bestPoint = Vector2.zero;
            float len = 0f;
            for (int j = i + 1; j < n - 1; j++)
            {
                float segment = Vector2.Distance(pts[j - 1], pts[j]);
                if (segment > radius) break;   // a straight edge: never merge across it (keeps the designer's corners)
                len += segment;
                if (len > radius * 4f) break;
                Vector2 dirOut = (pts[j + 1] - pts[j]).normalized;
                float turn = Mathf.Abs(Vector2.SignedAngle(dirIn, dirOut)) * Mathf.Deg2Rad;
                if (turn < 25f * Mathf.Deg2Rad || len > turn * radius) continue;   // gentle enough: keep the curve
                if (!LineIntersection(pts[i - 1], dirIn, pts[j + 1], dirOut, out var x)) x = (pts[i] + pts[j]) * 0.5f;
                // a hairpin's lines meet far away: keep the corner near the hook
                if (Vector2.Distance(x, (pts[i] + pts[j]) * 0.5f) > len + radius) x = (pts[i] + pts[j]) * 0.5f;
                best = j;
                bestPoint = x;
            }
            if (best < 0) { result.Add(pts[i]); i++; continue; }
            result.Add(bestPoint);
            i = best + 1;
        }
        result.Add(pts[n - 1]);
        return result;
    }

    private static List<Vector2> Dedupe(List<Vector2> pts, float minDistance)
    {
        var result = new List<Vector2>(pts.Count);
        foreach (var p in pts)
            if (result.Count == 0 || Vector2.Distance(result[result.Count - 1], p) > minDistance) result.Add(p);
        if (result.Count < 2) return pts;
        result[result.Count - 1] = pts[pts.Count - 1];
        return result;
    }

    /// <summary>Ramer-Douglas-Peucker: drops points that are within eps of the simplified line.</summary>
    private static List<Vector2> Simplify(List<Vector2> pts, float eps)
    {
        if (pts.Count < 3) return pts;
        var keep = new bool[pts.Count];
        keep[0] = keep[pts.Count - 1] = true;
        var stack = new Stack<Vector2Int>();
        stack.Push(new Vector2Int(0, pts.Count - 1));
        while (stack.Count > 0)
        {
            var seg = stack.Pop();
            Vector2 a = pts[seg.x], b = pts[seg.y], ab = b - a;
            float len = ab.magnitude;
            float worst = -1f; int index = -1;
            for (int i = seg.x + 1; i < seg.y; i++)
            {
                Vector2 ap = pts[i] - a;
                float dist = len > 1e-5f ? Mathf.Abs(ab.x * ap.y - ab.y * ap.x) / len : ap.magnitude;
                if (dist > worst) { worst = dist; index = i; }
            }
            if (index >= 0 && worst > eps)
            {
                keep[index] = true;
                stack.Push(new Vector2Int(seg.x, index));
                stack.Push(new Vector2Int(index, seg.y));
            }
        }
        var result = new List<Vector2>();
        for (int i = 0; i < pts.Count; i++) if (keep[i]) result.Add(pts[i]);
        return result;
    }

    private static bool LineIntersection(Vector2 p, Vector2 d, Vector2 q, Vector2 e, out Vector2 x)
    {
        float den = d.x * e.y - d.y * e.x;
        x = Vector2.zero;
        if (Mathf.Abs(den) < 1e-4f) return false;
        Vector2 w = q - p;
        float t = (w.x * e.y - w.y * e.x) / den;
        x = p + d * t;
        return true;
    }

    private void ClearPipes()
    {
        foreach (var rod in _pipes)
            if (rod != null) Destroy(rod.gameObject);   // RodGenerator destroys its own nuts
        _pipes.Clear();
    }

    private Vector3 ToBoard(Vector2 px)
    {
        return new Vector3((px.x - _center.x) * unitsPerPixel, (_center.y - px.y) * unitsPerPixel, 0f);
    }

#if UNITY_EDITOR
    private void OnDrawGizmos()
    {
        if (fitAreaPx.x <= 0f || fitAreaPx.y <= 0f) return;
        var root = boardRoot != null ? boardRoot : transform;
        // Fit Area is the fixed destination, so do not shrink it with the level.
        Vector3 scale = Application.isPlaying && _rootScaleSaved ? _rootScale : root.localScale;
        Matrix4x4 area = Matrix4x4.TRS(root.localPosition, root.localRotation, scale);
        if (root.parent != null) area = root.parent.localToWorldMatrix * area;
        Matrix4x4 previousMatrix = Gizmos.matrix;
        Color previousColor = Gizmos.color;
        try
        {
            Gizmos.matrix = area;
            Gizmos.color = Color.red;
            Gizmos.DrawWireCube(Vector3.zero,
                new Vector3(fitAreaPx.x * unitsPerPixel, fitAreaPx.y * unitsPerPixel, 0f));
        }
        finally
        {
            Gizmos.matrix = previousMatrix;
            Gizmos.color = previousColor;
        }
    }
#endif

    private ColorType ToColor(int index)
    {
        if (colorMap != null && index >= 0 && index < colorMap.Length) return colorMap[index];
        if (index >= 0 && index < DefaultColors.Length) return DefaultColors[index];   // scene still has the old 6-entry map
        Debug.LogWarning("[NutsAway] No ColorType for color index " + index, this);
        return ColorType.Gray;
    }

    private static bool Contains(int[] list, int value)
    {
        if (list == null) return false;
        foreach (int v in list) if (v == value) return true;
        return false;
    }

    /// <summary>Replaces sharp corners with circular fillets of the requested bend radius.</summary>
    private static List<Vector2> RoundCorners(List<Vector2> pts, float radius, float step, List<Vector2> joints = null,
        float jointBelow = 0f, float minRadius = 0f)
    {
        int count = pts.Count;
        if (count < 3) return pts;

        // 1) what every corner wants (cut length along its two segments) and the least it must get
        var turnOf = new float[count];
        var want = new float[count];
        var least = new float[count];
        for (int i = 1; i < count - 1; i++)
        {
            Vector2 a = pts[i] - pts[i - 1], b = pts[i + 1] - pts[i];
            float la = a.magnitude, lb = b.magnitude;
            if (la < 1e-4f || lb < 1e-4f) continue;
            float turn = Mathf.Min(Mathf.Abs(Vector2.SignedAngle(a, b)) * Mathf.Deg2Rad, 178f * Mathf.Deg2Rad);
            if (turn < 0.5f * Mathf.Deg2Rad) continue;
            turnOf[i] = turn;
            float tan = Mathf.Tan(turn * 0.5f);
            // small turns are the chords of a smooth curve: round them with the curve's own radius
            float r = turn < 25f * Mathf.Deg2Rad ? Mathf.Max(radius, 0.5f * (la + lb) / turn) : radius;
            want[i] = r * tan;
            least[i] = Mathf.Min(want[i], Mathf.Max(0f, minRadius) * tan);
        }

        // 2) share each segment between the corners at its two ends: minimums first, the rest by need
        var fromLeft = new float[count];    // cut corner i may use on the segment before it
        var fromRight = new float[count];   // cut corner i may use on the segment after it
        for (int i = 0; i < count - 1; i++)
        {
            float len = Vector2.Distance(pts[i], pts[i + 1]);
            bool endA = i == 0, endB = i + 1 == count - 1;
            float wa = endA ? 0f : want[i], wb = endB ? 0f : want[i + 1];
            float ma = endA ? 0f : least[i], mb = endB ? 0f : least[i + 1];
            float usable = (endA || endB) ? len * 0.9f : len;
            float ga, gb;
            if (wa + wb <= usable) { ga = wa; gb = wb; }
            else if (ma + mb >= usable)
            {
                float k = ma + mb > 1e-6f ? usable / (ma + mb) : 0f;
                ga = ma * k; gb = mb * k;
            }
            else
            {
                float rest = usable - ma - mb, extra = (wa - ma) + (wb - mb);
                ga = ma + (extra > 1e-6f ? rest * (wa - ma) / extra : 0f);
                gb = mb + (extra > 1e-6f ? rest * (wb - mb) / extra : 0f);
            }
            fromRight[i] = ga;
            fromLeft[i + 1] = gb;
        }

        // 3) build the fillets
        var result = new List<Vector2> { pts[0] };
        for (int i = 1; i < count - 1; i++)
        {
            Vector2 prev = pts[i - 1], p = pts[i], next = pts[i + 1];
            Vector2 a = p - prev, b = next - p;
            float la = a.magnitude, lb = b.magnitude;
            float turn = turnOf[i];
            if (turn <= 0f) { result.Add(p); continue; }
            float angle = Mathf.Sign(Vector2.SignedAngle(a, b)) * turn;
            float halfTangent = Mathf.Tan(turn * 0.5f);
            float cut = Mathf.Min(want[i], fromLeft[i], fromRight[i]);
            if (cut < 1e-4f) { result.Add(p); continue; }
            float bendRadius = cut / halfTangent;
            if (joints != null && bendRadius < jointBelow) joints.Add(p + MidOfFillet(p, a / la, b / lb, cut, bendRadius, angle));
            Vector2 incoming = a / la;
            Vector2 s = p - incoming * cut;
            Vector2 center = s + new Vector2(-incoming.y, incoming.x) * (Mathf.Sign(angle) * bendRadius);
            Vector2 radial = s - center;
            int n = Mathf.Max(3, Mathf.CeilToInt(turn * bendRadius / Mathf.Max(0.5f, step)),
                Mathf.CeilToInt(turn / (8f * Mathf.Deg2Rad)));
            for (int k = 0; k <= n; k++)
            {
                float rotation = angle * k / n;
                float cos = Mathf.Cos(rotation), sin = Mathf.Sin(rotation);
                result.Add(center + new Vector2(radial.x * cos - radial.y * sin, radial.x * sin + radial.y * cos));
            }
        }
        result.Add(pts[pts.Count - 1]);
        return result;
    }

    /// <summary>Middle point of the fillet arc (offset from the corner point p).</summary>
    private static Vector2 MidOfFillet(Vector2 p, Vector2 inDir, Vector2 outDir, float cut, float bendRadius, float angle)
    {
        Vector2 s = p - inDir * cut;
        Vector2 center = s + new Vector2(-inDir.y, inDir.x) * (Mathf.Sign(angle) * bendRadius);
        Vector2 radial = s - center;
        float h = angle * 0.5f, cos = Mathf.Cos(h), sin = Mathf.Sin(h);
        return center + new Vector2(radial.x * cos - radial.y * sin, radial.x * sin + radial.y * cos) - p;
    }

    // ---------------------------------------------------------------- JSON
    // JsonUtility can't read jagged arrays (path / pathEnd), so the pack is read with a tiny parser.

    private static LevelPack ParsePack(string text)
    {
        var root = new MiniJson(text).Parse() as Dictionary<string, object>;
        if (root == null) throw new Exception("root is not an object");
        var pack = new LevelPack();
        if (root.TryGetValue("colors", out var c) && c is List<object> cl) pack.colors = cl.ConvertAll(x => x as string).ToArray();
        var levels = new List<LevelData>();
        if (root.TryGetValue("levels", out var lv) && lv is List<object> ll)
            for (int i = 0; i < ll.Count; i++)
                if (ll[i] is Dictionary<string, object> lo) levels.Add(ReadLevel(lo, i + 1));
        pack.levels = levels.ToArray();
        return pack;
    }

    private static LevelData ReadLevel(Dictionary<string, object> o, int fallbackId)
    {
        var l = new LevelData
        {
            id = Int(o, "id", fallbackId),
            name = Str(o, "name"),
            lesson = Str(o, "lesson"),
            difficulty = Str(o, "difficulty"),
            queue = Ints(Get(o, "queue")),
        };
        var vb = Str(o, "viewBox");
        if (!string.IsNullOrEmpty(vb))
        {
            var parts = vb.Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 4)
                l.viewBox = new Rect(F(parts[0]), F(parts[1]), F(parts[2]), F(parts[3]));
        }
        var pipes = new List<PipeData>();
        if (Get(o, "pipes") is List<object> pl)
            foreach (var po in pl)
                if (po is Dictionary<string, object> p) pipes.Add(ReadPipe(p, pipes.Count + 1));
        l.pipes = pipes.ToArray();
        int total = 0;
        foreach (var p in l.pipes) total += p.nuts != null ? p.nuts.Length : 0;
        l.totalNuts = Int(o, "totalNuts", total);
        if (l.queue == null) l.queue = new int[0];
        return l;
    }

    private static PipeData ReadPipe(Dictionary<string, object> o, int fallbackId)
    {
        var p = new PipeData
        {
            id = Int(o, "id", fallbackId),
            name = Str(o, "name"),
            d = Str(o, "d"),
            opening = Str(o, "opening") ?? "start",
            nuts = Ints(Get(o, "nuts")) ?? new int[0],
            hidden = Ints(Get(o, "hidden")) ?? new int[0],
            exit = Ints(Get(o, "exit")),
            exitEnd = Ints(Get(o, "exitEnd")),
            path = Jagged(Get(o, "path")),
            pathEnd = Jagged(Get(o, "pathEnd")),
        };
        if (Get(o, "pos") is List<object> pos) p.pos = pos.ConvertAll(x => (float)Num(x)).ToArray();
        if (string.IsNullOrEmpty(p.d) && Get(o, "points") is List<object> pts)   // old editor format: [[x,y],...]
        {
            var sb = new System.Text.StringBuilder();
            foreach (var pt in pts)
                if (pt is List<object> xy && xy.Count >= 2)
                    sb.Append(sb.Length == 0 ? "M" : " L").Append(Num(xy[0]).ToString(System.Globalization.CultureInfo.InvariantCulture))
                      .Append(' ').Append(Num(xy[1]).ToString(System.Globalization.CultureInfo.InvariantCulture));
            p.d = sb.ToString();
        }
        var locks = new List<LockData>();
        if (Get(o, "locks") is List<object> ll)
            foreach (var lo in ll)
                if (lo is Dictionary<string, object> l)
                    locks.Add(new LockData { at = Int(l, "at", 0), count = Int(l, "count", 0), t = l.ContainsKey("t") ? (float)Num(l["t"]) : -1f });
        p.locks = locks.ToArray();
        return p;
    }

    private static object Get(Dictionary<string, object> o, string key) => o.TryGetValue(key, out var v) ? v : null;
    private static string Str(Dictionary<string, object> o, string key) => Get(o, key) as string;
    private static int Int(Dictionary<string, object> o, string key, int fallback) => Get(o, key) is double d ? (int)Math.Round(d) : fallback;
    private static double Num(object v) => v is double d ? d : 0d;
    private static float F(string s) => float.Parse(s, System.Globalization.CultureInfo.InvariantCulture);

    private static int[] Ints(object v)
    {
        if (!(v is List<object> list)) return null;
        var a = new int[list.Count];
        for (int i = 0; i < a.Length; i++) a[i] = (int)Math.Round(Num(list[i]));
        return a;
    }

    private static int[][] Jagged(object v)
    {
        if (!(v is List<object> list)) return null;
        var a = new int[list.Count][];
        for (int i = 0; i < a.Length; i++) a[i] = Ints(list[i]) ?? new int[0];
        return a;
    }

    private class MiniJson
    {
        private readonly string _s;
        private int _i;
        public MiniJson(string s) { _s = s; }

        public object Parse()
        {
            var v = Value();
            Ws();
            return v;
        }

        private void Ws() { while (_i < _s.Length && char.IsWhiteSpace(_s[_i])) _i++; }

        private object Value()
        {
            Ws();
            if (_i >= _s.Length) throw new Exception("unexpected end");
            char c = _s[_i];
            if (c == '{') return Obj();
            if (c == '[') return Arr();
            if (c == '"') return Str();
            if (_s.Length - _i >= 4 && string.CompareOrdinal(_s, _i, "true", 0, 4) == 0) { _i += 4; return true; }
            if (_s.Length - _i >= 5 && string.CompareOrdinal(_s, _i, "false", 0, 5) == 0) { _i += 5; return false; }
            if (_s.Length - _i >= 4 && string.CompareOrdinal(_s, _i, "null", 0, 4) == 0) { _i += 4; return null; }
            int start = _i;
            while (_i < _s.Length && "+-0123456789.eE".IndexOf(_s[_i]) >= 0) _i++;
            if (start == _i) throw new Exception("bad char '" + c + "' at " + _i);
            return double.Parse(_s.Substring(start, _i - start), System.Globalization.CultureInfo.InvariantCulture);
        }

        private Dictionary<string, object> Obj()
        {
            var d = new Dictionary<string, object>();
            _i++; Ws();
            if (_s[_i] == '}') { _i++; return d; }
            while (true)
            {
                Ws();
                string key = Str();
                Ws();
                if (_s[_i] != ':') throw new Exception("':' expected at " + _i);
                _i++;
                d[key] = Value();
                Ws();
                if (_s[_i] == ',') { _i++; continue; }
                if (_s[_i] == '}') { _i++; return d; }
                throw new Exception("',' or '}' expected at " + _i);
            }
        }

        private List<object> Arr()
        {
            var l = new List<object>();
            _i++; Ws();
            if (_s[_i] == ']') { _i++; return l; }
            while (true)
            {
                l.Add(Value());
                Ws();
                if (_s[_i] == ',') { _i++; continue; }
                if (_s[_i] == ']') { _i++; return l; }
                throw new Exception("',' or ']' expected at " + _i);
            }
        }

        private string Str()
        {
            if (_s[_i] != '"') throw new Exception("string expected at " + _i);
            _i++;
            var sb = new System.Text.StringBuilder();
            while (_i < _s.Length)
            {
                char c = _s[_i++];
                if (c == '"') return sb.ToString();
                if (c != '\\') { sb.Append(c); continue; }
                char e = _s[_i++];
                switch (e)
                {
                    case 'n': sb.Append('\n'); break;
                    case 't': sb.Append('\t'); break;
                    case 'r': sb.Append('\r'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'u': sb.Append((char)Convert.ToInt32(_s.Substring(_i, 4), 16)); _i += 4; break;
                    default: sb.Append(e); break;
                }
            }
            throw new Exception("unterminated string");
        }
    }
}
