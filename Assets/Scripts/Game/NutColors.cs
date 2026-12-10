using System.Collections.Generic;
using UnityEngine;

/// <summary>ColorType -> display color, applied with a MaterialPropertyBlock (no material copies).</summary>
public static class NutColors
{
    public static readonly Color Hidden = new Color(0.32f, 0.32f, 0.36f);

    private static readonly Dictionary<ColorType, Color> Table = new Dictionary<ColorType, Color>
    {
        { ColorType.Black, new Color(0.12f, 0.12f, 0.14f) },
        { ColorType.Blue, new Color(0.13f, 0.42f, 0.95f) },
        { ColorType.Brown, new Color(0.5f, 0.3f, 0.15f) },
        { ColorType.DarkGreen, new Color(0.08f, 0.42f, 0.2f) },
        { ColorType.Green, Hex(0x79,0xbd,0x25) },
        { ColorType.LightBlue, Hex(0x0b,0xba,0xd1) },
        { ColorType.MachaGreen, new Color(0.6f, 0.75f, 0.35f) },
        { ColorType.Magenta, new Color(0.9f, 0.15f, 0.75f) },
        { ColorType.Orange, Hex(0xff,0xac,0x25) },
        { ColorType.Pink, Hex(0xe9,0x4a,0x83) },
        { ColorType.Purple, Hex(0x95,0x62,0xd9) },
        { ColorType.Red, Hex(0xed,0x57,0x50) },
        { ColorType.White, new Color(0.95f, 0.95f, 0.95f) },
        { ColorType.Yellow, new Color(1f, 0.82f, 0.1f) },
        { ColorType.Iris, new Color(0.36f, 0.31f, 0.85f) },
        { ColorType.Indigo, new Color(0.25f, 0.15f, 0.55f) },
        { ColorType.Gray, new Color(0.55f, 0.55f, 0.58f) },
        { ColorType.CoffeeBrown, new Color(0.38f, 0.25f, 0.18f) },
    };

    private static MaterialPropertyBlock _mpb;

    private static Color Hex(int r, int g, int b)
    {
        return new Color32((byte)r, (byte)g, (byte)b, 255);
    }

    public static Color Get(ColorType type)
    {
        return Table.TryGetValue(type, out var c) ? c : Color.white;
    }

    public static void Apply(Renderer[] renderers, Color color)
    {
        if (renderers == null) return;
        if (_mpb == null) _mpb = new MaterialPropertyBlock();
        foreach (var r in renderers)
        {
            if (r == null) continue;
            r.GetPropertyBlock(_mpb);
            _mpb.SetColor("_BaseColor", color);
            _mpb.SetColor("_Color", color);
            r.SetPropertyBlock(_mpb);
        }
    }
}
