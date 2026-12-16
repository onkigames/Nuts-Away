using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering.Universal;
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
    [SerializeField] private Animator reviveTitleAnimator;
    [Tooltip("Slot icon / +1 / 'Add a new slot' text of the offer (pop in with the art)")]
    [SerializeField] private RectTransform reviveArt;
    [Tooltip("Shows the real extra slots (with their nuts) over the dim on the offer")]
    [SerializeField] private RawImage slotsView;
    [SerializeField] private RectTransform heart;
    [Tooltip("Glow behind the heart on the failed view (pops in together with the heart)")]
    [SerializeField] private Transform heartGlow;
    private Vector3 _heartGlowScale = Vector3.one;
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
    [SerializeField] private float dimAlpha = 0.99f;
    [Tooltip("Dim on the Out Of Space offer (the board shows through a little, the slots are drawn on top)")]
    [SerializeField] private float reviveDimAlpha = 0.99f;
    [Tooltip("Unused layer the slots are moved to while they are drawn over the dim")]
    [SerializeField] private int slotsLayer = 30;

    private bool _opened, _busy, _failed;
    private Sequence _anim;

    private void Awake()
    {
        AutoBind();
        RememberBaseScales();
        AnchorCloseTopRight();
        if (restartButton != null) restartButton.onClick.AddListener(Restart);
        if (playOnButton != null) playOnButton.onClick.AddListener(PlayOn);
        if (closeButton != null) closeButton.onClick.AddListener(CloseClicked);
        if (plusButton != null) plusButton.onClick.AddListener(Plus);
        if (plusButton != null && !GameConfig.CoinAddEnabled) plusButton.gameObject.SetActive(false);   // off for now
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
        ShowSlotsOverDim(false);
        if (_slotCam != null) Destroy(_slotCam.gameObject);
        if (_slotRt != null) { _slotRt.Release(); Destroy(_slotRt); }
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
        if (heartGlow == null && failedView != null) heartGlow = Find(failedView, "UIParticle_LooseGlow");
        if (heartGlow != null && heartGlow.localScale != Vector3.zero) _heartGlowScale = heartGlow.localScale;
        if (coinBar == null) coinBar = Find(root, "Coin Bar") as RectTransform;
        if (reviveTitle == null && reviveView != null) reviveTitle = Find(reviveView, "Title") as RectTransform;
        if (failedTitle == null && failedView != null) failedTitle = Find(failedView, "Title") as RectTransform;
        if (failedTitleAnimator == null && failedTitle != null) failedTitleAnimator = failedTitle.GetComponentInChildren<Animator>(true);
        if (reviveTitleAnimator == null && reviveTitle != null) reviveTitleAnimator = reviveTitle.GetComponentInChildren<Animator>(true);
        if (reviveArt == null && reviveView != null) reviveArt = Find(reviveView, "Slot Offer") as RectTransform;
        if (slotsView == null) { var t = Find(root, "Slots View"); if (t != null) slotsView = t.GetComponent<RawImage>(); }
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
        AnalyticsEventsManager.OnLosePanelShown(offer: !failed);   // level_failstate / level_fail as the panel shows
        _failed = failed;
        _anim?.Kill();
        if (reviveView != null) reviveView.gameObject.SetActive(!failed);
        if (failedView != null) failedView.gameObject.SetActive(failed);
        RefreshTexts();

        var title = failed ? failedTitle : reviveTitle;
        var art = failed ? heart : reviveArt;
        var titleAnimator = failed ? failedTitleAnimator : reviveTitleAnimator;
        ShowSlotsOverDim(!failed);
        var button = failed ? (restartButton != null ? restartButton.transform : null) : (playOnButton != null ? playOnButton.transform : null);
        var close = closeButton != null ? closeButton.transform : null;

        if (withDim && dim != null) { var c = dim.color; dim.color = new Color(c.r, c.g, c.b, 0f); }
        foreach (var t in new[] { title, art, button, close, coinBar })
            if (t != null) t.localScale = Vector3.zero;
        var glow = failed ? heartGlow : null;
        if (glow != null) { glow.DOKill(); glow.localScale = Vector3.zero; }
        if (titleAnimator != null)
        {
            titleAnimator.updateMode = AnimatorUpdateMode.UnscaledTime;
            titleAnimator.speed = 0f;
            titleAnimator.Rebind();
            titleAnimator.Update(0f);
        }

        _anim = DOTween.Sequence().SetUpdate(true).SetTarget(this).SetLink(gameObject);
        // Offer: the dim is drawn by the Slots View with holes where the slots are, so the real (post-processed)
        // slots show through it with their true colours. Failed: the plain dim.
        bool holes = !failed && _slotsShown && slotsView != null && slotsView.material == HoleMaterial && HoleMaterial != null;
        float targetDim = failed ? dimAlpha : (holes ? 0f : reviveDimAlpha);
        if (dim != null)
        {
            if (withDim) _anim.Insert(0f, dim.DOFade(targetDim, 0.25f).SetEase(Ease.Linear));
            else _anim.Insert(0f, dim.DOFade(targetDim, 0.2f));
        }
        if (!failed && slotsView != null)
        {
            if (holes)
            {
                var c = dim != null ? dim.color : Color.black;
                slotsView.color = new Color(c.r, c.g, c.b, withDim ? 0f : dimAlpha);
                _anim.Insert(0f, slotsView.DOFade(reviveDimAlpha, 0.25f).SetEase(Ease.Linear));
            }
            else
            {
                slotsView.color = new Color(1f, 1f, 1f, 0f);
                _anim.Insert(0.1f, slotsView.DOFade(1f, 0.25f));
            }
        }
        if (title != null) _anim.Insert(0.166f, Pop(title));
        if (titleAnimator != null)
            _anim.InsertCallback(0.166f, () =>
            {
                titleAnimator.speed = 1f;
                titleAnimator.Rebind();
                titleAnimator.Update(0f);
            });
        if (art != null) _anim.Insert(0.25f, Pop(art));
        if (glow != null) _anim.Insert(0.25f, Pop(glow, _heartGlowScale));   // grows with the heart
        if (!failed && coinBar != null) _anim.Insert(0.25f, Pop(coinBar));
        if (button != null) _anim.Insert(0.333f, Pop(button));
        if (close != null) _anim.Insert(0.5f, Pop(close));
    }

    /// <summary>Bouncy Breaker panel pop: 0 -> 1.02 -> 0.98 -> 1 in 0.5 s.</summary>
    private Sequence Pop(Transform target) => Pop(target, BaseScale(target));

    private static Sequence Pop(Transform target, Vector3 scale)
    {
        return DOTween.Sequence()
            .Append(target.DOScale(scale * 1.02f, 0.25f).SetEase(Ease.OutQuad))
            .Append(target.DOScale(scale * 0.98f, 0.1167f).SetEase(Ease.InOutSine))
            .Append(target.DOScale(scale, 0.1333f).SetEase(Ease.InOutSine));
    }

    private void RefreshTexts()
    {
        if (coinText != null) coinText.text = Data.Coins.ToString();
        if (priceText != null) priceText.text = revivePrice.ToString();
    }

    // ------------------------------------------------------------------ layout (any screen aspect)

    private readonly Dictionary<Transform, Vector3> _baseScale = new Dictionary<Transform, Vector3>();

    /// <summary>Scales set in the editor (e.g. Close at 0.73) are what the pop animates to, not 1.</summary>
    private void RememberBaseScales()
    {
        var items = new Transform[]
        {
            reviveTitle, failedTitle, reviveArt, heart, coinBar,
            closeButton != null ? closeButton.transform : null,
            playOnButton != null ? playOnButton.transform : null,
            restartButton != null ? restartButton.transform : null,
        };
        foreach (var t in items)
            if (t != null && !_baseScale.ContainsKey(t))
                _baseScale[t] = t.localScale == Vector3.zero ? Vector3.one : t.localScale;
        if (reviveTitle != null) _baseScale[reviveTitle] = Vector3.one;   // "Out Of Space!" always at full size
    }

    private Vector3 BaseScale(Transform t) => t != null && _baseScale.TryGetValue(t, out var s) ? s : Vector3.one;

    /// <summary>
    /// Close was anchored to the top centre with an x offset, so on wide screens (iPad) it ended up mid-screen.
    /// Re-anchor it to the top-right corner, keeping the same spot on the reference phone.
    /// </summary>
    private void AnchorCloseTopRight()
    {
        if (closeButton == null) return;
        var rt = (RectTransform)closeButton.transform;
        if (rt.anchorMin.x > 0.99f && rt.anchorMax.x > 0.99f) return;   // already right-anchored
        var scaler = GetComponentInParent<CanvasScaler>();
        float refW = scaler != null ? scaler.referenceResolution.x : 1125f;
        // x measured from the right edge on the reference layout
        float fromCenter = rt.anchoredPosition.x + (rt.anchorMin.x - 0.5f) * refW;
        float x = fromCenter - refW * 0.5f;
        rt.anchorMin = new Vector2(1f, rt.anchorMin.y);
        rt.anchorMax = new Vector2(1f, rt.anchorMax.y);
        rt.anchoredPosition = new Vector2(x, rt.anchoredPosition.y);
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
            ShowSlotsOverDim(false);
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
        ShowSlotsOverDim(false);
        if (NutsAwayLevelLoader.Instance != null) NutsAwayLevelLoader.Instance.Reload();
    }

    // ------------------------------------------------------------------ slots over the dim

    private Camera _slotCam;
    private static Material _holeMaterial;
    private static Material HoleMaterial
    {
        get
        {
            if (_holeMaterial == null)
            {
                var shader = Shader.Find("NutsAway/UI/Dim With Hole");
                if (shader != null) _holeMaterial = new Material(shader) { name = "Dim With Hole" };
            }
            return _holeMaterial;
        }
    }
    private RenderTexture _slotRt;
    private readonly List<KeyValuePair<GameObject, int>> _slotLayers = new List<KeyValuePair<GameObject, int>>();
    private bool _slotsShown;

    /// <summary>
    /// The full extra slots are drawn on top of the dim: a second camera renders only them (moved to an unused
    /// layer) into a texture that a RawImage above the dim shows. Same view as the main camera, so they sit
    /// exactly where they are on the board.
    /// </summary>
    private void ShowSlotsOverDim(bool show)
    {
        if (!show)
        {
            if (!_slotsShown) return;
            _slotsShown = false;
            foreach (var kv in _slotLayers) if (kv.Key != null) kv.Key.layer = kv.Value;
            _slotLayers.Clear();
            if (_slotCam != null) _slotCam.enabled = false;
            if (slotsView != null) slotsView.gameObject.SetActive(false);
            return;
        }
        var game = NutsAwayGame.Instance;
        var main = Camera.main;
        if (slotsView == null || game == null || main == null) return;
        if (!_slotsShown)
        {
            _slotLayers.Clear();
            foreach (var slot in game.ExtraSlots)
            {
                if (slot == null) continue;
                foreach (var t in slot.GetComponentsInChildren<Transform>(true))
                {
                    if (IsFakeShadow(t, slot.transform)) continue;   // ExtraSlot_Shadow: keep it under the dim, out of the mask
                    _slotLayers.Add(new KeyValuePair<GameObject, int>(t.gameObject, t.gameObject.layer));
                    t.gameObject.layer = slotsLayer;
                }
            }
        }
        _slotsShown = true;

        int w = Mathf.Max(1, Screen.width), h = Mathf.Max(1, Screen.height);
        if (_slotRt == null || _slotRt.width != w || _slotRt.height != h)
        {
            if (_slotRt != null) { _slotRt.Release(); Destroy(_slotRt); }
            _slotRt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { name = "Slots Over UI", antiAliasing = Mathf.Max(1, QualitySettings.antiAliasing) };
        }
        if (_slotCam == null)
        {
            var go = new GameObject("[Slots Over UI Camera]");
            _slotCam = go.AddComponent<Camera>();
            var data = go.AddComponent<UniversalAdditionalCameraData>();
            data.renderType = CameraRenderType.Base;
            data.renderPostProcessing = false;
            data.renderShadows = false;
        }
        SyncSlotCamera(main);
        _slotCam.enabled = true;
        slotsView.texture = _slotRt;
        // texture alpha = slot silhouettes -> holes in the dim (falls back to drawing the slots if the shader is missing)
        slotsView.material = HoleMaterial;
        slotsView.raycastTarget = false;
        slotsView.gameObject.SetActive(true);
    }

    /// <summary>Fake shadow objects (name contains "shadow", or anything under one) are not lifted over the dim.</summary>
    private static bool IsFakeShadow(Transform t, Transform slotRoot)
    {
        for (var p = t; p != null; p = p.parent)
        {
            if (p.name.IndexOf("shadow", System.StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (p == slotRoot) break;
        }
        return false;
    }

    private void SyncSlotCamera(Camera main)
    {
        _slotCam.CopyFrom(main);
        _slotCam.cullingMask = 1 << slotsLayer;
        _slotCam.clearFlags = CameraClearFlags.SolidColor;
        _slotCam.backgroundColor = new Color(0f, 0f, 0f, 0f);
        _slotCam.targetTexture = _slotRt;
        _slotCam.depth = main.depth - 1f;
    }

    private void LateUpdate()
    {
        // the board camera can zoom / move: keep the slot camera on the same view
        if (_slotsShown && _slotCam != null && Camera.main != null) SyncSlotCamera(Camera.main);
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
