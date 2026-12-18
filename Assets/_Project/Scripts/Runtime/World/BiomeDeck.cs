using System;
using System.Collections.Generic;

namespace ChubbyWhale.World
{
    /// <summary>
    /// Canonical biome identifiers and deterministic bag-shuffle deck matching Godot's BiomeCatalog.Deck.
    /// Segment 0 (0 ~ 550m) is fixed to "classic"; subsequent rounds shuffle without back-to-back repeats.
    /// </summary>
    public static class BiomeIds
    {
        public const int ZoneSpanMeters = 550;
        public const int ZoneSpanCols = 550;

        public const string Classic = "classic";
        public const string Bioluminescent = "bioluminescent";
        public const string Glacial = "glacial";
        public const string Thermal = "thermal";

        public static readonly string[] All =
        {
            Classic,
            Bioluminescent,
            Glacial,
            Thermal
        };

        /// <summary>
        /// Resolves a CLI/config specifier (numeric index or id string) to a canonical biome id.
        /// </summary>
        public static string ResolveId(string spec)
        {
            if (string.IsNullOrWhiteSpace(spec))
            {
                return Classic;
            }

            string trimmed = spec.Trim().ToLowerInvariant();
            if (int.TryParse(trimmed, out int index))
            {
                int clamped = Math.Clamp(index, 0, All.Length - 1);
                return All[clamped];
            }

            for (int i = 0; i < All.Length; i++)
            {
                if (All[i] == trimmed)
                {
                    return All[i];
                }
            }

            return Classic;
        }
    }

    /// <summary>
    /// Deterministic bag-shuffling biome selector.
    /// Guarantees:
    /// 1. Starts on "classic".
    /// 2. First 4 segments (initial classic + first 3 draws) cover all 4 biomes once.
    /// 3. Every subsequent 4-segment bag contains all 4 biomes, with boundary swap to prevent consecutive repeats.
    /// </summary>
    public sealed class BiomeDeck
    {
        private const int SeedSalt = 0x5A17B10E;

        private readonly Random _rng;
        private readonly List<string> _bag = new List<string>(4);
        private readonly IReadOnlyList<string> _orderedIds;

        public string Current { get; private set; }

        public BiomeDeck(int seed, IReadOnlyList<string> orderedBiomeIds = null)
        {
            _orderedIds = (orderedBiomeIds != null && orderedBiomeIds.Count > 0)
                ? orderedBiomeIds
                : BiomeIds.All;
            _rng = new Random(unchecked(seed ^ SeedSalt));
            Current = BiomeIds.Classic;
            RefillBag(includeClassic: false);
        }

        public string DrawNext()
        {
            if (_bag.Count == 0)
            {
                RefillBag(includeClassic: true);
            }

            string next = _bag[0];
            _bag.RemoveAt(0);
            Current = next;
            return Current;
        }

        public void AvoidNext(string biomeId)
        {
            if (string.IsNullOrEmpty(biomeId) || _bag.Count <= 1 || _bag[0] != biomeId)
            {
                return;
            }

            int swapIdx = _rng.Next(1, _bag.Count);
            (_bag[0], _bag[swapIdx]) = (_bag[swapIdx], _bag[0]);
        }

        private void RefillBag(bool includeClassic)
        {
            _bag.Clear();
            for (int i = 0; i < _orderedIds.Count; i++)
            {
                string id = _orderedIds[i];
                if (!includeClassic && id == BiomeIds.Classic)
                {
                    continue;
                }
                _bag.Add(id);
            }

            for (int i = _bag.Count - 1; i > 0; i--)
            {
                int j = _rng.Next(0, i + 1);
                (_bag[i], _bag[j]) = (_bag[j], _bag[i]);
            }

            if (_bag.Count > 1 && _bag[0] == Current)
            {
                int lastIdx = _bag.Count - 1;
                (_bag[0], _bag[lastIdx]) = (_bag[lastIdx], _bag[0]);
            }
        }
    }
}
