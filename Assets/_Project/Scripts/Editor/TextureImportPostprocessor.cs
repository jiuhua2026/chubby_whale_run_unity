using System;
using UnityEditor;
using UnityEngine;

namespace ChubbyWhale.Editor
{
    /// <summary>
    /// Enforces pixel-art import defaults (PPU=64, Point filtering, no mipmaps, uncompressed)
    /// for all textures under Assets/_Project/Art/.
    /// </summary>
    public sealed class TextureImportPostprocessor : AssetPostprocessor
    {
        private const string ArtRoot = "Assets/_Project/Art/";
        private const float TargetPixelsPerUnit = 64f;

        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(ArtRoot, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (assetImporter is not TextureImporter importer)
            {
                return;
            }

            importer.textureType = TextureImporterType.Sprite;
            if (importer.spriteImportMode != SpriteImportMode.Multiple)
            {
                importer.spriteImportMode = SpriteImportMode.Single;
            }

            importer.spritePixelsPerUnit = TargetPixelsPerUnit;
            bool softLinear = assetPath.EndsWith("/fx/dust.png", StringComparison.OrdinalIgnoreCase)
                || assetPath.EndsWith("/fx/bubble.png", StringComparison.OrdinalIgnoreCase)
                || assetPath.EndsWith("/intro/intro_horizon_bg.png", StringComparison.OrdinalIgnoreCase)
                || assetPath.EndsWith("/intro/fg_kelp_strip.png", StringComparison.OrdinalIgnoreCase)
                || assetPath.EndsWith("/intro/title_splash_2x.png", StringComparison.OrdinalIgnoreCase);
            importer.filterMode = softLinear ? FilterMode.Bilinear : FilterMode.Point;
            if (assetPath.EndsWith("/intro/intro_horizon_bg.png", StringComparison.OrdinalIgnoreCase)
                || assetPath.EndsWith("/intro/fg_kelp_strip.png", StringComparison.OrdinalIgnoreCase))
            {
                importer.wrapModeU = TextureWrapMode.Repeat;
                importer.wrapModeV = TextureWrapMode.Clamp;
            }
            importer.mipmapEnabled = false;
            importer.maxTextureSize = 4096;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.npotScale = TextureImporterNPOTScale.None;
        }
    }
}
