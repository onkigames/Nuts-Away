using System;
using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Win screen, same flow as Bouncy Breaker's WinPanel:
/// dim fades in -> panel pops (0 -> 1.02 -> 0.98 -> 1) -> buttons pop one after another -> "Completed!" letters
/// animation (BBreaker_Completed) -> reward coins pulse. Claim: the next level loads (no outro scale; coin fly is
/// optional and off for now). x2 Claim does the same with double coins (after a rewarded ad
/// when <see cref="ShowRewarded"/> is set; without an ad SDK it grants straight away).
/// Hierarchy (built by Nuts Away / UI: Build Win Panel): Win/Dim, Win/Panel/{Title, Reward/Amount, Next, DoubleReward}.
/// </summary>
public class WinPanel : BaseUIPanel
{
    /// <summary>Hook for an ad SDK: show a rewarded ad, call back with success. Return false if no ad is ready.</summary>
    public static Func<Action<bool>, bool> ShowRewarded;

    [SerializeField] private Button nextButton;
    [SerializeField] private Button doubleButton;
    [SerializeField] private Image dim;
    [SerializeField] private RectTransform panel;
    [SerializeField] private Animator titleAnimator;
    [SerializeField] private RectTransform coinSource;
    [SerializeField] private Image amountImage;
    [SerializeField] private TMP_Text nextLabel;
    [SerializeField] private RectTransform coinTarget;

    [Header("Rewards (Regular / Hard / Super Hard)")]
    [SerializeField] private int[] rewards = { 15, 30, 75 };
    [SerializeField] private Sprite[] rewardSprites = new Sprite[3];
    [SerializeField] private Sprite coinSprite;

    [Header("Timing")]
    [Tooltip("Wait after the win so the last nut and the falling pipes can finish")]
    [SerializeField] private float openDelay = 0.9f;
    [SerializeField] private float dimAlpha = 0.99f;
    [SerializeField] private float panelDelay = 0.35f;
    [SerializeField] private float titleDelay = 0.6f;
    [SerializeField] private float rewardShrinkDuration = 0.24f;
    [Tooltip("Coins fly from the reward to the level bar when claiming (off for now)")]
    [SerializeField] private bool flyCoinsOnClaim = false;
    [SerializeField] private int flyCoins = 8;
    [SerializeField] private float flyDuration = 0.55f;
    [SerializeField] private float leaveDelay = 0.2f;

    private bool _opened, _claimed, _rewardPending;
    private int _reward;
    private Sequence _intro, _idle;
    private CanvasGroup _panelGroup;
    private readonly List<GameObject> _flying = new List<GameObject>();

    private void Awake()
    {
        AutoBind();
        if (nextButton != null) nextButton.onClick.AddListener(Claim);
        if (doubleButton != null) doubleButton.onClick.AddListener(DoubleClaim);
        if (doubleButton != null && !GameConfig.DoubleRewardEnabled)
        {
            doubleButton.gameObject.SetActive(false);   // off for now
            CenterNext();
        }
        Hide();
    }

    public override void OnDestroy()
    {
        base.OnDestroy();
        if (nextButton != null) nextButton.onClick.RemoveListener(Claim);
        if (doubleButton != null) doubleButton.onClick.RemoveListener(DoubleClaim);
        DOTween.Kill(this);
        _intro?.Kill();
        _idle?.Kill();
    }

    /// <summary>x2 hidden: the level button alone, centred horizontally (same height).</summary>
    private void CenterNext()
    {
        if (nextButton == null) return;
        var rt = (RectTransform)nextButton.transform;
        var parent = rt.parent as RectTransform;
        if (parent == null) return;
        float y = rt.anchoredPosition.y;
        Vector2 size = rt.rect.size;
        rt.anchorMin = new Vector2(0.5f, rt.anchorMin.y);
        rt.anchorMax = new Vector2(0.5f, rt.anchorMax.y);
        rt.pivot = new Vector2(0.5f, rt.pivot.y);
        rt.sizeDelta = new Vector2(size.x, rt.sizeDelta.y);
        rt.anchoredPosition = new Vector2(0f, y);
    }

