using System;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "ColorSO", menuName = "Color/ColorSO")]
public class ColorSO : ScriptableObject
{
    public List<Colors>  colors = new List<Colors>();

    [Range(0f, 1f)]

  
    private Dictionary<ColorType, Colors> _map;

    private Colors Get(ColorType colorType)
    {
        if (_map == null || _map.Count != colors.Count)
        {
            _map = new Dictionary<ColorType, Colors>(colors.Count);
            for (int i = 0; i < colors.Count; i++)
                _map[colors[i]._colorType] = colors[i];
        }
        return _map[colorType];
    }

    public Material GetNutMaterial(ColorType colorType)
    {
        return Get(colorType).nutMaterial;
    }
    

    public Material GetBoxMaterial(ColorType colorType)
    {
        return Get(colorType).boxMaterial;
    }public Material GetBoxPipeMaterial(ColorType colorType)
    {
        return Get(colorType).boxPipeMaterial;
    }
    
   
}
[Serializable]
public class Colors
{
    public ColorType _colorType;
    public Material nutMaterial;
    public Material boxMaterial;
    public Material boxPipeMaterial;
    


}
