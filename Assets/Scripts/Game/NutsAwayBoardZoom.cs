using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>Pinch/wheel zoom of the board only. Finger or mouse drag pans it.</summary>
[DefaultExecutionOrder(-100)]
public class NutsAwayBoardZoom : MonoBehaviour
{
    [SerializeField, Range(0.5f, 1f)] private float minZoom = 0.7f;
    [SerializeField, Range(1f, 3f)] private float maxZoom = 5f;
    [SerializeField] private float wheelSensitivity = 0.12f;
    [Tooltip("Zoom response time in seconds. Smaller values follow the fingers more closely.")]
    [SerializeField, Min(0.01f)] private float zoomSmoothTime = 0.065f;
    [Tooltip("Drag follow time in seconds, including the short settle after release.")]
    [SerializeField, Min(0.01f)] private float dragSmoothTime = 0.055f;
    private Vector3 _pendingPan;
    private float _targetZoom = 1f;
    private Vector2 _zoomFocus;
    public float Zoom { get; private set; } = 1f;
    public static bool BlocksNutInput => Input.touchCount > 1 || Time.unscaledTime < _suppressUntil;
    private static float _suppressUntil;
    private static int _lastNutTapFrame = -1;
    public static void NotifyNutTap() => _lastNutTapFrame = Time.frameCount;
    private static NutsAwayBoardZoom _touchInputOwner;
    public static bool HandlesPointerInput => _touchInputOwner != null &&
        _touchInputOwner.isActiveAndEnabled && _touchInputOwner._ready;
    public static bool HandlesTouchInput => HandlesPointerInput &&
        (Application.isMobilePlatform || Input.touchCount > 0);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetInputSuppression()
    {
        // Play Mode can restart its clock without reloading static fields.
        _suppressUntil = 0f;
        _lastNutTapFrame = -1;
        _touchInputOwner = null;
    }
    private NutsAwayLevelLoader _loader;
    private Transform _board;
    private Camera _camera;
    private Vector3 _basePosition, _baseScale, _localCenter;
    private Bounds _bounds;
    private bool _ready, _pendingSetup, _pinching, _mousePanning, _touchConsumed;
    private float _previousSpan;
    private Vector2 _previousCenter;
    private bool _dragCandidate, _dragging;
    private Vector2 _dragStart, _dragPrevious;
    private Bead _touchTapCandidate, _pendingTouchTap;
    private Vector2 _touchRelease;
    private float _pendingTapExpires;
    private Vector2 _lastScreenSize;
    private Vector3? _homePosition;

    [Header("Level start zoom")]
    [SerializeField, Range(0.5f, 1f)] private float introStartScale = 0.7f;
     private float introZoomTime = 0.35f;
    [SerializeField] private DG.Tweening.Ease introZoomEase = DG.Tweening.Ease.OutSine;
    private float _introT = -1f;      // < 0: not playing
    private bool _introStarted;       // false: waiting for the loading screen and the nuts' entry
    private static NutsAwayBoardZoom _introOwner;
    /// <summary>The level-start zoom is waiting or playing: the board's scale is not final yet.</summary>
    public static bool IntroZooming => _introOwner != null && _introOwner._introT >= 0f;
    private float _introK = 1f;       // current factor on top of the fitted size
    private Vector3 _introLocalPivot, _introPivot, _fittedPosition, _fittedScale;
    private float _lastTop;
    private readonly List<RaycastResult> _uiHits = new List<RaycastResult>();
    private readonly List<MeshRenderer> _touchRenderers = new List<MeshRenderer>();
    private PointerEventData _uiPointer;
    private EventSystem _uiEventSystem;

    private void OnEnable()
    {
        _touchInputOwner = this;
        _loader = GetComponent<NutsAwayLevelLoader>();
        if (GetComponent<NutsAwayBoardMask>() == null) gameObject.AddComponent<NutsAwayBoardMask>();
        if (_loader != null) _loader.LevelLoaded += OnLevelLoaded;
    }

    private void OnDisable()
    {
        _pendingTouchTap = null;
        ResetInputSuppression();
        if (_loader != null) _loader.LevelLoaded -= OnLevelLoaded;
        ResetZoom();
        _pinching = _touchConsumed = _mousePanning = false;
        EndDrag();
    }

