using System;
using DG.Tweening;
using UnityEngine;


public class NutBox : MonoBehaviour
{
    public const int Capacity = 3;
    
    [SerializeField] private Transform[] slots = new Transform[0];
    [SerializeField] private Renderer colorRenderer;
    [SerializeField] private ColorSO _colorSO;
    [SerializeField] private float autoSlotRadius = 0.45f;
    [SerializeField] private float nutSizeRatio = 0.3f;
    [Min(0f)] [SerializeField] private float slotNutSize;
    [Tooltip("Size of a nut in the box relative to its size on the pipe (1 = same size)")]
    [SerializeField, Range(0.3f, 1.5f)] private float nutSizeInBox = 0.8f;

    [Header("Model with pegs")]
    [Tooltip("Nuts screw onto the model's pegs (the nut slots are moved onto the pegs)")]
    [SerializeField] private bool nutsOnPegs = true;
    [Tooltip("Also turn / move the model at runtime so the pegs point like the slot posts. Off = keep the prefab's model pose")]
    [SerializeField] private bool autoTurnModel = false;
    [Tooltip("Move and rotate nut slots onto the pegs. Off keeps their saved prefab transforms.")]
    [SerializeField] private bool autoPositionSlots = true;
    [Tooltip("Where a nut rests on a peg: 0 = pipe base (inside the box body), 1 = tip")]
    [SerializeField, Range(0f, 1f)] private float nutHeightOnPeg = 0.7f;

    [Header("Lid / complete")]
    [Tooltip("Box_Lid model (hidden until the box is full). Built by Nuts Away / Box: Add Lid.")]
    [SerializeField] private Transform lid;
    [Tooltip("How far above its closed place the lid starts (x box height)")]
    [SerializeField] private float lidDropHeight = 1.6f;
    [SerializeField] private float lidFallTime = 0.22f;
    [Tooltip("Pause after the lid closes, before the box leaves")]
    [SerializeField] private float closedHold = 0.05f;
    [SerializeField] private float completeSfxLead = 0.08f;
    [SerializeField] private float leaveTime = 0.32f;
    [Tooltip("Crouch before flying up (x box height)")]
    [SerializeField] private float leaveDip = 0.06f;

    [Header("Enter")]
    [SerializeField] private float enterTime = 0.45f;
    [Tooltip("Squash when the new box lands in its place")]
    [SerializeField] private float enterSquash = 0.14f;

    [SerializeField] private ParticleSystem completeParticle;
    public ColorType Color { get; private set; }
    public int Reserved { get; private set; }
    public int Landed { get; private set; }
    public bool IsFull => Reserved >= Capacity;
    public bool IsReady { get; private set; }
    /// <summary>Closed and flying away: done for the level's win check.</summary>
    public bool IsLeaving { get; private set; }
  
    public float NutSize { get; private set; }
    /// <summary>Nut size in the box relative to its size on the pipe.</summary>
    public float NutSizeInBox => nutSizeInBox;

    private bool _completed;
    private Action _onGone;
    private Tween _hit;
    private Vector3 _visualCenter;
    private Vector3 _baseScale;

    public void Setup(ColorType color)
    {
        Color = color;
        Reserved = Landed = 0;
        _completed = false;
        IsReady = false;
        var material = _colorSO.GetBoxMaterial(color);
        colorRenderer.sharedMaterial = material;
        SetupLid(material);
        var pipeMaterial = _colorSO.GetBoxPipeMaterial(color);
        //ColorModel(pipeMaterial != null ? pipeMaterial : material);   // the 3 pipes: ColorSO boxPipeMaterial
        //NutColors.Apply(colorRenderers, NutColors.Get(color));
        EnsureSlots();
        if (nutsOnPegs) FitModelToSlots();
        NutSize = MeasureNutSize() * nutSizeInBox;
        _baseScale = transform.localScale;
        var renderers = GetComponentsInChildren<Renderer>();
        if (renderers.Length > 0)
        {
            var bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
            _visualCenter = transform.InverseTransformPoint(bounds.center);
        }
    }

  
    private Vector3 CenterOffset(Vector3 scale)
    {
        Vector3 offset = transform.localRotation * Vector3.Scale(_visualCenter, _baseScale - scale);
        return transform.parent != null ? transform.parent.TransformVector(offset) : offset;
    }

