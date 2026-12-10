using System;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(menuName = "Nuts Away/Level Sizes")]
public class NutsAwayLevelSizes : ScriptableObject
{
    public const string ResourceName = "NutsAwayLevelSizes";

    [Serializable]
    private class Entry
    {
        public int level;
        public float multiplier = 1f;
    }

    [SerializeField] private List<Entry> levels = new List<Entry>();

    public float GetMultiplier(int layoutId)
    {
        foreach (var entry in levels)
            if (entry != null && entry.level == layoutId) return ValidMultiplier(entry.multiplier);
        return 1f;
    }

    public void SetMultiplier(int layoutId, float multiplier)
    {
        if (layoutId < 1) return;
        multiplier = ValidMultiplier(multiplier);
        foreach (var entry in levels)
            if (entry != null && entry.level == layoutId) { entry.multiplier = multiplier; return; }
        levels.Add(new Entry { level = layoutId, multiplier = multiplier });
    }

    public static float ValidMultiplier(float value)
        => float.IsNaN(value) || float.IsInfinity(value) ? 1f : Mathf.Max(0.1f, value);
}