    /// <summary>Fills empty references by object name (so the panel keeps working if the hierarchy is moved).</summary>
    public void AutoBind()
    {
        var root = MainGroup != null ? MainGroup.transform : transform;
        if (panel == null) panel = Find(root, "Panel") as RectTransform;
        if (panel != null && _panelGroup == null) _panelGroup = panel.GetComponent<CanvasGroup>();
        if (dim == null) { var t = Find(root, "Dim"); if (t != null) dim = t.GetComponent<Image>(); }
        if (titleAnimator == null) { var t = Find(root, "Title"); if (t != null) titleAnimator = t.GetComponentInChildren<Animator>(true); }
        if (coinSource == null) coinSource = Find(root, "Reward") as RectTransform;
        if (amountImage == null) { var t = Find(root, "Amount"); if (t != null) amountImage = t.GetComponent<Image>(); }
        if (nextButton == null) { var t = Find(root, "Next"); if (t != null) nextButton = t.GetComponent<Button>(); }
        if (doubleButton == null) { var t = Find(root, "DoubleReward"); if (t != null) doubleButton = t.GetComponent<Button>(); }
        if (nextLabel == null && nextButton != null) nextLabel = nextButton.GetComponentInChildren<TMP_Text>(true);
        if (coinTarget == null)
        {
            var canvas = root.GetComponentInParent<Canvas>();
            if (canvas != null) coinTarget = Find(canvas.rootCanvas.transform, "Level Bar") as RectTransform;
        }
        if (coinSprite == null && coinSource != null)
        {
            var img = coinSource.GetComponent<Image>();
            if (img != null) coinSprite = img.sprite;
        }
    }

    private static Transform Find(Transform root, string name)
    {
        if (root == null) return null;
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
            if (t.name == name) return t;
        return null;
    }

    private CanvasGroup MainGroup => MainCanvasGroup;

    private void Hide()
    {
        var group = MainGroup;
        if (group != null) { group.alpha = 0f; group.blocksRaycasts = false; group.interactable = false; }
    }

   

    public override void Open()
    {
        if (_opened) return;
        _opened = true;
        _reward = RewardFor(CurrentDifficulty());
        DOVirtual.DelayedCall(Mathf.Max(0f, openDelay), Present, true).SetTarget(this).SetLink(gameObject);
    }

    private void Present()
    {
        base.Open();
        RefreshOffers();
        PlayIntro();
    }

    private static LevelDifficulty CurrentDifficulty()
    {
        var loader = NutsAwayLevelLoader.Instance;
        return NutsAwayUI.Parse(loader != null && loader.CurrentLevel != null ? loader.CurrentLevel.difficulty : null);
    }

    private int RewardFor(LevelDifficulty d)
    {
        int i = (int)d;
        if (rewards != null && rewards.Length > 0) return rewards[Mathf.Clamp(i, 0, rewards.Length - 1)];
        return 15;
    }

    private void RefreshOffers()
    {
        int i = (int)CurrentDifficulty();
        if (amountImage != null && rewardSprites != null && rewardSprites.Length > 0)
        {
            var s = rewardSprites[Mathf.Clamp(i, 0, rewardSprites.Length - 1)];
            if (s != null) amountImage.sprite = s;
        }
        if (nextLabel != null) nextLabel.text = "Level " + (Data.Level + 1);
        bool interactable = !_claimed && !_rewardPending;
        if (nextButton != null) nextButton.interactable = interactable;
        if (doubleButton != null) doubleButton.interactable = interactable;
    }

    private void PlayIntro()
    {
        _intro?.Kill();
        if (_panelGroup != null) _panelGroup.interactable = false;

        // dim: transparent -> dimAlpha (Bouncy Breaker "Win Panel Intro")
        if (dim != null)
        {
            var c = dim.color;
            dim.color = new Color(c.r, c.g, c.b, 0f);
        }
        if (panel != null) panel.localScale = Vector3.zero;
        var buttons = new List<RectTransform>();
        if (nextButton != null) buttons.Add((RectTransform)nextButton.transform);
        if (doubleButton != null && doubleButton.gameObject.activeSelf) buttons.Add((RectTransform)doubleButton.transform);
        foreach (var b in buttons) b.localScale = Vector3.zero;

        if (titleAnimator != null)
        {
            // hold the letters on their first frame until the panel has popped in
            titleAnimator.updateMode = AnimatorUpdateMode.UnscaledTime;
            titleAnimator.speed = 0f;
            titleAnimator.Rebind();
            titleAnimator.Update(0f);
        }
        if (coinSource != null) coinSource.localScale = Vector3.one;

        _intro = DOTween.Sequence().SetUpdate(true).SetTarget(this).SetLink(gameObject);
        if (dim != null) _intro.Insert(0.08f, dim.DOFade(dimAlpha, 0.25f).SetEase(Ease.Linear));
        float t = Mathf.Max(0f, panelDelay);
        if (panel != null) _intro.Insert(t, Pop(panel));   // "Open" trigger in BB: 0 -> 1.02 -> 0.98 -> 1 in 0.5 s
        for (int i = 0; i < buttons.Count; i++)
            _intro.Insert(t + 0.25f + i * 0.12f, Pop(buttons[i]));
        _intro.InsertCallback(t + 0.5f, () => { if (_panelGroup != null) _panelGroup.interactable = true; });
        _intro.InsertCallback(t + titleDelay, () =>
        {
            if (titleAnimator == null) return;
            titleAnimator.speed = 1f;
            titleAnimator.Rebind();
            titleAnimator.Update(0f);
        });
        _intro.InsertCallback(t + 0.5f, StartIdle);
    }

