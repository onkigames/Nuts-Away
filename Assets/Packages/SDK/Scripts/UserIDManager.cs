using System;
using System.Collections;
using UnityEngine;

namespace SDK
{
	public static class UserIDManager
	{

		private static string _id;
		private static string _sessionId;
		private const string Key = "user_id";
		private const string SessionNumberKey = "session_id";
		private const string InstallKey = "installed_version";

		private static bool _sessionInited = false;
		private static int _sessionNumber;
		private static string _installVersion;
		
		public static string ID => _id;
		public static string SessionID => _sessionId;
		public static int SessionNumber => _sessionNumber;
		
		public static string InstallVersion => _installVersion;
		
		public static IEnumerator LoadId(Action onComplete)
		{
			string userId = Get();
			Data.Init();
			if (string.IsNullOrEmpty(userId))
			{
				userId = GenerateNewId();
				Set(userId);

				// Debug.Log($"Is same: {IsVerified(userId)}, {userId}, {Get()}");
				
				if (!IsVerified(userId))
				{
					yield return TryGeneratingNew(s => userId = s);
				}
			}
			
			_id = userId;
				
			onComplete?.Invoke();
			
		}

		public static void PrepareSessionDetails()
		{
			if (_sessionInited) return;
			_sessionInited = true;
			
			_sessionId = GenerateNewId();
			_sessionNumber = PlayerPrefs.GetInt(SessionNumberKey, 1);
			PlayerPrefs.SetInt(SessionNumberKey, _sessionNumber + 1);

			if (!PlayerPrefs.HasKey(InstallKey))
			{
				PlayerPrefs.SetString(InstallKey, Application.version);
			}

			PlayerPrefs.Save();
			_installVersion = PlayerPrefs.GetString(InstallKey, Application.version);
		}
		
		private static IEnumerator TryGeneratingNew(Action<string> onComplete)
		{
			string newId = "";

			newId = GenerateNewId();

			Set(newId);
			
			if (!IsVerified(newId))
			{
				Debug.Log($"Is same: {IsVerified(newId)}, {newId}, {Get()}");
				
				Debug.LogError($"Couldn't verify new id is same with from player prefs, retrying 1");
				yield return TryGenerate();

				if (!IsVerified(newId))
				{
					Debug.Log($"Is same: {IsVerified(newId)}, {newId}, {Get()}");
					Debug.LogError($"Couldn't verify new id is same with from player prefs, retrying 2");

					yield return TryGenerate();

					if (!IsVerified(newId))
					{
						Debug.Log($"Is same: {IsVerified(newId)}, {newId}, {Get()}");
						Debug.LogError($"Couldn't verify new id is same with from player prefs, retrying last time");
						yield return null;
						yield return TryGenerate();

						if (!IsVerified(newId))
						{
							Debug.Log($"Is same: {IsVerified(newId)}, {newId}, {Get()}");
							Debug.LogError($"Verification of new ID failed. Something is wrong in Player Prefs");
						}
						
					}
					
				}
			}

			onComplete?.Invoke(newId);
			
			yield break;

			IEnumerator TryGenerate()
			{
				yield return null;
				
				newId = GenerateNewId();

				Set(newId);
			}
		}

		private static string Get()
		{
			return PlayerPrefs.GetString(Key);
		}

		private static void Set(string userId)
		{
			PlayerPrefs.SetString(Key, userId);
			
			PlayerPrefs.Save();
		}

		private static bool IsVerified(string id)
		{
			return Get() == id;
		}

		private static string GenerateNewId()
		{
			return Guid.NewGuid().ToString();
		}


#if UNITY_EDITOR

		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			_sessionInited = false;
			_sessionId = "";
			_sessionNumber = 0;
		}
		
#endif
	}
}