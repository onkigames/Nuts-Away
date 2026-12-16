using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

/// <summary>
/// Hand hints. Lives in the scene (Canvas/Tutorial, built by Nuts Away / UI: Build Tutorial), so everything
/// can be edited by hand: hand size / sprites, dim colour, timings, levels.
/// Tutorial level, first nut only: the screen dims except the exact shape of that nut (same mask as the
/// Out Of Space slots: a camera renders only that nut, its alpha cuts the hole), the hand taps on it,
/// and only that nut can be tapped. After that first tap the level continues with the idle hint.
/// Idle hint (tutorial level after the first tap, and from Idle Hint From Level): after Idle Hint Delay
/// seconds without a tap the hand shows a good nut, no dim.
/// </summary>
public class NutsAwayTutorial : MonoBehaviour
{
    [Header("Levels")]
    [SerializeField] private int tutorialLevel = 1;
    [SerializeField] private int idleHintFromLevel = 2;
    [SerializeField] private int idleHintToLevel = 3;
    [SerializeField] private float idleHintDelay = 3f;

    [Header("References")]
    [SerializeField] private RawImage dim;
    [SerializeField] private RectTransform hand;
    [SerializeField] private Image handImage;
    [SerializeField] private Sprite handUp;
    [SerializeField] private Sprite handDown;
    [SerializeField] private Image ripple;

    [Header("Hand")]
    [SerializeField] private Vector2 tipDown = new Vector2(0.068f, 0.756f);   // pressing fingertip in the images (pivot)
    [SerializeField] private float upTime = 0.75f;      // waiting above the nut
    [SerializeField] private float downTime = 0.55f;    // pressing
    [SerializeField] private float pressScale = 0.88f;   // hand scale at the bottom of the press
    [SerializeField] private float handFadeTime = 0.25f;

    [Header("Press effect")]
    [SerializeField] private float rippleTime = 0.45f;
    [SerializeField] private float rippleStartScale = 0.35f;
    [SerializeField] private float rippleEndScale = 1.25f;
    [SerializeField] private float rippleAlpha = 0.9f;

    [Header("Dim")]
    [SerializeField] private float dimAlpha = 0.75f;
    [SerializeField] private float fadeTime = 0.3f;
    [SerializeField] private int maskLayer = 29;

    private static NutsAwayTutorial _instance;

    private NutsAwayLevelLoader _loader;
    private RectTransform _canvasRect;
    private Vector3 _handScale = Vector3.one;
    private Bead _target;
    private float _phase, _noMatchTime, _lastTapTime, _dimValue;
    private bool _tutorial, _idleHints, _idleShowing, _wasDown;
    private float _rippleT = -1f;
    private float _handAlpha;
    private Vector2 _lastNut;
    private Vector3 _rippleScale = Vector3.one;

    private Camera _maskCam;
    private RenderTexture _maskRt;
    private Bead _masked;
    private readonly List<KeyValuePair<GameObject, int>> _maskedLayers = new List<KeyValuePair<GameObject, int>>();
    private static Material _holeMaterial;

    /// <summary>Tutorial level, first nut: only the highlighted nut can be tapped.</summary>
    public static bool AllowsTap(Bead bead)
    {
        if (_instance == null || !_instance._tutorial || _instance._target == null) return true;
        return bead == _instance._target;
    }

    /// <summary>Any nut tap: resets the idle hint timer; the first tutorial tap ends the dimmed step.</summary>
    public static void NotifyTap(Bead bead = null)
    {
        if (_instance == null) return;
        _instance._lastTapTime = Time.unscaledTime;
        _instance._idleShowing = false;
        if (_instance._tutorial && (bead == null || bead == _instance._target))
        {
            _instance._tutorial = false;   // spotlight done: from now on only the idle hint
            _instance._idleHints = true;
            _instance._target = null;
        }
    }

