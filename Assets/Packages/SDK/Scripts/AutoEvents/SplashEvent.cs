using System.Collections;
using System.Diagnostics;
#if !DISABLE_SDK
using Firebase.Analytics;
#endif
using SDK.Firebase;
using UnityEngine;
using UnityEngine.Rendering;

namespace SDK
{
	public static class SplashEvent
	{
		private static bool _sent;
		private static bool _finished;
		private static float _duration;
		private static bool _opened;
		// Monotonic; Unity's realtime clock read at BeforeSplashScreen gave negative durations on iOS.
		private static readonly Stopwatch SplashTimer = new();
#if !DISABLE_SDK

		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void Reset()
		{
			SplashTimer.Reset();
			_duration = 0;

			_opened = false;
			_finished = false;
			_sent = false;
		}

		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSplashScreen)]
		private static void OnSplashOpening()
		{
			_opened = true;
			SplashTimer.Restart();
		}
		
		public static IEnumerator TrackSplashEnd()
		{
			if (!_opened || _finished)
				yield break;

			while (!SplashScreen.isFinished)
				yield return null;

			SplashTimer.Stop();
			_duration = (float) SplashTimer.Elapsed.TotalSeconds;

			_finished = true;

			TrySend();
		}
		public static void OnFirebaseReady()
		{
			TrySend();
		}

		private static void TrySend()
		{
			if (_sent)
				return;

			if (!_opened || !_finished || !FirebaseManager.IsInitialized)
				return;

			if (SdkAnalytics.Instance == null)
				return;

			_sent = true;

			SdkAnalytics.SplashEvent(_duration);
		}
#endif
	}
}