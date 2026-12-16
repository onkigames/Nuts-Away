using System.Runtime.InteropServices;
using UnityEngine;

/// <summary>
/// Short vibrations for game moments. iOS: Taptic Engine (Plugins/iOS/NutsAwayHaptics.mm).
/// Android: one-shot vibration with amplitude. Off when Settings > Haptics is off.
/// </summary>
public static class NutsAwayHaptics
{
    public enum Type { NutClick, Wrong, BoxComplete, Win, Lose }

    private static float _lastTime = -1f;
    private static Type _lastType;
    private const float Debounce = 0.06f;

    public static void Play(Type type)
    {
        if (!GameSettings.Haptics) return;
        float now = Time.unscaledTime;
        if (type == _lastType && now - _lastTime < Debounce) return;   // e.g. wrong tap + red pipe flash
        _lastTime = now;
        _lastType = type;

#if UNITY_IOS && !UNITY_EDITOR
        switch (type)
        {
            case Type.NutClick: NutsAwayHaptics_Impact(0); break;          // light
            case Type.Wrong: NutsAwayHaptics_Impact(3); break;             // rigid
            case Type.BoxComplete: NutsAwayHaptics_Impact(1); break;       // medium
            case Type.Win: NutsAwayHaptics_Notification(0); break;         // success
            case Type.Lose: NutsAwayHaptics_Notification(2); break;        // error
        }
#elif UNITY_ANDROID && !UNITY_EDITOR
        switch (type)
        {
            case Type.NutClick: Vibrate(15, 60); break;
            case Type.Wrong: Vibrate(40, 160); break;
            case Type.BoxComplete: Vibrate(30, 140); break;
            case Type.Win: Vibrate(80, 200); break;
            case Type.Lose: Vibrate(120, 255); break;
        }
#endif
    }

#if UNITY_IOS && !UNITY_EDITOR
    [DllImport("__Internal")] private static extern void NutsAwayHaptics_Impact(int style);
    [DllImport("__Internal")] private static extern void NutsAwayHaptics_Notification(int type);
#endif

#if UNITY_ANDROID && !UNITY_EDITOR
    // referencing Handheld.Vibrate makes Unity add the VIBRATE permission to the Android manifest
    private static void AddVibratePermission() => Handheld.Vibrate();

    private static AndroidJavaObject _vibrator;

    private static void Vibrate(long ms, int amplitude)
    {
        try
        {
            if (_vibrator == null)
            {
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                _vibrator = activity.Call<AndroidJavaObject>("getSystemService", "vibrator");
            }
            if (_vibrator == null) return;
            using var effect = new AndroidJavaClass("android.os.VibrationEffect");
            using var oneShot = effect.CallStatic<AndroidJavaObject>("createOneShot", ms, Mathf.Clamp(amplitude, 1, 255));
            _vibrator.Call("vibrate", oneShot);
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[Haptics] " + e.Message);
        }
    }
#endif
}