    private void Awake()
    {
        _instance = this;
        if (hand != null)
        {
            _handScale = hand.localScale == Vector3.zero ? Vector3.one : hand.localScale;
            if (handImage == null) handImage = hand.GetComponent<Image>();
        }
        // the dim must catch taps on the HUD buttons under it (it has no click handler, so nut taps still go through)
        var ownCanvas = GetComponent<Canvas>();
        if (ownCanvas != null && GetComponent<GraphicRaycaster>() == null) gameObject.AddComponent<GraphicRaycaster>();
        _canvasRect = GetComponentInParent<Canvas>() != null ? (RectTransform)GetComponentInParent<Canvas>().rootCanvas.transform : null;
        if (ripple == null && hand != null) ripple = CreateRipple();
        if (ripple != null)
        {
            _rippleScale = ripple.rectTransform.localScale == Vector3.zero ? Vector3.one : ripple.rectTransform.localScale;
            ripple.raycastTarget = false;
            ripple.gameObject.SetActive(false);
        }
        SetDim(0f);
        if (hand != null) hand.gameObject.SetActive(false);
    }

    /// <summary>Fallback when the scene has no Ripple yet (Nuts Away / UI: Build Tutorial adds it).</summary>
    private Image CreateRipple()
    {
        var sprite = Resources.Load<Sprite>("Tutorial/Tutorial_Ripple");
        if (sprite == null) return null;
        var rt = (RectTransform)new GameObject("Ripple", typeof(RectTransform)).transform;
        rt.SetParent(hand.parent, false);
        rt.SetSiblingIndex(hand.GetSiblingIndex());   // under the hand
        rt.anchorMin = rt.anchorMax = Vector2.zero;
        rt.sizeDelta = new Vector2(220f, 220f);
        var img = rt.gameObject.AddComponent<Image>();
        img.sprite = sprite;
        img.color = Color.white;
        return img;
    }

    private void OnEnable()
    {
        _loader = NutsAwayLevelLoader.Instance != null ? NutsAwayLevelLoader.Instance : FindFirstObjectByType<NutsAwayLevelLoader>();
        if (_loader != null) _loader.LevelLoaded += OnLevelLoaded;
    }

    private void OnDisable()
    {
        if (_loader != null) _loader.LevelLoaded -= OnLevelLoaded;
        Unmask();
    }

    private void OnDestroy()
    {
        Unmask();
        if (_maskRt != null) { _maskRt.Release(); Destroy(_maskRt); }
        if (_maskCam != null) Destroy(_maskCam.gameObject);
        if (_instance == this) _instance = null;
    }

    private void OnLevelLoaded(NutsAwayLevelLoader.LevelData level)
    {
        _tutorial = Data.Level == tutorialLevel;
        _idleHints = Data.Level >= idleHintFromLevel && Data.Level <= idleHintToLevel;
        _target = null;
        _phase = _noMatchTime = 0f;
        _lastTapTime = Time.unscaledTime;
        _idleShowing = false;
        _wasDown = false;
        _rippleT = -1f;
        _handAlpha = 0f;
        SetHandAlpha(0f);
        if (ripple != null) ripple.gameObject.SetActive(false);
        Unmask();
        SetDim(0f);
        if (hand != null) hand.gameObject.SetActive(false);
    }

    // ------------------------------------------------------------------ update

