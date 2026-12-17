using System;
using System.Collections.Generic;
using SDK;
using SDK.Firebase;
using UnityEngine;

/// <summary>Waits for Firebase before calling the supplied SDK from game code.</summary>
public sealed class GameAnalytics : MonoBehaviour
{
    private const int MaxPendingEvents = 256;
    private static readonly Queue<Action> Pending = new();
    private static GameAnalytics _instance;

    private static bool Ready => FirebaseManager.IsInitialized && SDKSettings.Instance != null;

    public const string FullScreenShown = "shown";
    public const string FullScreenDismiss = "dismiss";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Pending.Clear();
        _instance = null;
    }

    private static void Send(Action raw)
    {
        // events can wait in the queue: keep the level they were raised on
        int level = global::Data.Level;
        int actual = SdkAnalytics.ActualLevel;
        Action send = () =>
        {
            int prevActual = SdkAnalytics.ActualLevel;
            SdkAnalytics.LevelOverride = level;
            SdkAnalytics.ActualLevel = actual;
            try { raw(); }
            finally
            {
                SdkAnalytics.LevelOverride = 0;
                SdkAnalytics.ActualLevel = prevActual;
            }
        };
        if (Ready && Pending.Count == 0)
        {
            send();
            return;
        }
        if (Pending.Count >= MaxPendingEvents)
        {
            Debug.LogWarning("[GameAnalytics] Startup event queue is full; discarding the oldest event.");
            Pending.Dequeue();
        }
        Pending.Enqueue(send);
        if (_instance == null)
        {
            var host = new GameObject(nameof(GameAnalytics));
            DontDestroyOnLoad(host);
            _instance = host.AddComponent<GameAnalytics>();
        }
    }

    private void Update()
    {
        // Keep queued startup events in order, with at most one queued event per frame.
        if (Ready && Pending.Count > 0)
        {
            Action send = Pending.Dequeue();
            try { send(); }
            catch (Exception error) { Debug.LogException(error); }
        }
    }

    public static void MissionStart(int missionAttempt, string trigger) =>
        Send(() => SdkAnalytics.MissionStart(missionAttempt, trigger));

    public static void MissionComplete(int missionAttempt, string trigger, int playOnCount,
        int duration, int timerDuration, int progress) =>
        Send(() => SdkAnalytics.MissionComplete(missionAttempt, trigger, playOnCount, duration, timerDuration, progress));

    public static void MissionFail(int missionAttempt, string trigger, int playOnCount,
        int duration, int timerDuration, int progress) =>
        Send(() => SdkAnalytics.MissionFail(missionAttempt, trigger, playOnCount, duration, timerDuration, progress));

    public static void MissionSoftFail(int missionAttempt, string trigger, int playOnCount,
        int duration, int timerDuration, int progress) =>
        Send(() => SdkAnalytics.MissionSoftFail(missionAttempt, trigger, playOnCount, duration, timerDuration, progress));

    public static void MissionRevive(int missionAttempt, string trigger, int playOnCount,
        int duration, int timerDuration, int progress) =>
        Send(() => SdkAnalytics.MissionRevive(missionAttempt, trigger, playOnCount, duration, timerDuration, progress));

    public static void Source(string type, int amount, int balanceAfter, string trigger) =>
        Send(() => SdkAnalytics.Source(type, amount, balanceAfter, trigger));

    public static void Sink(string type, int amount, int balanceAfter, string trigger) =>
        Send(() => SdkAnalytics.Sink(type, amount, balanceAfter, trigger));

    public static void Tutorial(string type, int id, string name, string trigger) =>
        Send(() => SdkAnalytics.Tutorial(type, id, name, trigger));

    public static void FullScreen(string shownDismiss, string name, string trigger) =>
        Send(() => SdkAnalytics.FullScreen(shownDismiss, name, trigger));
}
