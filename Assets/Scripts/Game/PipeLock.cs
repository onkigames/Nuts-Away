using DG.Tweening;
using TMPro;
using UnityEngine;

/// <summary>
/// Visual of a locked pipe part: a padlock (model from Bus Sort Jam) with a countdown. Every rescued nut (any pipe)
/// counts it down. At 0 it opens (Animator trigger "Open"), falls off and nuts behind it can pass.
/// Logic lives in RodGenerator / NutsAwayGame. Prefab built by Nuts Away / Lock: Build Padlock Prefab.
/// </summary>
public class PipeLock : MonoBehaviour
{
    [SerializeField] private TMP_Text countText;
    [SerializeField] private Transform body;
    [Tooltip("Turns the padlock model to face the camera while locked")]
    [SerializeField] private Transform pivot;
    [SerializeField] private Animator animator;
    [Tooltip("Tilt the padlock along the pipe direction (off = always upright)")]
    [SerializeField] private bool alignToPipe = true;
    [Tooltip("Seconds the open animation plays before the lock falls")]
    [SerializeField] private float openTime = 0.4f;

    private Vector3 _bodyScale;
    private bool _unlocked;
    private Tween _introTween;
    private float _introRoll;
    private float _pipeRadius;
    public bool IsEntering { get; private set; }
    private static readonly int OpenHash = Animator.StringToHash("Open");

    private void Awake()
    {
        if (body == null) body = transform;
        _bodyScale = body.localScale;
        if (countText != null)
        {
            countText.outlineWidth = 0.28f;
            countText.outlineColor = new Color32(40, 30, 10, 255);
        }
        FaceCamera();
    }

    /// <summary>Fallback when no lock prefab is assigned: dark ring + number.</summary>
    public static PipeLock CreateDefault(Transform parent)
    {
        var root = new GameObject("PipeLock");
        root.transform.SetParent(parent, false);

        var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        Destroy(ring.GetComponent<Collider>());
        ring.name = "Body";
        ring.transform.SetParent(root.transform, false);
        ring.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);   // cylinder axis along the pipe (local Z)
        ring.transform.localScale = new Vector3(0.75f, 0.18f, 0.75f);
        var mpb = new MaterialPropertyBlock();
        mpb.SetColor("_BaseColor", new Color(0.25f, 0.25f, 0.3f));
        mpb.SetColor("_Color", new Color(0.25f, 0.25f, 0.3f));
        ring.GetComponent<Renderer>().SetPropertyBlock(mpb);

        var textGo = new GameObject("Count");
        textGo.transform.SetParent(root.transform, false);
        var text = textGo.AddComponent<TextMeshPro>();
        text.alignment = TextAlignmentOptions.Center;
        text.fontSize = 5f;
        text.color = Color.white;
        text.rectTransform.sizeDelta = new Vector2(2f, 1f);

