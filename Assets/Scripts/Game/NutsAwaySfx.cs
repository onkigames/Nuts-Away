using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;


public class NutsAwaySfx : MonoBehaviour
{
    public enum Sfx { NutOut, NutIn, BoxComplete, Win, Click, Lose, Hidden, Unlock, Wrong }

    private static NutsAwaySfx _instance;
    private AudioSource _source;
    private AudioClip _out, _in, _complete, _win, _click, _lose, _move, _tick, _landed, _hidden, _unlock, _wrong;
    private float _lastLanded, _lastWrong;

    // while a nut slides out of its pipe: a ratchet of short ticks whose pitch climbs (like the Mid / Long
    // references), then the full "zip" (NutMove) at the top pitch when it leaves the pipe
    private class Slide { public float start, duration, nextTick, basePitch; }
    private readonly System.Collections.Generic.List<Slide> _slides = new System.Collections.Generic.List<Slide>();
    private const float SlidePitchFrom = 0.95f, SlidePitchTo = 2.1f;
    private const float TickGapSlow = 0.085f, TickGapFast = 0.05f;
    public static float NutMoveVolume = 0.45f;   // overall loudness of the nut slide / zip / in sounds
    private float _lastIn;

    // nut out / in use one short sound (Sfx/NutMove) played with a pitch sweep:
    // out = sweeps up (zips off the pipe), in = sweeps down (screws onto the post).
    // Quick successive nuts climb a scale (combo), it falls back after a pause.
    private const float ComboWindow = 1.1f;      // seconds between nuts to keep the combo going
    private const int ComboSteps = 7;            // highest step
    private static readonly int[] Scale = { 0, 2, 4, 5, 7, 9, 11, 12 };   // major scale, semitones
    private int _outStep = -1, _inStep = -1;
    private float _lastOutTime = -10f, _lastInTime = -10f;

