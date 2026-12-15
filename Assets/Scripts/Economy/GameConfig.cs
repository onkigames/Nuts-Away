/// <summary>
/// Game-wide switches. First Test (Meta CPI) build: no ads, no IAP / shop, no lives.
/// Coins + coin revive stay on for now.
/// </summary>
public static class GameConfig
{
	public const bool RewardedAdsEnabled = false;
	public const bool InterstitialsEnabled = false;
	public const bool ShopEnabled = false;
	public const bool CoinsEnabled = true;
	public const bool LivesEnabled = false;

	/// x2 claim on the win screen (rewarded ad)
	public const bool DoubleRewardEnabled = false;
	/// "+" (add coins) button on the coin bar
	public const bool CoinAddEnabled = false;

	/// First Test: unique levels, then endless (loader repeats from LoopFromLevel).
	public const int UniqueLevelCount = 25;

	// Debug Mode in SDK Settings marks the build as a tester build.
	public static bool DevBuild
	{
		get => _devBuild || (SDK.SDKSettings.Instance != null && SDK.SDKSettings.Instance.DebugMode);
		set => _devBuild = value;
	}

	private static bool _devBuild;
}
