using System;
using System.Collections;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public enum LevelDifficulty { Regular, Hard, SuperHard }

/// <summary>Sound / music / haptics switches, saved in PlayerPrefs.</summary>
public static class GameSettings
{
    private const string SoundKey = "SETTINGS_SOUND", MusicKey = "SETTINGS_MUSIC", HapticsKey = "SETTINGS_HAPTICS";

    /// <summary>Raised after any switch changes (hook music players / haptics here).</summary>
    public static event Action Changed;

    public static bool Sound
    {
        get => PlayerPrefs.GetInt(SoundKey, 1) == 1;
        set { PlayerPrefs.SetInt(SoundKey, value ? 1 : 0); Apply(); Changed?.Invoke(); }
    }

    public static bool Music
    {
        get => PlayerPrefs.GetInt(MusicKey, 1) == 1;
        set { PlayerPrefs.SetInt(MusicKey, value ? 1 : 0); Changed?.Invoke(); }
    }

    public static bool Haptics
    {
        get => PlayerPrefs.GetInt(HapticsKey, 1) == 1;
        set { PlayerPrefs.SetInt(HapticsKey, value ? 1 : 0); Changed?.Invoke(); }
    }

    /// <summary>Sound off mutes everything that goes through the AudioListener.</summary>
    public static void Apply() => AudioListener.volume = Sound ? 1f : 0f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Init() => Apply();
}

/// <summary>
/// Gameplay UI: top bar (restart, level bar, pause) skinned by level difficulty, the "Hard Level!" /
/// "Super Hard!" intro banner, and the settings popup (sound, music, haptics, resume, restart).
/// Built by Nuts Away / UI: Build Gameplay UI.
/// </summary>
public class NutsAwayUI : MonoBehaviour
{
    [Serializable]
    public class Skin
    {
        public Sprite levelBar, restart, pause;
        [Tooltip("Level text material (outline + shadow colour for this bar)")]
        public Material textMaterial;
        public Color textOutline = new Color(0.11f, 0.25f, 0.55f);
        [Tooltip("Level text offset inside the bar (the Hard bars have a tag on top)")]
        public Vector2 textOffset;
    }

    [SerializeField] private NutsAwayLevelLoader loader;

    [Header("Top bar")]
    [SerializeField] private Image levelBar;
    [SerializeField] private TMP_Text levelText;
    [SerializeField] private Button restartButton;
    [SerializeField] private Image restartImage;
    [SerializeField] private Button pauseButton;
    [SerializeField] private Image pauseImage;
    [SerializeField] private Skin regular, hard, superHard;

    [Header("Settings popup")]
    [SerializeField] private CanvasGroup settingsGroup;
    [SerializeField] private RectTransform settingsPopup;
    [SerializeField] private Button closeButton, resumeButton, restartLevelButton;
    [SerializeField] private Button levelsButton;
    [SerializeField] private Button syncButton;
    [SerializeField] private TMP_Text syncStatusText;
    private bool _syncInProgress;
    [SerializeField] private UI.LevelsPanel levelsPanel;
    [SerializeField] private Button soundButton, musicButton, hapticsButton;
    [SerializeField] private Image soundImage, musicImage, hapticsImage;
    [SerializeField] private Sprite soundOn, soundOff, musicOn, musicOff, hapticsOn, hapticsOff;

    [Header("Hard intro")]
    [SerializeField] private CanvasGroup introGroup;
    [SerializeField] private RectTransform introBanner;
    [SerializeField] private RectTransform introTitleRect;
    [SerializeField] private Image introBack, introTitle;
    [SerializeField] private Sprite hardBack, hardTitle, superHardBack, superHardTitle;
    [SerializeField] private float introHold = 1.1f;

    public bool IsPaused { get; private set; }

