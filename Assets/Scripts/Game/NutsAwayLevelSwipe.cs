using System.Collections;
using DG.Tweening;
using UnityEngine;

/// <summary>
/// Bouncy Breaker style level change without the loading screen (DOTween):
/// 1) the finished board slides out to the left while the top bar (restart, level, pause) goes up,
/// 2) the scene reloads under it (no loading panel),
/// 3) the new board slides in from the right,
/// 4) then the top bar comes back down with the new level number.
/// The extra slots and the background stay put; the new boxes come in with their own animation.
/// </summary>
public class NutsAwayLevelSwipe : MonoBehaviour
{
    private const float OutTime = 0.3f;
    private const float InTime = 0.5f;
    private const float BarTime = 0.3f;
    private const float TopBarLift = 450f;   // canvas units the top bar moves up (off screen)
    private const float MaxWait = 8f;

    /// <summary>True from the start of the swipe until the new level is fully in (the loading panel stays hidden).</summary>
    public static bool Busy { get; private set; }

    private NutsAwayLevelLoader _newLoader;
    private Transform _newRoot;
    private Vector3 _newRootBase;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => Busy = false;

    // The swipe tweens run on manual update with the frame time capped at 1/30 s: the scene load, the level
    // build and the first nut animations make a few long frames, and a normal tween would jump through them.
    private void Update()
    {
        float dt = Mathf.Min(Time.unscaledDeltaTime, 1f / 30f);
        DOTween.ManualUpdate(dt, dt);
    }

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
        // 1) old board out to the left, top bar up
        var loader = NutsAwayLevelLoader.Instance;
        var outSeq = DOTween.Sequence().SetUpdate(UpdateType.Manual);
        if (loader != null && Board(loader, out var root, out var shift))
            outSeq.Join(root.DOMove(root.position - shift, OutTime).SetEase(Ease.Linear));
        if (!NutsAwayWinOutro.TopBarUp)   // usually already up: the win outro moved it
            foreach (var rt in TopBar())
                outSeq.Join(rt.DOAnchorPosY(rt.anchoredPosition.y + TopBarLift, OutTime).SetEase(Ease.InSine));
        yield return outSeq.WaitForCompletion();

        // 2) next level loads; its top bar is kept up and its board is placed off to the right once built
        if (loader != null) loader.Next();
        yield return null;
        float wait = Time.realtimeSinceStartup;
        while ((NutsAwayLevelLoader.Instance == null || NutsAwayLevelLoader.Instance == loader) &&
               Time.realtimeSinceStartup - wait < MaxWait)
            yield return null;   // the new scene is in
        var bar = TopBar();
        var barBase = new Vector2[bar.Length];
        for (int i = 0; i < bar.Length; i++)
        {
            barBase[i] = bar[i].anchoredPosition;
            bar[i].anchoredPosition = barBase[i] + new Vector2(0f, TopBarLift);
        }
        float start = Time.realtimeSinceStartup;
        while (_newRoot == null && Time.realtimeSinceStartup - start < MaxWait)
        {
            var l = NutsAwayLevelLoader.Instance;
            if (l != null && l != _newLoader)
            {
                _newLoader = l;
                l.LevelLoaded += OnNewLevelLoaded;
            }
            if (l != null && !l.IsLoading && l.CurrentLevel != null && _newRoot == null && Time.realtimeSinceStartup - start > 0.5f)
                break;   // built before we could listen: no slide-in, just show it
            yield return null;
        }
        if (_newLoader != null) _newLoader.LevelLoaded -= OnNewLevelLoaded;

        // 3) new board in from the right
        if (_newRoot != null)
            yield return _newRoot.DOMove(_newRootBase, InTime).SetEase(Ease.Linear).SetUpdate(UpdateType.Manual).WaitForCompletion();

        // 4) then the top bar comes down
        var inSeq = DOTween.Sequence().SetUpdate(UpdateType.Manual);
        for (int i = 0; i < bar.Length; i++)
            if (bar[i] != null) inSeq.Join(bar[i].DOAnchorPos(barBase[i], BarTime).SetEase(Ease.OutSine));
        yield return inSeq.WaitForCompletion();

        Busy = false;
        Destroy(gameObject);
    }

    // Runs after NutsAwayBoardZoom's LevelLoaded handler (it subscribed first), so the zoom keeps the real
    // board position as its base; the board starts off to the right and tweens back to exactly that position.
    private void OnNewLevelLoaded(NutsAwayLevelLoader.LevelData level)
    {
        if (!Board(_newLoader, out var root, out var shift)) return;
        _newRoot = root;
        _newRootBase = root.position;
        root.position = _newRootBase + shift;
    }

    private static bool Board(NutsAwayLevelLoader loader, out Transform root, out Vector3 shift)
    {
        root = loader != null ? loader.BoardRoot : null;
        shift = Vector3.zero;
        var cam = Camera.main;
        if (root == null || cam == null) return false;
        float depth = Mathf.Max(0.1f, Vector3.Dot(root.position - cam.transform.position, cam.transform.forward));
        float worldWidth = (cam.ViewportToWorldPoint(new Vector3(1f, 0.5f, depth)) -
                            cam.ViewportToWorldPoint(new Vector3(0f, 0.5f, depth))).magnitude;
        shift = cam.transform.right * worldWidth * 1.1f;   // a little extra so nothing peeks in
        return true;
    }

    private static RectTransform[] TopBar()
    {
        var ui = FindFirstObjectByType<NutsAwayUI>();
        var items = ui != null ? ui.TopBarItems : new RectTransform[0];
        var list = new System.Collections.Generic.List<RectTransform>();
        foreach (var rt in items) if (rt != null) list.Add(rt);
        return list.ToArray();
    }
}
