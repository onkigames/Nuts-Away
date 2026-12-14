using UnityEngine;

/// <summary>Keeps the unprocessed background aligned with the fitted gameplay camera.</summary>
[ExecuteAlways, RequireComponent(typeof(Camera)), DefaultExecutionOrder(1000)]
public class NutsAwayBackgroundCamera : MonoBehaviour
{
    [SerializeField] private SpriteRenderer background;
    [Tooltip("Just in front of the old background plane, behind gameplay geometry.")]
    [SerializeField] private float backgroundPlaneZ = 0.82f;
    private Camera _camera;
    private Camera _source;

    private void OnEnable()
    {
        _camera = GetComponent<Camera>();
        _source = transform.parent != null ? transform.parent.GetComponent<Camera>() : null;
    }

    private void LateUpdate()
    {
        if (_camera == null || _source == null) return;
        _camera.orthographic = _source.orthographic;
        _camera.orthographicSize = _source.orthographicSize;
        _camera.fieldOfView = _source.fieldOfView;
        _camera.nearClipPlane = _source.nearClipPlane;
        _camera.farClipPlane = _source.farClipPlane;
        _camera.aspect = _source.aspect;
        _camera.projectionMatrix = _source.projectionMatrix;
        if (background == null || background.sprite == null) return;
        float distance = Mathf.Max(_camera.nearClipPlane + 0.01f,
            Vector3.Dot(new Vector3(0f, 0f, backgroundPlaneZ) - _camera.transform.position, _camera.transform.forward));
        background.transform.SetPositionAndRotation(_camera.transform.position + _camera.transform.forward * distance,
            _camera.transform.rotation);
        float height = _camera.orthographic ? _camera.orthographicSize * 2f :
            2f * distance * Mathf.Tan(_camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
        Vector2 size = background.sprite.bounds.size;
        // Cover the viewport without stretching the art or leaving empty edges.
        float scale = Mathf.Max(height * _camera.aspect / Mathf.Max(0.001f, size.x),
            height / Mathf.Max(0.001f, size.y)) * 1.002f;
        Vector3 parentScale = background.transform.parent != null ? background.transform.parent.lossyScale : Vector3.one;
        background.transform.localScale = new Vector3(scale / Mathf.Max(0.001f, Mathf.Abs(parentScale.x)),
            scale / Mathf.Max(0.001f, Mathf.Abs(parentScale.y)), 1f);
    }
}