    /// <summary>Top bar pieces (restart, level bar, pause), e.g. for the level swipe.</summary>
    public RectTransform[] TopBarItems => new[]
    {
        restartButton != null ? (RectTransform)restartButton.transform : null,
        levelBar != null ? levelBar.rectTransform : null,
        pauseButton != null ? (RectTransform)pauseButton.transform : null,
    };
    public LevelDifficulty Difficulty { get; private set; }

    private Vector2 _levelTextBase;

    public static LevelDifficulty Parse(string value)
    {
        if (string.IsNullOrEmpty(value)) return LevelDifficulty.Regular;
        string v = value.Replace(" ", "").Replace("_", "").Replace("-", "").ToLowerInvariant();
        if (v == "superhard" || v == "veryhard" || v == "2") return LevelDifficulty.SuperHard;
        if (v == "hard" || v == "1") return LevelDifficulty.Hard;
        return LevelDifficulty.Regular;
    }

    private void Awake()
    {
        AutoBind();
        if (levelText != null) _levelTextBase = levelText.rectTransform.anchoredPosition;
        HideInstant(settingsGroup);
        HideInstant(introGroup);
    }

    private void Start()
    {
        if (loader == null) loader = NutsAwayLevelLoader.Instance;
        Hook(restartButton, Restart);
        Hook(pauseButton, OpenSettings);
        Hook(closeButton, CloseSettings);
        Hook(resumeButton, CloseSettings);
        Hook(restartLevelButton, Restart);
        Hook(levelsButton, OpenLevels);
        Hook(syncButton, SyncLevels);
        // level select / sync are developer tools: hidden in release (SDK Settings > Debug off)
        bool dev = GameConfig.DevBuild || Debug.isDebugBuild;
        if (levelsButton != null) levelsButton.gameObject.SetActive(dev);
        if (syncButton != null) syncButton.gameObject.SetActive(dev);
        Hook(soundButton, () => { GameSettings.Sound = !GameSettings.Sound; RefreshToggles(); });
        Hook(musicButton, () => { GameSettings.Music = !GameSettings.Music; RefreshToggles(); });
        Hook(hapticsButton, () => { GameSettings.Haptics = !GameSettings.Haptics; RefreshToggles(); });
        RefreshToggles();
        StartCoroutine(ApplyLevelWhenReady());
    }

    private void OnDestroy()
    {
        if (IsPaused) Time.timeScale = 1f;
    }

    private IEnumerator ApplyLevelWhenReady()
    {
        // Wait for the loader's Start even when runtime fields survived Play mode.
        yield return null;
        float wait = 0f;
        bool restartEnabled = restartButton != null && restartButton.interactable;
        bool pauseEnabled = pauseButton != null && pauseButton.interactable;
        if (levelText != null) levelText.text = "Level " + Mathf.Max(1, Data.Level);   // the saved level is already known
        try
        {
            while ((loader != null && loader.IsLoading) ||
                   ((loader == null || loader.CurrentLevel == null) &&
                    (wait < 1f || (loader != null && loader.IsSyncingLevels))))
            {
                if (loader == null) loader = NutsAwayLevelLoader.Instance;
                if (loader != null && loader.IsLoading)
                {
                    if (restartButton != null) restartButton.interactable = false;
                    if (pauseButton != null) pauseButton.interactable = false;
                }
                wait += Time.unscaledDeltaTime;
                yield return null;
            }
        }
        finally
        {
            if (restartButton != null) restartButton.interactable = restartEnabled;
            if (pauseButton != null) pauseButton.interactable = pauseEnabled;
        }
        ApplyLevel();
    }

