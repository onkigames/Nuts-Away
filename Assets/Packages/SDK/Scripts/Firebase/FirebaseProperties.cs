using System.Collections.Generic;
#if !DISABLE_SDK
using Firebase.Analytics;
#endif
using UnityEngine;

namespace SDK.Firebase
{
	public class FirebaseProperties
	{
		/// firebase has no getter for user properties, so the applied values are kept here for logging
		private readonly Dictionary<string, string> _applied = new();

		public IReadOnlyDictionary<string, string> Applied => _applied;

		private static string _currentScene = "gameplay";

		public void ApplyProperties(bool force = false)
		{
			if (force) _applied.Clear();

			SetProperty("level", SdkAnalytics.CurrentLevel.ToString());
			SetProperty("level_catalog_version", SdkAnalytics.LevelCatalogVersion);
			SetProperty("coin_balance", (GameConfig.CoinsEnabled ? global::Data.Coins : 0).ToString());
			SetProperty("booster_balances", "0");
			SetProperty("scene", _currentScene);
			SetProperty("is_tester", SDKSettings.Instance != null && SDKSettings.Instance.IsDebug ? "1" : "0");
			SetProperty("install_version", UserIDManager.InstallVersion);
			SetProperty("app_session_id", UserIDManager.SessionID);
			SetProperty("app_session_number", UserIDManager.SessionNumber.ToString());
			SetProperty("settings", EncodeSettings()); // s_1_m_1_h_0_n_1
			SetProperty("device_ram", SystemInfo.systemMemorySize.ToString());
		}

		private void SetProperty(string name, string value)
		{
			if (_applied.TryGetValue(name, out string old) && old == value) return;
			_applied[name] = value;
#if !DISABLE_SDK
			FirebaseAnalytics.SetUserProperty(name, value);
#endif
		}

		private string EncodeSettings()
		{
			string sound = GameSettings.Sound ? "1" : "0";
			string music = GameSettings.Music ? "1" : "0";
			string haptic = GameSettings.Haptics ? "1" : "0";
			string notification = "1"; // no notification setting in the game -> 1 (guide §3)

			return $"s_{sound}_m_{music}_h_{haptic}_n_{notification}";
		}

		public static void SetScene(string scene)
		{
			_currentScene = scene;
		}
	}
}
