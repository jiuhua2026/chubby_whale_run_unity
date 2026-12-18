using System.Collections.Generic;
using ChubbyWhale.Config;
using ChubbyWhale.World;
using NUnit.Framework;
using UnityEngine;

namespace ChubbyWhale.Tests
{
    public sealed class TerrainSolvabilityTests
    {
        private GameConfigSO _gameConfig;
        private DifficultyConfigSO _diffConfig;

        [SetUp]
        public void SetUp()
        {
            _gameConfig = ScriptableObject.CreateInstance<GameConfigSO>();
            _diffConfig = ScriptableObject.CreateInstance<DifficultyConfigSO>();
        }

        [TearDown]
        public void TearDown()
        {
            if (_gameConfig != null) Object.DestroyImmediate(_gameConfig);
            if (_diffConfig != null) Object.DestroyImmediate(_diffConfig);
        }

        [TestCase(SpecialKind.Ice)]
        [TestCase(SpecialKind.Volcano)]
        public void BoardFootprint_SupportsNormalAndDashApproach(SpecialKind kind)
        {
            Assert.IsTrue(SolvabilityChecker.SpecialFits(kind, _gameConfig));
            _gameConfig.standWidth = 3f / 64;
            Assert.IsFalse(SolvabilityChecker.SpecialFits(kind, _gameConfig));
        }

        [Test]
        public void ShipAndBubble_KeepTwoRoutesAndSlideClearance()
        {
            Assert.IsTrue(SolvabilityChecker.SpecialFits(SpecialKind.Ship, _gameConfig));
            Assert.IsTrue(SolvabilityChecker.SpecialFits(SpecialKind.Bubble, _gameConfig));
            _gameConfig.slideHeightRatio = 1;
            Assert.IsFalse(SolvabilityChecker.SpecialFits(SpecialKind.Ship, _gameConfig));
            Assert.IsTrue(SolvabilityChecker.SpecialFits(SpecialKind.Bubble, _gameConfig));
        }

        [Test]
        public void Volcano_RequiresEnoughSpeedToReachLipBeforeOverflow()
        {
            Assert.IsTrue(SolvabilityChecker.SpecialFits(SpecialKind.Volcano, _gameConfig));
            _gameConfig.runSpeedStart = 3f;
            Assert.IsFalse(SolvabilityChecker.SpecialFits(SpecialKind.Volcano, _gameConfig));
        }

        [Test]
        public void HundredSeeds_Generate2300Meters_AllChunksStrictlySolvable()
        {
            for (int seed = 1; seed <= 100; seed++)
            {
                var planner = new TerrainSequencePlanner(_gameConfig, _diffConfig, seed * 997 + 17);
                List<PlannedTerrainChunk> chunks = planner.Reset();

                int[] prevTailH = System.Array.Empty<int>();
                int[] prevTailB = System.Array.Empty<int>();

                void VerifyList(List<PlannedTerrainChunk> batch, float evalDistanceUnits)
                {
                    foreach (PlannedTerrainChunk ch in batch)
                    {
                        float speed = _diffConfig.GetPlayerTargetSpeed(_gameConfig, evalDistanceUnits);
                        int[] mergedH = new int[prevTailH.Length + ch.Heights.Length];
                        int[] mergedB = new int[prevTailB.Length + ch.Hazards.Length];
                        System.Array.Copy(prevTailH, 0, mergedH, 0, prevTailH.Length);
                        System.Array.Copy(ch.Heights, 0, mergedH, prevTailH.Length, ch.Heights.Length);
                        System.Array.Copy(prevTailB, 0, mergedB, 0, prevTailB.Length);
                        System.Array.Copy(ch.Hazards, 0, mergedB, prevTailB.Length, ch.Hazards.Length);

                        SolvabilityResult res = SolvabilityChecker.Validate(
                            mergedH, mergedB, _gameConfig, _diffConfig, speed, prevTailH.Length, ch.Broken);

                        Assert.IsTrue(res.Ok, $"Seed {seed} chunk {ch.Name}@{ch.StartCol} errors: {string.Join("; ", res.Errors)}");
                        Assert.AreEqual(0, res.Warnings.Count, $"Seed {seed} chunk {ch.Name}@{ch.StartCol} warnings: {string.Join("; ", res.Warnings)}");

                        int keep = Mathf.Min(8, ch.Heights.Length);
                        prevTailH = new int[keep];
                        prevTailB = new int[keep];
                        System.Array.Copy(ch.Heights, ch.Heights.Length - keep, prevTailH, 0, keep);
                        System.Array.Copy(ch.Hazards, ch.Hazards.Length - keep, prevTailB, 0, keep);
                    }
                }

                VerifyList(chunks, 0f);

                for (float x = 0f; x <= 2300f; x += 24f)
                {
                    List<PlannedTerrainChunk> more = planner.StepGenerateAhead(x, x, allowBiomeSwitch: true);
                    VerifyList(more, x);
                }

                Assert.GreaterOrEqual(planner.NextCol, 2300, $"Seed {seed} did not advance past 2300m");
            }
        }