    /// <summary>Level number + difficulty skin; hard levels play their intro banner.</summary>
    public void ApplyLevel()
    {
        var level = loader != null ? loader.CurrentLevel : null;
        Difficulty = Parse(level != null ? level.difficulty : null);
        if (levelText != null) levelText.text = "Level " + Mathf.Max(1, Data.Level);

        var skin = Difficulty == LevelDifficulty.SuperHard ? superHard : Difficulty == LevelDifficulty.Hard ? hard : regular;
        if (skin != null)
        {
            if (levelBar != null && skin.levelBar != null) levelBar.sprite = skin.levelBar;
            if (restartImage != null && skin.restart != null) restartImage.sprite = skin.restart;
            if (pauseImage != null && skin.pause != null) pauseImage.sprite = skin.pause;
            if (levelText != null)
            {
                if (skin.textMaterial != null) levelText.fontSharedMaterial = skin.textMaterial;
                else { levelText.outlineColor = skin.textOutline; levelText.outlineWidth = 0.22f; }
                // levelText.rectTransform.anchoredPosition = _levelTextBase + skin.textOffset;
            }
        }
        if (Difficulty != LevelDifficulty.Regular) PlayIntro(Difficulty);
    }

    // ------------------------------------------------------------------ intro

    public void PlayIntro(LevelDifficulty difficulty)
    {
        if (introGroup == null || introBanner == null) return;
        bool super = difficulty == LevelDifficulty.SuperHard;
        if (introBack != null) introBack.sprite = super ? superHardBack : hardBack;
        if (introTitle != null) introTitle.sprite = super ? superHardTitle : hardTitle;

        DOTween.Kill(introGroup);
        introGroup.gameObject.SetActive(true);
        introGroup.alpha = 0f;
        introGroup.blocksRaycasts = true;   // no taps while the banner is up
        introBanner.localScale = new Vector3(1f, 0f, 1f);
        var title = introTitleRect != null ? introTitleRect : introBanner;
        float width = ((RectTransform)transform).rect.width + 400f;
        title.anchoredPosition = new Vector2(width, title.anchoredPosition.y);

        var seq = DOTween.Sequence().SetId(introGroup).SetUpdate(true).SetLink(gameObject);
        seq.AppendInterval(0.25f);
        seq.Append(introGroup.DOFade(1f, 0.2f));
        seq.Join(introBanner.DOScaleY(1f, 0.32f).SetEase(Ease.OutBack, 1.6f));
        seq.Insert(0.35f, title.DOAnchorPosX(0f, 0.38f).SetEase(Ease.OutCubic));
        seq.AppendInterval(introHold);
        seq.Append(title.DOAnchorPosX(-width, 0.3f).SetEase(Ease.InCubic));
        seq.Append(introBanner.DOScaleY(0f, 0.2f).SetEase(Ease.InBack));
        seq.Join(introGroup.DOFade(0f, 0.25f));
        seq.OnComplete(() => HideInstant(introGroup));
    }

    // ------------------------------------------------------------------ settings

    public void OpenSettings()
    {
        if (settingsGroup == null || IsPaused) return;
        IsPaused = true;
        Time.timeScale = 0f;
        RefreshToggles();
        DOTween.Kill(settingsGroup);
        settingsGroup.gameObject.SetActive(true);
        settingsGroup.blocksRaycasts = true;
        settingsGroup.interactable = true;
        settingsGroup.alpha = 0f;
        var seq = DOTween.Sequence().SetId(settingsGroup).SetUpdate(true).SetLink(gameObject);
        seq.Append(settingsGroup.DOFade(1f, 0.18f));
        if (settingsPopup != null)
        {
            settingsPopup.localScale = Vector3.one * 0.75f;
            seq.Join(settingsPopup.DOScale(1f, 0.32f).SetEase(Ease.OutBack, 1.4f));
        }
    }

    public void CloseSettings()
    {
        if (settingsGroup == null || !IsPaused) return;
        DOTween.Kill(settingsGroup);
        settingsGroup.interactable = false;
        var seq = DOTween.Sequence().SetId(settingsGroup).SetUpdate(true).SetLink(gameObject);
        if (settingsPopup != null) seq.Append(settingsPopup.DOScale(0.8f, 0.14f).SetEase(Ease.InBack));
        seq.Join(settingsGroup.DOFade(0f, 0.16f));
        seq.OnComplete(() =>
        {
            HideInstant(settingsGroup);
            IsPaused = false;
            Time.timeScale = 1f;
        });
    }

