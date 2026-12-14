#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

public static class NutsAwayEditorLevelSync
{
    private static readonly Stack<IEnumerator> Routines = new Stack<IEnumerator>();
    private static AsyncOperation _pending;
    private static NutsAwayLevelLoader _loader;
    public static bool IsRunning => Routines.Count > 0;
    public static string Status { get; private set; }
    public static bool Failed { get; private set; }

    public static void Start(NutsAwayLevelLoader loader)
    {
        if (IsRunning || loader == null || EditorApplication.isPlayingOrWillChangePlaymode) return;
        _loader = loader;
        Status = "Downloading published levels…";
        Failed = false;
        Routines.Push(loader.SyncBundledLevelsInEditor((success, message) =>
        {
            Status = message;
            Failed = !success;
            if (success) Debug.Log("[NutsAway] " + message, loader);
        }));
        EditorApplication.update += Tick;
        AssemblyReloadEvents.beforeAssemblyReload += Cancel;
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
    }

    private static void Tick()
    {
        if (_loader == null) { Cancel(); return; }
        if (_pending != null && !_pending.isDone) return;
        _pending = null;
        try
        {
            while (Routines.Count > 0)
            {
                var routine = Routines.Peek();
                if (!routine.MoveNext())
                {
                    (Routines.Pop() as IDisposable)?.Dispose();
                    continue;
                }
                if (routine.Current is IEnumerator nested) { Routines.Push(nested); continue; }
                _pending = routine.Current as AsyncOperation;
                return;
            }
            Cleanup();
        }
        catch (Exception e)
        {
            Status = "Sync failed: " + e.Message;
            Failed = true;
            Cleanup();
        }
    }

    private static void OnPlayModeChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.ExitingEditMode) Cancel();
    }

    private static void Cancel()
    {
        Status = "Sync cancelled; project levels were not installed.";
        Failed = true;
        Cleanup();
    }

    private static void Cleanup()
    {
        EditorApplication.update -= Tick;
        AssemblyReloadEvents.beforeAssemblyReload -= Cancel;
        EditorApplication.playModeStateChanged -= OnPlayModeChanged;
        while (Routines.Count > 0) (Routines.Pop() as IDisposable)?.Dispose();
        _pending = null;
        if (_loader != null) _loader.CancelEditorLevelSync();
        _loader = null;
    }
}
#endif
