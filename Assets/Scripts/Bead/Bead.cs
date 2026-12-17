using System;
using DG.Tweening;
using UnityEngine;
using UnityEngine.EventSystems;

public class Bead : MonoBehaviour, IPointerClickHandler
{
    public ColorType colorType;
    [SerializeField] private bool hidden;
    [SerializeField] private RodGenerator parentRod;
    [SerializeField] private float speed = 12f;       
    [SerializeField] private float bumpAmount = 0.12f;
    [Tooltip("Renderers tinted with the nut color. Empty = all renderers.")]
    [SerializeField] private Renderer colorRenderer;

    [SerializeField] private ColorSO _colorSO;
    [Header("Feel")]
    [SerializeField] private float exitOvershoot = 0.28f;
    [Tooltip("Fixed start-up time of the slide out (s); the rest scales with the distance")]
    [SerializeField] private float exitStartTime = 0.07f;
    [Tooltip("Multiplies Speed for the slide out of the pipe")]
    [SerializeField] private float exitSpeedBoost = 1.2f;
    [Tooltip("How fast the nut leaves its spot (start tangent, x travel): 0 = from rest, 1.2 = punchy")]
    [SerializeField] private float exitLaunch = 1.2f;
    [Tooltip("Seconds the nut waits after reaching Exit Hold Distance, before it flies (0 = no pause)")]
    [SerializeField] private float exitHold = 0.18f;
    [Tooltip("How much further past the pipe exit (pipe units) the nut moves before the Exit Hold interval starts")]
    [SerializeField] private float exitHoldDistance = 0.5f;
    [SerializeField] private float flySpeed = 14f;
    [SerializeField, Range(0.3f, 1f)] private float slotToBoxTimeScale = 0.6f;   // slot -> box flights are this much shorter
    [SerializeField] private float flyArc = 0.85f;
    [SerializeField] private float landPunch = 0.045f;
    
    [Header("Unscrew (leaving the pipe)")]
    [Tooltip("Degrees the nut turns per unit it travels along the pipe")]
    [SerializeField] private float spinPerUnit = 100f;
    [Tooltip("Degrees per unit while unscrewing off / screwing onto the pipe (used instead of Spin Per Unit)")]
    [SerializeField] private float screwSpinPerUnit = 240f;
    [Tooltip("Max turning speed in degrees per second, so long pipes don't blur")]
    [SerializeField] private float maxSpinSpeed = 600f;
    [Tooltip("How long the spin keeps going after the nut pops off the pipe (seconds)")]
    [SerializeField] private float flightSpinCarry = 0.22f;
    [Tooltip("Small pull back before it starts unscrewing")]
    [SerializeField] private float anticipation = 0.055f;
    [SerializeField] private float anticipationTime = 0.06f;
    [Tooltip("Flight progress where the nut starts aligning with the socket")]
    [Range(0.1f, 0.8f)] [SerializeField] private float faceStart = 0.55f;

    [Header("Landing (box / slot)")]
    [Tooltip("Duration of the small contact response after landing")]
    [SerializeField] private float screwTime = 0.17f;

    [Header("Intro (screwing on at level start)")]
    [Tooltip("Units per second while the nut screws onto the pipe")]
    [SerializeField] private float enterSpeed = 9f;
    [SerializeField] private float enterMinTime = 0.3f;
    [SerializeField] private float enterMaxTime = 0.75f;
    [Tooltip("Pop-in time when the nut appears at the pipe end")]
    [SerializeField] private float enterPopTime = 0.12f;

    [SerializeField] private GameObject hiddenGameObject;
    [SerializeField] private GameObject modelGameObject;
    [SerializeField] private ParticleSystem hiddenParticle;
    public RodGenerator ParentRod => parentRod;
    public float Distance { get; private set; }         
    public bool IsHidden => hidden;
    public bool IsMoving => _tween != null && _tween.IsActive();
    public bool IsExiting { get; private set; }         
    public bool IsEntering { get; private set; }