        [Test]
        public void Planner_SwitchesAllFourBiomesAndRespectsBossLock()
        {
            var planner = new TerrainSequencePlanner(_gameConfig, _diffConfig, 20261205);
            var seenBiomes = new HashSet<string>();

            foreach (var ch in planner.Reset()) seenBiomes.Add(ch.BiomeId);

            // Lock biome switch while crossing 550m
            for (float x = 0f; x <= 700f; x += 20f)
            {
                var batch = planner.StepGenerateAhead(x, x, allowBiomeSwitch: false);
                foreach (var ch in batch)
                {
                    Assert.AreEqual(BiomeIds.Classic, ch.BiomeId, "Biome switched despite allowBiomeSwitch=false");
                }
            }

            // Unlock and continue past 2200m: should immediately switch and cover all 4 biomes
            for (float x = 700f; x <= 2400f; x += 20f)
            {
                var batch = planner.StepGenerateAhead(x, x, allowBiomeSwitch: true);
                foreach (var ch in batch) seenBiomes.Add(ch.BiomeId);
            }

            Assert.AreEqual(4, seenBiomes.Count, "Did not encounter all 4 biomes across 2400m");
        }

        [Test]
        public void SpecialArt_IsBoundToAllFourBiomes()
        {
            var catalog = UnityEditor.AssetDatabase.LoadAssetAtPath<BiomeCatalogSO>("Assets/_Project/Configs/BiomeCatalog.asset");
            var art = new Dictionary<string,string[]>
            {
                { BiomeIds.Classic, new[] { "ship" } },
                { BiomeIds.Bioluminescent, new[] { "bubble" } },
                { BiomeIds.Glacial, new[] { "ice" } },
                { BiomeIds.Thermal, new[] { "chainBridge", "bank", "summit", "lava", "spill", "bed",
                    "steam0", "steam1", "steam2", "steam3", "steam4", "steam5", "steam6", "steam7" } }
            };
            foreach (var pair in art)
            {
                var biome = catalog.GetBiome(pair.Key);
                foreach (string key in pair.Value)
                {
                    var sprite = biome.SpecialSprite(key);
                    Assert.NotNull(sprite, $"{pair.Key}/{key}");
                    Assert.AreEqual(64f, sprite.pixelsPerUnit, key);
                    Assert.AreEqual(FilterMode.Point, sprite.texture.filterMode, key);
                    Assert.AreEqual(1, sprite.texture.mipmapCount, key);
                }
            }
            Assert.NotNull(catalog.GetBiome(BiomeIds.Thermal).overHazardExts[3]);
        }

        [Test]
        public void SpecialRolls_RespectBoundariesAndPity()
        {
            Assert.AreEqual(1, SpecialLayout.Count(BiomeIds.Classic, .749, 0));
            Assert.AreEqual(0, SpecialLayout.Count(BiomeIds.Classic, .75, 0));
            foreach (var id in new[] { BiomeIds.Bioluminescent, BiomeIds.Glacial })
            {
                Assert.AreEqual(2, SpecialLayout.Count(id, .499, 0));
                Assert.AreEqual(1, SpecialLayout.Count(id, .5, 0));
            }
            Assert.AreEqual(0, SpecialLayout.Count(BiomeIds.Thermal, .5, 1));
            Assert.AreEqual(1, SpecialLayout.Count(BiomeIds.Thermal, .99, 2));
            Assert.AreEqual(1, SpecialLayout.Count(BiomeIds.Thermal, .49, 0));
        }

