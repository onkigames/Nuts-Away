using System.Collections.Generic;
using System.Linq;
using UnityEditor;

namespace NaughtyAttributes.Editor
{
    // Buckets serialized properties into the same groups NaughtyInspector draws. Shared by the
    // inspector (top-level properties) and NaughtyDataDrawer (nested serializable classes).
    public static class PropertyGroupingUtility
    {
        public class FoldGroup
        {
            public string Name { get; }
            public List<SerializedProperty> Properties { get; } = new List<SerializedProperty>();

            public FoldGroup(string name)
            {
                Name = name;
            }
        }

        public static IEnumerable<SerializedProperty> GetNonGroupedProperties(IEnumerable<SerializedProperty> properties)
        {
            return properties.Where(p => PropertyUtility.GetAttribute<IGroupAttribute>(p) == null);
        }

        public static IEnumerable<IGrouping<string, SerializedProperty>> GetBoxGroupedProperties(IEnumerable<SerializedProperty> properties)
        {
            return properties
                .Where(p => PropertyUtility.GetAttribute<BoxGroupAttribute>(p) != null)
                .GroupBy(p => PropertyUtility.GetAttribute<BoxGroupAttribute>(p).Name);
        }

        public static IEnumerable<IGrouping<string, SerializedProperty>> GetFoldoutProperties(IEnumerable<SerializedProperty> properties)
        {
            return properties
                .Where(p => PropertyUtility.GetAttribute<FoldoutAttribute>(p) != null)
                .GroupBy(p => PropertyUtility.GetAttribute<FoldoutAttribute>(p).Name);
        }

        // FoldGroup uses start/end markers instead of per-field tagging, so it depends on declaration
        // order: [FoldGroup] opens a group, everything after joins it, [EndFoldGroup] closes it.
        public static List<FoldGroup> GetFoldGroups(IEnumerable<SerializedProperty> properties)
        {
            List<FoldGroup> groups = new List<FoldGroup>();
            Dictionary<string, FoldGroup> byName = new Dictionary<string, FoldGroup>();
            string currentName = null;

            foreach (var property in properties)
            {
                var begin = PropertyUtility.GetAttribute<FoldGroupAttribute>(property);
                if (begin != null)
                {
                    currentName = begin.Name;
                }

                if (currentName != null)
                {
                    if (!byName.TryGetValue(currentName, out FoldGroup group))
                    {
                        group = new FoldGroup(currentName);
                        byName[currentName] = group;
                        groups.Add(group);
                    }

                    group.Properties.Add(property);
                }

                if (PropertyUtility.GetAttribute<EndFoldGroupAttribute>(property) != null)
                {
                    currentName = null;
                }
            }

            return groups;
        }

        // FoldGroup members (except the first) carry no group attribute, so callers need this to
        // exclude them from the non-grouped pass and avoid drawing them twice.
        public static HashSet<string> GetFoldGroupMembers(IEnumerable<FoldGroup> foldGroups)
        {
            HashSet<string> members = new HashSet<string>();
            foreach (var group in foldGroups)
            {
                foreach (var property in group.Properties)
                {
                    members.Add(property.propertyPath);
                }
            }

            return members;
        }
    }
}
