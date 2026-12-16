using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// The UI is laid out for a 1125x2436 phone. On clearly wider screens (iPad, 4:3, foldables) the editor's
/// Match makes it too big: the canvas runs out of height and the top HUD / panel titles overlap. There, and
/// only there, the canvas fits the height (Match 1). On phones the Match set in the editor is kept.
/// Added automatically to every root ScaleWithScreenSize canvas.
/// </summary>
[RequireComponent(typeof(CanvasScaler))]
public class NutsAwayCanvasFit : MonoBehaviour
{
    private const float TabletAspectRatio = 1.15f;   // screen this much wider than the reference = tablet
    private CanvasScaler _scaler;
    private int _w, _h;
    private float _editorMatch = -1f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Hook()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        foreach (var s in Object.FindObjectsByType<CanvasScaler>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (s.uiScaleMode != CanvasScaler.ScaleMode.ScaleWithScreenSize) continue;
            var c = s.GetComponent<Canvas>();
            if (c == null || !c.isRootCanvas) continue;
            if (s.GetComponent<NutsAwayCanvasFit>() == null) s.gameObject.AddComponent<NutsAwayCanvasFit>().Apply();
            // "Envelope Parent" fitters don't follow a canvas size change: replace them with a cover that does
            foreach (var f in s.GetComponentsInChildren<AspectRatioFitter>(true))
                if (f.aspectMode == AspectRatioFitter.AspectMode.EnvelopeParent && f.GetComponent<CoverParent>() == null)
                {
                    f.gameObject.AddComponent<CoverParent>().aspect = f.aspectRatio;
                    f.enabled = false;
                }
        }
    }

    /// <summary>Keeps a RectTransform covering its parent at a fixed aspect, every frame.</summary>
    public class CoverParent : MonoBehaviour
    {
        public float aspect = 1f;
        private RectTransform _rt;

        private void LateUpdate()
        {
            if (_rt == null)
            {
                _rt = (RectTransform)transform;
                var img = GetComponent<Image>();
                if (img != null && img.sprite != null && img.sprite.rect.height > 0f)
                    aspect = img.sprite.rect.width / img.sprite.rect.height;   // the real picture's aspect
            }
            var parent = _rt.parent as RectTransform;
            if (parent == null || aspect <= 0f) return;
            Vector2 size = parent.rect.size;
            if (size.x <= 0f || size.y <= 0f) return;
            float w = Mathf.Max(size.x, size.y * aspect);
            var target = new Vector2(w, w / aspect);
            _rt.anchorMin = _rt.anchorMax = new Vector2(0.5f, 0.5f);
            _rt.anchoredPosition = Vector2.zero;
            if (_rt.sizeDelta != target) _rt.sizeDelta = target;
        }
    }

    /// <summary>
    /// How much bigger UI under this canvas must be drawn to look exactly as with the editor's Match
    /// (1 on phones). Used by full-screen panels that should not change on tablets (the loading panel).
    /// </summary>
    public static float EditorLookScale(Transform anyChild)
    {
        var canvas = anyChild != null ? anyChild.GetComponentInParent<Canvas>() : null;
        if (canvas == null) return 1f;
        var fit = canvas.rootCanvas.GetComponent<NutsAwayCanvasFit>();
        if (fit == null || fit._scaler == null || fit._editorMatch < 0f) return 1f;
        var r = fit._scaler.referenceResolution;
        float w = Mathf.Max(1f, Screen.width) / Mathf.Max(1f, r.x), h = Mathf.Max(1f, Screen.height) / Mathf.Max(1f, r.y);
        float now = Factor(w, h, fit._scaler.matchWidthOrHeight);
        float editor = Factor(w, h, fit._editorMatch);
        return now > 0f ? editor / now : 1f;
    }

    // CanvasScaler's ScaleWithScreenSize / MatchWidthOrHeight formula
    private static float Factor(float w, float h, float match) =>
        Mathf.Pow(2f, Mathf.Lerp(Mathf.Log(w, 2f), Mathf.Log(h, 2f), match));

    private void Awake() => _scaler = GetComponent<CanvasScaler>();

    private void Update()
    {
        if (Screen.width != _w || Screen.height != _h) Apply();
    }

    private void Apply()
    {
        if (_scaler == null) _scaler = GetComponent<CanvasScaler>();
        _w = Screen.width;
        _h = Screen.height;
        if (_w <= 0 || _h <= 0) return;
        if (_editorMatch < 0f) _editorMatch = _scaler.matchWidthOrHeight;
        var r = _scaler.referenceResolution;
        float refAspect = r.x / Mathf.Max(1f, r.y);
        float aspect = _w / (float)_h;
        float match = aspect > refAspect * TabletAspectRatio ? 1f : _editorMatch;
        if (Mathf.Approximately(_scaler.matchWidthOrHeight, match)) return;
        _scaler.matchWidthOrHeight = match;
    }


}
