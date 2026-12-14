using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Lose screen with the Bouncy Breaker / Bounce Pop revive flow (LosePanel + RevivePanel + ReviveFlowUI):
/// 1. Offer ("Out Of Space!"): Play On for coins adds a temporary slot and the level goes on. X skips the offer.
/// 2. Failed ("Level Failed!" letters, broken heart): Try Again (or X) restarts the level.
/// No offer when the level was lost for another reason (no moves left) or the revives are used up.
/// Entrance timings = Bouncy Breaker "LosePanel" clip: dim 0-0.25 s, title 0.17 s, art 0.25 s, button 0.33 s, X 0.5 s.
/// Hierarchy (built by Nuts Away / UI: Build Lose Panel): Lose/Dim, Lose/Panel/{Revive, Failed, Close}.
/// </summary>
public class LosePanel : BaseUIPanel
{
    [SerializeField] private Button restartButton;   // Try Again
    [SerializeField] private Button playOnButton;
    [SerializeField] private Button closeButton;
    [SerializeField] private Button plusButton;
    [SerializeField] private Image dim;
    [SerializeField] private RectTransform reviveView;
    [SerializeField] private RectTransform failedView;
    [SerializeField] private RectTransform reviveTitle;
    [SerializeField] private RectTransform failedTitle;
    [SerializeField] private Animator failedTitleAnimator;
    [SerializeField] private RectTransform heart;
    [SerializeField] private RectTransform coinBar;
    [SerializeField] private TMP_Text coinText;
    [SerializeField] private TMP_Text priceText;

    [Header("Revive")]
    [SerializeField] private int revivePrice = 800;
    [Tooltip("Editor / development builds: the + on the coin bar adds this many coins (no shop yet)")]
    [SerializeField] private int debugCoinGift = 1000;

    [Header("Timing")]
    [Tooltip("Wait after the lose so the last nut can land")]
    [SerializeField] private float openDelay = 0.4f;
    [SerializeField] private float dimAlpha = 0.97f;

    private bool _opened, _busy, _failed;
    private Sequence _anim;

    private void Awake()
    {
        AutoBind();
        if (restartButton != null) restartButton.onClick.AddListener(Restart);
        if (playOnButton != null) playOnButton.onClick.AddListener(PlayOn);
        if (closeButton != null) closeButton.onClick.AddListener(CloseClicked);
        if (plusButton != null) plusButton.onClick.AddListener(Plus);
        Hide();
    }

    public override void OnDestroy()
    {
        base.OnDestroy();
        if (restartButton != null) restartButton.onClick.RemoveListener(Restart);
        if (playOnButton != null) playOnButton.onClick.RemoveListener(PlayOn);
        if (closeButton != null) closeButton.onClick.RemoveListener(CloseClicked);
        if (plusButton != null) plusButton.onClick.RemoveListener(Plus);
        DOTween.Kill(this);
        _anim?.Kill();
    }

    /// <summary>Fills empty references by object name (so the panel keeps working if the hierarchy is moved).</summary>
    public void AutoBind()
    {
        var root = MainCanvasGroup != null ? MainCanvasGroup.transform : transform;
        if (dim == null) { var t = Find(root, "Dim"); if (t != null) dim = t.GetComponent<Image>(); }
        if (reviveView == null) reviveView = Find(root, "Revive") as RectTransform;
        if (failedView == null) failedView = Find(root, "Failed") as RectTransform;
        if (restartButton == null) { var t = Find(root, "Try Again"); if (t != null) restartButton = t.GetComponent<Button>(); }
        if (playOnButton == null) { var t = Find(root, "Play On"); if (t != null) playOnButton = t.GetComponent<Button>(); }
        if (closeButton == null) { var t = Find(root, "Close"); if (t != null) closeButton = t.GetComponent<Button>(); }
        if (plusButton == null) { var t = Find(root, "Plus"); if (t != null) plusButton = t.GetComponent<Button>(); }
        if (heart == null) heart = Find(root, "Heart") as RectTransform;
        if (coinBar == null) coinBar = Find(root, "Coin Bar") as RectTransform;
        if (reviveTitle == null && reviveView != null) reviveTitle = Find(reviveView, "Title") as RectTransform;
        if (failedTitle == null && failedView != null) failedTitle = Find(failedView, "Title") as RectTransform;
        if (failedTitleAnimator == null && failedTitle != null) failedTitleAnimator = failedTitle.GetComponentInChildren<Animator>(true);
        if (coinText == null && coinBar != null) { var t = Find(coinBar, "Amount"); if (t != null) coinText = t.GetComponent<TMP_Text>(); }
        if (priceText == null && playOnButton != null) { var t = Find(playOnButton.transform, "Price"); if (t != null) priceText = t.GetComponent<TMP_Text>(); }
    }

    private static Transform Find(Transform root, string name)
    {
        if (root == null) return null;
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
            if (t.name == name) return t;
        return null;
    }

    private void Hide()
    {
        var group = MainCanvasGroup;
        if (group != null) { group.alpha = 0f; group.blocksRaycasts = false; group.interactable = false; }
    }

    // ------------------------------------------------------------------ open

