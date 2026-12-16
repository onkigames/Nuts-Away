using System.Collections.Generic;
using UnityEngine;

/// <summary>Defines the space below the slots for zoom and drag. Does not clip geometry.</summary>
[DefaultExecutionOrder(100)]
public class NutsAwayBoardMask : MonoBehaviour
{
    private static NutsAwayBoardMask _instance;
    private readonly List<MeshRenderer> _slotRenderers = new List<MeshRenderer>();
    private readonly List<Transform> _slotTransforms = new List<Transform>();
    private readonly List<Vector3> _slotScales = new List<Vector3>();
    private readonly List<Vector3> _lastScales = new List<Vector3>();
    private readonly List<Vector3> _lastPositions = new List<Vector3>();
    private bool _needMeasure = true;   // nothing moved since the last measure: skip the work
    private Vector3 _camPos;
    private float _camSize, _camFov;
    private int _screenW, _screenH, _activeSlots = -1;
    private readonly List<int> _stillFrames = new List<int>();
    private const int SettleFrames = 10;   // a scale that stays put this long becomes the slot's default
    private bool _measured;
    private NutsAwayLevelLoader _loader;
    private Camera _camera;
    private float _top = 0.72f;
    public static float TopViewport => _instance != null ? _instance._top : 0.72f;

    private bool SlotsAnimating()
    {
        bool animating = false;
        for (int i = 0; i < _slotTransforms.Count; i++)
        {
            var t = _slotTransforms[i];
            if (t == null) continue;
            Vector3 s = t.lossyScale;   // also catches a punch on any parent in between
            Vector3 pos = t.position;
            if ((s - _lastScales[i]).sqrMagnitude >= 1e-8f || (pos - _lastPositions[i]).sqrMagnitude >= 1e-8f) _needMeasure = true;
            _lastPositions[i] = pos;
            _stillFrames[i] = (s - _lastScales[i]).sqrMagnitude < 1e-8f ? _stillFrames[i] + 1 : 0;
            _lastScales[i] = s;
            if (_stillFrames[i] >= SettleFrames) _slotScales[i] = s;   // settled (e.g. after a pop-in)
            if ((s - _slotScales[i]).sqrMagnitude > 1e-6f) animating = true;
        }
        return animating;
    }

    public static bool ContainsScreenPoint(Vector2 screen)
    {
        return _instance == null || _instance._camera == null ||
            _instance._camera.ScreenToViewportPoint(screen).y <= _instance._top;
    }

    private void OnEnable()
    {
        _instance = this;
        _loader = GetComponent<NutsAwayLevelLoader>();
        _loader.LevelLoaded += OnLevelLoaded;
    }

    private void OnDisable()
    {
        if (_loader != null) _loader.LevelLoaded -= OnLevelLoaded;
        if (_instance == this) _instance = null;
    }

    /// <summary>Measures the slot line right now (before the level's pipes appear) so the board can be fitted early.</summary>
    public static void MeasureNow()
    {
        if (_instance != null) _instance.OnLevelLoaded(default);
    }

    private void OnLevelLoaded(NutsAwayLevelLoader.LevelData level)
    {
        _camera = Camera.main;
        _slotRenderers.Clear();
        _slotTransforms.Clear();
        _slotScales.Clear();
        _lastScales.Clear();
        _lastPositions.Clear();
        _needMeasure = true;
        _stillFrames.Clear();
        _measured = false;
        foreach (var slot in FindObjectsByType<ExtraSlot>(FindObjectsSortMode.None))
        {
            var renderers = slot.GetComponentsInChildren<MeshRenderer>();
            _slotRenderers.AddRange(renderers);
            // Only the slot and its meshes: the line depends on nothing else, and fewer checks per frame.
            var watched = new List<Transform> { slot.transform };
            foreach (var r in renderers) if (r.transform != slot.transform) watched.Add(r.transform);
            foreach (var t in watched)
            {
                _slotTransforms.Add(t);
                _slotScales.Add(t.lossyScale);
                _lastScales.Add(t.lossyScale);
                _lastPositions.Add(t.position);
                _stillFrames.Add(SettleFrames);
            }
        }
        LateUpdate();
    }

    private void LateUpdate()
    {
        if (_camera == null) return;
        // A slot that is not at its default scale (landing punch, win wave, pop-in) must not move the line:
        // the board zoom would re-fit and the board's scale would jump. Keep the last value until it is back.
        if (_measured && SlotsAnimating()) return;
        var game = NutsAwayGame.Instance;
        if (_measured && game != null && game.CurrentState != NutsAwayGame.State.Playing) return;   // win / lose: freeze
        var camT = _camera.transform;
        if (camT.position != _camPos || _camera.orthographicSize != _camSize || _camera.fieldOfView != _camFov ||
            Screen.width != _screenW || Screen.height != _screenH) _needMeasure = true;
        int active = 0;
        foreach (var r in _slotRenderers) if (r != null && r.gameObject.activeInHierarchy) active++;
        if (active != _activeSlots) { _activeSlots = active; _needMeasure = true; }   // a slot was added (revive)
        if (_measured && !_needMeasure) return;
        _needMeasure = false;
        _camPos = camT.position; _camSize = _camera.orthographicSize; _camFov = _camera.fieldOfView;
        _screenW = Screen.width; _screenH = Screen.height;
        _measured = true;
        // Slot meshes, rather than fixed screen pixels, keep the boundary correct on different aspect ratios.
        float top = 0.72f;
        bool found = false;
        foreach (var renderer in _slotRenderers)
        {
            if (renderer == null || !renderer.gameObject.activeInHierarchy) continue;
            if (renderer.transform.lossyScale.sqrMagnitude < 1e-4f) continue;   // still popping in
            var bounds = renderer.bounds;
            for (int corner = 0; corner < 8; corner++)
            {
                var point = bounds.center + Vector3.Scale(bounds.extents,
                    new Vector3((corner & 1) == 0 ? -1 : 1, (corner & 2) == 0 ? -1 : 1, (corner & 4) == 0 ? -1 : 1));
                float y = _camera.WorldToViewportPoint(point).y - 0.008f;   // right under the slots
                top = found ? Mathf.Min(top, y) : y;
                found = true;
            }
        }
        _top = Mathf.Clamp(top, 0.4f, 0.9f);
    }
}
