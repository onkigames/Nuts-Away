using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace UI
{
    // Adapted from Bouncy Breaker's LevelCellUI and its Level Cell prefab.
    public class LevelCellUI : MonoBehaviour
    {
        [SerializeField] private TextMeshProUGUI LevelText;
        private int _level;
        private LevelsPanel _panel;

        public void Setup(int level, LevelsPanel panel, bool selected)
        {
            _level = level;
            _panel = panel;
            LevelText.text = level.ToString();
            var image = GetComponent<Image>();
            if (image != null) image.color = selected ? new Color(0.55f, 0.9f, 1f) : Color.white;
        }

        public void OnClick()
        {
            if (_panel != null) _panel.SelectLevel(_level);
        }
    }
}
