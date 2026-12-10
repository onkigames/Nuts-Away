using UnityEngine;
using UnityEngine.UI;

namespace UI
{
    // Bouncy Breaker's lazy-built level grid, using Nuts Away's loader and pause state.
    public class LevelsPanel : MonoBehaviour
    {
        [SerializeField] private CanvasGroup Panel;
        [SerializeField] private LevelCellUI LevelCell;
        [SerializeField] private Transform LevelsParent;
        [SerializeField] private ScrollRect scrollView;
        [SerializeField] private NutsAwayLevelLoader loader;
        private bool _built;
        private float _previousTimeScale = 1f;
        public bool IsOpened { get; private set; }

        private void Awake() => SetVisible(false);

        public void Open()
        {
            if (IsOpened) return;
            if (loader == null) loader = NutsAwayLevelLoader.Instance;
            if (loader == null || loader.LevelCount == 0 || LevelCell == null || LevelsParent == null) return;
            if (!_built)
            {
                for (int i = 0; i < loader.LevelCount; i++) Instantiate(LevelCell, LevelsParent);
                _built = true;
            }
            int selected = loader.CurrentLevel != null ? loader.CurrentLevel.id : Data.Level;
            for (int i = 0; i < LevelsParent.childCount; i++)
                LevelsParent.GetChild(i).GetComponent<LevelCellUI>().Setup(i + 1, this, i + 1 == selected);
            _previousTimeScale = Time.timeScale;
            Time.timeScale = 0f;
            IsOpened = true;
            SetVisible(true);
            Canvas.ForceUpdateCanvases();
            if (scrollView != null) scrollView.verticalNormalizedPosition = 1f;
        }

        public void Close()
        {
            if (!IsOpened) return;
            IsOpened = false;
            SetVisible(false);
            Time.timeScale = _previousTimeScale;
        }

        public void SelectLevel(int level)
        {
            Close();
            loader.SelectLevel(level);
        }

        public void Restart()
        {
            Close();
            if (loader != null) loader.Reload();
        }

        private void SetVisible(bool visible)
        {
            if (Panel == null) return;
            Panel.alpha = visible ? 1f : 0f;
            Panel.interactable = visible;
            Panel.blocksRaycasts = visible;
        }

        private void Update()
        {
            if (IsOpened && Input.GetKeyDown(KeyCode.Escape)) Close();
        }

        private void OnDisable() => Close();
    }
}