        [Test]
        public void SpecialPlanning_PreservesQuotaSpacingLocksAndElevation()
        {
            for (int seed = 1; seed <= 32; seed++)
            {
                var plan = new TerrainSequencePlanner(_gameConfig, _diffConfig, seed)
                    { EnableSpecials = true, Misses = () => 2 };
                var first = plan.Reset();
                Assert.AreEqual("safe_start", first[0].Name);
                string zone = BiomeIds.Classic;
                int count = 0, last = -160, volcanoes = 0;
                for (int x = 0; x < 5500; x += 5)
                {
                    bool allowBiomeSwitch = x % 185 < 115;
                    foreach (var chunk in plan.StepGenerateAhead(x, x, allowBiomeSwitch))
                    {
                        if (zone != chunk.BiomeId)
                        {
                            Assert.IsTrue(allowBiomeSwitch, $"Biome changed under lock: seed={seed}, x={x}, {zone} -> {chunk.BiomeId}");
                            Assert.That(count, Is.InRange(zone == BiomeIds.Classic ? 0 : 1,
                                zone == BiomeIds.Classic || zone == BiomeIds.Thermal ? 1 : 2));
                            zone = chunk.BiomeId;
                            count = 0;
                            last = -160;
                        }
                        Assert.AreEqual(volcanoes * SpecialLayout.Rise / 64f, chunk.BaseY);
                        if (chunk.Feature == SpecialKind.None) continue;
                        // The biome lock defers only volcanoes. BarrageSafeMode is tested separately.
                        if (!allowBiomeSwitch)
                            Assert.AreNotEqual(SpecialKind.Volcano, chunk.Feature,
                                $"Volcano spawned under lock: seed={seed}, x={x}, zone={zone}");
                        Assert.AreEqual(SpecialLayout.Kind(zone), chunk.Feature);
                        Assert.GreaterOrEqual(chunk.StartCol - last, 160);
                        Assert.IsEmpty(chunk.PlantSpawns);
                        Assert.IsTrue(SolvabilityChecker.SpecialFits(chunk.Feature, _gameConfig));
                        last = chunk.StartCol;
                        count++;
                        if (chunk.Feature == SpecialKind.Volcano) volcanoes++;
                    }
                }
                Assert.GreaterOrEqual(volcanoes, 1);
            }
        }

        [Test]
        public void FlatSandboxAndBarrage_SuppressSpecials()
        {
            var plan = new TerrainSequencePlanner(_gameConfig, _diffConfig, 6)
                { EnableSpecials = true, FlatOnly = true };
            plan.Reset();
            Assert.AreEqual(int.MaxValue, plan.NextFeatureCol);
            plan.FlatOnly = false;
            plan.SandboxMode = true;
            plan.Reset();
            Assert.AreEqual(int.MaxValue, plan.NextFeatureCol);
            plan.SandboxMode = false;
            var tail = plan.Reset()[1];
            plan.EnterBarrageRunway(tail.StartCol, tail.Heights, tail.Hazards);
            foreach (var chunk in plan.StepGenerateAhead(350, 350))
                Assert.AreEqual(SpecialKind.None, chunk.Feature);
        }

        [Test]
        public void Volcano_LavaWaitsAtLipAndStopsBelowSummit()
        {
            Assert.AreEqual(246, SpecialLayout.LavaHeight(0));
            Assert.Less(SpecialLayout.LavaHeight(.1f), 270);
            Assert.AreEqual(276, SpecialLayout.LavaHeight(.2f));
            Assert.AreEqual(SpecialLayout.Rise - 6, SpecialLayout.LavaHeight(8));
            float last = 0;
            for (int i = 0; i < 200; i++)
            {
                float level = SpecialLayout.LavaHeight(.02f * i);
                Assert.GreaterOrEqual(level, last);
                last = level;
            }
        }
    }
}
