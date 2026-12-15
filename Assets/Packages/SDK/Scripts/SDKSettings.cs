using System;
using NaughtyAttributes;
using UnityEngine;
// ReSharper disable InconsistentNaming

namespace SDK
{
	/// SDK ids and switches (Assets/Resources/SDKSettings.asset). First Test build: no ads / IAP.
	[CreateAssetMenu(fileName = "SDKSettings", menuName = "ScriptableObjects/SDK Settings")]
	public class SDKSettings : ScriptableObject
	{
		public const string ResourcePath = "SDKSettings";

		public static SDKSettings Instance;

		[SerializeField] private LogType LogsType;

		[InfoBox("True if any dev build, false only for the store / UA build.\nTrue -> Adjust Sandbox, is_tester = 1")]
		[SerializeField] private bool _debug;

		[Header("Consent (no CMP / MAX in this build)")]
		[InfoBox("Ad consent sent to Firebase + Adjust DMA. A legal decision: First Test is US-only -> granted, not EEA.")]
		[SerializeField] private bool _adConsentGranted = true;
		[SerializeField] private bool _eeaUser;

		[Tooltip("iOS: show the ATT prompt before Adjust starts (needs the ATT framework + usage text in AdjustSettings)")]
		[SerializeField] private bool _requestAtt = true;

		[SerializeField] private string _adjustToken;
		[SerializeField] private AdjustLevelToken[] AdjustLevelsData;

		public void Init()
		{
			Instance = this;
		}

		public static SDKSettings Load()
		{
			if (Instance == null)
			{
				var settings = Resources.Load<SDKSettings>(ResourcePath);
				if (settings != null) settings.Init();
			}
			return Instance;
		}

		public string AdjustToken => _adjustToken;
		public bool AdConsentGranted => _adConsentGranted;
		public bool EeaUser => _eeaUser;
		public bool RequestAtt => _requestAtt;
		public bool IsDebug => _debug || Application.isEditor || Debug.isDebugBuild;
		public bool DebugMode => _debug;
		public LogType LogLevel => LogsType;
		public AdjustLevelToken[] AdjustLevels => AdjustLevelsData;

		[Serializable]
		public enum LogType
		{
			Verbose,
			Minimal,
			None
		}
	}

	[Serializable]
	public class AdjustLevelToken
	{
		public int Level;
		public string Token;
	}
}
