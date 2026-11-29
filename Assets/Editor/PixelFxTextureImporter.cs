using UnityEditor;
using UnityEngine;

// Keeps PixelFX sprite sheets crisp (point filtering, no compression, no mipmaps)
// and imports UI icons from Resources/UI without compression artefacts.
public sealed class PixelFxTextureImporter : AssetPostprocessor
{
    private void OnPreprocessTexture()
    {
        string path = assetPath.Replace('\\', '/');
        var importer = (TextureImporter)assetImporter;
        if (path.StartsWith("Assets/Resources/UI/"))
        {
            importer.textureType = TextureImporterType.Default;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.filterMode = path.Contains("/Pixel/") ? FilterMode.Point : FilterMode.Bilinear;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            return;
        }
        if (!path.StartsWith("Assets/Resources/Effects/")) return;
        importer.textureType = TextureImporterType.Default;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.filterMode = FilterMode.Point;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.npotScale = TextureImporterNPOTScale.None;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
    }
}
