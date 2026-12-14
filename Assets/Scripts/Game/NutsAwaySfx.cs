using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Game sounds (Assets/Resources/Sfx): nut out of a pipe, nut in (slot / box), box complete, win, lose, UI click.
/// Creates itself; every Button in a loaded scene gets the click sound. Volume follows the Sound setting
/// (AudioListener.volume).
/// </summary>
public class NutsAwaySfx : MonoBehaviour
{
    public enum Sfx { NutOut, NutIn, BoxComplete, Win, Click, Lose }

    private static NutsAwaySfx _instance;
    private AudioSource _source;
    private AudioClip _out, _in, _complete, _win, _click, _lose;
    private float _lastIn;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        if (_instance != null) return;
        var go = new GameObject("[NutsAway Sfx]");
        DontDestroyOnLoad(go);
        _instance = go.AddComponent<NutsAwaySfx>();
    }

    // On iOS, keep Unity's initial audio configuration. Resetting it here can
    // synchronously reactivate the native audio session during scene startup.
#if !UNITY_IOS || UNITY_EDITOR
    /// <summary>Request a smaller audio buffer on platforms that allow a startup reset.</summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void LowLatency()
    {
        var config = AudioSettings.GetConfiguration();
        if (config.dspBufferSize > 0 && config.dspBufferSize <= 256) return;
        config.dspBufferSize = 256;
        AudioSettings.Reset(config);
    }
#endif

    private void Awake()
    {
        _source = gameObject.AddComponent<AudioSource>();
        _source.playOnAwake = false;
        _source.spatialBlend = 0f;
        // WAVs with the MP3 start silence / decoder delay cut off (Assets/Resources/Sfx)
        _out = Load("NutsOut");
        _in = Load("NutsIn");
        _complete = Load("NutsComplete");
        _win = Load("Win");
        _click = Load("UIClick");
        _lose = Load("Lose");
        foreach (var clip in new[] { _out, _in, _complete, _win, _click, _lose })
            if (clip != null && clip.loadState == AudioDataLoadState.Unloaded) clip.LoadAudioData();   // decoded before the first play
        SceneManager.sceneLoaded += (s, m) => HookButtons();
        HookButtons();
    }

    private static AudioClip Load(string name)
    {
        var clip = Resources.Load<AudioClip>("Sfx/" + name);
        return clip != null ? clip : Resources.Load<AudioClip>("Sounds/" + name);
    }

    public static void Play(Sfx sfx)
    {
        if (_instance == null) Boot();
        _instance.PlayInternal(sfx);
    }

    private void PlayInternal(Sfx sfx)
    {
        AudioClip clip = null;
        float volume = 1f, pitch = 1f;
        switch (sfx)
        {
            case Sfx.NutOut: clip = _out; pitch = Random.Range(0.94f, 1.06f); break;
            case Sfx.NutIn:
                // several nuts landing in the same frame (wave) don't stack into one loud hit
                if (Time.unscaledTime - _lastIn < 0.03f) return;
                _lastIn = Time.unscaledTime;
                clip = _in; pitch = Random.Range(0.95f, 1.05f); break;
            case Sfx.BoxComplete: clip = _complete; break;
            case Sfx.Win: clip = _win; break;
            case Sfx.Lose: clip = _lose; break;
            case Sfx.Click: clip = _click; volume = 0.8f; break;
        }
        if (clip == null) return;
        _source.pitch = pitch;
        _source.PlayOneShot(clip, volume);
    }

    /// <summary>Click sound on every Button in the loaded scenes (once per button).</summary>
    public static void HookButtons()
    {
        foreach (var button in FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (button.GetComponent<ClickSfxHook>() != null) continue;
            button.gameObject.AddComponent<ClickSfxHook>();
            if (button.GetComponent<ButtonPressFx>() == null) button.gameObject.AddComponent<ButtonPressFx>();   // content presses in, frame stays
            button.onClick.AddListener(() => Play(Sfx.Click));
        }
    }

    /// <summary>Marker so a button gets the click sound only once.</summary>
    private class ClickSfxHook : MonoBehaviour { }
}
