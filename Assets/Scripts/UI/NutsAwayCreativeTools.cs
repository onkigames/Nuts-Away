using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Creative recording helpers (creative_project branch). Starts by itself and survives level reloads.
/// U: hide / show every UI canvas. The mouse is replaced by the tutorial hand, which presses (sprite + scale + ripple)
/// on click. Clicks still go through to the game: the hand has no raycast target.
/// Values can be tweaked on the "[Creative Tools]" object in play mode.
/// </summary>
public class NutsAwayCreativeTools : MonoBehaviour
{
    [Header("UI toggle")]
    public KeyCode toggleUiKey = KeyCode.U;
    public KeyCode toggleHandKey = KeyCode.H;

    [Header("Hand")]
    public bool showHand = true;
    public Vector2 handSize = new Vector2(200f, 200f);
    public Vector2 tipPivot = new Vector2(0.068f, 0.756f);   // pressing fingertip in the images
    [Range(0.5f, 1f)] public float pressScale = 0.88f;
    public float pressTime = 0.06f;
    public float releaseTime = 0.12f;

    [Header("Ripple")]
    public float rippleSize = 220f;
    public float rippleTime = 0.45f;
    public float rippleStartScale = 0.35f;
    public float rippleEndScale = 1.25f;
    [Range(0f, 1f)] public float rippleAlpha = 0.9f;

    private Canvas _canvas;
    private RectTransform _hand, _ripple;
    private Image _handImage, _rippleImage;
    private Sprite _up, _down;
    private bool _uiHidden;
    private float _press;          // 0 = up, 1 = pressed
    private float _rippleT = -1f;
    private Vector2 _rippleAt;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        if (Application.isMobilePlatform) return;   // recording happens in the editor / on desktop
        if (FindFirstObjectByType<NutsAwayCreativeTools>() != null) return;
        var go = new GameObject("[Creative Tools]");
        DontDestroyOnLoad(go);
        go.AddComponent<NutsAwayCreativeTools>();
    }

    private void Awake()
    {
        _up = Resources.Load<Sprite>("Tutorial/Tutorial_Hand_01");
        _down = Resources.Load<Sprite>("Tutorial/Tutorial_Hand_02");

        _canvas = gameObject.AddComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder = 32000;   // above every game canvas
        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1125f, 2436f);   // same as the game canvas
        scaler.matchWidthOrHeight = 0.5f;

        _rippleImage = NewImage("Ripple", Resources.Load<Sprite>("Tutorial/Tutorial_Ripple"));
        _ripple = _rippleImage.rectTransform;
        _ripple.gameObject.SetActive(false);
        _handImage = NewImage("Hand", _up);
        _hand = _handImage.rectTransform;
        // a newly loaded level brings its canvases back: keep them hidden
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
    {
        if (_uiHidden) SetUiHidden(true);
    }

    private Image NewImage(string name, Sprite sprite)
    {
        var rt = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rt.SetParent(transform, false);
        rt.anchorMin = rt.anchorMax = Vector2.zero;
        var img = rt.gameObject.AddComponent<Image>();
        img.sprite = sprite;
        img.raycastTarget = false;   // clicks reach the game
        return img;
    }

    private void Update()
    {
        if (Input.GetKeyDown(toggleUiKey)) SetUiHidden(!_uiHidden);
        if (Input.GetKeyDown(toggleHandKey)) showHand = !showHand;

        bool hand = showHand && Input.mousePresent;
        Cursor.visible = !hand;
        _hand.gameObject.SetActive(hand);
        if (!hand) { _ripple.gameObject.SetActive(false); return; }

        Vector2 pos = ToCanvas(Input.mousePosition);
        bool down = Input.GetMouseButton(0);
        if (Input.GetMouseButtonDown(0)) { _rippleT = 0f; _rippleAt = pos; }

        float speed = Time.unscaledDeltaTime / Mathf.Max(0.01f, down ? pressTime : releaseTime);
        _press = Mathf.MoveTowards(_press, down ? 1f : 0f, speed);

        _hand.sizeDelta = handSize;
        _hand.pivot = tipPivot;   // the fingertip sits on the cursor and is the scale centre
        _hand.anchoredPosition = pos;
        _hand.localScale = Vector3.one * Mathf.Lerp(1f, pressScale, _press);
        _handImage.sprite = down && _down != null ? _down : _up;

        UpdateRipple();
    }

    private void UpdateRipple()
    {
        if (_rippleT < 0f || _rippleImage.sprite == null) { _ripple.gameObject.SetActive(false); return; }
        _rippleT += Time.unscaledDeltaTime / Mathf.Max(0.01f, rippleTime);
        if (_rippleT >= 1f) { _rippleT = -1f; _ripple.gameObject.SetActive(false); return; }
        float k = 1f - (1f - _rippleT) * (1f - _rippleT);   // ease out
        _ripple.sizeDelta = Vector2.one * rippleSize;
        _ripple.pivot = new Vector2(0.5f, 0.5f);
        _ripple.anchoredPosition = _rippleAt;
        _ripple.localScale = Vector3.one * Mathf.Lerp(rippleStartScale, rippleEndScale, k);
        _rippleImage.color = new Color(1f, 1f, 1f, rippleAlpha * (1f - _rippleT));
        _ripple.gameObject.SetActive(true);
    }

    private Vector2 ToCanvas(Vector3 screen)
    {
        float f = _canvas.scaleFactor > 0f ? _canvas.scaleFactor : 1f;
        return new Vector2(screen.x / f, screen.y / f);
    }

    private void SetUiHidden(bool hidden)
    {
        _uiHidden = hidden;
        foreach (var c in FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (c == _canvas || !c.isRootCanvas) continue;
            if (c.renderMode != RenderMode.ScreenSpaceOverlay) continue;   // camera / world canvases are part of the scene
            if (c.enabled == hidden) c.enabled = !hidden;
        }
    }

    private void OnDestroy()
    {
        UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded;
        Cursor.visible = true;
    }
}
