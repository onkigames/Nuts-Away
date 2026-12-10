using UnityEngine;

// Bake edilen Circle Light teksturasyny obýekte berýär.
// Bu komponenti CircleLightController "Bake" düwmesi özi goşýar, elde goşmak gerek däl.
[ExecuteAlways]
public class CircleLightBaked : MonoBehaviour
{
    public Texture2D bakedMap;
    [Tooltip("0 = UV0, 1 = UV2 (Lightmap UV)")]
    public int uvChannel = 1;
    [Tooltip("Specular we Rim hem bake edildimi (onda realtime specular goşulmaýar)")]
    public bool includesSpecular = false;

    static readonly int BakedMapId = Shader.PropertyToID("_CircleLightBakedMap");
    static readonly int UseBakedId = Shader.PropertyToID("_CircleLightUseBaked");
    static readonly int BakedUVId = Shader.PropertyToID("_CircleLightBakedUV");
    static readonly int HasSpecId = Shader.PropertyToID("_CircleLightBakedHasSpec");

    MaterialPropertyBlock _mpb;

    void OnEnable() { Apply(); }
    void OnValidate() { Apply(); }
    void OnDisable() { Clear(); }

    public void Apply()
    {
        var r = GetComponent<Renderer>();
        if (r == null) return;
        if (bakedMap == null) { Clear(); return; }

        if (_mpb == null) _mpb = new MaterialPropertyBlock();
        r.GetPropertyBlock(_mpb);
        _mpb.SetTexture(BakedMapId, bakedMap);
        _mpb.SetFloat(UseBakedId, 1f);
        _mpb.SetFloat(BakedUVId, uvChannel);
        _mpb.SetFloat(HasSpecId, includesSpecular ? 1f : 0f);
        r.SetPropertyBlock(_mpb);

        // Circle Light pass must stay active for the baked map to be visible
        foreach (var m in r.sharedMaterials)
            if (m != null && m.shader != null && m.shader.name.Contains("Circle Light"))
                m.EnableKeyword("TCP2_CIRCLE_LIGHT");
    }

    public void Clear()
    {
        var r = GetComponent<Renderer>();
        if (r == null) return;
        if (_mpb == null) _mpb = new MaterialPropertyBlock();
        r.GetPropertyBlock(_mpb);
        _mpb.SetFloat(UseBakedId, 0f);
        r.SetPropertyBlock(_mpb);
    }
}