    private void OnLevelLoaded(NutsAwayLevelLoader.LevelData level)
    {
        _pendingTouchTap = null;
        ResetInputSuppression();
        _touchInputOwner = this;
        _board = _loader.BoardRoot;
        _camera = Camera.main;
        _basePosition = _introT >= 0f ? _fittedPosition : _board.position;
        _baseScale = _introT >= 0f ? _fittedScale : _board.localScale;
        Zoom = 1f;
        _targetZoom = Zoom;
        _pendingPan = Vector3.zero;
        _ready = false;
        _pendingSetup = true;
        _pinching = _touchConsumed = _mousePanning = false;
        EndDrag();
    }

    /// <summary>
    /// Called by the loader after the pipes are built but before they appear. Shrinks the board to its fitted size
    /// right away, so big levels do not snap smaller after the intro. Nuts are not spawned yet: a nut radius margin
    /// (slightly generous) is added, so FinishSetup later finds the board already fits and does not change it.
    /// </summary>
    public void PreFit()
    {
        if (_loader == null) return;
        _board = _loader.BoardRoot;
        _camera = Camera.main;
        if (_board == null || _camera == null) return;
        _introT = -1f;
        _introK = 1f;
        if (_homePosition == null) _homePosition = _board.position;
        _board.position = _homePosition.Value;
        NutsAwayBoardMask.MeasureNow();
        bool any = false;
        foreach (var rod in _loader.Pipes)
        {
            if (rod == null) continue;
            float margin = rod.NutWorldRadius * 1.05f;
            foreach (var mf in rod.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                var mb = mf.sharedMesh.bounds;
                for (int c = 0; c < 8; c++)
                {
                    var p = mf.transform.TransformPoint(mb.center + Vector3.Scale(mb.extents,
                        new Vector3((c & 1) == 0 ? -1 : 1, (c & 2) == 0 ? -1 : 1, (c & 4) == 0 ? -1 : 1)));
                    var nut = new Bounds(p, Vector3.one * margin * 2f);
                    if (!any) { _bounds = nut; any = true; }
                    else _bounds.Encapsulate(nut);
                }
            }
        }
        if (!any) return;
        _basePosition = _board.position;
        _baseScale = _board.localScale;
        _localCenter = _board.InverseTransformPoint(_bounds.center);
        Zoom = 1f;
        _ready = true;
        ChangeZoom(1f, ScreenCenter, ScreenCenter, false);   // clamps to the fitted size and places the board
        _ready = false;
        Zoom = 1f;   // the fitted scale becomes the new base in OnLevelLoaded
        _targetZoom = 1f;
        StartIntroZoom();
    }

    /// <summary>Level start: the board appears a bit smaller and eases up to its fitted size.</summary>
    private void StartIntroZoom()
    {
        // The swipe between the first levels moves the board itself; it is the intro there.
        if (introStartScale >= 0.999f || introZoomTime <= 0f || NutsAwayLevelSwipe.Busy) return;
        _fittedPosition = _board.position;
        _fittedScale = _board.localScale;
        _introLocalPivot = _localCenter;   // centre of the board's contents
        _introPivot = _board.TransformPoint(_introLocalPivot);
        _introT = 0f;
        _introStarted = false;
        _introOwner = this;
        SetIntroScale(introStartScale);
    }

    private void UpdateIntroZoom()
    {
        if (_introT < 0f || _board == null) return;
        if (!_introStarted)
        {
            // stay small until the loading screen is fully gone and every nut has finished its entry
            if (NutsAwayLoadingPanel.Covering || !_pendingSetup || IsBoardMoving()) return;
            _introStarted = true;
        }
        _introT += Mathf.Min(Time.deltaTime, 1f / 30f) / introZoomTime;   // a load hitch must not skip the zoom
        if (_introT >= 1f)
        {
            SetIntroScale(1f);
            _introT = -1f;
            return;
        }
        SetIntroScale(Mathf.LerpUnclamped(introStartScale, 1f, DG.Tweening.DOVirtual.EasedValue(0f, 1f, _introT, introZoomEase)));
    }

    private void SetIntroScale(float k)
    {
        _board.localScale = _fittedScale * k;
        if (k >= 1f) _board.position = _fittedPosition;
        else _board.position += _introPivot - _board.TransformPoint(_introLocalPivot);   // scale around the board's centre
        float ratio = k / _introK;
        _introK = k;
        if (!Mathf.Approximately(ratio, 1f)) RefreshNuts(ratio);   // nuts live outside the board
    }

