using UnityEditor;

namespace NaughtyAttributes.Editor
{
    internal class SavedBool
    {
        private bool _default;
        private string _name;

        // Reads through to EditorPrefs rather than caching, so foldout state stays consistent across
        // the multiple drawer instances that can key onto the same pref (e.g. nested NaughtyData).
        public bool Value
        {
            get
            {
                return EditorPrefs.GetBool(_name, _default);
            }
            set
            {
                if (Value == value)
                {
                    return;
                }

                _default = value;
                EditorPrefs.SetBool(_name, value);
            }
        }

        public SavedBool(string name, bool value)
        {
            _name = name;
            _default = value;
        }
    }
}