using System;
using System.Collections;
#if ONKI_SDK
using AdjustSdk;
using Facebook.Unity;
#endif
using SDK.Firebase;
using UnityEngine;

// ReSharper disable AccessToStaticMemberViaDerivedType

namespace SDK
{
	/// Boot order: user id -> Firebase (timeout 8s) + iOS ATT -> Adjust -> Facebook. No MAX / ads in the First Test build.
	public class InitializationManager : MonoBehaviour
	{
		public static InitializationManager Instance;

		[SerializeField] private SDKSettings Settings;
		[SerializeField] private bool IsInInitScene = false;

		private int _step;
		private const int MaxStep = 3;

		private bool _canStart = false;
		private bool _firebaseStepDone;
		private bool _adjustStepDone;
		private const float FirebaseTimeout = 8f;

		public float Progress => _step / (float)MaxStep;
		public event Action OnSDKReady;
		public bool IsReady { get; private set; }

		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
		private static void BootstrapGameplayEntry()
		{
			// The Init scene already has its InitializationManager. This is only for pressing Play
			// in another scene (e.g. the game scene) in the editor: start the SDKs from there.
			if (Instance != null) return;
			if (SDKSettings.Load() == null)
			{
				Debug.LogError("[SDK] Resources/SDKSettings.asset is missing, SDKs are not started");
				return;
			}
			if (FirebaseManager.Instance == null)
				new GameObject("FirebaseManager").AddComponent<FirebaseManager>();
			if (SdkAnalytics.Instance == null)
				new GameObject("SdkAnalytics").AddComponent<SdkAnalytics>();
			var manager = new GameObject("SDK Initialization").AddComponent<InitializationManager>();
			manager.Settings = SDKSettings.Instance;
			manager.IsInInitScene = false;
		}

		private void Awake()
		{
			if (Instance != null)
			{
				_canStart = false;
				return;
			}

			_canStart = true;

			Instance = this;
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

			if (Settings == null) Settings = SDKSettings.Load();
			Settings.Init();
			FirebaseProperties.SetScene(IsInInitScene ? "loading" : "gameplay");

#if ONKI_SDK
			StartCoroutine(SplashEvent.TrackSplashEnd());
#endif

			StartCoroutine(UserIDManager.LoadId(OnIdLoaded));
		}

		private void OnIdLoaded()
		{
			_step++;
			UserIDManager.PrepareSessionDetails();

			// Adjust only needs the user id + the ATT answer, so it starts alongside Firebase.
			RequestTrackingThenAdjust();

			FirebaseManager.Instance.OnInited += OnFirebaseInitialized;
			FirebaseManager.Instance.OnError += OnFirebaseFailed;

			Debug.Log("Loading Firebase");
			FirebaseManager.Instance.TryInit();
			StartCoroutine(FirebaseTimeoutRoutine());
		}

		private IEnumerator FirebaseTimeoutRoutine()
		{
			yield return new WaitForSecondsRealtime(FirebaseTimeout);
			if (_firebaseStepDone) yield break;
			Debug.LogWarning("Firebase initialization timed out; continuing startup.");
			ContinueAfterFirebase();
		}

		private void OnFirebaseFailed()
		{
			Debug.LogWarning("Firebase initialization failed; continuing startup.");
			ContinueAfterFirebase();
		}

		private void OnFirebaseInitialized()
		{
			try
			{
#if ONKI_SDK
				SplashEvent.OnFirebaseReady();
#endif
				FirstSceneLoadEvent.OnFirebaseReady();
			}
			catch (Exception e)
			{
				Debug.LogError($"Something went wrong: {e.Message}");
				Debug.LogException(e);
			}
			Debug.Log("Firebase loaded");

			ContinueAfterFirebase();
		}

		private void ContinueAfterFirebase()
		{
			if (_firebaseStepDone) return;
			_firebaseStepDone = true;
			_step++;
			TryFinishInitialization();
		}

		// iOS: ATT is resolved BEFORE Adjust starts (guide §2.1). Other platforms go straight on.
		private void RequestTrackingThenAdjust()
		{
#if ONKI_SDK && UNITY_IOS && !UNITY_EDITOR
			if (Settings.RequestAtt)
			{
				try
				{
					Adjust.RequestAppTrackingAuthorization(status =>
					{
						// 3 = authorized; 0 not determined, 1 restricted, 2 denied
						_attStatus = status;
						_attAnswered = true;
					});
					StartCoroutine(WaitForAtt());
					return;
				}
				catch (Exception e)
				{
					Debug.LogError($"ATT request failed: {e.Message}");
				}
			}
#endif
			InitAdjust();
		}

