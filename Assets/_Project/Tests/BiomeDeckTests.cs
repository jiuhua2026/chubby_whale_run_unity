using System.Collections.Generic;
using ChubbyWhale.World;
using NUnit.Framework;

namespace ChubbyWhale.Tests
{
    public sealed class BiomeDeckTests
    {
        [Test]
        public void InitialBiome_IsAlwaysClassic()
        {
            for (int seed = -5; seed <= 25; seed++)
            {
                var deck = new BiomeDeck(seed);
                Assert.AreEqual(BiomeIds.Classic, deck.Current);
            }
        }

        [Test]
        public void SameSeed_ProducesIdenticalSequence()
        {
            var deckA = new BiomeDeck(20261205);
            var deckB = new BiomeDeck(20261205);

            Assert.AreEqual(deckA.Current, deckB.Current);
            for (int i = 0; i < 32; i++)
            {
                Assert.AreEqual(deckA.DrawNext(), deckB.DrawNext(), $"Mismatch at draw index {i}");
            }
        }

        [Test]
        public void FirstFourSegments_ContainAllFourBiomes()
        {
            for (int seed = 0; seed < 50; seed++)
            {
                var deck = new BiomeDeck(seed * 7919 + 13);
                var seen = new HashSet<string> { deck.Current };
                for (int i = 0; i < 3; i++)
                {
                    seen.Add(deck.DrawNext());
                }

                Assert.AreEqual(4, seen.Count, $"Seed {seed} did not cover all 4 biomes in first round");
                foreach (string id in BiomeIds.All)
                {
                    Assert.IsTrue(seen.Contains(id), $"Missing biome {id} for seed {seed}");
                }
            }
        }

        [Test]
        public void TwentyFourConsecutiveSegments_HaveNoAdjacentDuplicates()
        {
            for (int seed = 0; seed < 50; seed++)
            {
                var deck = new BiomeDeck(seed * 104729 + 7);
                string prev = deck.Current;

                for (int seg = 1; seg < 24; seg++)
                {
                    string next = deck.DrawNext();
                    Assert.AreNotEqual(prev, next, $"Adjacent repeat '{next}' at segment {seg} for seed {seed}");
                    prev = next;
                }
            }
        }

        [Test]
        public void SubsequentFourSegmentRounds_CoverAllFourBiomes()
        {
            var deck = new BiomeDeck(424242);
            for (int i = 0; i < 3; i++)
            {
                deck.DrawNext();
            }

            for (int round = 1; round <= 5; round++)
            {
                var roundSet = new HashSet<string>();
                for (int i = 0; i < 4; i++)
                {
                    roundSet.Add(deck.DrawNext());
                }

                Assert.AreEqual(4, roundSet.Count, $"Round {round} did not contain all 4 biomes");
            }
        }

        [Test]
        public void ResolveId_HandlesIndicesIdsAndFallbacks()
        {
            Assert.AreEqual(BiomeIds.Classic, BiomeIds.ResolveId("0"));
            Assert.AreEqual(BiomeIds.Bioluminescent, BiomeIds.ResolveId("1"));
            Assert.AreEqual(BiomeIds.Glacial, BiomeIds.ResolveId("2"));
            Assert.AreEqual(BiomeIds.Thermal, BiomeIds.ResolveId("3"));
            Assert.AreEqual(BiomeIds.Thermal, BiomeIds.ResolveId("99"));
            Assert.AreEqual(BiomeIds.Glacial, BiomeIds.ResolveId("  GLACIAL "));
            Assert.AreEqual(BiomeIds.Classic, BiomeIds.ResolveId("unknown_id"));
            Assert.AreEqual(BiomeIds.Classic, BiomeIds.ResolveId(null));
        }

        [Test]
        public void AvoidNext_NeverDrawsExcludedBiomeFirst_AndPreservesFullFirstRound()
        {
            string[] candidates = { BiomeIds.Bioluminescent, BiomeIds.Glacial, BiomeIds.Thermal };
            for (int seed = 0; seed < 50; seed++)
            {
                foreach (string avoided in candidates)
                {
                    var deck = new BiomeDeck(seed * 3571 + 29);
                    deck.AvoidNext(avoided);

                    string first = deck.DrawNext();
                    Assert.AreNotEqual(avoided, first, $"Seed {seed} still drew avoided biome {avoided} first");

                    var seen = new HashSet<string> { BiomeIds.Classic, first, deck.DrawNext(), deck.DrawNext() };
                    Assert.AreEqual(4, seen.Count, $"Seed {seed} lost full biome coverage after AvoidNext({avoided})");
                }
            }
        }
    }
}