    public void OpenLevels()
    {
        if (levelsPanel == null) levelsPanel = FindAnyObjectByType<UI.LevelsPanel>();
        if (levelsPanel == null) return;
        DOTween.Kill(settingsGroup);
        HideInstant(settingsGroup);
        IsPaused = false;
        Time.timeScale = 1f;
        levelsPanel.Open();
    }

    public void SyncLevels()
    {
        if (_syncInProgress) return;
        if (loader == null) loader = NutsAwayLevelLoader.Instance;
        if (loader == null) return;
        StartCoroutine(SyncLevelsRoutine());
    }

    private IEnumerator SyncLevelsRoutine()
    {
        _syncInProgress = true;
        if (syncButton != null) syncButton.interactable = false;
        if (syncStatusText != null) syncStatusText.text = "Downloading levels...";
        bool success = false;
        string message = "Could not sync. Try again.";
        yield return loader.DownloadAndApplyLevels((ok, result) => { success = ok; message = result; });
        _syncInProgress = false;
        if (syncButton != null) syncButton.interactable = true;
        if (syncStatusText != null) syncStatusText.text = message;
        if (!success) yield break;
        // The network coroutine also runs while the settings menu has timeScale at zero.
        DOTween.Kill(settingsGroup);
        HideInstant(settingsGroup);
        IsPaused = false;
        Time.timeScale = 1f;
        ApplyLevel();
    }

    private void RefreshToggles()
    {
        if (soundImage != null) soundImage.sprite = GameSettings.Sound ? soundOn : soundOff;
        if (musicImage != null) musicImage.sprite = GameSettings.Music ? musicOn : musicOff;
        if (hapticsImage != null) hapticsImage.sprite = GameSettings.Haptics ? hapticsOn : hapticsOff;
    }

    private void Restart()
    {
        DOTween.KillAll();
        IsPaused = false;
        Time.timeScale = 1f;
        if (loader != null) loader.Reload();
    }

    // ------------------------------------------------------------------ auto wiring

