using System;
using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// "New item unlocked!" popup the first time a level has hidden nuts or locks (mockups: new_feature / Artboard 65).
/// Dark screen, letter-animation title (HiddenNuts_Animation / Lock_Animation), icon and the info card.
/// Tap anywhere to continue. Each feature is shown once (PlayerPrefs). Built by Nuts Away / UI: Build Feature Intro.
/// </summary>
public class FeatureIntroPanel : MonoBehaviour
{
    [Serializable]
    public class Feature
    {
        public string prefsKey;
        public RectTransform root;
        public RectTransform title;
        public Animator titleAnimator;
        public RectTransform icon;
        public RectTransform card;
        [Tooltip("Glow + sparkles behind the icon (Bouncy Breaker item intro)")]
        public RectTransform fx;
    }

    [SerializeField] private CanvasGroup group;
    [SerializeField] private Image dim;
    [SerializeField] private Button tapArea;
    [SerializeField] private RectTransform newItem;
    [SerializeField] private Feature hiddenNuts = new Feature { prefsKey = "NA_Feature_HiddenNuts" };
    [SerializeField] private Feature locks = new Feature { prefsKey = "NA_Feature_Lock" };

    [SerializeField] private float dimAlpha = 0.99f;
    [Tooltip("Seconds before a tap can close it (so the entrance is seen)")]
    [SerializeField] private float tapDelay = 0.8f;
    [Tooltip("Show every time (testing)")]
    [SerializeField] private bool alwaysShow;

    private readonly Queue<Feature> _queue = new Queue<Feature>();
    private Feature _current;
    private float _shownAt;
    private Sequence _anim;
    private NutsAwayLevelLoader _loader;
    // scales set in the editor (pop / bob animate relative to these, so a resized icon keeps its size)
    private readonly Dictionary<Transform, Vector3> _baseScale = new Dictionary<Transform, Vector3>();

    private void Awake()
    {
        if (group == null) group = GetComponent<CanvasGroup>();
        foreach (var f in new[] { hiddenNuts, locks })
            if (f != null)
                foreach (var t in new Transform[] { f.title, f.icon, f.card, f.fx })
                    Remember(t);
        Remember(newItem);
        if (tapArea != null) tapArea.onClick.AddListener(Tap);
        HideInstant();
    }

    private void Start()
    {
        _loader = NutsAwayLevelLoader.Instance;
        if (_loader == null) return;
        _loader.LevelLoaded += OnLevelLoaded;
        if (_loader.CurrentLevel != null) OnLevelLoaded(_loader.CurrentLevel);
    }

    private void OnDestroy()
    {
        if (_loader != null) _loader.LevelLoaded -= OnLevelLoaded;
        if (tapArea != null) tapArea.onClick.RemoveListener(Tap);
        _anim?.Kill();
    }

    private void OnLevelLoaded(NutsAwayLevelLoader.LevelData level)
    {
        _queue.Clear();
        if (level == null || level.pipes == null) return;
        bool hasHidden = false, hasLock = false;
        foreach (var p in level.pipes)
        {
            if (p == null) continue;
            if (p.hidden != null && p.hidden.Length > 0) hasHidden = true;
            if (p.locks != null && p.locks.Length > 0) hasLock = true;
        }
        if (hasHidden && ShouldShow(hiddenNuts)) _queue.Enqueue(hiddenNuts);
        if (hasLock && ShouldShow(locks)) _queue.Enqueue(locks);
        if (_current == null) ShowNext();
    }

    private bool ShouldShow(Feature f) =>
        f != null && f.root != null && (alwaysShow || PlayerPrefs.GetInt(f.prefsKey, 0) == 0);

