using UnityEngine;

/// <summary>
/// Where a nut sits on a slot's post (the threaded pipe of the slot model). Forward = post axis (base -> tip).
/// Nuts fly to the tip and screw down to this point. Made at runtime by NutsAwayGame.
/// </summary>
public class NutSlotPoint : MonoBehaviour
{
    [Tooltip("World distance from this point to just past the post tip (where the nut starts screwing on)")]
    public float screwLength = 0.5f;
    [Tooltip("World radius of the post, used to size the nut like on the pipes")]
    public float postRadius;
}
