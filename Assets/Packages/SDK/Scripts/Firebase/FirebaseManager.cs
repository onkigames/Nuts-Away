using System;
using System.Collections.Generic;
#if ONKI_SDK
using Firebase;
using Firebase.Analytics;
using Firebase.Extensions;
#endif
using UnityEngine;

namespace SDK.Firebase
{
	public class FirebaseManager : MonoBehaviour
	{
		public static FirebaseManager Instance;

		public event Action OnInited;
		public event Action OnError;

		private bool _inited = false;
		private bool _analyticsReady  = false;
		private bool _canStart = false;
		private bool? _pendingAdConsent;
		private FirebaseProperties _properties;

		public static bool IsInitialized => Instance != null && Instance._inited;

		public IReadOnlyDictionary<string, string> Properties => _properties.Applied;

		private void Awake()
		{
			if (Instance != null)
			{
				_canStart = false;
				return;
			}

			Instance = this;
			_canStart = true;
			_properties = new FirebaseProperties();

			transform.SetParent(null);
			DontDestroyOnLoad(gameObject);
		}

		private void Start()
		{
			if (!_canStart)
			{
				Destroy(gameObject);
				return;
			}
		}

		public void TryInit()
		{
			if (_inited) return;
			
			Debug.Log($"Checking");
#if ONKI_SDK
			try
			{
				CheckDependencies();
			}
			catch (Exception e) when (e is TypeInitializationException || e is DllNotFoundException)
			{
				// Editor on a machine without the Firebase native library for its OS
				// (e.g. the 111 MB macOS .bundle is not in git): run the game without Firebase.
				Debug.LogWarning($"[Firebase] Native library missing on this platform, Firebase disabled: {e.GetBaseException().Message}");
				OnError?.Invoke();
			}
#endif
		}
#if ONKI_SDK

		private void CheckDependencies()
		{
			FirebaseApp.CheckAndFixDependenciesAsync().ContinueWithOnMainThread(task =>
			{
				if (task.IsCanceled || task.IsFaulted)
				{
					Debug.LogWarning("Firebase dependency check did not complete successfully.");
					OnError?.Invoke();
					return;
				}
				DependencyStatus dependencyStatus = task.Result;
				Debug.Log($"Result: {dependencyStatus}");
				if (dependencyStatus == DependencyStatus.Available)
				{
					StartCoroutine(InitializeFirebase());
				}
				else
				{
					Debug.LogError(
						"Could not resolve all Firebase dependencies: " + dependencyStatus);
					OnError?.Invoke();
				}
			});
		}

		private System.Collections.IEnumerator InitializeFirebase()
		{
			// Native SDK setup stays on the main thread, spread across loading frames.
			yield return null;
			FirebaseAnalytics.SetAnalyticsCollectionEnabled(true);
			yield return null;
			FirebaseAnalytics.SetConsent(new Dictionary<ConsentType, ConsentStatus> {
				{ ConsentType.AnalyticsStorage,  ConsentStatus.Granted },
				// ATT authorization and advertising consent are separate decisions. These stay
				// denied until SetAdConsent is called with the CMP result.
				{ ConsentType.AdStorage,         ConsentStatus.Denied  },
				{ ConsentType.AdUserData,        ConsentStatus.Denied  },
				{ ConsentType.AdPersonalization, ConsentStatus.Denied  }
			});
			yield return null;
			FirebaseAnalytics.SetUserId(UserIDManager.ID);
			yield return null;
			_properties.ApplyProperties(force: true); // all user properties before the first event


			_analyticsReady = true;

			yield return null;
			if (_pendingAdConsent.HasValue)
				SetAdConsent(_pendingAdConsent.Value);
			
			yield return null;
			_inited = true;
			OnInited?.Invoke();
		}
#endif

		public void ApplyProperties()
		{
			_properties.ApplyProperties();
		}

		public void SetAdConsent(bool granted)
		{
#if ONKI_SDK
			if (!_analyticsReady)
			{
				_pendingAdConsent = granted;
				Debug.Log("Ad consent kept until Firebase Analytics is ready");
				return;
			}

			_pendingAdConsent = null;

			ConsentStatus status = granted ? ConsentStatus.Granted : ConsentStatus.Denied;

			FirebaseAnalytics.SetConsent(new Dictionary<ConsentType, ConsentStatus> {
				{ ConsentType.AdStorage,         status },
				{ ConsentType.AdUserData,        status },
				{ ConsentType.AdPersonalization, status }
			});

			Debug.Log($"[Firebase] Ad consent set to {status}");

			// a consent change can clear user properties: push them again (guide §2.2)
			_properties.ApplyProperties(force: true);
#endif
		}
	}
}