    private static Sequence Pop(Transform target)
    {
        return DOTween.Sequence()
            .Append(target.DOScale(1.02f, 0.25f).SetEase(Ease.OutQuad))
            .Append(target.DOScale(0.98f, 0.1167f).SetEase(Ease.InOutSine))
            .Append(target.DOScale(1f, 0.1333f).SetEase(Ease.InOutSine));
    }

    /// <summary>Reward pulse (Bouncy Breaker UIIdleLoops: 1.04, 0.9 s yoyo).</summary>
    private void StartIdle()
    {
        _idle?.Kill();
        if (coinSource == null || _claimed) return;
        _idle = DOTween.Sequence().SetUpdate(true).SetTarget(this).SetLink(gameObject)
            .Append(coinSource.DOScale(1.04f, 0.9f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo));
    }

    // ------------------------------------------------------------------ claim / leave

    /// <summary>Level button: take the reward and go to the next level.</summary>
    public void Claim()
    {
        if (!_opened || _claimed || _rewardPending) return;
        ClaimAndLeave(1);
    }

    /// <summary>x2 Claim: rewarded ad (if a hook is set), then double reward.</summary>
    public void DoubleClaim()
    {
        if (!_opened || _claimed || _rewardPending) return;
        if (ShowRewarded == null) { ClaimAndLeave(2); return; }   // no ad SDK yet: grant directly
        _rewardPending = true;
        RefreshOffers();
        bool shown = ShowRewarded(success =>
        {
            if (this == null || !_rewardPending) return;
            _rewardPending = false;
            if (success) ClaimAndLeave(2);
            else RefreshOffers();
        });
        if (!shown) { _rewardPending = false; RefreshOffers(); }
    }

    private void ClaimAndLeave(int multiplier)
    {
        if (_claimed) return;
        _claimed = true;
        Data.AddCoins(_reward * multiplier);
        RefreshOffers();
        _idle?.Kill();

        var seq = DOTween.Sequence().SetUpdate(true).SetTarget(this).SetLink(gameObject);
        if (flyCoinsOnClaim) seq.Insert(0f, FlyCoins(multiplier));   // off for now
        seq.AppendInterval(Mathf.Max(0.01f, leaveDelay));
        seq.OnComplete(Leave);
    }

    /// <summary>Coins burst out of the reward and fly to the level bar (Bouncy Breaker: coins to the coin holder).</summary>
    private Sequence FlyCoins(int multiplier)
    {
        var seq = DOTween.Sequence();
        if (coinSource == null || coinSprite == null) return seq;
        var canvas = coinSource.GetComponentInParent<Canvas>();
        if (canvas == null) return seq;
        var layer = (RectTransform)canvas.rootCanvas.transform;
        Vector3 from = coinSource.position;
        Vector3 to = coinTarget != null ? coinTarget.position : layer.TransformPoint(new Vector3(0f, layer.rect.yMax - 200f, 0f));
        int count = Mathf.Max(1, flyCoins * multiplier);
        float size = Mathf.Max(60f, coinSource.rect.width * 0.28f);
        for (int i = 0; i < count; i++)
        {
            var go = new GameObject("Fly Coin", typeof(RectTransform), typeof(Image));
            _flying.Add(go);
            var rt = (RectTransform)go.transform;
            rt.SetParent(layer, false);
            rt.SetAsLastSibling();
            rt.sizeDelta = new Vector2(size, size);
            rt.position = from;
            rt.localScale = Vector3.zero;
            var img = go.GetComponent<Image>();
            img.sprite = coinSprite;
            img.preserveAspect = true;
            img.raycastTarget = false;
            Vector2 burst = UnityEngine.Random.insideUnitCircle * coinSource.rect.width * 0.45f;
            Vector3 mid = from + layer.TransformVector(new Vector3(burst.x, burst.y, 0f));
            float delay = i * 0.035f;
            seq.Insert(delay, rt.DOScale(1f, 0.18f).SetEase(Ease.OutBack));
            seq.Insert(delay, rt.DOMove(mid, 0.22f).SetEase(Ease.OutQuad));
            seq.Insert(delay + 0.24f, rt.DOMove(to, flyDuration).SetEase(Ease.InCubic));
            seq.Insert(delay + 0.24f + flyDuration * 0.7f, rt.DOScale(0.4f, flyDuration * 0.3f));
            seq.InsertCallback(delay + 0.24f + flyDuration, () =>
            {
                if (go != null) Destroy(go);
                if (coinTarget != null)
                {
                    coinTarget.DOKill(true);
                    coinTarget.DOPunchScale(Vector3.one * 0.08f, 0.15f, 1, 0.5f).SetUpdate(true);
                }
            });
        }
        return seq;
    }

    private void Leave()
    {
        foreach (var go in _flying) if (go != null) Destroy(go);
        _flying.Clear();
        if (NutsAwayLevelLoader.Instance != null) NutsAwayLevelLoader.Instance.Next();
    }
}