    private class Voice { public AudioSource src; public float from, to, start, length; }
    private readonly Voice[] _voices = new Voice[12];
    private int _nextVoice;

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
        for (int i = 0; i < _voices.Length; i++)
        {
            var src = gameObject.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.spatialBlend = 0f;
            _voices[i] = new Voice { src = src };
        }
        StartCoroutine(PrepareClips());
        SceneManager.sceneLoaded += (s, m) => HookButtons();
        HookButtons();
    }

    private System.Collections.IEnumerator PrepareClips()
    {
        // Let the loading screen render first; prepare early interaction sounds first.
        yield return null;
        yield return LoadClip("UIClick", clip => _click = clip);
        yield return LoadClip("NutMove", clip => _move = clip);
        yield return LoadClip("NutClick", clip => _tick = clip);
        yield return LoadClip("Landed", clip => _landed = clip);
        yield return LoadClip("NutsOut", clip => _out = clip);
        yield return LoadClip("NutsIn", clip => _in = clip);
        yield return LoadClip("Complete", clip => _complete = clip);
        yield return LoadClip("Win", clip => _win = clip);
        yield return LoadClip("Lose", clip => _lose = clip);
        yield return LoadClip("Hidden", clip => _hidden = clip);
        yield return LoadClip("Lock unlock", clip => _unlock = clip);
        yield return LoadClip("Wrong", clip => _wrong = clip);
    }

    private static System.Collections.IEnumerator LoadClip(string name, System.Action<AudioClip> assign)
    {
        var request = Resources.LoadAsync<AudioClip>("Sfx/" + name);
        yield return request;
        var clip = request.asset as AudioClip;
        if (clip == null)
        {
            request = Resources.LoadAsync<AudioClip>("Sounds/" + name);
            yield return request;
            clip = request.asset as AudioClip;
        }
        if (clip != null)
        {
            if (clip.loadState == AudioDataLoadState.Unloaded) clip.LoadAudioData();
            while (clip.loadState == AudioDataLoadState.Loading) yield return null;
            if (clip.loadState == AudioDataLoadState.Loaded) assign(clip);
        }
        // Cached requests must not collapse all twelve preparations into one frame.
        yield return null;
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
        if (sfx == Sfx.NutOut && _tick != null && _move != null) return;   // the slide (StartSlide) plays it
        if (_move != null && sfx == Sfx.NutOut)   // landing (NutIn) keeps its own NutsIn sound
        {
            PlayMove(sfx == Sfx.NutOut);
            return;
        }
        switch (sfx)
        {
            case Sfx.NutOut: clip = _out; pitch = Random.Range(0.94f, 1.06f); break;
            case Sfx.NutIn:
                if (Time.unscaledTime - _lastLanded < 0.04f) return;   // a wave landing together = one sound
                _lastLanded = Time.unscaledTime;
                clip = _landed; pitch = Random.Range(0.95f, 1.05f);volume = 0.3f; break;
            case Sfx.Hidden: clip = _hidden; volume = 0.15f;break;
            case Sfx.Unlock: clip = _unlock;volume = 0.15f; break;
            case Sfx.Wrong:
                if (Time.unscaledTime - _lastWrong < 0.08f) return;
                _lastWrong = Time.unscaledTime;
                clip = _wrong;volume = 0.4f; break;
            case Sfx.BoxComplete: clip = _complete;volume = 0.4f; break;
            case Sfx.Win: clip = _win; break;
            case Sfx.Lose: clip = _lose; break;
            case Sfx.Click: clip = _click; volume = 0.05f; break;
        }
        if (clip == null) return;
        _source.pitch = pitch;
        _source.PlayOneShot(clip, volume);
    }

    private void PlayMove(bool goingOut)
    {
        float now = Time.unscaledTime;
        if (goingOut)
        {
            _outStep = now - _lastOutTime < ComboWindow ? Mathf.Min(_outStep + 1, ComboSteps) : 0;
            _lastOutTime = now;
            float b = Semis(Scale[_outStep]);
            Sweep(_move, b * 0.92f, b * 1.30f, 0.9f * NutMoveVolume);      // rising "zip" out of the pipe
        }
        else
        {
            if (now - _lastIn < 0.03f) return;               // a wave landing in one frame = one sound
            _lastIn = now;
            _inStep = now - _lastInTime < ComboWindow ? Mathf.Min(_inStep + 1, ComboSteps) : 0;
            _lastInTime = now;
            float b = Semis(Scale[_inStep]);
            Sweep(_move, b * 1.25f, b * 0.85f, 0.8f * NutMoveVolume);      // falling "screw" onto the post
        }
    }

    /// <summary>
    /// Nut starts sliding out of its pipe; <paramref name="duration"/> = seconds until it leaves the pipe end.
    /// Ticks climb in pitch for the whole slide (longer slide = longer ratchet), then the zip plays.
    /// </summary>
    public static void StartSlide(float duration)
    {
        if (_instance == null) Boot();
        _instance.StartSlideInternal(duration);
    }

    private void StartSlideInternal(float duration)
    {
        if (_tick == null || _move == null) { PlayMove(true); return; }
        float now = Time.unscaledTime;
        _outStep = now - _lastOutTime < ComboWindow ? Mathf.Min(_outStep + 1, 4) : 0;   // combo lifts the whole run a little
        _lastOutTime = now;
        _slides.Add(new Slide
        {
            start = now,
            duration = Mathf.Max(0.05f, duration),
            nextTick = now,
            basePitch = Semis(Scale[_outStep]),
        });
    }

    private void UpdateSlides(float now)
    {
        for (int i = _slides.Count - 1; i >= 0; i--)
        {
            var s = _slides[i];
            float t = Mathf.Clamp01((now - s.start) / s.duration);
            if (t >= 1f)
            {
                // leaves the pipe: full zip from the top of the climb
                float top = Mathf.Min(3f, s.basePitch * SlidePitchTo);
                Sweep(_move, top * 0.9f, Mathf.Min(3f, top * 1.15f), 0.9f * NutMoveVolume);
                _slides.RemoveAt(i);
                continue;
            }
            if (now < s.nextTick) continue;
            float k = t * t * (3f - 2f * t);                                   // climbs smooth, fastest mid-way
            float pitch = Mathf.Min(3f, s.basePitch * Mathf.Lerp(SlidePitchFrom, SlidePitchTo, k) * Random.Range(0.97f, 1.03f));
            Sweep(_tick, pitch, pitch, Mathf.Lerp(0.55f, 0.8f, t) * NutMoveVolume);
            s.nextTick = now + Mathf.Lerp(TickGapSlow, TickGapFast, t) * Random.Range(0.85f, 1.15f);
        }
    }

    private static float Semis(int semitones) => Mathf.Pow(2f, semitones / 12f);

    private void Sweep(AudioClip clip, float from, float to, float volume)
    {
        var v = _voices[_nextVoice];
        _nextVoice = (_nextVoice + 1) % _voices.Length;
        v.from = from;
        v.to = to;
        v.start = Time.unscaledTime;
        v.length = clip.length / Mathf.Max(0.1f, (from + to) * 0.5f);   // real duration at the average pitch
        v.src.Stop();
        v.src.clip = clip;
        v.src.volume = volume;
        v.src.pitch = from;
        v.src.Play();
    }

    private void Update()
    {
        float now = Time.unscaledTime;
        UpdateSlides(now);
        foreach (var v in _voices)
        {
            if (v.src == null || !v.src.isPlaying) continue;
            float t = Mathf.Clamp01((now - v.start) / Mathf.Max(0.01f, v.length));
            v.src.pitch = Mathf.Lerp(v.from, v.to, t * (2f - t));   // ease-out sweep
        }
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
