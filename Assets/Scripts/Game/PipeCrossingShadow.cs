using DG.Tweening;
using UnityEngine;
using UnityEngine.Rendering;
using System.Collections.Generic;

public sealed class PipeCrossingShadow : MonoBehaviour
{
    private const float FadeTime = 0.25f;

    private RodGenerator _upper;
    private readonly List<RodGenerator> _lowerPipes = new List<RodGenerator>();
    private bool _fading;

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorId = Shader.PropertyToID("_Color");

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
        if (_fading) return;
        if (_upper != null && !_upper.IsCleared)
            foreach (var lower in _lowerPipes)
                if (lower != null && !lower.IsCleared) return;
        FadeOut();
    }

    /// <summary>The crossing is gone: fade the shadow out instead of popping it off.</summary>
    private void FadeOut()
    {
        _fading = true;
        // detach so the falling pipe doesn't drag the shadow along while it fades
        transform.SetParent(transform.parent != null ? transform.parent.parent : null, true);

        var seq = DOTween.Sequence().SetLink(gameObject);
        foreach (var renderer in GetComponentsInChildren<Renderer>())
        {
            if (renderer is SpriteRenderer sprite)
            {
                seq.Join(sprite.DOFade(0f, FadeTime));
                continue;
            }
            var mat = renderer.sharedMaterial;
            if (mat == null) continue;
            int id = mat.HasProperty(BaseColorId) ? BaseColorId : mat.HasProperty(ColorId) ? ColorId : -1;
            if (id < 0) continue;
            Color start = mat.GetColor(id);
            var block = new MaterialPropertyBlock();
            var r = renderer;
            seq.Join(DOVirtual.Float(start.a, 0f, FadeTime, a =>
            {
                if (r == null) return;
                r.GetPropertyBlock(block);
                block.SetColor(id, new Color(start.r, start.g, start.b, a));
                r.SetPropertyBlock(block);
            }));
        }
        seq.OnComplete(() => Destroy(gameObject));
    }
}
