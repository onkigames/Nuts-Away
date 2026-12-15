using UnityEngine;

public static class NutsAwayFx
{
    public enum Fx { Complete, HiddenOpen, StandHit, WrongTapHit }

    // Prefab settings control the effect. Instances are removed after five seconds.
    public static GameObject Play(Fx fx, Vector3 position, Transform align = null, Quaternion? rotation = null)
    {
        string name = fx switch
        {
            Fx.Complete => "Complete",
            Fx.HiddenOpen => "Hidden_Open",
            Fx.StandHit => "Stand_Hit",
            Fx.WrongTapHit => "WrongTap_Hit",
            _ => null
        };
        if (name == null) return null;

        var prefab = Resources.Load<GameObject>("NutsAwayFx/" + name);
        if (prefab == null) return null;

        if ((align == null || fx == Fx.WrongTapHit) && Camera.main != null)
            position -= Camera.main.transform.forward * 0.3f;

        Quaternion orientation = rotation.HasValue ? rotation.Value * prefab.transform.localRotation
            : align != null ? align.rotation : prefab.transform.rotation;

        var instance = Object.Instantiate(prefab, position, orientation);
        return instance;
    }
}
