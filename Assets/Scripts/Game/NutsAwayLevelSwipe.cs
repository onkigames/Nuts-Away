using System.Collections;
using UnityEngine;

/// <summary>
/// Bouncy Breaker style level change without the loading screen. The finished board (pipes + nuts) slides out
/// to the left while the top bar (restart, level, pause) slides up off the screen; the scene reloads; then the
/// new board slides in from the right and the top bar comes back down with the new level number.
/// The extra slots and the background stay where they are (same in every level), and the new boxes come in
/// with their own animation. No screenshot, so the colours stay exactly as in the game.
/// </summary>
[DefaultExecutionOrder(1000)]
public class NutsAwayLevelSwipe : MonoBehaviour
{
    private const float OutTime = 0.3f;
    private const float InTime = 0.4f;
    private const float MaxWait = 8f;

    /// <summary>True from the start of the swipe until the new level has slid in (the loading panel stays hidden).</summary>
    public static bool Busy { get; private set; }

    private Transform _root;
    private Vector3 _rootBase, _shiftDir;
    private float _shift;   // in screen widths: -1 = one screen to the left, +1 = one screen to the right
    private NutsAwayLevelLoader _newLoader;
    private const float TopBarLift = 450f;   // canvas units the top bar moves up (off screen)
    private RectTransform[] _topBar;
    private Vector2[] _topBarBase;
    private float _barShift;                 // 0 = in place, 1 = up off screen
    private const float BarInTime = 0.3f;
    private float _barIn = -1f;              // 0..1 while the new top bar comes down
    private int _barWait;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => Busy = false;

    /// <summary>Go to the next level with the swipe.</summary>
    public static void PlayNext()
    {
        if (Busy) return;
        Busy = true;
        var go = new GameObject("[Level Swipe]");
        DontDestroyOnLoad(go);
        var swipe = go.AddComponent<NutsAwayLevelSwipe>();
        swipe.StartCoroutine(swipe.Run());
    }

    private IEnumerator Run()
    {
        // 1) the finished board slides out to the left
        var loader = NutsAwayLevelLoader.Instance;
        TakeBoard(loader);
        TakeTopBar();
        for (float t = 0f; t < 1f; )
        {
            t = Mathf.Min(1f, t + Dt / OutTime);
            _shift = -t * t * t;   // ease in
            _barShift = t;   // linear
            yield return null;
        }
        _topBar = null;

        // 2) next level loads; its board is placed one screen to the right as soon as it is built
        _root = null;
        if (loader != null) loader.Next();
        yield return null;
        float start = Time.realtimeSinceStartup;
        while (_root == null && Time.realtimeSinceStartup - start < MaxWait)
        {
            if (_topBar == null)
            {
                TakeTopBar();   // new scene's top bar: starts up and comes down right away
                _barShift = 1f;
                _barIn = 0f;
                _barWait = 2;
            }
            StepTopBarIn();
            var l = NutsAwayLevelLoader.Instance;
            if (l != null && l != _newLoader)
            {
                _newLoader = l;
                l.LevelLoaded += OnNewLevelLoaded;
            }
            if (l != null && !l.IsLoading && l.CurrentLevel != null && _root == null && Time.realtimeSinceStartup - start > 0.5f)
                break;   // built before we could listen: no slide-in, just show it
            yield return null;
        }

        // 3) the new board slides in from the right
        for (float t = 0f; t < 1f && _root != null; )
        {
            t = Mathf.Min(1f, t + Dt / InTime);
            float k = 1f - (1f - t) * (1f - t) * (1f - t);   // ease out
            _shift = 1f - k;
            StepTopBarIn();
            yield return null;
        }

        while (_barIn >= 0f && _barIn < 1f) { StepTopBarIn(); yield return null; }
        _shift = 0f;
        _barShift = 0f;
        ApplyTopBar();
        _topBar = null;
        if (_root != null) _root.position = _rootBase;
        if (_newLoader != null) _newLoader.LevelLoaded -= OnNewLevelLoaded;
        _root = null;
        Busy = false;
        Destroy(gameObject);
    }

    // Runs after NutsAwayBoardZoom's own LevelLoaded handler (it subscribed first), so the zoom keeps the
    // real board position as its base; the shift is only visual and ends at exactly that position.
    private void OnNewLevelLoaded(NutsAwayLevelLoader.LevelData level)
    {
        TakeBoard(_newLoader);
        if (_topBar == null) { TakeTopBar(); _barShift = 1f; _barIn = 0f; }
        _shift = 1f;
        if (_root != null) _root.position = _rootBase + _shiftDir * _shift;
        ApplyTopBar();
    }

    private void TakeBoard(NutsAwayLevelLoader loader)
    {
        _root = loader != null ? loader.BoardRoot : null;
        var cam = Camera.main;
        if (_root == null || cam == null) { _root = null; return; }
        _rootBase = _root.position;
        float depth = Mathf.Max(0.1f, Vector3.Dot(_rootBase - cam.transform.position, cam.transform.forward));
        float worldWidth = (cam.ViewportToWorldPoint(new Vector3(1f, 0.5f, depth)) -
                            cam.ViewportToWorldPoint(new Vector3(0f, 0.5f, depth))).magnitude;
        _shiftDir = cam.transform.right * worldWidth * 1.1f;   // a little extra so nothing peeks in
    }

    // Frame time capped at 1/30 s: the scene load and the first build frames are long, and an uncapped step
    // would make the motion jump instead of gliding.
    private static float Dt => Mathf.Min(Time.unscaledDeltaTime, 1f / 30f);

    private void StepTopBarIn()
    {
        if (_barIn < 0f || _barIn >= 1f) return;
        if (_barWait > 0) { _barWait--; return; }   // let the new scene's first heavy frames pass
        _barIn = Mathf.Min(1f, _barIn + Dt / BarInTime);
        _barShift = 1f - _barIn;   // linear
    }

    private void TakeTopBar()
    {
        var ui = FindFirstObjectByType<NutsAwayUI>();
        _topBar = ui != null ? ui.TopBarItems : null;
        if (_topBar == null) return;
        _topBarBase = new Vector2[_topBar.Length];
        for (int i = 0; i < _topBar.Length; i++)
            if (_topBar[i] != null) _topBarBase[i] = _topBar[i].anchoredPosition;
    }

    private void ApplyTopBar()
    {
        if (_topBar == null) return;
        for (int i = 0; i < _topBar.Length; i++)
            if (_topBar[i] != null) _topBar[i].anchoredPosition = _topBarBase[i] + new Vector2(0f, TopBarLift * _barShift);
    }

    private void LateUpdate()
    {
        if (_root != null) _root.position = _rootBase + _shiftDir * _shift;
        ApplyTopBar();
    }
}