    public override void Open()
    {
        if (_opened) return;
        _opened = true;
        _busy = false;
        DOVirtual.DelayedCall(Mathf.Max(0f, openDelay), () =>
        {
            base.Open();
            var game = NutsAwayGame.Instance;
            bool offer = game != null && game.CanRevive;
            ShowStage(failed: !offer, withDim: true);
        }, true).SetTarget(this).SetLink(gameObject);
    }

    private void ShowStage(bool failed, bool withDim)
    {
        NutsAwaySfx.Play(NutsAwaySfx.Sfx.Lose);
        _failed = failed;
        _anim?.Kill();
        if (reviveView != null) reviveView.gameObject.SetActive(!failed);
        if (failedView != null) failedView.gameObject.SetActive(failed);
        RefreshTexts();

        var title = failed ? failedTitle : reviveTitle;
        var art = failed ? heart : null;
        var button = failed ? (restartButton != null ? restartButton.transform : null) : (playOnButton != null ? playOnButton.transform : null);
        var close = closeButton != null ? closeButton.transform : null;

        if (withDim && dim != null) { var c = dim.color; dim.color = new Color(c.r, c.g, c.b, 0f); }
        foreach (var t in new[] { title, art, button, close, coinBar })
            if (t != null) t.localScale = Vector3.zero;
        if (failed && failedTitleAnimator != null)
        {
            failedTitleAnimator.updateMode = AnimatorUpdateMode.UnscaledTime;
            failedTitleAnimator.speed = 0f;
            failedTitleAnimator.Rebind();
            failedTitleAnimator.Update(0f);
        }

        _anim = DOTween.Sequence().SetUpdate(true).SetTarget(this).SetLink(gameObject);
        if (withDim && dim != null) _anim.Insert(0f, dim.DOFade(dimAlpha, 0.25f).SetEase(Ease.Linear));
        if (title != null) _anim.Insert(0.166f, Pop(title));
        if (failed && failedTitleAnimator != null)
            _anim.InsertCallback(0.166f, () =>
            {
                failedTitleAnimator.speed = 1f;
                failedTitleAnimator.Rebind();
                failedTitleAnimator.Update(0f);
            });
        if (art != null) _anim.Insert(0.25f, Pop(art));
        if (!failed && coinBar != null) _anim.Insert(0.25f, Pop(coinBar));
        if (button != null) _anim.Insert(0.333f, Pop(button));
        if (close != null) _anim.Insert(0.5f, Pop(close));
    }

    /// <summary>Bouncy Breaker panel pop: 0 -> 1.02 -> 0.98 -> 1 in 0.5 s.</summary>
    private static Sequence Pop(Transform target)
    {
        return DOTween.Sequence()
            .Append(target.DOScale(1.02f, 0.25f).SetEase(Ease.OutQuad))
            .Append(target.DOScale(0.98f, 0.1167f).SetEase(Ease.InOutSine))
            .Append(target.DOScale(1f, 0.1333f).SetEase(Ease.InOutSine));
    }

    private void RefreshTexts()
    {
        if (coinText != null) coinText.text = Data.Coins.ToString();
        if (priceText != null) priceText.text = revivePrice.ToString();
    }

    // ------------------------------------------------------------------ buttons

    private void PlayOn()
    {
        if (_busy || _failed) return;
        var game = NutsAwayGame.Instance;
        if (game == null || !game.CanRevive) { ShowStage(failed: true, withDim: false); return; }
        if (Data.Coins < revivePrice)
        {
            // not enough coins (no shop yet): shake the price and the coin bar
            if (playOnButton != null) { playOnButton.transform.DOKill(true); playOnButton.transform.DOShakePosition(0.35f, new Vector3(18f, 0f, 0f), 14, 0f).SetUpdate(true); }
            if (coinBar != null) { coinBar.DOKill(true); coinBar.DOPunchScale(Vector3.one * 0.12f, 0.3f, 6, 0.6f).SetUpdate(true); }
            return;
        }
        _busy = true;
        Data.AddCoins(-revivePrice);
        RefreshTexts();
        _anim?.Kill();
        var group = MainCanvasGroup;
        var seq = DOTween.Sequence().SetUpdate(true).SetTarget(this).SetLink(gameObject);
        if (group != null) seq.Append(group.DOFade(0f, 0.2f));
        seq.OnComplete(() =>
        {
            base.Close();
            _opened = false;
            _busy = false;
            game.Revive();
        });
    }

    private void CloseClicked()
    {
        if (_busy) return;
        if (!_failed) { ShowStage(failed: true, withDim: false); return; }   // skip the offer
        Restart();   // no home screen yet: X on the failed view restarts too
    }

    private void Restart()
    {
        if (_busy) return;
        _busy = true;
        if (NutsAwayLevelLoader.Instance != null) NutsAwayLevelLoader.Instance.Reload();
    }

    private void Plus()
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        Data.AddCoins(debugCoinGift);
        RefreshTexts();
        if (coinText != null) { coinText.transform.DOKill(true); coinText.transform.DOPunchScale(Vector3.one * 0.2f, 0.25f, 6, 0.6f).SetUpdate(true); }
#endif
    }
}
