using System.Collections.Generic;
using UnityEngine;

/// <summary>Defines the space below the slots for zoom and drag. Does not clip geometry.</summary>
[DefaultExecutionOrder(100)]
public class NutsAwayBoardMask : MonoBehaviour
{
    private static NutsAwayBoardMask _instance;
    private readonly List<MeshRenderer> _slotRenderers = new List<MeshRenderer>();
    private NutsAwayLevelLoader _loader;
    private Camera _camera;
    private float _top = 0.72f;
    public static float TopViewport => _instance != null ? _instance._top : 0.72f;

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

    private void OnLevelLoaded(NutsAwayLevelLoader.LevelData level)
    {
        _camera = Camera.main;
        _slotRenderers.Clear();
        foreach (var slot in FindObjectsByType<ExtraSlot>(FindObjectsSortMode.None))
            _slotRenderers.AddRange(slot.GetComponentsInChildren<MeshRenderer>());
        LateUpdate();
    }

    private void LateUpdate()
    {
        if (_camera == null) return;
        // Slot meshes, rather than fixed screen pixels, keep the boundary correct on different aspect ratios.
        float top = 0.72f;
        bool found = false;
        foreach (var renderer in _slotRenderers)
        {
            if (renderer == null || !renderer.gameObject.activeInHierarchy) continue;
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
