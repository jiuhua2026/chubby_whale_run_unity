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
    }
}