    private void SetCenteredPose(Vector3 position, Vector3 scale)
    {
        transform.localScale = scale;
        transform.position = position + CenterOffset(scale);
    }

    private Tween PunchFromCenter(Vector3 amount, float duration, int vibrato, float elasticity)
    {
        Vector3 position = transform.position - CenterOffset(transform.localScale);
        return transform.DOPunchScale(amount, duration, vibrato, elasticity)
            .OnUpdate(() => transform.position = position + CenterOffset(transform.localScale));
    }

    private float MeasureNutSize()
    {
        if (slotNutSize > 0f)
            return slotNutSize * Mathf.Min(transform.TransformVector(Vector3.right).magnitude,
                transform.TransformVector(Vector3.up).magnitude);
        if (nutSizeRatio <= 0f) return 0f;
        var rs = GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return 0f;
        var bounds = rs[0].bounds;
        for (int i = 1; i < rs.Length; i++) bounds.Encapsulate(rs[i].bounds);
        return Mathf.Min(bounds.size.x, bounds.size.y) * nutSizeRatio;
    }

    private void EnsureSlots()
    {
        if (slots != null && slots.Length >= Capacity && slots[0] != null) return;
        slots = new Transform[Capacity];
        for (int i = 0; i < Capacity; i++)
        {
            float a = (90f + i * 120f) * Mathf.Deg2Rad;
            var t = new GameObject("Slot " + i).transform;
            t.SetParent(transform, false);
            t.localPosition = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * autoSlotRadius + Vector3.back * 0.2f;
            slots[i] = t;
        }
    }

   
    public Transform Reserve()
    {
        return slots[Mathf.Min(Reserved++, Capacity - 1)];
    }

    public void OnNutLanded()
    {
        Landed++;
        PlayLandingResponse();
        TryPlayComplete();
        if (Landed >= Capacity) NutsAwayGame.Instance?.OnBoxProgress();   // the last box filling up can win the level
    }

    private void PlayLandingResponse()
    {
        // A burst shares one response: never snap an unfinished punch back to its start.
        if (_hit != null && _hit.IsActive()) return;
        Vector3 scale = transform.localScale;
        Vector3 position = transform.position - CenterOffset(scale);
        // Landed nuts inherit the same centred pulse through the box's slot hierarchy.
        _hit = DOVirtual.Float(0f, 1f, 0.18f, t =>
            {
                float pulse = Mathf.Sin(t * Mathf.PI);
                pulse *= pulse; // zero velocity at both ends, with no repeated wobble
                SetCenteredPose(position, Vector3.Scale(scale,
                    new Vector3(1f + 0.025f * pulse, 1f - 0.02f * pulse, 1f + 0.025f * pulse)));
            })
            .SetEase(Ease.Linear)
            .OnKill(() =>
            {
                if (this != null) SetCenteredPose(position, scale);
            })
            .SetLink(gameObject);
    }
    
    public void MarkCompleted(Vector3 exitPosition, Action onGone)
    {
        _completed = true;
        _onGone = onGone;
        _exitPosition = exitPosition;
        TryPlayComplete();
    }

    private Vector3 _exitPosition;

