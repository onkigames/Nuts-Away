using SDK.Firebase;
using UnityEngine;

namespace SDK
{
	public static class FirstSceneLoadEvent
	{
		private const string SentKey = "analytics_first_scene_load_sent";
		private const string PendingKey = "analytics_first_scene_load_pending";

#if !DISABLE_SDK
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
#endif
		private static void OnFirstSceneLoaded()
		{
			// Already recorded for this installation.
			if (PlayerPrefs.GetInt(SentKey, 0) == 1)
				return;

			// Record immediately that the first scene load happened.
			PlayerPrefs.SetInt(PendingKey, 1);
			PlayerPrefs.Save();
		}

		public static void OnFirebaseReady()
		{
			TrySend();
		}

		private static void TrySend()
		{
			if (!FirebaseManager.IsInitialized)
				return;

			if (PlayerPrefs.GetInt(SentKey, 0) == 1)
				return;

			if (PlayerPrefs.GetInt(PendingKey, 0) != 1)
				return;

			if (SdkAnalytics.Instance == null)
				return;

			SdkAnalytics.FirstSceneLoad();

			PlayerPrefs.SetInt(SentKey, 1);
			PlayerPrefs.DeleteKey(PendingKey);
			PlayerPrefs.Save();
		}
	}
}