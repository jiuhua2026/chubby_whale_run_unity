using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ChubbyWhale.Editor
{
    /// <summary>
    /// Configures audio load type defaults under Assets/_Project/Audio/:
    /// Long BGM tracks stream from disk. The short intro and SFX decompress on load.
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
            bool intro = fileName == "bgm_enrage_intro.wav";
            if (intro) settings.compressionFormat = AudioCompressionFormat.PCM;
            settings.loadType = isBgm && !intro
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
