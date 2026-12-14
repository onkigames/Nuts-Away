using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace NaughtyAttributes.Editor
{
    // Draws a nested [Serializable] class deriving from NaughtyData with the same grouping and meta
    // attributes NaughtyInspector applies at the top level. The inspector's grouping logic only runs
    // for the inspected object's own properties, so nested classes need their own drawer to get it.
    [CustomPropertyDrawer(typeof(NaughtyData), useForChildren: true)]
    public class NaughtyDataDrawer : PropertyDrawer
    {
        private readonly Dictionary<string, SavedBool> _foldouts = new Dictionary<string, SavedBool>();

        public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
        {
            float height = EditorGUIUtility.singleLineHeight;
            if (property.isExpanded)
            {
                height += EditorGUIUtility.standardVerticalSpacing;
                height += LayoutChildren(property, new Rect(), draw: false);
            }

            return height;
        }

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            // BeginProperty/EndProperty registers this rect with the property so Unity's right-click
            // context menu (Copy/Paste, Revert) and prefab-override bolding work. A hand-drawn Foldout
            // alone loses them; child fields keep their own menus via their inner BeginProperty scopes.
            label = EditorGUI.BeginProperty(position, label, property);

            Rect headerRect = new Rect(position.x, position.y, position.width, EditorGUIUtility.singleLineHeight);
            bool wasExpanded = property.isExpanded;
            property.isExpanded = EditorGUI.Foldout(headerRect, wasExpanded, label, true);

            // Alt+clicking the header expands/collapses every nested foldout, matching Unity's default
            // inspector. The modifier is live on the event that just toggled the foldout.
            if (property.isExpanded != wasExpanded && Event.current.alt)
            {
                SetExpandedRecursive(property, property.isExpanded);
            }

            if (property.isExpanded)
            {
                Rect contentRect = new Rect(
                    position.x,
                    position.y + EditorGUIUtility.singleLineHeight + EditorGUIUtility.standardVerticalSpacing,
                    position.width,
                    position.height);

                using (new EditorGUI.IndentLevelScope())
                {
                    LayoutChildren(property, contentRect, draw: true);
                }
            }

            EditorGUI.EndProperty();
        }

        // Single pass used for both measuring (draw: false) and drawing (draw: true) so the two can
        // never drift out of sync. Returns the total height consumed. Section order mirrors
        // NaughtyInspector.DrawSerializedProperties.
        private float LayoutChildren(SerializedProperty property, Rect rect, bool draw)
        {
            float startY = rect.y;

            List<SerializedProperty> children = GetChildren(property);
            List<PropertyGroupingUtility.FoldGroup> foldGroups = PropertyGroupingUtility.GetFoldGroups(children);
            HashSet<string> foldGroupMembers = PropertyGroupingUtility.GetFoldGroupMembers(foldGroups);

            foreach (var child in PropertyGroupingUtility.GetNonGroupedProperties(children))
            {
                if (foldGroupMembers.Contains(child.propertyPath) || !PropertyUtility.IsVisible(child))
                {
                    continue;
                }

                rect.y = DrawProperty(child, rect, draw);
            }

            foreach (var group in PropertyGroupingUtility.GetBoxGroupedProperties(children))
            {
                List<SerializedProperty> visible = group.Where(PropertyUtility.IsVisible).ToList();
                if (visible.Count == 0)
                {
                    continue;
                }

                rect.y = DrawBoxGroup(group.Key, visible, rect, draw);
            }

            foreach (var group in PropertyGroupingUtility.GetFoldoutProperties(children))
            {
                List<SerializedProperty> visible = group.Where(PropertyUtility.IsVisible).ToList();
                if (visible.Count == 0)
                {
                    continue;
                }

                rect.y = DrawFoldableGroup(property, $"foldout.{group.Key}", group.Key, visible, rect, draw);
            }

            foreach (var group in foldGroups)
            {
                List<SerializedProperty> visible = group.Properties.Where(PropertyUtility.IsVisible).ToList();
                if (visible.Count == 0)
                {
                    continue;
                }

                rect.y = DrawFoldableGroup(property, $"foldgroup.{group.Name}", group.Name, visible, rect, draw);
            }

            return rect.y - startY;
        }

        private static float DrawProperty(SerializedProperty property, Rect rect, bool draw)
        {
            float height = EditorGUI.GetPropertyHeight(property, includeChildren: true);
            if (draw)
            {
                NaughtyEditorGUI.PropertyField(new Rect(rect.x, rect.y, rect.width, height), property, includeChildren: true);
            }

            return rect.y + height + EditorGUIUtility.standardVerticalSpacing;
        }

        private float DrawFoldableGroup(
            SerializedProperty property, string key, string title, List<SerializedProperty> visible, Rect rect, bool draw)
        {
            SavedBool foldout = GetFoldout(property, key);
            if (draw)
            {
                Rect headerRect = new Rect(rect.x, rect.y, rect.width, EditorGUIUtility.singleLineHeight);
                foldout.Value = EditorGUI.Foldout(headerRect, foldout.Value, title, true);
            }

            rect.y += EditorGUIUtility.singleLineHeight + EditorGUIUtility.standardVerticalSpacing;

            if (foldout.Value)
            {
                using (new EditorGUI.IndentLevelScope())
                {
                    foreach (var child in visible)
                    {
                        rect.y = DrawProperty(child, rect, draw);
                    }
                }
            }

            return rect.y;
        }

        private static float DrawBoxGroup(string title, List<SerializedProperty> visible, Rect rect, bool draw)
        {
            float spacing = EditorGUIUtility.standardVerticalSpacing;
            float line = EditorGUIUtility.singleLineHeight;

            if (draw)
            {
                float inner = line + spacing;
                foreach (var child in visible)
                {
                    inner += EditorGUI.GetPropertyHeight(child, includeChildren: true) + spacing;
                }

                GUI.Box(new Rect(rect.x, rect.y, rect.width, inner + spacing), GUIContent.none);
                EditorGUI.LabelField(new Rect(rect.x, rect.y + spacing, rect.width, line), title, EditorStyles.boldLabel);
            }

            rect.y += line + spacing + spacing;

            using (new EditorGUI.IndentLevelScope())
            {
                foreach (var child in visible)
                {
                    rect.y = DrawProperty(child, rect, draw);
                }
            }

            return rect.y + spacing;
        }

        private SavedBool GetFoldout(SerializedProperty property, string key)
        {
            string cacheKey = $"{property.propertyPath}.{key}";
            if (!_foldouts.TryGetValue(cacheKey, out SavedBool foldout))
            {
                EntityId id = property.serializedObject.targetObject.GetEntityId();
                foldout = new SavedBool($"{id}.{cacheKey}", false);
                _foldouts[cacheKey] = foldout;
            }

            return foldout;
        }

        // Walks the whole subtree setting every foldout to `expanded`: standard/nested headers via
        // isExpanded, and NaughtyData group foldouts via the same SavedBools the draw pass reads.
        private void SetExpandedRecursive(SerializedProperty property, bool expanded)
        {
            List<SerializedProperty> children = GetChildren(property);

            foreach (var group in PropertyGroupingUtility.GetFoldoutProperties(children))
            {
                GetFoldout(property, $"foldout.{group.Key}").Value = expanded;
            }

            foreach (var group in PropertyGroupingUtility.GetFoldGroups(children))
            {
                GetFoldout(property, $"foldgroup.{group.Name}").Value = expanded;
            }

            foreach (var child in children)
            {
                if (!child.hasVisibleChildren)
                {
                    continue;
                }

                child.isExpanded = expanded;
                SetExpandedRecursive(child, expanded);
            }
        }

        private static List<SerializedProperty> GetChildren(SerializedProperty property)
        {
            List<SerializedProperty> children = new List<SerializedProperty>();
            SerializedProperty iterator = property.Copy();
            SerializedProperty end = property.GetEndProperty();
            bool enterChildren = true;

            while (iterator.NextVisible(enterChildren) && !SerializedProperty.EqualContents(iterator, end))
            {
                enterChildren = false;
                children.Add(iterator.Copy());
            }

            return children;
        }
    }
}
