using UnityEngine;
using UnityEngine.Rendering;
using System.Collections.Generic;

public sealed class PipeCrossingShadow : MonoBehaviour
{
    private RodGenerator _upper;
    private readonly List<RodGenerator> _lowerPipes = new List<RodGenerator>();

    public void Initialize(RodGenerator upper, RodGenerator lower)
    {
        _upper = upper;
        AddLowerPipe(lower);
        foreach (var renderer in GetComponentsInChildren<Renderer>())
        {
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }
    }

    public void AddLowerPipe(RodGenerator lower)
    {
        if (!_lowerPipes.Contains(lower)) _lowerPipes.Add(lower);
    }

    private void LateUpdate()
    {
        if (_upper != null && !_upper.IsCleared)
            foreach (var lower in _lowerPipes)
                if (lower != null && !lower.IsCleared) return;
        gameObject.SetActive(false);
        Destroy(gameObject);
    }
}