    private Tween _tween;
    private Vector3 _baseScale;
    private float _spin;   // degrees around the pipe axis
    private Vector3 _departureDirection;
    private float _departureSpeed;
    private float _departureSpinSpeed;
    private bool _pipeOutlineRemoved;

    [Header("Rescue trail")]
    [SerializeField] private ParticleSystem rescueTrailPrefab;
    [Tooltip("Trail is drawn this far (world units) towards the camera, so it shows over the pipe instead of inside it")]
    [SerializeField] private float trailAbovePipe = 0.35f;
    private ParticleSystem _rescueTrail;

    /// <summary>Nut position lifted towards the camera, in front of the pipe surface.</summary>
    private Vector3 TrailPosition()
    {
        var cam = Camera.main;
        return cam != null ? transform.position - cam.transform.forward * trailAbovePipe : transform.position;
    }

    public void SetParentRod(RodGenerator _parentRod)
    {
        parentRod = _parentRod;
    }

    public void SetPosition(Vector3 position)
    {
        transform.position = position;
    }

   
    private Vector3 _pipeWorldScale;
    private float _pipeTubeRadius;   // world radius of the pipe the nut came from, at board scale 1
    [Tooltip("Time to screw down a slot post after reaching its tip")]
    [SerializeField] private float postScrewTime = 0.28f;
    [SerializeField] private float postScrewTurns = 0.5f;
    [Tooltip("Local Z rotation (degrees) of a nut sitting on a temporary slot post")]
    [SerializeField] private float slotNutRollZ = 30f;

    public void Init(RodGenerator rod, float distance)
    {
        parentRod = rod;
        Distance = distance;
        _baseScale = transform.localScale;
        _spin = 30f;
        Apply();
    }

    public void SetColor(ColorType color, bool isHidden)
    {
        colorType = color;
        hidden = isHidden;
        RefreshColor();
    }

    private void RefreshColor()
    {
        colorRenderer.sharedMaterial = _colorSO.GetNutMaterial(colorType);
        hiddenParticle.startColor =  _colorSO.GetNutMaterial(colorType).color;
        hiddenGameObject.SetActive(hidden);
        modelGameObject.SetActive(!hidden);
        //NutColors.Apply(colorRenderers, hidden ? NutColors.Hidden : NutColors.Get(colorType));
    }
    
  
    public void Reveal()
    {
        if (!hidden) return;
        hidden = false;
        RefreshColor();
        if (IsEntering) return;   // revealed while screwing on: no punch, the intro owns the scale
        hiddenParticle.Play();
        NutsAwaySfx.Play(NutsAwaySfx.Sfx.Hidden);
       
        //NutsAwayFx.Play(NutsAwayFx.Fx.HiddenOpen, transform.position, transform);
        transform.DOKill();
        transform.localScale = _baseScale;
        transform.DOPunchScale(_baseScale * 0.3f, 0.35f, 8, 0.6f).SetLink(gameObject);
    }

    public void PlaySpawn(float delay)
    {
        transform.localScale = Vector3.zero;
        transform.DOScale(_baseScale, 0.35f).SetEase(Ease.OutBack).SetDelay(delay).SetLink(gameObject);
    }