    private void LateUpdate()
    {
        bool spotlight = false, showHand = false;
        var game = NutsAwayGame.Instance;
        var cam = Camera.main;
        bool playing = _loader != null && game != null && cam != null && !_loader.IsLoading &&
                       game.CurrentState == NutsAwayGame.State.Playing;

        if (playing && (_tutorial || _idleHints))
        {
            if (_target == null || _target.IsExiting || !CanLeave(_target)) _target = PickTarget(game);
            if (_tutorial) showHand = spotlight = _target != null;
            else
            {
                if (!_idleShowing && _target != null && Time.unscaledTime - _lastTapTime >= idleHintDelay) _idleShowing = true;
                showHand = _idleShowing && _target != null;
            }
        }
        else _target = null;

        // dim with a hole the shape of the target nut
        if (spotlight) Mask(_target, cam);
        float goal = spotlight ? 1f : 0f;
        SetDim(Mathf.MoveTowards(_dimValue, goal, Time.unscaledDeltaTime / Mathf.Max(0.01f, fadeTime)));
        if (!spotlight && _dimValue <= 0f) Unmask();

        if (hand == null) return;
        Vector2 nut = _lastNut;
        if (showHand && !NutOnCanvas(cam, _target, out nut)) { showHand = false; nut = _lastNut; }
        if (showHand) _lastNut = nut;

        // the hand fades in / out instead of popping
        _handAlpha = Mathf.MoveTowards(_handAlpha, showHand ? 1f : 0f, Time.unscaledDeltaTime / Mathf.Max(0.01f, handFadeTime));
        SetHandAlpha(_handAlpha);
        if (_handAlpha <= 0f)
        {
            if (hand.gameObject.activeSelf) hand.gameObject.SetActive(false);
            if (ripple != null && ripple.gameObject.activeSelf) ripple.gameObject.SetActive(false);
            _phase = 0f;
            _wasDown = false;
            _rippleT = -1f;
            return;
        }
        if (!showHand)
        {
            // fading out where it was: keep the pose, no new taps
            hand.anchoredPosition = nut;
            if (!hand.gameObject.activeSelf) hand.gameObject.SetActive(true);
            UpdateRipple(nut);
            return;
        }

        // tap loop: the two images swap in place (same wrist, only the finger moves): 01 finger up -> 02 pressing.
        // The hand doesn't move; the pressing fingertip (Tip Down) sits on the nut and is the scale centre.
        _phase = (_phase + Time.unscaledDeltaTime) % (upTime + downTime);
        bool down = _phase >= upTime && handDown != null;
        if (handImage != null) handImage.sprite = down ? handDown : handUp;
        hand.pivot = tipDown;
        hand.anchorMin = hand.anchorMax = Vector2.zero;
        // tap motion: scale only (the hand stays on the nut) - squeezes in while pressing and springs back
        float press = down ? Mathf.Sin(Mathf.Clamp01((_phase - upTime) / Mathf.Max(0.01f, downTime)) * Mathf.PI) : 0f;
        hand.localScale = _handScale * Mathf.Lerp(1f, pressScale, press);
        hand.anchoredPosition = nut;

        // press effect: a ring pops out of the fingertip each time the finger goes down
        if (down && !_wasDown) _rippleT = 0f;
        _wasDown = down;
        UpdateRipple(nut);
        if (!hand.gameObject.activeSelf) hand.gameObject.SetActive(true);
    }

    private void SetHandAlpha(float a)
    {
        if (handImage == null) return;
        var c = handImage.color;
        if (!Mathf.Approximately(c.a, a)) handImage.color = new Color(c.r, c.g, c.b, a);
    }

    private void UpdateRipple(Vector2 at)
    {
        if (ripple == null) return;
        if (_rippleT < 0f) { if (ripple.gameObject.activeSelf) ripple.gameObject.SetActive(false); return; }
        _rippleT += Time.unscaledDeltaTime / Mathf.Max(0.01f, rippleTime);
        if (_rippleT >= 1f) { _rippleT = -1f; ripple.gameObject.SetActive(false); return; }
        float k = 1f - (1f - _rippleT) * (1f - _rippleT);   // ease out
        var rt = ripple.rectTransform;
        rt.anchorMin = rt.anchorMax = Vector2.zero;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = at;
        rt.localScale = _rippleScale * Mathf.Lerp(rippleStartScale, rippleEndScale, k);
        var c = ripple.color;
        ripple.color = new Color(c.r, c.g, c.b, rippleAlpha * (1f - _rippleT) * _handAlpha);
        if (!ripple.gameObject.activeSelf) ripple.gameObject.SetActive(true);
    }

    private void SetDim(float v)
    {
        _dimValue = v;
        if (dim == null) return;
        var c = dim.color;
        dim.color = new Color(c.r, c.g, c.b, dimAlpha * v);
        bool on = v > 0f;
        dim.raycastTarget = on;   // blocks restart / settings while the tutorial dim is up
        if (dim.gameObject.activeSelf != on) dim.gameObject.SetActive(on);
    }

