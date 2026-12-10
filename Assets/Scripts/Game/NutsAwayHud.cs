using System.Text;
using UnityEngine;

/// <summary>
/// Simple prototype HUD (IMGUI): level title + lesson, prev / retry / next, upcoming boxes, win / lose message.
/// Replace with real UI later.
/// </summary>
public class NutsAwayHud : MonoBehaviour
{
    [SerializeField] private NutsAwayLevelLoader loader;
    [Tooltip("Reference screen height the HUD is designed for")]
    [SerializeField] private float referenceHeight = 1920f;

    private GUIStyle _title, _small, _button, _banner;

    private void Awake()
    {
        if (loader == null) loader = GetComponent<NutsAwayLevelLoader>();
    }

    private void OnGUI()
    {
        if (loader == null) return;
        EnsureStyles();

        float scale = Screen.height / referenceHeight;
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
        float w = Screen.width / scale;

        var level = loader.CurrentLevel;
        var game = NutsAwayGame.Instance;

        // top bar
        if (GUI.Button(new Rect(30f, 40f, 140f, 110f), "<", _button)) loader.Previous();
        if (GUI.Button(new Rect(w - 170f, 40f, 140f, 110f), ">", _button)) loader.Next();
        if (level != null)
        {
            GUI.Label(new Rect(180f, 35f, w - 360f, 70f), "Level " + loader.LevelIndex + "  ·  " + level.name, _title);
            GUI.Label(new Rect(180f, 105f, w - 360f, 60f), level.lesson, _small);
        }

        // upcoming boxes
        if (game != null && game.UpcomingBoxes.Count > 0)
        {
            var sb = new StringBuilder("Next: ");
            foreach (var c in game.UpcomingBoxes) sb.Append(c).Append("  ");
            GUI.Label(new Rect(30f, 170f, w - 60f, 50f), sb.ToString(), _small);
        }

        // bottom: retry
        if (GUI.Button(new Rect(w * 0.5f - 160f, Screen.height / scale - 170f, 320f, 120f), "Retry", _button)) loader.Reload();

        // result banner
        if (game != null && game.CurrentState != NutsAwayGame.State.Playing)
        {
            bool won = game.CurrentState == NutsAwayGame.State.Won;
            float h = Screen.height / scale;
            GUI.Box(new Rect(60f, h * 0.38f, w - 120f, 380f), GUIContent.none);
            GUI.Label(new Rect(60f, h * 0.38f + 30f, w - 120f, 120f), won ? "Level complete!" : "No space left!", _banner);
            if (!won && !string.IsNullOrEmpty(game.LoseReason))
                GUI.Label(new Rect(60f, h * 0.38f + 150f, w - 120f, 60f), game.LoseReason, _small);
            if (GUI.Button(new Rect(w * 0.5f - 200f, h * 0.38f + 230f, 400f, 120f), won ? "Next level" : "Retry", _button))
            {
                if (won) loader.Next(); else loader.Reload();
            }
        }
    }

    private void EnsureStyles()
    {
        if (_title != null) return;
        var font = Resources.Load<Font>("Fonts/Mikado-Black");
        _title = new GUIStyle(GUI.skin.label) { fontSize = 52, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        _title.normal.textColor = new Color(0.16f, 0.19f, 0.28f);
        _small = new GUIStyle(GUI.skin.label) { fontSize = 34, alignment = TextAnchor.MiddleCenter, wordWrap = true };
        _small.normal.textColor = new Color(0.35f, 0.3f, 0.45f);
        _button = new GUIStyle(GUI.skin.button) { fontSize = 56, fontStyle = FontStyle.Bold };
        _banner = new GUIStyle(_title) { fontSize = 72 };
        _title.font = _small.font = _button.font = _banner.font = font;
        _banner.normal.textColor = Color.white;
    }
}
