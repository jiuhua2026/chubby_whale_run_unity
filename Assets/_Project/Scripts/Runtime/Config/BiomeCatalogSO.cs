using System;
using System.Collections.Generic;
using ChubbyWhale.World;
using UnityEngine;

namespace ChubbyWhale.Config
{
    /// <summary>
    /// Master biome registry holding all 4 biomes and creating deterministic BiomeDeck shufflers.
    /// </summary>
    [CreateAssetMenu(fileName = "BiomeCatalog", menuName = "ChubbyWhale/Config/BiomeCatalog")]
    public sealed class BiomeCatalogSO : ScriptableObject
    {
        public int zoneSpanMeters = BiomeIds.ZoneSpanMeters;
        public int zoneSpanCols = BiomeIds.ZoneSpanCols;
        public string classicId = BiomeIds.Classic;
        public List<BiomeConfigSO> biomes = new List<BiomeConfigSO>(4);

        public BiomeConfigSO GetBiome(string biomeId)
        {
            string resolved = ResolveId(biomeId);
            for (int i = 0; i < biomes.Count; i++)
            {
                if (biomes[i] != null && biomes[i].id == resolved)
                {
                    return biomes[i];
                }
            }

            return biomes.Count > 0 ? biomes[0] : null;
        }

        public string ResolveId(string spec)
        {
            if (string.IsNullOrWhiteSpace(spec))
            {
                return classicId;
            }

            string trimmed = spec.Trim().ToLowerInvariant();
            if (int.TryParse(trimmed, out int index) && biomes.Count > 0)
            {
                int clamped = Mathf.Clamp(index, 0, biomes.Count - 1);
                return biomes[clamped] != null ? biomes[clamped].id : classicId;
            }

            for (int i = 0; i < biomes.Count; i++)
            {
                if (biomes[i] != null && string.Equals(biomes[i].id, trimmed, StringComparison.OrdinalIgnoreCase))
                {
                    return biomes[i].id;
                }
            }

            return BiomeIds.ResolveId(spec);
        }

        public BiomeDeck CreateDeck(int seed)
        {
            var ids = new List<string>(biomes.Count);
            for (int i = 0; i < biomes.Count; i++)
            {
                if (biomes[i] != null && !string.IsNullOrEmpty(biomes[i].id))
                {
                    ids.Add(biomes[i].id);
                }
            }

            return new BiomeDeck(seed, ids.Count > 0 ? ids : BiomeIds.All);
        }
    }
}
