using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ChubbyWhale.Editor
{
    /// <summary>
    /// Configures audio load type defaults under Assets/_Project/Audio/:
    /// BGM tracks (bgm_*) stream from disk, while SFX clips decompress on load.
    /// </summary>
    public sealed class AudioImportPostprocessor : AssetPostprocessor
    {
        private const string AudioRoot = "Assets/_Project/Audio/";

        private void OnPreprocessAudio()
        {
            if (!assetPath.StartsWith(AudioRoot, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (assetImporter is not AudioImporter importer)
            {
                return;
            }

            string fileName = Path.GetFileName(assetPath);
            bool isBgm = fileName.StartsWith("bgm_", StringComparison.OrdinalIgnoreCase);

            AudioImporterSampleSettings settings = importer.defaultSampleSettings;
            settings.loadType = isBgm
                ? AudioClipLoadType.Streaming
                : AudioClipLoadType.DecompressOnLoad;
            importer.defaultSampleSettings = settings;

            AudioImporterSampleSettings webgl = importer.GetOverrideSampleSettings("WebGL");
            webgl.loadType = isBgm
                ? AudioClipLoadType.CompressedInMemory
                : AudioClipLoadType.DecompressOnLoad;
            webgl.compressionFormat = AudioCompressionFormat.AAC;
            webgl.quality = isBgm ? 0.45f : 0.65f;
            importer.SetOverrideSampleSettings("WebGL", webgl);
        }
    }
}