    /// <summary>Nut centre in canvas units, from the root canvas' bottom-left (hand anchors there).</summary>
    private bool NutOnCanvas(Camera cam, Bead bead, out Vector2 pos)
    {
        pos = Vector2.zero;
        if (bead == null || _canvasRect == null) return false;
        Vector3 screen = cam.WorldToScreenPoint(bead.transform.position);
        if (screen.z <= 0f) return false;
        var parent = hand.parent as RectTransform;
        if (parent == null) return false;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, screen, null, out var local)) return false;
        pos = local - parent.rect.min;
        return true;
    }

    // ------------------------------------------------------------------ mask (Out Of Space style)

    private static Material HoleMaterial
    {
        get
        {
            if (_holeMaterial == null)
            {
                var shader = Shader.Find("NutsAway/UI/Dim With Hole");
                if (shader != null) _holeMaterial = new Material(shader) { name = "Tutorial Dim With Hole" };
            }
            return _holeMaterial;
        }
    }

    private void Mask(Bead bead, Camera main)
    {
        if (dim == null || bead == null) return;
        if (_masked != bead)
        {
            Unmask();
            _masked = bead;
            foreach (var r in bead.GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer || r is TrailRenderer) continue;
                _maskedLayers.Add(new KeyValuePair<GameObject, int>(r.gameObject, r.gameObject.layer));
                r.gameObject.layer = maskLayer;
            }
        }

        int w = Mathf.Max(1, Screen.width), h = Mathf.Max(1, Screen.height);
        if (_maskRt == null || _maskRt.width != w || _maskRt.height != h)
        {
            if (_maskRt != null) { _maskRt.Release(); Destroy(_maskRt); }
            _maskRt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { name = "Tutorial Nut Mask" };
        }
        if (_maskCam == null)
        {
            var go = new GameObject("[Tutorial Mask Camera]");
            go.transform.SetParent(transform, false);
            _maskCam = go.AddComponent<Camera>();
            var data = go.AddComponent<UniversalAdditionalCameraData>();
            data.renderType = CameraRenderType.Base;
            data.renderPostProcessing = false;
            data.renderShadows = false;
        }
        _maskCam.CopyFrom(main);
        _maskCam.cullingMask = 1 << maskLayer;
        _maskCam.clearFlags = CameraClearFlags.SolidColor;
        _maskCam.backgroundColor = new Color(0f, 0f, 0f, 0f);
        _maskCam.targetTexture = _maskRt;
        _maskCam.depth = main.depth - 1f;
        _maskCam.enabled = true;

        dim.texture = _maskRt;
        if (HoleMaterial != null) dim.material = HoleMaterial;
    }

    private void Unmask()
    {
        foreach (var kv in _maskedLayers) if (kv.Key != null) kv.Key.layer = kv.Value;
        _maskedLayers.Clear();
        _masked = null;
        if (_maskCam != null) _maskCam.enabled = false;
    }

    // ------------------------------------------------------------------ target

    private bool CanLeave(Bead bead)
    {
        foreach (var rod in _loader.Pipes)
            if (rod != null && ContainsBead(rod, bead)) return !rod.IsIntroPlaying && rod.TryGetExitDir(bead, out _);
        return false;
    }

    private static bool ContainsBead(RodGenerator rod, Bead bead)
    {
        foreach (var b in rod.Beads) if (b == bead) return true;
        return false;
    }

    /// <summary>A nut that can leave now and has a ready box of its colour; any free nut if none for a while.</summary>
    private Bead PickTarget(NutsAwayGame game)
    {
        Bead match = null, anyFree = null;
        foreach (var rod in _loader.Pipes)
        {
            if (rod == null || rod.IsIntroPlaying) continue;
            foreach (var bead in rod.Beads)
            {
                if (bead == null || bead.IsExiting || !rod.TryGetExitDir(bead, out _)) continue;
                if (match == null && game.HasBoxFor(bead.colorType)) match = bead;
                if (anyFree == null) anyFree = bead;
            }
        }
        if (match != null) { _noMatchTime = 0f; return match; }
        _noMatchTime += Time.unscaledDeltaTime;
        return _noMatchTime > 1.5f ? anyFree : null;   // boxes still arriving: wait a moment
    }
}
