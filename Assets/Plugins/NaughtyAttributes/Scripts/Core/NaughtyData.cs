using System;

namespace NaughtyAttributes
{
    // Inherit a [Serializable] data class from this to make it draw with the full NaughtyAttributes
    // treatment (grouping + meta attributes like ShowIf) when nested inside another type.
    [Serializable]
    public abstract class NaughtyData
    {
    }
}