        var pl = root.AddComponent<PipeLock>();
        pl.countText = text;
        pl.body = ring.transform;
        pl._bodyScale = ring.transform.localScale;
        return pl;
    }

    public void Place(Vector3 pipePosition, Quaternion rotation, float pipeRadius)
    {
        _pipeRadius = pipeRadius;
        transform.SetPositionAndRotation(pipePosition, rotation);
        FaceCamera();
        var cam = Camera.main;
        Vector3 front = cam != null ? -cam.transform.forward : transform.up;
        Vector3 depthAxis = new Vector3(Mathf.Abs(front.x), Mathf.Abs(front.y), Mathf.Abs(front.z));
        float back = float.PositiveInfinity;
        foreach (var renderer in body.GetComponentsInChildren<Renderer>(true))
        {
            if (renderer.GetComponent<TMP_Text>() != null) continue;
            var bounds = renderer.bounds;
            back = Mathf.Min(back, Vector3.Dot(bounds.center - pipePosition, front)
                                   - Vector3.Dot(bounds.extents, depthAxis));
        }
        if (float.IsPositiveInfinity(back)) back = 0f;
        float gap = 0.03f * Mathf.Abs(transform.lossyScale.x);
        transform.position += front * Mathf.Max(0f, pipeRadius + gap - back);
    }

    public void PlayEnter(RodGenerator rod, float distance, int fromDir, float delay)
    {
        _introTween?.Kill();
        Vector3 scale = transform.localScale;
        float radius = _pipeRadius;
        float start = fromDir > 0 ? rod.Length + 0.28f : -0.28f;
        float travel = Mathf.Abs(distance - start);
        float duration = Mathf.Clamp(travel / 9f, 0.3f, 0.75f);
        float turn = Mathf.Min(600f * travel, duration * 1500f);

        void Finish()
        {
            if (this == null) return;
            IsEntering = false;
            _introRoll = 0f;
            transform.localScale = scale;
            if (rod == null) return;
            rod.Evaluate(distance, out var position, out var rotation);
            Place(position, rotation, radius);
        }

        IsEntering = true;
        transform.localScale = Vector3.zero;
        var sequence = DOTween.Sequence();
        sequence.AppendInterval(delay);
        sequence.Append(DOVirtual.Float(0f, 1f, duration, f =>
        {
            float pop = Mathf.Clamp01(f * duration / 0.12f);
            transform.localScale = scale * DOVirtual.EasedValue(0f, 1f, pop, Ease.OutBack);
            float progress = DOVirtual.EasedValue(0f, 1f, f, Ease.OutBack, 0.45f);
            _introRoll = fromDir * turn * (1f - progress);
            rod.Evaluate(Mathf.LerpUnclamped(start, distance, progress), out var position, out var rotation);
            Place(position, rotation, radius);
        }).SetEase(Ease.Linear));
        sequence.OnComplete(Finish).OnKill(Finish).SetLink(gameObject);
        _introTween = sequence;
    }

    public void SetCount(int count, bool animate)
    {
        if (countText != null) countText.text = count.ToString();
        if (!animate) return;
        body.DOKill();
        body.localScale = _bodyScale;
        body.DOPunchScale(_bodyScale * 0.25f, 0.25f, 6, 0.6f).SetLink(gameObject);
    }

    public void Unlock()
    {
        if (_unlocked) return;
        _introTween?.Kill();
        _unlocked = true;
        if (countText != null) countText.text = "";
        // The pipe can fall or be hidden while this lock finishes opening.
        transform.SetParent(null, true);
        transform.DOKill();
        body.DOKill();
        body.localScale = _bodyScale;
        var seq = DOTween.Sequence();
        if (animator != null)
        {
            animator.SetTrigger(OpenHash);                    // shackle pops open
            seq.Append(body.DOPunchScale(_bodyScale * 0.18f, openTime, 5, 0.6f));
        }
        else seq.AppendInterval(openTime);
        seq.OnComplete(() => StartCoroutine(Fall()));
        seq.SetLink(gameObject);
    }

    private System.Collections.IEnumerator Fall()
    {
        foreach (var collider in GetComponentsInChildren<Collider>()) collider.enabled = false;
        var rb = GetComponent<Rigidbody>();
        if (rb == null) rb = gameObject.AddComponent<Rigidbody>();
        rb.isKinematic = false;
        rb.detectCollisions = false;
        rb.useGravity = false;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.linearDamping = 0f;
        rb.angularDamping = 0f;
        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;

        Vector3 normal = transform.up;
        Vector3 velocity = normal * 0.6f;
        Vector3 spin = (Vector3.Cross(Vector3.up, normal) * 25f
                        + Random.onUnitSphere * 35f) * Mathf.Deg2Rad;
        float time = 0f, previous = 0f;
        while (time < 3f)
        {
            yield return new WaitForFixedUpdate();
            time += Time.fixedDeltaTime;
            float release = Mathf.SmoothStep(0f, 1f, time / 0.35f);
            rb.AddForce(velocity * (release - previous), ForceMode.VelocityChange);
            rb.AddForce(Physics.gravity * (3f * release), ForceMode.Acceleration);
            rb.angularVelocity = spin * release;
            previous = release;
        }
        Destroy(gameObject);
    }

    private void FaceCamera()
    {
        var cam = Camera.main;
        if (cam == null) return;
        Vector3 up = PipeUp(cam);
        if (pivot != null) pivot.rotation = Quaternion.LookRotation(-cam.transform.forward, up)
                                              * Quaternion.AngleAxis(_introRoll, Vector3.forward);
        if (countText != null) countText.transform.rotation = Quaternion.LookRotation(cam.transform.forward, up);
    }

    /// <summary>
    /// The padlock lies across the pipe: its "up" (shackle) is perpendicular to the pipe on screen. On flat pipes
    /// it points up (never upside down); on upright pipes it points away from the board centre.
    /// </summary>
    private Vector3 PipeUp(Camera cam)
    {
        if (!alignToPipe) return cam.transform.up;
        Vector3 view = cam.transform.forward;
        Vector3 tangent = Vector3.ProjectOnPlane(transform.forward, view);
        if (tangent.sqrMagnitude < 1e-6f) return cam.transform.up;
        Vector3 side = Vector3.Cross(view, tangent).normalized;   // in the screen plane, across the pipe
        float upness = Vector3.Dot(side, cam.transform.up);
        if (Mathf.Abs(upness) > 0.35f)
        {
            // flat-ish pipe: shackle up, never upside down
            if (upness < 0f) side = -side;
            return side;
        }
        // upright pipe: shackle sideways, away from the board centre
        Vector3 outward = Vector3.ProjectOnPlane(transform.position - cam.transform.position, view);
        if (Vector3.Dot(side, outward) < 0f) side = -side;
        return side;
    }

    private void LateUpdate()
    {
        if (!_unlocked) FaceCamera();
    }
}