    /// <summary>
    /// Fills every empty scene reference by object name, so the UI keeps working after its objects are moved
    /// to another canvas / panel (names from the UI builder: Restart, Pause, Level Bar, Level Text, Settings,
    /// Popup, Sound, Music, Haptics, Resume, Close, Hard Intro, Banner, Back, Title). Sprites are not touched.
    /// </summary>
    public void AutoBind()
    {
        var canvas = GetComponentInParent<Canvas>();
        Transform root = canvas != null ? canvas.rootCanvas.transform : transform;
        if (settingsGroup == null)
        {
            var t = FindByName(root, "Settings", null, true);
            if (t == null) t = FindAnywhere("Settings", "Popup");
            if (t != null) settingsGroup = t.GetComponent<CanvasGroup>();
        }
        Transform settingsT = settingsGroup != null ? settingsGroup.transform : null;
        if (settingsT != null) root = settingsT.GetComponentInParent<Canvas>(true) != null ? settingsT.GetComponentInParent<Canvas>(true).rootCanvas.transform : root;
        if (settingsPopup == null && settingsT != null) settingsPopup = FindByName(settingsT, "Popup", null, true) as RectTransform;
        Transform popupT = settingsPopup != null ? (Transform)settingsPopup : settingsT;

        if (introGroup == null)
        {
            var t = FindByName(root, "Hard Intro", null, true) ?? FindAnywhere("Hard Intro", "Banner");
            if (t != null) introGroup = t.GetComponent<CanvasGroup>();
        }
        Transform introT = introGroup != null ? introGroup.transform : null;
        if (introT != null)
        {
            if (introBanner == null) introBanner = FindByName(introT, "Banner", null, true) as RectTransform;
            if (introBack == null) introBack = FindByName(introT, "Back", null, true)?.GetComponent<Image>();
            if (introTitleRect == null) introTitleRect = FindByName(introT, "Title", null, true) as RectTransform;
            if (introTitle == null && introTitleRect != null) introTitle = introTitleRect.GetComponentInChildren<Image>(true);
        }

        // top bar: the Restart / Pause that are NOT inside the settings popup
        if (restartButton == null) restartButton = ButtonByName(root, "Restart", settingsT);
        if (pauseButton == null) pauseButton = ButtonByName(root, "Pause", settingsT);
        if (restartImage == null) restartImage = ArtOf(restartButton);
        if (pauseImage == null) pauseImage = ArtOf(pauseButton);
        if (levelBar == null) levelBar = FindByName(root, "Level Bar", settingsT, true)?.GetComponent<Image>();
        if (levelText == null && levelBar != null) levelText = levelBar.GetComponentInChildren<TMP_Text>(true);

        if (popupT != null)
        {
            if (closeButton == null) closeButton = ButtonByName(popupT, "Close", null);
            if (resumeButton == null) resumeButton = ButtonByName(popupT, "Resume", null);
            if (restartLevelButton == null) restartLevelButton = ButtonByName(popupT, "Restart", null);
            if (levelsButton == null) levelsButton = ButtonByName(popupT, "Levels", null);
            if (syncButton == null) syncButton = ButtonByName(popupT, "Sync", null);
            if (syncStatusText == null) syncStatusText = FindByName(popupT, "Sync Status", null, true)?.GetComponent<TMP_Text>();
            if (soundButton == null) soundButton = ButtonByName(popupT, "Sound", null);
            if (musicButton == null) musicButton = ButtonByName(popupT, "Music", null);
            if (hapticsButton == null) hapticsButton = ButtonByName(popupT, "Haptics", null);
            if (soundImage == null) soundImage = ArtOf(soundButton);
            if (musicImage == null) musicImage = ArtOf(musicButton);
            if (hapticsImage == null) hapticsImage = ArtOf(hapticsButton);
        }
        if (loader == null) loader = NutsAwayLevelLoader.Instance != null ? NutsAwayLevelLoader.Instance : FindFirstObjectByType<NutsAwayLevelLoader>();
    }

    private static Transform FindAnywhere(string name, string childName)
    {
        foreach (var t in FindObjectsByType<RectTransform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (t.name == name && t.Find(childName) != null) return t;
        return null;
    }

    private static Transform FindByName(Transform root, string name, Transform exclude, bool includeSelf)
    {
        if (root == null) return null;
        if (includeSelf && root.name == name) return root;
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
        {
            if (t == root || t.name != name) continue;
            if (exclude != null && t.IsChildOf(exclude)) continue;
            return t;
        }
        return null;
    }

    private static Button ButtonByName(Transform root, string name, Transform exclude)
    {
        if (root == null) return null;
        foreach (var b in root.GetComponentsInChildren<Button>(true))
        {
            if (exclude != null && b.transform.IsChildOf(exclude)) continue;
            if (b.name == name || (b.transform.parent != null && b.name == "Art" && b.transform.parent.name == name)) return b;
        }
        return null;
    }

    /// <summary>The button art image: the "Art" child (framed buttons) or the button's own image.</summary>
    private static Image ArtOf(Button b)
    {
        if (b == null) return null;
        var art = b.transform.Find("Art");
        if (art != null && art.TryGetComponent(out Image img)) return img;
        return b.targetGraphic as Image ?? b.GetComponent<Image>();
    }

    // ------------------------------------------------------------------ helpers

    private void Hook(Button button, Action action)
    {
        if (button == null) return;
        button.onClick.AddListener(() =>
        {
            var t = button.transform;
            t.DOKill(true);
            t.DOPunchScale(Vector3.one * -0.12f, 0.18f, 6, 0.6f).SetUpdate(true).SetLink(t.gameObject);
            action();
        });
    }

    private static void HideInstant(CanvasGroup group)
    {
        if (group == null) return;
        group.alpha = 0f;
        group.blocksRaycasts = false;
        group.interactable = false;
        group.gameObject.SetActive(false);
    }
}