    private void TryPlayComplete()
    {
        if (!_completed || Landed < Capacity) return;
        _completed = false;
        // let the 3rd nut's landing punch play like the others
        bool punching = _hit != null && _hit.IsActive() && _hit.IsPlaying();
        float wait = punching ? _hit.Duration(false) - _hit.Elapsed(false) : 0f;
        var seq = DOTween.Sequence();
        seq.AppendInterval(Mathf.Max(0f, wait) + 0.04f);
        seq.AppendCallback(() => _hit?.Complete());
        AnalyticsEventsManager._collectedBoxes++;
        completeParticle.Play();
        // 1) the lid falls from above the screen (world y), then presses down onto the opening
        if (lid != null)
        {
            Vector3 closedLocal = _lidClosedLocal;
            Vector3 hoverLocal = closedLocal + _lidDropLocal * 0.25f;
            Vector3 startWorld = Vector3.zero, hoverWorld = Vector3.zero;
            
            seq.AppendCallback(() =>
            {
                lid.localPosition = hoverLocal;
                hoverWorld = lid.position;
                startWorld = OffscreenAbove(hoverWorld);
                lid.position = startWorld;
                lid.localScale = _lidScale;
                lid.gameObject.SetActive(true);
            });
            seq.Append(DOVirtual.Float(0f, 1f, lidFallTime, t => lid.position = Vector3.LerpUnclamped(startWorld, hoverWorld, t))
                .SetEase(Ease.InQuad));
            seq.Append(DOVirtual.Float(0f, 1f, 0.05f, t => lid.localPosition = Vector3.Lerp(hoverLocal, closedLocal, t))
                .SetEase(Ease.Linear));
        }
        // 2) slam: sound (a touch before the lid lands, so it feels in sync) + squash of the whole box
        float slamTime = seq.Duration(false);
        seq.InsertCallback(Mathf.Max(0f, slamTime - completeSfxLead), () => NutsAwaySfx.Play(NutsAwaySfx.Sfx.BoxComplete));
        seq.AppendCallback(() =>
        {
            NutsAwayHaptics.Play(NutsAwayHaptics.Type.BoxComplete);   // as the lid slams
            _hit?.Kill();
            transform.localScale = _baseScale;
            _hit = PunchFromCenter(new Vector3(0.16f, -0.14f, 0.16f), 0.3f, 6, 0.55f).SetLink(gameObject);
        });
        seq.AppendInterval(0.18f + closedHold);

        // 3) small hop, then the closed box flies out
        Vector3 from = Vector3.zero, scale = Vector3.one;
        seq.AppendCallback(() =>
        {
            IsLeaving = true;
            NutsAwayGame.Instance?.OnBoxProgress();
            _hit?.Complete();
            from = transform.position - CenterOffset(transform.localScale);
            scale = transform.localScale;
        });
        Vector3 top = Vector3.zero, dipped = Vector3.zero;
        seq.AppendCallback(() =>
        {
            top = OffscreenAbove(from);                     // straight up (y only) until off screen
            float size = colorRenderer != null ? colorRenderer.bounds.size.y : 1f;
            dipped = from + Vector3.down * size * leaveDip;  // small fixed crouch, not a % of the flight
        });
        seq.Append(DOVirtual.Float(0f, 1f, 0.09f, t => SetCenteredPose(Vector3.Lerp(from, dipped, t), scale))
            .SetEase(Ease.OutQuad));
        seq.Append(DOVirtual.Float(0f, 1f, leaveTime, t =>
            {
                SetCenteredPose(Vector3.LerpUnclamped(dipped, top, t), scale);
            })
            .SetEase(Ease.InQuad));
        seq.OnComplete(() =>
        {
            _onGone?.Invoke();
            Destroy(gameObject);
        });
        seq.SetTarget(transform).SetLink(gameObject);
    }

    /// <summary>Same x / z, raised in world y until the whole box is above the top of the screen.</summary>
    private Vector3 OffscreenAbove(Vector3 p)
    {
        var cam = Camera.main;
        float size = 2f;
        if (colorRenderer != null) size = Mathf.Max(1f, colorRenderer.bounds.size.magnitude);
        if (cam == null) return p + Vector3.up * 6f;
        float h = size;
        for (int i = 0; i < 60; i++, h += size * 0.5f)
            if (cam.WorldToViewportPoint(p + Vector3.up * (h - size)).y > 1.05f) break;
        return p + Vector3.up * h;
    }

    // ------------------------------------------------------------ lid

    private Vector3 _lidClosedLocal, _lidDropLocal, _lidScale;

