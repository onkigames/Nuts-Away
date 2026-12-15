using SDK;
using SDK.Firebase;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Turns the Nuts Away level flow into mission events (level_start / win / failstate / playon / fail).
/// Every level is a scene reload, so it re-hooks NutsAwayLevelLoader / NutsAwayGame after each load.
/// </summary>
// ReSharper disable once CheckNamespace
public static class AnalyticsEventsManager
{
	private const string AttemptKeyPrefix = "level_attempt_";

	private static bool _missionStarted;
	private static bool _missionEnded;
	private static bool _softFailed;
	private static int _level;
	private static int _reviveCount;
	private static int _totalBoxes;
	private static float _activeSeconds;   // gameplay time only: no pause, lose screen or loading
	private static string _loseReason;

	private static NutsAwayLevelLoader _loader;
	private static NutsAwayGame _game;

	private static int Attempt => PlayerPrefs.GetInt(AttemptKeyPrefix + _level, 0);

	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
	private static void ResetStatics()
	{
		_missionStarted = _missionEnded = _softFailed = false;
		_loader = null;
		_game = null;
		_ticker = null;
	}

	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
	public static void Initialize()
	{
		SceneManager.sceneLoaded -= OnSceneLoaded;
		SceneManager.sceneLoaded += OnSceneLoaded;
		Application.quitting -= OnQuit;
		Application.quitting += OnQuit;
		FirebaseProperties.SetScene("gameplay");
	}

	// sceneLoaded runs after Awake, so the loader / game singletons already exist
	private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
	{
		if (_loader != null) _loader.LevelLoaded -= OnLevelLoaded;
		if (_game != null) _game.StateChanged -= OnStateChanged;

		_loader = NutsAwayLevelLoader.Instance;
		_game = NutsAwayGame.Instance;

		if (_loader != null) _loader.LevelLoaded += OnLevelLoaded;
		if (_game != null) _game.StateChanged += OnStateChanged;
	}

	private static void OnLevelLoaded(NutsAwayLevelLoader.LevelData level)
	{
		// still open when the next level builds: it was restarted or the lose screen was left
		if (_missionStarted && !_missionEnded)
		{
			if (_softFailed) OnMissionFailed(Trigger(_loseReason));
			else OnMissionAbandoned();
		}

		_level = Data.Level;
		_reviveCount = 0;
		_softFailed = false;
		_loseReason = null;
		_activeSeconds = 0f;
		_totalBoxes = level != null && level.queue != null ? level.queue.Length : 0;
		SdkAnalytics.ActualLevel = level != null ? level.id : _level;
		_missionStarted = false;
		_missionEnded = false;

		OnMissionStart();
	}

	private static void OnStateChanged(NutsAwayGame.State state)
	{
		if (!_missionStarted || _missionEnded) return;
		switch (state)
		{
			case NutsAwayGame.State.Won:
				OnMissionComplete();
				break;

			case NutsAwayGame.State.Lost:
				_loseReason = _game != null ? _game.LoseReason : null;
				if (_game != null && _game.CanRevive) OnSoftFail(Trigger(_loseReason));
				else OnMissionFailed(Trigger(_loseReason));
				break;

			case NutsAwayGame.State.Playing:
				if (!_softFailed) return;   // BeginLevel also reports Playing
				_reviveCount++;
				OnRevive("coins");
				_softFailed = false;
				break;
		}
	}

	private static void OnQuit()
	{
		if (_missionStarted && !_missionEnded) OnMissionFailed("quit");
	}

	// ------------------------------------------------------------------ events

	public static void OnMissionStart()
	{
		if (_missionStarted) return;
		_missionStarted = true;
		EnsureTicker();

		int attempt = Attempt + 1;
		PlayerPrefs.SetInt(AttemptKeyPrefix + _level, attempt);
		PlayerPrefs.Save();

//		GameAnalytics.MissionStart(
//			missionAttempt: attempt,
//			trigger: attempt > 1 ? "replay" : "next_level");
	}

	public static void OnMissionComplete()
	{
		if (_missionEnded) return;
		_missionEnded = true;

//		GameAnalytics.MissionComplete(Attempt, "win", _reviveCount, Duration(), 0, MissionProgress());
	}

	public static void OnSoftFail(string failReason)
	{
		_softFailed = true;
//		GameAnalytics.MissionSoftFail(Attempt, failReason, _reviveCount, Duration(), 0, MissionProgress());
	}

	public static void OnRevive(string reviveOption)
	{
//		GameAnalytics.MissionRevive(Attempt, reviveOption, _reviveCount, Duration(), 0, MissionProgress());
	}

	public static void OnMissionFailed(string failReason)
	{
		if (_missionEnded) return;
		_missionEnded = true;

//		GameAnalytics.MissionFail(Attempt, failReason, _reviveCount, Duration(), 0, MissionProgress());
	}

	public static void OnMissionAbandoned()
	{
		if (_missionEnded) return;
		_missionEnded = true;

//		GameAnalytics.MissionFail(Attempt, "restart", _reviveCount, Duration(), 0, MissionProgress());
	}

	// ------------------------------------------------------------------ helpers

	private static string Trigger(string loseReason)
	{
		if (loseReason == NutsAwayGame.SlotsFullReason) return "out_of_space";
		if (string.IsNullOrEmpty(loseReason)) return "fail";
		return loseReason.ToLowerInvariant().Replace(' ', '_');
	}

	private static int Duration() => Mathf.Max(1, Mathf.RoundToInt(_activeSeconds));

	// counts only while the level is being played (state Playing, not paused, not loading)
	private static void Tick(float unscaledDelta)
	{
		if (!_missionStarted || _missionEnded || _softFailed) return;
		if (_game == null || _game.CurrentState != NutsAwayGame.State.Playing) return;
		if (Time.timeScale <= 0f) return;   // pause menu
		if (_loader != null && _loader.IsLoading) return;
		_activeSeconds += unscaledDelta;
	}

	private static Ticker _ticker;

	private static void EnsureTicker()
	{
		if (_ticker != null) return;
		var go = new GameObject("[AnalyticsTicker]") { hideFlags = HideFlags.HideInHierarchy };
		Object.DontDestroyOnLoad(go);
		_ticker = go.AddComponent<Ticker>();
	}

	private sealed class Ticker : MonoBehaviour
	{
		private void Update() => Tick(Time.unscaledDeltaTime);
	}

	/// 0-100: share of the level's boxes already completed (or on the board).
	private static int MissionProgress()
	{
		if (_game == null || _totalBoxes <= 0) return 0;
		int left = _game.UpcomingBoxes != null ? _game.UpcomingBoxes.Count : 0;
		return Mathf.Clamp(Mathf.RoundToInt(100f * (_totalBoxes - left) / _totalBoxes), 0, 100);
	}
}