    private void ShowNext()
    {
        if (_queue.Count == 0) { _current = null; Close(); return; }
        _current = _queue.Dequeue();
        PlayerPrefs.SetInt(_current.prefsKey, 1);
        PlayerPrefs.Save();

        foreach (var f in new[] { hiddenNuts, locks })
            if (f != null && f.root != null) f.root.gameObject.SetActive(f == _current);

        gameObject.SetActive(true);
        group.blocksRaycasts = true;   // no nut taps under the popup
        group.interactable = true;
        _shownAt = Time.unscaledTime;

        _anim?.Kill();
        foreach (var t in new[] { _current.title, newItem, _current.icon, _current.card, _current.fx })
            if (t != null) { t.DOKill(); Remember(t); t.localScale = Vector3.zero; }
        var anim = _current.titleAnimator;
        if (anim != null)
        {
            anim.updateMode = AnimatorUpdateMode.UnscaledTime;
            anim.speed = 0f;
            anim.Rebind();
            anim.Update(0f);
        }

        bool fresh = group.alpha < 0.01f;
        _anim = DOTween.Sequence().SetUpdate(true).SetLink(gameObject);
        if (fresh)
        {
            group.alpha = 1f;
            if (dim != null) { var c = dim.color; dim.color = new Color(c.r, c.g, c.b, 0f); _anim.Insert(0f, dim.DOFade(dimAlpha, 0.25f)); }
        }
        if (_current.title != null) _anim.Insert(0.15f, Pop(_current.title));
        if (anim != null) _anim.InsertCallback(0.15f, () => { anim.speed = 1f; anim.Rebind(); anim.Update(0f); });
        if (newItem != null) _anim.Insert(0.3f, Pop(newItem));
        if (_current.icon != null)
        {
            var icon = _current.icon;
            _anim.Insert(0.4f, Pop(icon));
            // gentle idle bob after it lands
            _anim.InsertCallback(0.9f, () =>
                icon.DOScale(Base(icon) * 1.05f, 0.7f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetUpdate(true).SetLink(icon.gameObject));
        }
        if (_current.fx != null) _anim.Insert(0.35f, _current.fx.DOScale(Base(_current.fx), 0.45f).SetEase(Ease.OutBack));
        if (_current.card != null) _anim.Insert(0.55f, Pop(_current.card));
    }

    private void Tap()
    {
        if (_current == null || Time.unscaledTime - _shownAt < tapDelay) return;
        NutsAwaySfx.Play(NutsAwaySfx.Sfx.Click);
        var leaving = _current;
        _anim?.Kill();
        foreach (var t in new[] { leaving.title, newItem, leaving.icon, leaving.card, leaving.fx })
            if (t != null) t.DOKill();
        var seq = DOTween.Sequence().SetUpdate(true).SetLink(gameObject);
        foreach (var t in new[] { leaving.card, leaving.fx, leaving.icon, newItem, leaving.title })
            if (t != null) seq.Join(t.DOScale(0f, 0.18f).SetEase(Ease.InBack));
        _current = null;
        if (_queue.Count > 0) seq.OnComplete(ShowNext);
        else
        {
            if (dim != null) seq.Join(dim.DOFade(0f, 0.22f));
            seq.OnComplete(Close);
        }
        _anim = seq;
    }

    private void Close()
    {
        HideInstant();
    }

    private void HideInstant()
    {
        if (group == null) return;
        group.alpha = 0f;
        group.blocksRaycasts = false;
        group.interactable = false;
    }

    private void Remember(Transform t)
    {
        if (t != null && !_baseScale.ContainsKey(t)) _baseScale[t] = t.localScale;
    }

    private Vector3 Base(Transform t) => t != null && _baseScale.TryGetValue(t, out var s) ? s : Vector3.one;

    /// <summary>Same pop as the lose / win panels: 0 -> 1.02 -> 0.98 -> 1 (times the editor scale).</summary>
    private Sequence Pop(Transform target)
    {
        var s = Base(target);
        return DOTween.Sequence()
            .Append(target.DOScale(s * 1.02f, 0.25f).SetEase(Ease.OutQuad))
            .Append(target.DOScale(s * 0.98f, 0.1167f).SetEase(Ease.InOutSine))
            .Append(target.DOScale(s, 0.1333f).SetEase(Ease.InOutSine));
    }

    [ContextMenu("Reset seen features")]
    private void ResetSeen()
    {
        PlayerPrefs.DeleteKey(hiddenNuts.prefsKey);
        PlayerPrefs.DeleteKey(locks.prefsKey);
    }
}
