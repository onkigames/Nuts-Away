using UnityEngine;

public  class Data
{
    public static int Level;
    public const string LEVEL_KEY = "LEVEL";
    
    public static void Init()
    {
        Load();
    }

    public static void Load()
    {
        Level = PlayerPrefs.GetInt(LEVEL_KEY, 1);
    }
    public static void Save()
    {
        PlayerPrefs.SetInt(LEVEL_KEY, Level);
    }

    public const string COINS_KEY = "COINS";
    public static int Coins => PlayerPrefs.GetInt(COINS_KEY,1000);
    public static void AddCoins(int amount)
    {
        PlayerPrefs.SetInt(COINS_KEY, Mathf.Max(0, Coins + amount));
        PlayerPrefs.Save();
    }
}