    /// <summary>
    /// Level start: the nut appears at an open end of the pipe and screws on (spinning) to its place.
    /// </summary>
    /// <param name="fromDir">-1 = enters at the pipe start, +1 = enters at the pipe end</param>
    public void PlayEnter(int fromDir, float delay)
    {
        if (parentRod == null) { PlaySpawn(delay); return; }
        _tween?.Kill();
        transform.DOKill();

        float target = Distance;
        float start = fromDir > 0 ? parentRod.Length + exitOvershoot : -exitOvershoot;
        float travel = Mathf.Abs(target - start);
        float duration = Mathf.Clamp(travel / Mathf.Max(0.1f, enterSpeed), enterMinTime, enterMaxTime);
        float spinTo = _spin;
        float spinAngle = Mathf.Min(screwSpinPerUnit * travel, duration * maxSpinSpeed);

        IsEntering = true;
        // Distance stays at the target until the move starts, so blocking / reveal checks made
        // in the same frame still see the real layout; the nut is invisible (scale 0) meanwhile.
        transform.localScale = Vector3.zero;

        var seq = DOTween.Sequence();
        seq.AppendInterval(delay);
        seq.Append(DOVirtual.Float(0f, 1f, duration, f =>
            {
                float pop = Mathf.Clamp01(f * duration / Mathf.Max(0.01f, enterPopTime));
                transform.localScale = _baseScale * DOVirtual.EasedValue(0f, 1f, pop, Ease.OutBack);
                float e = DOVirtual.EasedValue(0f, 1f, f, Ease.OutBack, 0.45f);  // fast in, soft seat at the end
                _spin = spinTo + fromDir * spinAngle * (1f - e);
                SetDistance(Mathf.LerpUnclamped(start, target, e));
            })
            .SetEase(Ease.Linear));
        seq.OnComplete(() =>
        {
            IsEntering = false;
            _spin = spinTo;
            transform.localScale = _baseScale;
            SetDistance(target);
        });
        seq.OnKill(() => IsEntering = false);
        seq.SetLink(gameObject);
        _tween = seq;
    }

    public void OnPointerClick(PointerEventData pointerEventData)
    {
        if (NutsAwayBoardZoom.HandlesPointerInput) return;
        if (NutsAwayBoardZoom.BlocksNutInput) return;
        if (!NutsAwayBoardMask.ContainsScreenPoint(pointerEventData.position)) return;
        if (parentRod != null && !IsExiting)
        {
            NutsAwayBoardZoom.NotifyNutTap();
            parentRod.Tap(this);
        }
    }

    
    /// <summary>
    /// Leave the pipe: short pull back, then unscrew along the pipe (spinning with the distance,
    /// speeding up), pop off the open end and fly to the target.
    /// </summary>
    public void Rescue(int dir, Transform target, Action onLanded, float landSize = 0f, bool alignToTarget = false)
    {
        if (IsExiting) return;
        IsExiting = true;
        _tween?.Kill();
        transform.DOKill();
        transform.localScale = _baseScale;
        StartRescueTrail();
        NutsAwayHaptics.Play(NutsAwayHaptics.Type.NutClick);

        float from = Distance;
        float end = dir > 0 ? parentRod.Length + exitOvershoot : -exitOvershoot;
        float back = from - dir * anticipation;
        float travel = Mathf.Abs(end - back);
        // ~30% quicker than before: smaller fixed start-up cost, a little more top speed
        float duration = exitStartTime + travel / Mathf.Max(0.1f, speed * exitSpeedBoost);
        NutsAwaySfx.StartSlide(anticipationTime + duration);   // ratchet while it slides, zip at the pipe end
        parentRod.Evaluate(end, out var releasePosition, out var releaseRotation);
        Vector3 releaseDirection = releaseRotation * Vector3.forward * dir;
        float releaseSpeed = Mathf.Min(flySpeed, travel / duration * 1.2f);
        // Near the screen border the slide used to be capped to the room left, so nuts on pipes ending close to
        // the edge slowed down on the way out. Keep the full slide speed; only the glide past the pipe end and
        // the speed carried into the flight are limited by the room.
        float edgeRoom = RoomToScreenEdge(releasePosition, releaseDirection);
        float spinAngle = Mathf.Min(screwSpinPerUnit * travel, duration * maxSpinSpeed);
        float spinFrom = _spin;
        float spinSign = dir > 0 ? 1f : -1f;   // unscrew direction follows the way out

        var seq = DOTween.Sequence();
        // A quick mechanical release, keeping the metal nut rigid.
        seq.Append(DOVirtual.Float(0f, 1f, anticipationTime, t =>
            {
                float k = Mathf.SmoothStep(0f, 1f, t);
                _spin = spinFrom - spinSign * 12f * k;
                SetDistance(from - dir * anticipation * k);
            })
            .SetEase(Ease.Linear));
        // Snappy launch out of the crouch (starts already moving), then carries the flight's speed out of the pipe.
        // Cubic Hermite: start tangent m0, end tangent m1 = release speed (no speed jump at release).
        float m0 = travel * Mathf.Clamp(exitLaunch, 0f, 2.5f);
        float m1 = Mathf.Clamp(releaseSpeed * duration, travel * 0.3f, travel * 2.5f);
        seq.Append(DOVirtual.Float(0f, 1f, duration, t =>
            {
                float t2 = t * t, t3 = t2 * t;
                float travelled = (t3 - 2f * t2 + t) * m0 + (-2f * t3 + 3f * t2) * travel + (t3 - t2) * m1;
                float d = back + dir * travelled;
                _spin = spinFrom - spinSign * 12f + spinSign * spinAngle * travelled / Mathf.Max(0.001f, travel);
                SetDistance(d);
            })
            .SetEase(Ease.Linear));
        float departSpeed = Mathf.Min(releaseSpeed, Mathf.Max(0.5f, edgeRoom / 0.14f));
        float glide = Mathf.Min(Mathf.Max(0f, exitHoldDistance), edgeRoom * 0.8f);
        if (glide > 0.001f)
        {
            // Keep moving at the exit speed until the hold point. Decelerating
            // here made the end of this motion feel like extra waiting time.
            float glideTime = glide / Mathf.Max(0.1f, releaseSpeed);
            float spinRate = spinAngle / Mathf.Max(0.001f, travel);
            float spinAtEnd = spinFrom - spinSign * 12f + spinSign * spinAngle;
            seq.Append(DOVirtual.Float(0f, 1f, glideTime, t =>
                {
                    float moved = glide * t;
                    _spin = spinAtEnd + spinSign * spinRate * moved;
                    SetDistance(end + dir * moved);
                })
                .SetEase(Ease.Linear));
        }
        if (exitHold > 0f)
        {
            seq.AppendInterval(exitHold);
            departSpeed = 0f;
        }
        seq.OnComplete(() =>
        {
            _departureDirection = transform.forward * dir;
            _departureSpeed = departSpeed;
            _departureSpinSpeed = spinSign * spinAngle * departSpeed / Mathf.Max(0.001f, travel);
            if (parentRod != null) parentRod.OnBeadExited(this);
            parentRod = null;
            FlyTo(target, onLanded, landSize, alignToTarget);
        });
        seq.SetLink(gameObject);
        _tween = seq;
    }

