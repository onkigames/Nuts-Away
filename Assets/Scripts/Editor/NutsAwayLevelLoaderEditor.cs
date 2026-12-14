#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(NutsAwayLevelLoader))]
public class NutsAwayLevelLoaderEditor : Editor
{
    private const string SizesPath = "Assets/Resources/NutsAwayLevelSizes.asset";
    private int _selected = -1;
    private float _draft = 1f;
    private string _savedMessage;

    public override void OnInspectorGUI()
    {
        var loader = (NutsAwayLevelLoader)target;
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField("Online Level Sync", EditorStyles.boldLabel);
        using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode || NutsAwayEditorLevelSync.IsRunning))
            if (GUILayout.Button("Sync Published Levels (Edit Mode)")) NutsAwayEditorLevelSync.Start(loader);
        EditorGUILayout.HelpBox("Downloads the latest published levels into the assigned JSON file. Included in your next build; Play Mode is not required.", MessageType.Info);
        if (!string.IsNullOrEmpty(NutsAwayEditorLevelSync.Status))
            EditorGUILayout.HelpBox(NutsAwayEditorLevelSync.Status, NutsAwayEditorLevelSync.Failed ? MessageType.Error : MessageType.None);
        if (NutsAwayEditorLevelSync.IsRunning) Repaint();
        EditorGUILayout.EndVertical();
        EditorGUILayout.Space();
        var levels = loader.AuthoredLevels;
        var sizes = AssetDatabase.LoadAssetAtPath<NutsAwayLevelSizes>(SizesPath);
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField("Per-Level Size", EditorStyles.boldLabel);
        if (levels.Count == 0 || sizes == null)
        {
            EditorGUILayout.HelpBox("Level data or NutsAwayLevelSizes asset is missing.", MessageType.Warning);
        }
        else
        {
            if (_selected < 0 || _selected >= levels.Count)
            {
                _selected = 0;
                if (loader.CurrentLevel != null)
                    for (int i = 0; i < levels.Count; i++)
                        if (levels[i].id == loader.CurrentLevel.id) _selected = i;
                ReadSaved(sizes, levels[_selected].id);
            }
            var names = new string[levels.Count];
            for (int i = 0; i < levels.Count; i++) names[i] = "Level " + levels[i].id + " — " + levels[i].name;
            int selected = EditorGUILayout.Popup("Level", _selected, names);
            if (selected != _selected)
            {
                _selected = selected;
                ReadSaved(sizes, levels[_selected].id);
            }
            int layoutId = levels[_selected].id;
            _draft = EditorGUILayout.Slider("Size (%)", _draft * 100f, 10f, 300f) / 100f;
            EditorGUILayout.LabelField("Saved Size", (sizes.GetMultiplier(layoutId) * 100f).ToString("0.#") + "%");
            EditorGUILayout.HelpBox("100% = automatic Fit Area size. Preview restarts the selected level in Play Mode. Save Size persists after leaving Play Mode and is included in builds.", MessageType.Info);
            EditorGUILayout.BeginHorizontal();
            using (new EditorGUI.DisabledScope(!Application.isPlaying))
                if (GUILayout.Button("Preview")) loader.PreviewLevelSize(_selected + 1, _draft);
            if (GUILayout.Button("Save Size"))
            {
                Undo.RecordObject(sizes, "Save level size");
                sizes.SetMultiplier(layoutId, _draft);
                EditorUtility.SetDirty(sizes);
                AssetDatabase.SaveAssetIfDirty(sizes);
                _savedMessage = "Level " + layoutId + " saved: " + (_draft * 100f).ToString("0.#") + "%";
                if (Application.isPlaying && loader.CurrentLevel != null && loader.CurrentLevel.id == layoutId)
                {
                    loader.ClearLevelSizePreview();
                    loader.Load(loader.LevelIndex);
                }
            }
            if (GUILayout.Button("Reset to 100%")) { _draft = 1f; _savedMessage = null; }
            EditorGUILayout.EndHorizontal();
            if (!string.IsNullOrEmpty(_savedMessage)) EditorGUILayout.HelpBox(_savedMessage, MessageType.None);
        }
        EditorGUILayout.EndVertical();
        EditorGUILayout.Space();
        DrawDefaultInspector();
    }

    private void ReadSaved(NutsAwayLevelSizes sizes, int layoutId)
    {
        _draft = sizes.GetMultiplier(layoutId);
        _savedMessage = null;
    }
}
#endif