    private void FinishSetup()
    {
        bool any = false;
        foreach (var rod in _loader.Pipes)
        {
            foreach (var renderer in rod.GetComponentsInChildren<MeshRenderer>())
            {
                if (!any) { _bounds = renderer.bounds; any = true; }
                else _bounds.Encapsulate(renderer.bounds);
            }
            // Nuts live outside the board hierarchy; include their full mesh, not just the pipe.
            foreach (var nut in rod.Beads)
                if (nut != null) foreach (var renderer in nut.GetComponentsInChildren<MeshRenderer>())
                {
                    if (!any) { _bounds = renderer.bounds; any = true; }
                    else _bounds.Encapsulate(renderer.bounds);
                }
        }
        _localCenter = _board.InverseTransformPoint(_bounds.center);
        _ready = any && _camera != null;
        _pendingSetup = false;
        if (_ready)
        {
            ChangeZoom(Zoom, ScreenCenter, ScreenCenter);
            _targetZoom = Zoom;
        }
    }

    public void ResetZoom()
    {
        if (_ready && _board != null)
        {
            float ratio = 1f / Zoom;
            _board.SetPositionAndRotation(_basePosition, _board.rotation);
            _board.localScale = _baseScale;
            RefreshNuts(ratio);
        }
        Zoom = 1f;
        _targetZoom = Zoom;
        _pendingPan = Vector3.zero;
        _ready = _pendingSetup = false;
    }

    private void Update()
    {
        UpdateIntroZoom();
        if (_pendingSetup && _introT < 0f && !IsBoardMoving()) FinishSetup();
        if (_ready && (_lastScreenSize != new Vector2(Screen.width, Screen.height) ||
            !Mathf.Approximately(_lastTop, NutsAwayBoardMask.TopViewport)))
        {
            ChangeZoom(Zoom, ScreenCenter, ScreenCenter);
            _targetZoom = Zoom;
            _pendingPan = Vector3.zero;
        }
        if (_touchConsumed)
        {
            _suppressUntil = Time.unscaledTime + 0.15f;
            if (Input.touchCount == 0) _touchConsumed = false;
        }
        if (!_ready || Time.timeScale <= 0f)
        {
            _pinching = _mousePanning = false;
            EndDrag();
            return;
        }
        if (Input.touchCount >= 2)
        {
            EndDrag();
            var a = Input.GetTouch(0);
            var b = Input.GetTouch(1);
            Vector2 center = (a.position + b.position) * 0.5f;
            float span = Vector2.Distance(a.position, b.position);
            if (!_pinching)
            {
                if (!CanStart(a.position) || !CanStart(b.position)) return;
                _pinching = _touchConsumed = true;
                _targetZoom = Zoom;
                _pendingPan = Vector3.zero;
            }
            else if (_previousSpan > 1f && span > 1f)
            {
                QueuePan(_previousCenter, center);
                RequestZoom(_targetZoom * span / _previousSpan, center);
            }
            _previousSpan = span;
            _previousCenter = center;
            _suppressUntil = Time.unscaledTime + 0.15f;
            return;
        }
        _pinching = false;
        if (Input.touchCount == 1)
        {
            var touch = Input.GetTouch(0);
            if (touch.phase == TouchPhase.Began)
            {
                BeginDrag(touch.position);
                // A fresh finger is a new gesture, even immediately after a pan.
                _touchConsumed = false;
                _suppressUntil = 0f;
            }
            ContinueDrag(touch.position);
            if (touch.phase == TouchPhase.Ended && !_dragging && !_touchConsumed &&
                _touchTapCandidate != null && CanStart(touch.position))
            {
                QueueNutTap(touch.position);
            }
            if (touch.phase == TouchPhase.Ended || touch.phase == TouchPhase.Canceled) EndDrag();
            return;
        }
        Vector2 mouse = Input.mousePosition;
        if (Input.GetMouseButtonDown(0)) BeginDrag(mouse);
        if (Input.GetMouseButton(0) || Input.GetMouseButtonUp(0)) ContinueDrag(mouse);
        if (Input.GetMouseButtonUp(0) && !_dragging && _touchTapCandidate != null && CanStart(mouse))
            QueueNutTap(mouse);
        if (!Input.GetMouseButton(0)) EndDrag();
        float wheel = Input.mouseScrollDelta.y;
        if (Mathf.Abs(wheel) > 0.001f && CanStart(mouse))
        {
            RequestZoom(_targetZoom * Mathf.Exp(wheel * wheelSensitivity), mouse);
            _suppressUntil = Time.unscaledTime + 0.15f;
        }
        if (Input.GetMouseButtonDown(2) && CanStart(mouse))
        {
            _mousePanning = true;
            _previousCenter = mouse;
            _pendingPan = Vector3.zero;
            _targetZoom = Zoom;
        }
        if (!Input.GetMouseButton(2)) _mousePanning = false;
        if (_mousePanning)
        {
            QueuePan(_previousCenter, mouse);
            _previousCenter = mouse;
            _suppressUntil = Time.unscaledTime + 0.15f;
        }
    }

