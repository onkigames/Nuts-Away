using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
#if !DISABLE_SDK
using Firebase.Analytics;
#endif
using SDK.Firebase;
using UnityEngine;
using static SDK.EventNames;

namespace SDK
{
	public class SdkAnalytics : MonoBehaviour
	{
		public static SdkAnalytics Instance;

		private bool _canStart;
		private float _prevHeartbeatTime = 0f;
		public const float HeartbeatInterval = 30f;
		public const string FullScreenShown = "shown";
		public const string FullScreenDismiss = "dismiss";

		private FpsTracker _fps = new FpsTracker();
		private int _pauseCount;

		/// used for level_version, which should have level's version date or first release date
		private static string _firstReleaseDate = "1.0";

		public const string LevelCatalogVersion = "1";

		/// shown level number (endless keeps counting)
		public static int CurrentLevel => LevelOverride > 0 ? LevelOverride : global::Data.Level;

		/// level captured when a queued event was raised (GameAnalytics sets it while sending)
		public static int LevelOverride;

		/// layout actually played (set by the game when a level loads)
		public static int ActualLevel;

		private static List<AnalyticsParam> _tempParameters = new();

		private const string Indent = "  ";

		private bool _isInInitScene => InitializationManager.Instance != null;

		private void Awake()
		{
			if (Instance != null)
			{
				_canStart = false;
				return;
			}

			Instance = this;
			_canStart = true;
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

		private void Update()
		{
			_fps.Tick(Time.unscaledDeltaTime);

			_prevHeartbeatTime += Time.unscaledDeltaTime;

			if (_prevHeartbeatTime >= HeartbeatInterval)
			{
				_prevHeartbeatTime = 0f;
				if (FirebaseManager.IsInitialized) Heartbeat();
			}
		}

		public static void SplashEvent(float duration)
		{
			FireEvent(splash_open, true, new AnalyticsParam("duration", duration));
		}

		public static void FirstSceneLoad()
		{
			FireEvent(first_scene_load, true);
		}

		private static void Heartbeat()
		{
			FireEvent(session, true);
		}

		public static void MissionStart(int missionAttempt, string trigger, LevelType levelType = LevelType.main)
		{
			FireLevelEvent(
				name: level_start,
				missionAttempt: missionAttempt,
				trigger: trigger,
				levelType: levelType
			);
		}

		public static void MissionComplete(int missionAttempt, string trigger, int playOnCount, int duration,
			int timerDuration, int progress, LevelType levelType = LevelType.main)
		{
			AnalyticsParam[] parameters =
				CreateLevelParameters(playOnCount, duration, timerDuration, progress, sendProgress: false);

			FireLevelEvent(
				name: level_win,
				missionAttempt: missionAttempt,
				trigger: trigger,
				levelType: levelType,
				customParameters: parameters
			);


			AdjustAnalytics.TryFireEvent();
		}

		public static void MissionFail(int missionAttempt, string trigger, int playOnCount, int duration,
			int timerDuration, int progress, LevelType levelType = LevelType.main)
		{
			AnalyticsParam[] parameters = CreateLevelParameters(playOnCount, duration, timerDuration, progress);

			FireLevelEvent(
				name: level_fail,
				missionAttempt: missionAttempt,
				trigger: trigger,
				levelType: levelType,
				customParameters: parameters
			);
		}

		public static void MissionSoftFail(int missionAttempt, string trigger, int playOnCount, int duration,
			int timerDuration, int progress, LevelType levelType = LevelType.main)
		{
			AnalyticsParam[] parameters = CreateLevelParameters(playOnCount, duration, timerDuration, progress);

			FireLevelEvent(
				name: level_failstate,
				missionAttempt: missionAttempt,
				trigger: trigger,
				levelType: levelType,
				customParameters: parameters
			);
		}

		public static void MissionRevive(int missionAttempt, string trigger, int playOnCount, int duration,
			int timerDuration, int progress, LevelType levelType = LevelType.main)
		{
			AnalyticsParam[] parameters = CreateLevelParameters(playOnCount, duration, timerDuration, progress);

			FireLevelEvent(
				name: level_playon,
				missionAttempt: missionAttempt,
				trigger: trigger,
				levelType: levelType,
				customParameters: parameters
			);
		}

		private static void FireLevelEvent(string name, int missionAttempt, string trigger, LevelType levelType,
			AnalyticsParam[] customParameters = null)
		{
			// ReSharper disable scope ArrangeObjectCreationWhenTypeNotEvident
			try
			{
				_tempParameters.Clear();

				_tempParameters.Add(new("level", CurrentLevel));
				_tempParameters.Add(new("actual_level", ActualLevel > 0 ? ActualLevel : CurrentLevel));
				_tempParameters.Add(new("level_type", levelType.ToString()));
				_tempParameters.Add(new("level_version", _firstReleaseDate));
				_tempParameters.Add(new("level_catalog_version", LevelCatalogVersion));
				_tempParameters.Add(new("attempt_number", missionAttempt));
				_tempParameters.Add(new("trigger", trigger));

				if (customParameters != null)
				{
					_tempParameters.AddRange(customParameters);
				}

				FireEvent(name, true, _tempParameters.ToArray());
			}
			catch (Exception e)
			{
				Debug.LogError($"Error on sending event {e.Message}");
				Debug.LogException(e);
			}
		}

		private static AnalyticsParam[] CreateLevelParameters(int playOnCount, int duration, int timerDuration,
			int progress, bool sendProgress = true)
		{
			if (sendProgress)
			{
				return new AnalyticsParam[]
				{
					new("playon_count", playOnCount),
					new("duration", duration),
					new("timer_duration", timerDuration),
					new("move_limit", 0),
					new("moves_used", 0),
					new("life_limit", 0),
					new("lives_lost", 0),
					new("progression", progress),
				};
			}
			else
			{
				return new AnalyticsParam[]
				{
					new("playon_count", playOnCount),
					new("duration", duration),
					new("timer_duration", timerDuration),
					new("move_limit", 0),
					new("moves_used", 0),
					new("life_limit", 0),
					new("lives_lost", 0),
				};
			}
		}

		private static void FireEvent(string name, bool applyProperties, params AnalyticsParam[] parameters)
		{
			if (!FirebaseManager.IsInitialized)
			{
				Debug.LogError($"{name} event was skipped because Firebase was not initialized. Should have sent: " +
				               $"\n{GetEventLog(name, parameters)}");
				return;
			}

			if (applyProperties)
				FirebaseManager.Instance.ApplyProperties();

			if (SDKSettings.Instance.LogLevel != SDKSettings.LogType.None)
			{
				string eventInfo = GetEventLog(name, parameters);

				Debug.Log(eventInfo);
			}

#if !DISABLE_SDK
			Parameter[] firebaseParameters = new Parameter[parameters.Length];

			for (int i = 0; i < parameters.Length; i++)
			{
				firebaseParameters[i] = parameters[i].Parameter;
			}


			FirebaseAnalytics.LogEvent(name, firebaseParameters);

#endif
		}

		private static string GetEventLog(string name, AnalyticsParam[] parameters)
		{
			string data = "";
			if (SDKSettings.Instance.LogLevel == SDKSettings.LogType.Verbose)
			{
				data = GetData(name, parameters);
			}

			string eventInfo = $"Sending {name} event to Firebase analytics: {data}";
			return eventInfo;
		}

		private static string GetData(string eventName, AnalyticsParam[] parameters)
		{
			//{
			//	"event_name": eventName,
			//	"parameter1": parameter1Value,
			//	"parameter2": parameter2Value,
			//	...
			//	firebase properties (if available to get)
			//}

			try
			{
				StringBuilder builder = new();

				builder.Append("{\n");
				AppendField(builder, Indent, "event_name", eventName);

				foreach (AnalyticsParam parameter in parameters)
				{
					AppendField(builder, Indent, parameter.Name, parameter.Value);
				}

				AppendUserProperties(builder);
				TrimSeparator(builder);
				builder.Append("\n}");

				return builder.ToString();
			}
			catch (Exception exception)
			{
				return $"<could not build event data: {exception.Message}>";
			}
		}

		private static void AppendUserProperties(StringBuilder builder)
		{
			if (!FirebaseManager.IsInitialized) return;

			IReadOnlyDictionary<string, string> properties = FirebaseManager.Instance.Properties;

			if (properties.Count == 0) return;

			builder.Append(Indent).Append("\"user_properties\": {\n");

			foreach (KeyValuePair<string, string> property in properties)
			{
				AppendField(builder, Indent + Indent, property.Key, property.Value);
			}

			TrimSeparator(builder);
			builder.Append('\n').Append(Indent).Append("},\n");
		}

		private static void AppendField(StringBuilder builder, string indent, string name, object value)
		{
			builder.Append(indent).Append(Quote(name)).Append(": ").Append(FormatValue(value)).Append(",\n");
		}

		/// removes the trailing ",\n" so the enclosing object closes as valid json
		private static void TrimSeparator(StringBuilder builder)
		{
			if (builder.Length >= 2 && builder[builder.Length - 2] == ',' && builder[builder.Length - 1] == '\n')
			{
				builder.Length -= 2;
			}
		}

		private static string FormatValue(object value)
		{
			switch (value)
			{
				case null: return "null";
				case string text: return Quote(text);
				case long number: return number.ToString(CultureInfo.InvariantCulture);
				case double number: return number.ToString("R", CultureInfo.InvariantCulture);
				default: return Quote(Convert.ToString(value, CultureInfo.InvariantCulture));
			}
		}

		private static string Quote(string text)
		{
			if (text == null) return "null";

			StringBuilder builder = new(text.Length + 2);

			builder.Append('"');

			foreach (char character in text)
			{
				switch (character)
				{
					case '"': builder.Append("\\\""); break;
					case '\\': builder.Append("\\\\"); break;
					case '\n': builder.Append("\\n"); break;
					case '\r': builder.Append("\\r"); break;
					case '\t': builder.Append("\\t"); break;
					default: builder.Append(character); break;
				}
			}

			builder.Append('"');

			return builder.ToString();
		}

		public static void Tutorial(string type, int id, string name, string trigger)
		{
			FireEvent(tutorial, true,
				new AnalyticsParam("type", type),
				new AnalyticsParam("id", id),
				new AnalyticsParam("name", name),
				new AnalyticsParam("trigger", trigger)
			);
		}
		
		public static void FullScreen(string shown_dismiss, string name, string trigger, string detail = "-")
		{
			FireEvent(screen, true,
				new AnalyticsParam("shown_dismiss", shown_dismiss),
				new AnalyticsParam("name", name),
				new AnalyticsParam("trigger", trigger),
				new AnalyticsParam("detail", detail)
			);
		}

		public static void Source(string type, int amount, int balanceAfter, string trigger)
		{
			if (amount < 1) return;

			FireEvent(source, true,
				new AnalyticsParam("type", type),
				new AnalyticsParam("amount", amount),
				new AnalyticsParam("balance_after", Mathf.Max(balanceAfter, 0)),
				new AnalyticsParam("trigger", trigger));
		}
		public static void Sink(string type, int amount, int balanceAfter, string trigger)
		{
			if (amount < 1) return;

			FireEvent(sink, true,
				new AnalyticsParam("type", type),
				new AnalyticsParam("amount", amount),
				new AnalyticsParam("balance_after", Mathf.Max(balanceAfter, 0)),
				new AnalyticsParam("trigger", trigger));
		}

		private void OnApplicationPause(bool pause)
		{
			Debug.Log($"Trying to show app pause {!pause} || {!_canStart}");
			if (!pause || !_canStart)
			{
				return;
			}

			_pauseCount++;

//			FireEvent(app_pause, true,
//				new AnalyticsParam("fps", _fps.BuildJson()),
//				new AnalyticsParam("nth_app_pause", _pauseCount),
//				new AnalyticsParam("total_time", _fps.Elapsed)
//			);

			_fps.Reset();
		}
	}

	public enum LevelType
	{
		// ReSharper disable scope InconsistentNaming
		main,
		daily_challenge
	}

	/// keeps the name and value readable for logging, next to the Parameter that actually gets sent
	public class AnalyticsParam
	{
		public readonly string Name;
		public readonly object Value;
#if !DISABLE_SDK
		public readonly Parameter Parameter;
#endif

		public AnalyticsParam(string name, string value)
		{
			Name = name;
			Value = value;
#if !DISABLE_SDK
			Parameter = new Parameter(name, value);
#endif
		}

		public AnalyticsParam(string name, long value)
		{
			Name = name;
			Value = value;
#if !DISABLE_SDK
			Parameter = new Parameter(name, value);
#endif
		}

		public AnalyticsParam(string name, double value)
		{
			Name = name;
			Value = value;
#if !DISABLE_SDK
			Parameter = new Parameter(name, value);
#endif
		}
	}
}