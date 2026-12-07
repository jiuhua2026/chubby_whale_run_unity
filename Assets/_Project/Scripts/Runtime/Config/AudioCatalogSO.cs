using System;
using System.Collections.Generic;
using UnityEngine;

namespace ChubbyWhale.Config
{
    [Serializable]
    public struct SfxEntry
    {
        public string key;
        public AudioClip clip;
    }

    [Serializable]
    public struct BgmEntry
    {
        public string key;
        public AudioClip clip;
        [Tooltip("Reference gain in dB from AudioManager.gd")]
        public float baseDb;
    }

    /// <summary>
    /// Audio clip registry mapping Godot SFX/BGM string keys to imported Unity AudioClips.
    /// </summary>
    [CreateAssetMenu(fileName = "AudioCatalog", menuName = "ChubbyWhale/Config/AudioCatalog")]
    public sealed class AudioCatalogSO : ScriptableObject
    {
        public List<SfxEntry> sfxEntries = new List<SfxEntry>();
        public List<BgmEntry> bgmEntries = new List<BgmEntry>();

        public bool TryGetSfx(string key, out AudioClip clip)
        {
            for (int i = 0; i < sfxEntries.Count; i++)
            {
                if (string.Equals(sfxEntries[i].key, key, StringComparison.Ordinal))
                {
                    clip = sfxEntries[i].clip;
                    return clip != null;
                }
            }

            clip = null;
            return false;
        }

        public bool TryGetBgm(string key, out BgmEntry entry)
        {
            for (int i = 0; i < bgmEntries.Count; i++)
            {
                if (string.Equals(bgmEntries[i].key, key, StringComparison.Ordinal))
                {
                    entry = bgmEntries[i];
                    return entry.clip != null;
                }
            }

            entry = default;
            return false;
        }
    }
}