		private volatile bool _attAnswered;
		private volatile int _attStatus = -1;
		private const float AttTimeout = 60f;

		private bool AdvertiserTrackingEnabled =>
#if UNITY_IOS && !UNITY_EDITOR
			_attStatus == 3;
#else
			true;
#endif

		private IEnumerator WaitForAtt()
		{
			float t = 0f;
			while (!_attAnswered && t < AttTimeout)
			{
				t += Time.unscaledDeltaTime;
				yield return null;
			}
			Debug.Log($"[ATT] status {_attStatus}");
			InitAdjust();
		}

		private void InitAdjust()
		{
			// no CMP in this build: consent comes from SDKSettings (Firebase keeps it until it is ready)
			FirebaseManager.Instance.SetAdConsent(Settings.AdConsentGranted);

#if ONKI_SDK
			try
			{
				AdjustEnvironment environment = Settings.IsDebug ? AdjustEnvironment.Sandbox : AdjustEnvironment.Production;

				var config = new AdjustConfig(Settings.AdjustToken, environment)
				{
					ExternalDeviceId = UserIDManager.ID,
					LogLevel = Settings.IsDebug ? AdjustLogLevel.Verbose : AdjustLogLevel.Error,
					EventDeduplicationIdsMaxSize = 40
				};
				config.AttributionChangedDelegate = OnAttributionChanged; // BEFORE init

				// CRITICAL: the global callback parameter is added BEFORE InitSdk, on EVERY launch,
				// so install + session + all event packages carry user_id.
				Adjust.AddGlobalCallbackParameter("user_id", UserIDManager.ID);

				SendDmaConsent(); // before InitSdk, so it rides on the install package

				Adjust.InitSdk(config);
			}
			catch (Exception e)
			{
				Debug.LogError($"Adjust init failed: {e.Message}");
				Debug.LogException(e);
			}
#endif
			_step++;
			_adjustStepDone = true;
			TryFinishInitialization();
		}

		private void TryFinishInitialization()
		{
			if (IsReady || !_firebaseStepDone || !_adjustStepDone) return;
			FinishInitialization();
		}

#if ONKI_SDK
		private void SendDmaConsent()
		{
			bool consent = Settings.AdConsentGranted;
			var thirdPartySharing = new AdjustThirdPartySharing(true);
			thirdPartySharing.AddGranularOption("google_dma", "eea", Settings.EeaUser ? "1" : "0");
			thirdPartySharing.AddGranularOption("google_dma", "ad_personalization", consent ? "1" : "0");
			thirdPartySharing.AddGranularOption("google_dma", "ad_user_data", consent ? "1" : "0");
			Adjust.TrackThirdPartySharing(thirdPartySharing);
		}

		private void OnAttributionChanged(AdjustAttribution attribution)
		{
			if (attribution == null)
				return;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
			Debug.Log(
				$"[Adjust] Attribution changed\n" +
				$"Network: {attribution.Network}\n" +
				$"Campaign: {attribution.Campaign}\n" +
				$"Adgroup: {attribution.Adgroup}\n" +
				$"Creative: {attribution.Creative}\n" +
				$"Tracker: {attribution.TrackerName}"
			);
#endif
		}
#endif

		private void FinishInitialization()
		{
			try
			{
				InitFacebook();
				AdjustAnalytics.Init();
			}
			catch (Exception e)
			{
				Debug.LogError($"Something went wrong: {e.Message}");
				Debug.LogException(e);
			}

			Debug.Log("SDK ready");
			IsReady = true;
			OnSDKReady?.Invoke();
		}

		private void InitFacebook()
		{
#if ONKI_SDK
			if (FB.IsInitialized)
			{
				OnFacebookInitialized();
				return;
			}

			FB.Init(OnFacebookInitialized);
#endif
		}

		private void OnFacebookInitialized()
		{
#if ONKI_SDK
			if (!FB.IsInitialized)
			{
				Debug.LogError("Facebook SDK failed to initialize");
				return;
			}

#if UNITY_IOS && !UNITY_EDITOR
			FB.Mobile.SetAdvertiserTrackingEnabled(AdvertiserTrackingEnabled);
			FB.Mobile.SetAdvertiserIDCollectionEnabled(AdvertiserTrackingEnabled);
#endif
			FB.ActivateApp();
#endif
		}

		private void OnApplicationPause(bool paused)
		{
#if ONKI_SDK
			if (!paused && FB.IsInitialized) FB.ActivateApp();
#endif
		}
	}
}