    /// <summary>
    /// Continue along the pipe's exit tangent, then arc into the socket in one motion.
    /// Finish the turn and scale change before touching down, without a rotation snap.
    /// </summary>
    /// <param name="landSize">World size (width) the nut should have when it sits on the target. 0 = keep.</param>
    public void FlyTo(Transform target, Action onLanded, float landSize = 0f, bool alignToTarget = false)
    {
        _tween?.Kill();
        transform.DOKill();
        IsExiting = true;
        DisablePipeOutline();
        if (target != null) StartRescueTrail();
        else StopRescueTrail();
        if (target == null)
        {
            _tween = transform.DOScale(0f, 0.25f).SetEase(Ease.InBack).OnComplete(() => Destroy(gameObject)).SetLink(gameObject);
            return;
        }

        // remember the nut's size on the pipe once (first flight is always off the pipe)
        if (_pipeWorldScale == Vector3.zero)
        {
            _pipeWorldScale = transform.parent != null ? Vector3.Scale(_baseScale, transform.parent.lossyScale) : _baseScale;
            // big levels shrink the board to fit; boxes and slots keep their size, so take the size at board scale 1
            var loader = NutsAwayLevelLoader.Instance;
            float fit = loader != null ? loader.BoardFit * loader.BoardZoom : 1f;
            if (fit > 1e-4f) _pipeWorldScale /= fit;
            var deformer = parentRod != null ? parentRod.GetComponentInChildren<SplineMeshDeformer>() : null;
            if (deformer != null)
                _pipeTubeRadius = deformer.TubeRadius * Mathf.Abs(deformer.transform.lossyScale.x) / Mathf.Max(1e-4f, fit);
        }
        bool fromSlot = transform.parent != null && transform.parent.GetComponentInParent<NutBox>() == null &&
                        (transform.parent.GetComponentInParent<ExtraSlot>() != null || transform.parent.GetComponentInParent<NutSlotPoint>() != null);
        transform.SetParent(null, true);
        Vector3 start = transform.position;
        Quaternion startRot = transform.rotation;
        Vector3 startScale = transform.localScale;
        Vector3 endScale = startScale;
        var cam = Camera.main;
        Vector3 toCam = cam != null ? -cam.transform.forward : Vector3.back;
        // slot post: land aligned with the post (hole on its axis), first at its tip, then screw down
        var post = landSize <= 0f ? target.GetComponent<NutSlotPoint>() : null;   // slot post or box peg
        Quaternion landRot = alignToTarget || post != null ? target.rotation : Quaternion.LookRotation(-toCam, Vector3.up);
        Vector3 Destination() => post != null ? target.position + target.forward * post.screwLength : target.position;
        Vector3 departure = _departureDirection;
        float releaseSpeed = _departureSpeed;
        float releaseSpin = _departureSpinSpeed;
        _departureDirection = Vector3.zero;
        _departureSpeed = _departureSpinSpeed = 0f;
        if (departure.sqrMagnitude < 1e-6f)
        {
            departure = (target.position - start).normalized;
            releaseSpeed = 0f;
        }
        var game = NutsAwayGame.Instance;
        float fitOnPost = game != null ? game.NutSizeInSlot : 1f;
        if (post != null && post.postRadius > 1e-4f && _pipeTubeRadius > 1e-4f)
        {
            endScale = _pipeWorldScale * (post.postRadius / _pipeTubeRadius) * fitOnPost;   // fits the post / peg like the pipe
        }
        else if (alignToTarget)
        {
            // In a box the nut is NutSizeInBox x its size on the pipe (0.8 = 80%).
            var box = target.GetComponentInParent<NutBox>();
            endScale = box != null ? _pipeWorldScale * box.NutSizeInBox : target.lossyScale;   // same size on every level
        }
        else if (landSize > 0f)
        {
            transform.rotation = landRot;
            float current = WorldSize();
            transform.rotation = startRot;
            if (current > 1e-4f) endScale = startScale * (landSize / current);
        }
        else
        {
            // temporary slot without a post: same size on every level
            endScale = _pipeWorldScale * 0.6f * fitOnPost;
        }
        float distance = Vector3.Distance(start, Destination());
        float duration = Mathf.Clamp(0.18f + distance / Mathf.Max(0.1f, flySpeed) * 0.45f, 0.26f, 0.7f);
        if (fromSlot) duration *= slotToBoxTimeScale;   // waiting nut jumping into its box: quicker
        Vector3 launchVelocity = departure * releaseSpeed;
        Vector3 screenDirection = Vector3.ProjectOnPlane(Destination() - start, toCam).normalized;
        Vector3 landingVelocity = screenDirection * Mathf.Min(2.5f, distance / duration * 0.25f);

        var seq = DOTween.Sequence();
        seq.Append(DOVirtual.Float(0f, 1f, duration, t =>
            {
                if (target == null) { _tween.Kill(); Destroy(gameObject); return; }
                Quaternion destinationRotation = alignToTarget || post != null ? target.rotation : landRot;
                Vector3 position = FlightPoint(start, Destination(), launchVelocity * duration, landingVelocity * duration, t);
                float lift = 16f * t * t * (1f - t) * (1f - t);
                position += toCam * Mathf.Min(flyArc, distance * 0.15f) * lift;
                float carry = Mathf.Max(0.01f, flightSpinCarry);
                float carryTurn = releaseSpin * carry * (1f - Mathf.Exp(-t * duration / carry));   // keeps turning, slowing down
                float alignment = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(faceStart, 1f, t));
                Quaternion rotation = Quaternion.Slerp(startRot, destinationRotation, alignment)
                                      * Quaternion.AngleAxis(carryTurn * (1f - alignment), Vector3.forward);
                transform.SetPositionAndRotation(position, rotation);
                transform.localScale = Vector3.Lerp(startScale, endScale, Mathf.SmoothStep(0f, 1f, t));
            })
            .SetEase(Ease.Linear));
        seq.OnComplete(() =>
        {
            StopRescueTrail();
            if (target == null) return;
            if (alignToTarget || post != null) landRot = target.rotation;
            transform.SetPositionAndRotation(Destination(), landRot);
            transform.localScale = endScale;
            transform.SetParent(target, true);
            _baseScale = transform.localScale;
            if (post == null)
            {
                Land();
                onLanded?.Invoke();
                return;
            }
           
       
            Vector3 from = transform.localPosition;
            bool onStand = target.GetComponentInParent<NutBox>() == null;  
            if (onStand)
            {
                var slot = target.GetComponentInParent<ExtraSlot>();
                slot.PlayStandHit();
            }
            float roll = onStand ? slotNutRollZ : 0f;
            _tween = DOVirtual.Float(0f, 1f, Mathf.Max(0.05f, postScrewTime), s =>
                {
                    transform.localPosition = Vector3.LerpUnclamped(from, Vector3.zero, s);
                    transform.localRotation = Quaternion.AngleAxis(roll + 360f * postScrewTurns * (1f - s), Vector3.forward);
                })
                .SetEase(Ease.OutQuad)
                .OnComplete(() =>
                {
                    NutsAwaySfx.Play(NutsAwaySfx.Sfx.NutIn);   
                    transform.localPosition = Vector3.zero;
                    transform.localRotation = Quaternion.Euler(0f, 0f, roll);
                   
                    Land(false);
                    onLanded?.Invoke();
                })
                .SetLink(gameObject);
        });
        seq.SetLink(gameObject);
        _tween = seq;
    }

    private void StartRescueTrail()
    {
        if (_rescueTrail != null || rescueTrailPrefab == null) return;
        _rescueTrail = Instantiate(rescueTrailPrefab, TrailPosition(), rescueTrailPrefab.transform.rotation);
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(_rescueTrail.gameObject, gameObject.scene);
        _rescueTrail.transform.localScale = Vector3.Scale(rescueTrailPrefab.transform.localScale, transform.lossyScale);
        _rescueTrail.Play(true);
    }

    private void LateUpdate()
    {
        // The emitter follows position only, so the nut's screw spin and landing
        // scale cannot rotate or drag the particles already left along its path.
        if (_rescueTrail != null) _rescueTrail.transform.position = TrailPosition();
    }

    private void StopRescueTrail()
    {
        if (_rescueTrail == null) return;
        var trail = _rescueTrail;
        _rescueTrail = null;
        trail.transform.position = TrailPosition();
        trail.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        float fade = 0f;
        foreach (var system in trail.GetComponentsInChildren<ParticleSystem>())
        {
            var main = system.main;
            fade = Mathf.Max(fade, main.startLifetime.constantMax / Mathf.Max(.01f, main.simulationSpeed));
        }
        Destroy(trail.gameObject, fade + .1f);
    }

    private void OnDisable()
    {
        // A level reset removes active emitters immediately.
        if (_rescueTrail != null) Destroy(_rescueTrail.gameObject);
        _rescueTrail = null;
    }

    private void DisablePipeOutline()
    {
        if (_pipeOutlineRemoved) return;
        int collectedLayer = LayerMask.NameToLayer("CollectedNut");
        if (collectedLayer < 0) return;
        // Free Outline selects the pipe nuts on layer 9 (Col). Keep their
        // materials and lighting intact, and exclude all model/hidden variants.
        foreach (var child in GetComponentsInChildren<Transform>(true))
            if (child.gameObject.layer == 9) child.gameObject.layer = collectedLayer;
        _pipeOutlineRemoved = true;
    }

    /// <summary>World distance along direction before the point reaches 3% from the screen edge.</summary>
    private static float RoomToScreenEdge(Vector3 position, Vector3 direction)
    {
        var camera = Camera.main;
        if (camera == null) return float.PositiveInfinity;
        Vector3 viewport = camera.WorldToViewportPoint(position);
        Vector3 step = camera.WorldToViewportPoint(position + direction) - viewport;
        float room = float.PositiveInfinity;
        if (step.x > 0.001f) room = Mathf.Min(room, (0.97f - viewport.x) / step.x);
        else if (step.x < -0.001f) room = Mathf.Min(room, (0.03f - viewport.x) / step.x);
        if (step.y > 0.001f) room = Mathf.Min(room, (0.97f - viewport.y) / step.y);
        else if (step.y < -0.001f) room = Mathf.Min(room, (0.03f - viewport.y) / step.y);
        return Mathf.Max(0f, room / Mathf.Max(0.0001f, direction.magnitude));
    }

    private static Vector3 FlightPoint(Vector3 start, Vector3 end, Vector3 launchTangent, Vector3 landingTangent, float t)
    {
        float t2 = t * t;
        float t3 = t2 * t;
        float t4 = t3 * t;
        float t5 = t4 * t;
        float blend = 10f * t3 - 15f * t4 + 6f * t5;
        return Vector3.LerpUnclamped(start, end, blend)
               + launchTangent * (t - 6f * t3 + 8f * t4 - 3f * t5)
               + landingTangent * (-4f * t3 + 7f * t4 - 3f * t5);
    }

    private float WorldSize()
    {
        bool any = false;
        var b = new Bounds();
      
            if (colorRenderer == null) return 0f;
            if (!any) { b = colorRenderer.bounds; any = true; }
            else b.Encapsulate(colorRenderer.bounds);
       
        return any ? Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z)) : 0f;
    }

    
    [Header("Blocked tap")]
    [Tooltip("Speed (units/s) of the 'can't leave' run towards what blocks the nut")]
    [SerializeField] private float blockedRunSpeed = 9f;

    /// <summary>
    /// Wrong tap: the nut unscrews towards what is in its way, hits it and screws back to its place.
    /// target = where it touches the obstacle (pipe distance). onHit runs at the moment of impact.
    /// </summary>
    public void BumpTo(float target, int dir, Action onHit = null, Func<Vector3> hitPosition = null, bool playHitParticles = true)
    {
        if (IsMoving || IsExiting || parentRod == null) return;
        float from = Distance;
        float travel = (target - from) * dir;
        if (travel < 0.06f) { Bump(dir); if (playHitParticles) WrongTapFx(dir, hitPosition?.Invoke()); else WrongTapSound(); onHit?.Invoke(); return; }

        float spinFrom = _spin, spinSign = dir > 0 ? 1f : -1f;
        float spinTotal = screwSpinPerUnit * travel;
        float goTime = Mathf.Clamp(travel / Mathf.Max(0.1f, blockedRunSpeed), 0.09f, 0.4f);
        float backTime = Mathf.Clamp(goTime * 1.5f, 0.16f, 0.55f);

        var seq = DOTween.Sequence();
        seq.Append(DOVirtual.Float(0f, 1f, goTime, k =>
            {
                _spin = spinFrom + spinSign * spinTotal * k;
                SetDistance(Mathf.LerpUnclamped(from, target, k));
            })
            .SetEase(Ease.InQuad));                       // speeds up into the obstacle
        seq.AppendCallback(() => { if (playHitParticles) WrongTapFx(dir, hitPosition?.Invoke()); else WrongTapSound(); onHit?.Invoke(); });
        seq.Append(DOVirtual.Float(1f, 0f, backTime, k =>
            {
                _spin = spinFrom + spinSign * spinTotal * k;
                SetDistance(Mathf.LerpUnclamped(from, target, k));
            })
            .SetEase(Ease.OutBack, 0.9f));                // bounces back home with a soft settle
        seq.OnComplete(() => { _spin = spinFrom; SetDistance(from); });
        seq.SetLink(gameObject);
        _tween = seq;
    }

    /// <summary>Particles where the nut touches what blocks it (front face of the nut).</summary>
    /// <summary>Wrong sound + haptic. Also used when the blocking pipe flashes red instead of the hit particles.</summary>
    private static void WrongTapSound()
    {
        NutsAwaySfx.Play(NutsAwaySfx.Sfx.Wrong);
        NutsAwayHaptics.Play(NutsAwayHaptics.Type.Wrong);
    }

    private void WrongTapFx(int dir, Vector3? hitPosition = null)
    {
        WrongTapSound();
        // Follow the pipe tangent without inheriting the nut's screw spin.
        parentRod.Evaluate(Distance, out var position, out var pipeRotation);
        Vector3 direction = pipeRotation * Vector3.forward * dir;
        Vector3 extent = colorRenderer != null ? colorRenderer.bounds.extents : Vector3.one * (transform.lossyScale.z * .25f);
        float half = Vector3.Dot(extent, new Vector3(Mathf.Abs(direction.x), Mathf.Abs(direction.y), Mathf.Abs(direction.z))) + .02f;
        Quaternion rotation = Quaternion.LookRotation(direction, pipeRotation * Vector3.up);
        NutsAwayFx.Play(NutsAwayFx.Fx.WrongTapHit, hitPosition ?? position + direction * half, transform, rotation);
    }

    public void Bump(int dir)
    {
        if (IsMoving || IsExiting || parentRod == null) return;
        float from = Distance;
        _tween = DOTween.To(() => 0f, x => SetDistance(from + x * dir), bumpAmount, 0.075f)
            .SetEase(Ease.OutQuad)
            .SetLoops(2, LoopType.Yoyo)
            .OnComplete(() => SetDistance(from))
            .SetLink(gameObject);
    }

    private void Land(bool playSound = true)
    {
        if (playSound) NutsAwaySfx.Play(NutsAwaySfx.Sfx.NutIn);
        transform.DOKill();
        Vector3 position = transform.localPosition;
        Quaternion rotation = transform.localRotation;
        Vector3 toCamera = Camera.main != null ? -Camera.main.transform.forward : Vector3.back;
        Vector3 normal = transform.parent != null ? transform.parent.InverseTransformVector(toCamera) : toCamera;
        float amount = Mathf.Clamp(landPunch, 0f, 0.045f);
        _tween = DOVirtual.Float(0f, 1f, Mathf.Clamp(screwTime, 0.12f, 0.2f), t =>
            {
                float contact = Mathf.Sin(t * Mathf.PI) * Mathf.Exp(-4f * t);
                transform.localPosition = position + normal * (amount * contact);
                transform.localRotation = rotation * Quaternion.AngleAxis(3f * contact, Vector3.right);
            })
            .SetEase(Ease.Linear)
            .OnComplete(() =>
            {
                transform.localPosition = position;
                transform.localRotation = rotation;
                transform.localScale = _baseScale;
            })
            .SetLink(gameObject);
    }

    private void SetDistance(float d)
    {
        Distance = d;
        Apply();
    }

    private void Apply()
    {
        if (parentRod == null) return;
        parentRod.Evaluate(Distance, out var pos, out var rot);
        transform.SetPositionAndRotation(pos, rot * Quaternion.AngleAxis(_spin, Vector3.forward));
        if (hiddenGameObject != null)
        {
            // The texture reads along the pipe axis. Reverse only the hidden visual
            // when the spline points down, so its question marks stay upright.
            var camera = Camera.main;
            Vector3 screenUp = camera != null ? camera.transform.up : Vector3.up;
            bool pointsDown = Vector3.Dot(rot * Vector3.forward, screenUp) < -0.001f;
            hiddenGameObject.transform.localRotation = pointsDown
                ? Quaternion.Euler(0f, 180f, 0f)
                : Quaternion.identity;
        }
    }

    public void RefreshBoardZoom(float ratio)
    {
        if (parentRod == null || IsExiting) return;
        _baseScale *= ratio;
        transform.localScale *= ratio;
        Apply();
    }
}
