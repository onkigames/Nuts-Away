using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Press feel for a UI button: while held, everything inside the frame (icon, text...) sinks in a little;
/// the frame itself (the button's own image, or a child image filling the button) does not move.
/// Added to every Button by NutsAwaySfx.HookButtons.
/// </summary>
public class ButtonPressFx : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
{
    [SerializeField] private float pressedScale = 0.88f;
    [Tooltip("Content moves down by this part of the button height while pressed")]
    [SerializeField] private float pressedDrop = 0f;
    [SerializeField] private float pressTime = 0.06f;
    [SerializeField] private float releaseTime = 0.2f;

    private Button _button;
    private readonly List<RectTransform> _content = new List<RectTransform>();
    private readonly List<Vector3> _scale = new List<Vector3>();
    private readonly List<Vector3> _pos = new List<Vector3>();
    private bool _pressed;
    private float _amount;   // 0 = rest, 1 = fully pressed
    private Tween _tween;

    private void Awake() => _button = GetComponent<Button>();

    private void Collect()
    {
        _content.Clear(); _scale.Clear(); _pos.Clear();
        var rt = (RectTransform)transform;
        bool rootIsFrame = GetComponent<Graphic>() != null;
        for (int i = 0; i < transform.childCount; i++)
        {
            if (!(transform.GetChild(i) is RectTransform c)) continue;
            // no image on the button itself: a child image covering the whole button is the frame
            if (!rootIsFrame && c.GetComponent<Image>() != null && Covers(c, rt)) { rootIsFrame = true; continue; }
            _content.Add(c);
            _scale.Add(c.localScale);
            _pos.Add(c.localPosition);
        }
    }

    private static bool Covers(RectTransform child, RectTransform root)
    {
        Vector2 a = child.rect.size, b = root.rect.size;
        return b.x > 0f && b.y > 0f && a.x >= b.x * 0.9f && a.y >= b.y * 0.9f;
    }

    public void OnPointerDown(PointerEventData e)
    {
        if (_button != null && !_button.IsInteractable()) return;
        // Only read the rest scale when nothing is animating. The release springs back with OutBack, so for a moment
        // the content is a bit bigger than rest (_amount < 0); reading it then made fast repeated taps grow the button.
        if (!_pressed && (_tween == null || !_tween.IsActive())) Collect();
        _pressed = true;
        Animate(1f, pressTime, Ease.OutQuad);
    }

    public void OnPointerUp(PointerEventData e) => Release();
    public void OnPointerExit(PointerEventData e) { if (_pressed) Release(); }
    private void OnDisable() { if (_pressed || _amount > 0f) { _pressed = false; _tween?.Kill(); Apply(0f); } }

    private void Release()
    {
        if (!_pressed) return;
        _pressed = false;
        Animate(0f, releaseTime, Ease.OutBack);
    }

    private void Animate(float to, float time, Ease ease)
    {
        _tween?.Kill();
        _tween = DOVirtual.Float(_amount, to, time, Apply).SetEase(ease).SetUpdate(true).SetLink(gameObject)
            .OnComplete(() => _tween = null);
    }

    /// <summary>Scales the content around the button's centre (not each child's own pivot).</summary>
    private void Apply(float amount)
    {
        _amount = amount;
        var rt = (RectTransform)transform;
        Vector3 center = rt.rect.center;
        float s = Mathf.LerpUnclamped(1f, pressedScale, amount);
        Vector3 drop = Vector3.down * rt.rect.height * pressedDrop * amount;
        for (int i = 0; i < _content.Count; i++)
        {
            var c = _content[i];
            if (c == null) continue;
            c.localScale = _scale[i] * s;
            c.localPosition = center + (_pos[i] - center) * s + drop;
        }
    }
}
