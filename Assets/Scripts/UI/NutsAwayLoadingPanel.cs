using DG.Tweening;
using TMPro;
using UnityEngine;

/// <summary>
/// Full-screen loading panel (loading bg + "Loading..."). It is up from the first frame and stays until the level
/// loader has a level ready, then fades away. It comes back if a level load takes a moment later on.
/// Built by Nuts Away / UI: Build Loading Panel.
/// </summary>
public class NutsAwayLoadingPanel : MonoBehaviour
{
    [SerializeField] private CanvasGroup group;
    [SerializeField] private TMP_Text label;
    [Tooltip("Shortest time the panel stays up at start (s), so it doesn't just flash")]
    [SerializeField] private float minShowTime = 0.6f;
    [SerializeField] private float fadeTime = 0.35f;
    [Tooltip("Give up waiting after this long (s) if no level ever loads")]
    [SerializeField] private float maxWait = 15f;

    private bool _visible = true, _firstDone;
    private float _shownAt;
    private Tween _fade;
    private string _baseText = "Loading";
    private int _dots = -1;
    private Vector3 _baseScale = Vector3.one;
    private static NutsAwayLoadingPanel _instance;

    /// <summary>The panel is up or still fading out: anything behind it is not fully visible yet.</summary>
    public static bool Covering => _instance != null && _instance.isActiveAndEnabled &&
        (_instance._visible || (_instance.group != null && _instance.group.alpha > 0.01f));

    private void Awake()
    {
        _instance = this;
        if (group == null) group = GetComponent<CanvasGroup>();
        if (label != null) _baseScale = label.transform.localScale == Vector3.zero ? Vector3.one : label.transform.localScale;
        if (label != null) _baseText = label.text.TrimEnd('.');
        if (NutsAwayLevelSwipe.Busy) { _firstDone = true; SetVisible(false, true); return; }   // level swipe: no loading screen
        SetVisible(true, true);
    }

    private void LateUpdate()
    {
        // tablets: the background covers the screen either way; only the text keeps its phone size
        // (same as the Init scene's loading screen)
        if (label != null) label.transform.localScale = _baseScale * NutsAwayCanvasFit.EditorLookScale(label.transform);
    }

    private void Update()
    {
        if (NutsAwayLevelSwipe.Busy) { if (_visible) SetVisible(false, true); return; }
        var loader = NutsAwayLevelLoader.Instance;
        bool busy = loader == null || loader.IsLoading || loader.CurrentLevel == null || (!_firstDone && loader.IsSyncingLevels);
        if (!_firstDone && Time.realtimeSinceStartup > maxWait) busy = false;

        if (_visible)
        {
            if (!busy && Time.unscaledTime - _shownAt >= (_firstDone ? 0.15f : minShowTime))
            {
                _firstDone = true;
                SetVisible(false, false);
            }
            if (label != null)
            {
                int d = Mathf.FloorToInt(Time.unscaledTime * 3f) % 4;
                if (d != _dots) { _dots = d; label.text = _baseText + new string('.', d); }
            }
        }
        else if (_firstDone && loader != null && loader.IsLoading)
            SetVisible(true, false);
    }

    private void SetVisible(bool on, bool instant)
    {
        _visible = on;
        if (on) _shownAt = Time.unscaledTime;
        if (group == null) return;
        _fade?.Kill();
        group.blocksRaycasts = on;   // nothing under it can be tapped while loading
        group.interactable = on;
        if (instant) { group.alpha = on ? 1f : 0f; return; }
        _fade = group.DOFade(on ? 1f : 0f, on ? 0.15f : fadeTime).SetEase(on ? Ease.OutQuad : Ease.InQuad)
            .SetUpdate(true).SetLink(gameObject);
    }
}
