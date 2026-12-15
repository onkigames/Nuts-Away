using System;
using System.Collections.Generic;
#if ONKI_SDK
using AdjustSdk;
#endif
using UnityEngine;

namespace SDK
{
	public static class AdjustAnalytics
	{
		private static SDKSettings Settings => SDKSettings.Instance;

		private static readonly Dictionary<int, AdjustLevelToken> _milestone = new();

		private static bool _inited = false;

		public static void Init()
		{
			if (_inited || Settings == null) return;

			_inited = true;
			try
			{
				if (Settings.AdjustLevels == null) return;
				foreach (AdjustLevelToken level in Settings.AdjustLevels)
				{
					_milestone.TryAdd(level.Level, level);
				}
			}
			catch (Exception e)
			{
				Debug.LogError($"Error on initing adjust analytics, {e.Message}");
				Debug.LogError(e);
			}
		}

		/// level_reached_N: sent on the first win of level N-1 (call before the level number goes up), once per user.
		public static void TryFireEvent()
		{
			int reached = SdkAnalytics.CurrentLevel + 1;

			if (!_inited)
			{
				Init();
			}

			if (_milestone.TryGetValue(reached, out AdjustLevelToken info) && !PlayerPrefs.HasKey($"adjust_{reached}"))
			{
#if ONKI_SDK

#if UNITY_EDITOR
				Debug.Log($"Sending {reached} level milestone to Adjust");
#endif

				Adjust.TrackEvent(new AdjustEvent(info.Token));
#endif
				PlayerPrefs.SetInt($"adjust_{reached}", 1);
				PlayerPrefs.Save();
			}
		}
	}
}