    private void SetupLid(Material material)
    {
        if (lid == null) return;
        foreach (var r in lid.GetComponentsInChildren<Renderer>(true))
        {
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++) mats[i] = material;
            r.sharedMaterials = mats;
        }
        lid.gameObject.SetActive(true);
        _lidClosedLocal = lid.localPosition;
        _lidScale = lid.localScale;
        // the lid comes from above the box opening: from the body centre through the lid centre
        Vector3 dir = Vector3.up;
        float height = 1f;
        var lidRenderer = lid.GetComponentInChildren<Renderer>(true);
        if (lidRenderer != null && colorRenderer != null)
        {
            var body = colorRenderer.bounds;
            Vector3 d = lidRenderer.bounds.center - body.center;
            if (d.sqrMagnitude > 1e-6f) dir = d.normalized;
            height = Mathf.Max(0.2f, Vector3.Dot(body.extents, new Vector3(Mathf.Abs(dir.x), Mathf.Abs(dir.y), Mathf.Abs(dir.z))) * 2f);
        }
        Vector3 worldDrop = dir * height * lidDropHeight;
        _lidDropLocal = lid.parent != null ? lid.parent.InverseTransformVector(worldDrop) : worldDrop;
        lid.gameObject.SetActive(false);
    }

    // ------------------------------------------------------------ model with pegs

    private Transform ModelRoot()
    {
        if (colorRenderer == null) return null;
        var t = colorRenderer.transform;
        while (t.parent != null && t.parent != transform) t = t.parent;
        return t.parent == transform ? t : null;
    }

    private void ColorModel(Material material)
    {
        var model = ModelRoot();
        if (model == null || material == null) return;
        foreach (var r in model.GetComponentsInChildren<Renderer>(true))
        {
            if (r == colorRenderer) continue;
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++) mats[i] = material;
            r.sharedMaterials = mats;
        }
    }

    /// <summary>The pegs run left -> right on screen (like the slot row).</summary>
    private Vector3 RowDirection()
    {
        var cam = Camera.main;
        if (cam != null) return cam.transform.right;
        return slots[Capacity - 1].position - slots[0].position;
    }

    private struct Peg { public Vector3 root, tip, center; public float radius; }

    /// <summary>
    /// Pegs = the long thin meshes of the model. Turns the model so the pegs point like the slot posts and run
    /// in the same direction as the nut slots, moves it so the pegs sit where the slots were, then puts each
    /// slot on its peg (NutSlotPoint) so nuts fly to the peg tip and screw down.
    /// </summary>
    private void FitModelToSlots()
    {
        var model = ModelRoot();
        if (model == null || slots == null || slots.Length < Capacity) return;
        var pegs = FindPegs(model);
        if (pegs.Length < Capacity) return;

        Vector3 slotSpread = RowDirection();
        Vector3 slotMid = Vector3.zero;
        for (int i = 0; i < Capacity; i++) slotMid += slots[i].position;
        slotMid /= Capacity;

        Vector3 targetAxis;
        var game = NutsAwayGame.Instance;
        if (game == null || !game.TryGetSlotPostAxis(out targetAxis))
        {
            var cam = Camera.main;
            targetAxis = cam != null ? (-cam.transform.forward + cam.transform.up * 0.6f).normalized : Vector3.back;
        }
        Vector3 targetSpread = Vector3.ProjectOnPlane(slotSpread, targetAxis);
        if (targetSpread.sqrMagnitude < 1e-6f) return;

        // current peg axis + spread
        Vector3 axis = Vector3.zero;
        foreach (var p in pegs) axis += (p.tip - p.root).normalized;
        axis.Normalize();
        Vector3 spread = Vector3.ProjectOnPlane(pegs[pegs.Length - 1].center - pegs[0].center, axis);
        if (spread.sqrMagnitude < 1e-6f || axis.sqrMagnitude < 1e-6f) return;

        if (autoTurnModel)
        {
            Quaternion turn = Quaternion.LookRotation(targetAxis, targetSpread) * Quaternion.Inverse(Quaternion.LookRotation(axis, spread));
            model.rotation = turn * model.rotation;

            pegs = FindPegs(model);
            Vector3 restMid = Vector3.zero;
            for (int i = 0; i < Capacity; i++) restMid += Vector3.Lerp(pegs[i].root, pegs[i].tip, nutHeightOnPeg);
            restMid /= Capacity;
            model.position += slotMid - restMid;
            pegs = FindPegs(model);
        }
        Vector3 up = autoTurnModel ? targetSpread.normalized : spread.normalized;
        for (int i = 0; i < Capacity; i++)
        {
            var p = pegs[i];
            Vector3 dir = p.tip - p.root;
            float length = dir.magnitude;
            dir /= Mathf.Max(1e-4f, length);
            if (autoPositionSlots)
                slots[i].SetPositionAndRotation(Vector3.Lerp(p.root, p.tip, nutHeightOnPeg), Quaternion.LookRotation(dir, up));
            if (!slots[i].TryGetComponent(out NutSlotPoint point)) point = slots[i].gameObject.AddComponent<NutSlotPoint>();
            point.postRadius = p.radius;
            point.screwLength = Mathf.Max(0f, Vector3.Dot(p.tip - slots[i].position, dir)) + p.radius * 0.8f;
        }
    }

    /// <summary>Long thin meshes under the model (not the box body), ordered along their row.</summary>
    private Peg[] FindPegs(Transform model)
    {
        var list = new System.Collections.Generic.List<Peg>();
        foreach (var mf in model.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh == null || mf.gameObject == colorRenderer.gameObject) continue;
            Bounds b = mf.sharedMesh.bounds;
            Vector3 s = b.size;
            int a = s.x >= s.y ? (s.x >= s.z ? 0 : 2) : (s.y >= s.z ? 1 : 2);
            float other = Mathf.Max(s[(a + 1) % 3], s[(a + 2) % 3]);
            if (s[a] < other * 1.3f) continue;
            Vector3 dir = Vector3.zero;
            dir[a] = 1f;
            Vector3 e1 = mf.transform.TransformPoint(b.center + dir * b.extents[a]);
            Vector3 e2 = mf.transform.TransformPoint(b.center - dir * b.extents[a]);
            // tip = the end away from the pipe's pivot (the pipe meshes are modelled from their base)
            bool oneIsTip = Mathf.Abs(b.center[a] + b.extents[a]) >= Mathf.Abs(b.center[a] - b.extents[a]);
            Vector3 perp = Vector3.zero;
            perp[(a + 1) % 3] = 1f;
            list.Add(new Peg
            {
                tip = oneIsTip ? e1 : e2,
                root = oneIsTip ? e2 : e1,
                center = mf.transform.TransformPoint(b.center),
                radius = b.extents[(a + 1) % 3] * mf.transform.TransformVector(perp).magnitude,
            });
        }
        if (list.Count < 2) return list.ToArray();
        // order along the row (farthest pair defines the direction), matching slots[0] -> slots[last]
        int ia = 0, ib = 1;
        float best = -1f;
        for (int i = 0; i < list.Count; i++)
            for (int j = i + 1; j < list.Count; j++)
            {
                float d = (list[i].center - list[j].center).sqrMagnitude;
                if (d > best) { best = d; ia = i; ib = j; }
            }
        Vector3 row = list[ib].center - list[ia].center;
        if (Vector3.Dot(row, RowDirection()) < 0f) row = -row;   // slots[0] = leftmost peg on screen
        list.Sort((x, y) => Vector3.Dot(x.center, row).CompareTo(Vector3.Dot(y.center, row)));
        return list.ToArray();
    }

    public void PlayEnter(Vector3 from, Vector3 to, float delay, Action onArrived = null)
    {
        IsReady = false;
        var scale = transform.localScale;
        from = OffscreenAbove(to);   // always drops straight down from above the screen (y only)
        SetCenteredPose(from, scale);
        var seq = DOTween.Sequence();
        seq.AppendInterval(delay);
        // falls in, overshoots a little below its place and settles
        seq.Append(DOVirtual.Float(0f, 1f, enterTime, t =>
            SetCenteredPose(Vector3.LerpUnclamped(from, to, t), scale))
            .SetEase(DG.Tweening.Ease.OutBack, 1.1f));
        // lands: squash and wobble back
        seq.Append(DOVirtual.Float(0f, 1f, 0.32f, t =>
            {
                float w = Mathf.Sin(t * Mathf.PI * 2f) * Mathf.Exp(-5f * t) * enterSquash;
                SetCenteredPose(to, Vector3.Scale(scale, new Vector3(1f + w, 1f - w, 1f + w)));
            })
            .SetEase(DG.Tweening.Ease.Linear));
        seq.OnComplete(() =>
        {
            SetCenteredPose(to, scale);
            IsReady = true;
            onArrived?.Invoke();
        });
        seq.SetTarget(transform).SetLink(gameObject);
    }
}
