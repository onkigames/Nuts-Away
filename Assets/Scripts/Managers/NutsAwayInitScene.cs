using System.Collections;
using SDK;
using SDK.Firebase;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// First scene of the build (Assets/Scenes/Init.unity). Starts the SDKs (InitializationManager in this scene),
/// loads the game scene in the background and switches to it once the SDKs are ready or maxWait has passed.
/// Shows the same "Loading" look as the game's loading panel, so the switch is seamless.
/// </summary>
public class NutsAwayInitScene : MonoBehaviour
{
    [SerializeField] private string gameScene = "Spline";
    [SerializeField] private TMP_Text label;
    [SerializeField, Tooltip("Never wait longer than this for the SDKs (iOS ATT popup, slow network...)")]
    private float maxWait = 10f;
    [SerializeField, Tooltip("Keep the init screen at least this long, so it doesn't just flash")]
    private float minShow = 0.5f;

    private Vector3 _labelScale = Vector3.one;

    private void LateUpdate()
    {
        // tablets: keep the Loading text as big as on phones (same as the game's loading panel)
        if (label != null) label.transform.localScale = _labelScale * NutsAwayCanvasFit.EditorLookScale(label.transform);
    }

    private void Awake()
    {
        // loading background: cover the screen at any aspect (the Aspect Ratio Fitter misses canvas size changes)
        foreach (var f in FindObjectsByType<UnityEngine.UI.AspectRatioFitter>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (f.gameObject.scene != gameObject.scene || f.aspectMode != UnityEngine.UI.AspectRatioFitter.AspectMode.EnvelopeParent) continue;
            if (f.GetComponent<NutsAwayCanvasFit.CoverParent>() == null) f.gameObject.AddComponent<NutsAwayCanvasFit.CoverParent>().aspect = f.aspectRatio;
            f.enabled = false;
        }
    }

    private void Start()
    {
        if (label != null) _labelScale = label.transform.localScale;
        Application.targetFrameRate = 60;
        StartCoroutine(Run());
        if (label != null) StartCoroutine(Dots());
    }

    private IEnumerator Run()
    {
        float start = Time.realtimeSinceStartup;

        var op = SceneManager.LoadSceneAsync(gameScene, LoadSceneMode.Single);
        if (op == null)
        {
            Debug.LogError($"[Init] Scene '{gameScene}' is not in Build Settings");
            yield break;
        }
        op.allowSceneActivation = false;

        while (true)
        {
            float t = Time.realtimeSinceStartup - start;
            bool sdkReady = InitializationManager.Instance == null || InitializationManager.Instance.IsReady;
            bool loaded = op.progress >= 0.9f;
            if (loaded && t >= minShow && (sdkReady || t >= maxWait)) break;
            yield return null;
        }

        if (InitializationManager.Instance != null && !InitializationManager.Instance.IsReady)
            Debug.LogWarning("[Init] SDKs not ready yet, opening the game anyway (they keep starting in the background)");

        FirebaseProperties.SetScene("gameplay");
        op.allowSceneActivation = true;
    }

    private IEnumerator Dots()
    {
        int n = 0;
        var wait = new WaitForSecondsRealtime(0.35f);
        while (true)
        {
            label.text = "Loading" + new string('.', n);
            n = (n + 1) % 4;
            yield return wait;
        }
    }
}