    private void BeginDrag(Vector2 screen)
    {
        // Stop a zoom tail before picking a nut or starting a new pan.
        _targetZoom = Zoom;
        _pendingPan = Vector3.zero;
        _pendingTouchTap = null;
        _dragCandidate = CanStart(screen);
        _touchTapCandidate = _dragCandidate ? FindTouchNut(screen) : null;
        _suppressUntil = 0f;
        _dragging = false;
        _dragStart = _dragPrevious = screen;
    }

    private void ContinueDrag(Vector2 screen)
    {
        if (!_dragCandidate) return;
        float threshold = Input.touchCount > 0
            ? TouchDragThreshold * (_touchTapCandidate != null ? 1.75f : 1f)
            : Mathf.Max(10f, Screen.height * 0.008f) * (_touchTapCandidate != null ? 1.75f : 1f);
        if (!_dragging && (screen - _dragStart).sqrMagnitude < threshold * threshold) return;
        _dragging = true;
        _suppressUntil = Time.unscaledTime + 0.15f;
        if (Input.touchCount > 0) _touchConsumed = true;
        QueuePan(_dragPrevious, screen);
        _dragPrevious = screen;
    }

    private void EndDrag()
    {
        _dragCandidate = _dragging = false;
        _touchTapCandidate = null;
    }

    private float TouchDragThreshold => Screen.dpi >= 72f && Screen.dpi <= 1000f
        ? Mathf.Clamp(Screen.dpi * 0.12f, Screen.height * 0.012f, Screen.height * 0.025f)
        : Screen.height * 0.018f;

    private void LateUpdate()
    {
        if (_ready)
        {
            Vector3 before = _board.position;
            float previousZoom = Zoom;
            SmoothPan();
            SmoothZoom();
            // Pan and zoom can run together; evaluate each nut only once.
            if (_board.position != before || Zoom != previousZoom) RefreshNuts(Zoom / previousZoom);
        }
        var nut = _pendingTouchTap;
        if (nut == null) return;
        if (!_ready || Time.unscaledTime > _pendingTapExpires || BlocksNutInput ||
            Time.timeScale <= 0f || !CanStart(_touchRelease) || nut.IsExiting ||
            nut.ParentRod == null || nut.ParentRod.IsIntroPlaying)
        {
            _pendingTouchTap = null;
            return;
        }
        // Keep a deliberate tap through the end of a short bump/settle rather
        // than losing it between pointer-down and pointer-up.
        if (nut.IsMoving || _lastNutTapFrame == Time.frameCount) return;
        _pendingTouchTap = null;
        NotifyNutTap();
        nut.ParentRod.Tap(nut);
    }

    private void QueueNutTap(Vector2 screen)
    {
        _pendingTouchTap = _touchTapCandidate;
        _touchRelease = screen;
        _pendingTapExpires = Time.unscaledTime + .35f;
    }

