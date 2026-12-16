#if UNITY_EDITOR
using UnityEditor;

/// <summary>Tutorial hand images (Resources/Tutorial): sprites with clean alpha edges, no mipmaps.</summary>
public class NutsAwayTutorialImport : AssetPostprocessor
{
    private void OnPreprocessTexture()
    {
        if (!assetPath.Replace('\\', '/').Contains("/Resources/Tutorial/")) return;
        var importer = (TextureImporter)assetImporter;
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
    }
}
#endif
