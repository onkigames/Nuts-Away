using UnityEngine;

/// <summary>
/// Keeps a world rectangle (on the z = 0 plane) fully visible for any screen aspect
/// by moving the perspective camera along Z (or setting the orthographic size).
/// </summary>
[RequireComponent(typeof(Camera))]
[ExecuteAlways]
public class NutsAwayCameraFit : MonoBehaviour
{
    [SerializeField] private Vector2 center = new Vector2(0f, 0f);
    [SerializeField] private Vector2 size = new Vector2(11.5f, 21f);
    [SerializeField] private float planeZ = 0f;

    private Camera _cam;
    private float _lastAspect = -1f;

    private void OnEnable()
    {
        _cam = GetComponent<Camera>();
        _lastAspect = -1f;
    }

    private void LateUpdate()
    {
        if (_cam == null) return;
        float aspect = _cam.aspect;
        if (Mathf.Approximately(aspect, _lastAspect)) return;
        _lastAspect = aspect;

        if (_cam.orthographic)
        {
            _cam.orthographicSize = Mathf.Max(size.y * 0.5f, size.x * 0.5f / aspect);
            transform.position = new Vector3(center.x, center.y, transform.position.z);
            return;
        }
        float tan = Mathf.Tan(_cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
        float distance = Mathf.Max(size.y * 0.5f / tan, size.x * 0.5f / (tan * aspect));
        transform.SetPositionAndRotation(new Vector3(center.x, center.y, planeZ - distance), Quaternion.identity);
    }

    private void OnValidate()
    {
        _lastAspect = -1f;
    }
}
