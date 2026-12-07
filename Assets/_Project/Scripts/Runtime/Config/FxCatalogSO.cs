using System;
using System.Collections.Generic;
using UnityEngine;

namespace ChubbyWhale.Config
{
    [Serializable]
    public sealed class FxSpecEntry
    {
        public string key;
        public Texture2D texture;
        public int frameWidth;
        public int frameHeight;
        public int frameCount;
        public int columns;
        public float fps = 30f;
        public bool loop;
        public Vector2 originPx;
    }

    /// <summary>
    /// Registry of sprite-sheet VFX definitions mirrored from FxCatalog.gd.
    /// </summary>
    [CreateAssetMenu(fileName = "FxCatalog", menuName = "ChubbyWhale/Config/FxCatalog")]
    public sealed class FxCatalogSO : ScriptableObject
    {
        public List<FxSpecEntry> entries = new List<FxSpecEntry>();

        public bool TryGet(string key, out FxSpecEntry entry)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                if (string.Equals(entries[i].key, key, StringComparison.Ordinal))
                {
                    entry = entries[i];
                    return entry.texture != null;
                }
            }

            entry = null;
            return false;
        }
    }
}