    private Bead FindTouchNut(Vector2 screen)
    {
        Bead closest = null;
        float bestGap = float.PositiveInfinity, bestCenter = float.PositiveInfinity;
        float padding = Screen.dpi >= 72f && Screen.dpi <= 1000f
            ? Mathf.Clamp(Screen.dpi * 0.16f, Screen.width * 0.045f, Screen.width * 0.075f)
            : Screen.width * 0.06f;
        foreach (var rod in _loader.Pipes)
        {
            if (rod == null || rod.IsIntroPlaying) continue;
            foreach (var nut in rod.Beads)
            {
                if (nut == null || nut.IsExiting || !nut.gameObject.activeInHierarchy) continue;
                Vector2 min = Vector2.positiveInfinity, max = Vector2.negativeInfinity;
                _touchRenderers.Clear();
                nut.GetComponentsInChildren(false, _touchRenderers);
                foreach (var renderer in _touchRenderers)
                {
                    if (!renderer.enabled) continue;
                    Bounds bounds = renderer.bounds;
                    for (int i = 0; i < 8; i++)
                    {
                        Vector3 corner = bounds.center + Vector3.Scale(bounds.extents,
                            new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
                        Vector3 projected = _camera.WorldToScreenPoint(corner);
                        if (projected.z <= 0f) continue;
                        min = Vector2.Min(min, projected);
                        max = Vector2.Max(max, projected);
                    }
                }
                if (float.IsInfinity(min.x)) continue;
                Vector2 nearest = new Vector2(Mathf.Clamp(screen.x, min.x, max.x), Mathf.Clamp(screen.y, min.y, max.y));
                float gap = (screen - nearest).sqrMagnitude;
                float center = (screen - (min + max) * 0.5f).sqrMagnitude;
                if (gap > padding * padding || gap > bestGap ||
                    (Mathf.Approximately(gap, bestGap) && center >= bestCenter)) continue;
                closest = nut;
                bestGap = gap;
                bestCenter = center;
            }
        }
        return closest;
    }

    private bool IsBoardMoving()
    {
        foreach (var rod in _loader.Pipes)
        {
            if (rod.IsIntroPlaying || rod.HasExitingBeads) return true;
            foreach (var nut in rod.Beads)
                if (nut != null && (nut.IsMoving || nut.IsEntering)) return true;
        }
        return false;
    }

    private bool CanStart(Vector2 screen)
    {
        if (!NutsAwayBoardMask.ContainsScreenPoint(screen)) return false;
        if (_camera == null) return false;
        var events = EventSystem.current;
        if (events == null) return true;
        _uiHits.Clear();
        if (_uiPointer == null || _uiEventSystem != events)
        {
            _uiEventSystem = events;
            _uiPointer = new PointerEventData(events);
        }
        _uiPointer.Reset();
        _uiPointer.position = screen;
        events.RaycastAll(_uiPointer, _uiHits);
        foreach (var hit in _uiHits)
        {
            if (!(hit.module is GraphicRaycaster)) continue;
            // Backgrounds and decorative Images can cover the whole screen.
            // Only UI controls that actually handle input should block nuts.
            var target = hit.gameObject;
            if (target.GetComponentInParent<Selectable>() != null ||
                target.GetComponentInParent<IPointerClickHandler>() != null ||
                target.GetComponentInParent<IPointerDownHandler>() != null ||
                target.GetComponentInParent<IDragHandler>() != null) return false;
        }
        return true;
    }

    private Vector3 OnBoardPlane(Vector2 screen)
    {
        var plane = new Plane(_camera.transform.forward, _bounds.center);
        var ray = _camera.ScreenPointToRay(screen);
        return plane.Raycast(ray, out float distance) ? ray.GetPoint(distance) : _bounds.center;
    }

    private void RequestZoom(float zoom, Vector2 focus)
    {
        if (!_ready || IsBoardMoving()) return;
        _targetZoom = ClampZoom(zoom);
        _zoomFocus = focus;
    }

    private void QueuePan(Vector2 previousFocus, Vector2 focus)
    {
        if (!_ready || IsBoardMoving()) return;
        _pendingPan += OnBoardPlane(focus) - OnBoardPlane(previousFocus);
    }

    private void SmoothPan()
    {
        if (!_ready || Time.timeScale <= 0f) return;
        if (_pendingPan.sqrMagnitude < 0.00000001f) { _pendingPan = Vector3.zero; return; }
        if (IsBoardMoving()) { _pendingPan = Vector3.zero; return; }
        float blend = 1f - Mathf.Exp(-Time.unscaledDeltaTime / Mathf.Max(0.01f, dragSmoothTime));
        Vector3 step = _pendingPan * blend;
        if (_pendingPan.sqrMagnitude < 0.000001f) step = _pendingPan;
        Vector3 before = _board.position;
        Vector2 focus = _camera.WorldToScreenPoint(OnBoardPlane(ScreenCenter) + step);
        ChangeZoom(Zoom, ScreenCenter, focus, false);
        _pendingPan -= step;
        // Discard movement resisted by the bounds, so reversing away from an
        // edge responds immediately instead of paying off accumulated drag.
        Vector3 blocked = step - (_board.position - before);
        if (Mathf.Abs(blocked.x) > 0.00001f) _pendingPan.x = 0f;
        if (Mathf.Abs(blocked.y) > 0.00001f) _pendingPan.y = 0f;
        if (Mathf.Abs(blocked.z) > 0.00001f) _pendingPan.z = 0f;
    }

    private float ClampZoom(float zoom)
    {
        Vector3 up = _camera.transform.up;
        float bottom = Vector3.Dot(OnBoardPlane(new Vector2(Screen.width * 0.5f, Screen.height * BottomViewport)), up);
        float top = Vector3.Dot(OnBoardPlane(new Vector2(Screen.width * 0.5f,
            Screen.height * NutsAwayBoardMask.TopViewport)), up);
        float halfHeight = Vector3.Dot(_bounds.extents, new Vector3(Mathf.Abs(up.x), Mathf.Abs(up.y), Mathf.Abs(up.z)));
        float limit = Mathf.Min(maxZoom, Mathf.Max(0.01f, (top - bottom) / Mathf.Max(0.001f, halfHeight * 2f)));
        return Mathf.Clamp(zoom, Mathf.Min(minZoom, limit), limit);
    }

    private void SmoothZoom()
    {
        if (!_ready || Time.timeScale <= 0f) return;
        if (Mathf.Abs(Zoom - _targetZoom) < 0.00001f) return;
        if (IsBoardMoving()) { _targetZoom = Zoom; return; }
        _targetZoom = ClampZoom(_targetZoom);
        if (Mathf.Abs(Zoom - _targetZoom) < 0.00001f) return;
        float blend = 1f - Mathf.Exp(-Time.unscaledDeltaTime / Mathf.Max(0.01f, zoomSmoothTime));
        float next = Mathf.Lerp(Zoom, _targetZoom, blend);
        if (Mathf.Abs(next - _targetZoom) < 0.0005f) next = _targetZoom;
        ChangeZoom(next, _zoomFocus, _zoomFocus, false);
    }

    public void ChangeZoom(float zoom, Vector2 previousFocus, Vector2 focus, bool refreshNuts = true)
    {
        if (!_ready || IsBoardMoving()) return;
        Vector3 up = _camera.transform.up;
        float bottom = Vector3.Dot(OnBoardPlane(new Vector2(Screen.width * 0.5f, Screen.height * BottomViewport)), up);
        float top = Vector3.Dot(OnBoardPlane(new Vector2(Screen.width * 0.5f,
            Screen.height * NutsAwayBoardMask.TopViewport)), up);
        float halfHeight = Vector3.Dot(_bounds.extents, new Vector3(Mathf.Abs(up.x), Mathf.Abs(up.y), Mathf.Abs(up.z)));
        zoom = ClampZoom(zoom);
        Vector3 before = OnBoardPlane(previousFocus);
        Vector3 after = OnBoardPlane(focus);
        Vector3 localFocus = _board.InverseTransformPoint(before);
        float ratio = zoom / Zoom;
        _board.localScale = _baseScale * zoom;
        _board.position += after - _board.TransformPoint(localFocus);
        Zoom = zoom;
        // Keep the full height below the slots instead of cutting off meshes with a shader mask.
        Vector3 center = _board.TransformPoint(_localCenter);
        Vector3 offset = center - _bounds.center;
        float extra = Mathf.Max(0f, zoom - 1f) + 0.5f;
        offset.x = Mathf.Clamp(offset.x, -_bounds.extents.x * extra, _bounds.extents.x * extra);
        offset.y = Mathf.Clamp(offset.y, -_bounds.extents.y * extra, _bounds.extents.y * extra);
        offset.z = 0f;
        _board.position += _bounds.center + offset - center;
        center = _board.TransformPoint(_localCenter);
        float centerHeight = Vector3.Dot(center, up);
        float clampedHeight = Mathf.Clamp(centerHeight, bottom + halfHeight * zoom, top - halfHeight * zoom);
        _board.position += up * (clampedHeight - centerHeight);
        if (refreshNuts) RefreshNuts(ratio);
        _lastScreenSize = new Vector2(Screen.width, Screen.height);
        _lastTop = NutsAwayBoardMask.TopViewport;
    }

    private Vector2 ScreenCenter => new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);

    /// <summary>Lowest usable screen height for the board: just above the home indicator / safe area.</summary>
    private static float BottomViewport =>
        Mathf.Max(0.01f, Screen.height > 0 ? Screen.safeArea.yMin / Screen.height + 0.005f : 0.01f);


    private void RefreshNuts(float ratio)
    {
        foreach (var rod in _loader.Pipes)
            foreach (var nut in rod.Beads)
                if (nut != null) nut.RefreshBoardZoom(ratio);
    }
}
