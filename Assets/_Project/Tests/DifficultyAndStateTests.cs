using System;
using System.IO;
using ChubbyWhale.Config;
using ChubbyWhale.Services;
using NUnit.Framework;
using UnityEngine;

namespace ChubbyWhale.Tests
{
    public sealed class DifficultyAndStateTests
    {
        private GameConfigSO _gameConfig;
        private DifficultyConfigSO _diffConfig;
        private string _tempSaveDir;

        [SetUp]
        public void SetUp()
        {
            _gameConfig = ScriptableObject.CreateInstance<GameConfigSO>();
            _diffConfig = ScriptableObject.CreateInstance<DifficultyConfigSO>();
            _tempSaveDir = Path.Combine(Path.GetTempPath(), "ChubbyWhaleTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempSaveDir);
        }

        [TearDown]
        public void TearDown()
        {
            if (_gameConfig != null) UnityEngine.Object.DestroyImmediate(_gameConfig);
            if (_diffConfig != null) UnityEngine.Object.DestroyImmediate(_diffConfig);
            if (!string.IsNullOrEmpty(_tempSaveDir) && Directory.Exists(_tempSaveDir))
            {
                Directory.Delete(_tempSaveDir, recursive: true);
            }
        }

        [Test]
        public void GameConfig_PhysicsConversionsMatchGodotBaseline()
        {
            // apex = 760^2 / (2 * 2100) = 137.5238 px = 2.1488 u
            Assert.That(_gameConfig.JumpApexHeightUnits(), Is.EqualTo(137.5238f / 64f).Within(0.002f));
            // rise + fall ~ 0.7238s
            Assert.That(_gameConfig.JumpAirTime(), Is.EqualTo(0.7238f).Within(0.005f));
            // 470 px/s * 0.7238s ~ 340.19 px = 5.315 u
            Assert.That(_gameConfig.JumpDistanceUnits(), Is.EqualTo(5.315f).Within(0.03f));

            Assert.AreEqual(new Vector2Int(3, 0), GameConfigSO.CoolerCapsForLevel(0));
            Assert.AreEqual(new Vector2Int(3, 1), GameConfigSO.CoolerCapsForLevel(1));
            Assert.AreEqual(new Vector2Int(5, 1), GameConfigSO.CoolerCapsForLevel(2));
            Assert.AreEqual(new Vector2Int(5, 2), GameConfigSO.CoolerCapsForLevel(3));
        }

        [Test]
        public void DifficultyConfig_SpeedAndSafetyCurves_AreConsistent()
        {
            Assert.AreEqual(0, _diffConfig.GetTier(0f));
            Assert.AreEqual(1, _diffConfig.GetTier(94f));
            Assert.AreEqual(3, _diffConfig.GetTier(400f));

            float startSpeed = _diffConfig.GetPlayerTargetSpeed(_gameConfig, 0f);
            float maxSpeed = _diffConfig.GetPlayerTargetSpeed(_gameConfig, 10000f);
            Assert.That(startSpeed, Is.EqualTo(470f / 64f).Within(0.0001f));
            Assert.That(maxSpeed, Is.EqualTo(655f / 64f).Within(0.0001f));

            // Max wall speed (630 px/s) must stay strictly below max player speed (655 px/s).
            float maxWallSpeed = _diffConfig.GetWallBaseSpeed(_gameConfig, 10000f);
            Assert.Less(maxWallSpeed, maxSpeed);

            // With double jump enabled: climbing 2 tiles (0 -> -2) is allowed, climbing 3+ tiles (0 -> -3) is forbidden.
            Assert.Greater(_diffConfig.MaxSafeGapUnitsBetween(_gameConfig, startSpeed, 0, -2), 0f);
            Assert.AreEqual(0f, _diffConfig.MaxSafeGapUnitsBetween(_gameConfig, startSpeed, 0, -3));
            Assert.Greater(_diffConfig.MaxSafeGapUnitsBetween(_gameConfig, startSpeed, 0, -1), 0f);

            // With double jump disabled: climbing 2+ tiles reverts to forbidden (returns 0).
            _gameConfig.doubleJumpEnabled = false;
            Assert.AreEqual(0f, _diffConfig.MaxSafeGapUnitsBetween(_gameConfig, startSpeed, 0, -2));
            _gameConfig.doubleJumpEnabled = true;
        }

        [Test]
        public void GameState_CoolerAndBossHardMode_WorkAsDesigned()
        {
            using var save = new SaveService(_tempSaveDir);
            var state = new GameStateService(_gameConfig, rngSeed: 123);
            save.Bind(state);

            state.StartRun(GameMode.Hard);
            Assert.AreEqual(3, state.BasicCap);
            Assert.AreEqual(0, state.StarCap);

            // Star algae blocked before cooler lv.1
            Assert.IsFalse(state.AddPlant("star_algae"));
            Assert.IsTrue(state.AddPlant("kelp"));
            Assert.IsTrue(state.AddPlant("nori"));
            Assert.IsTrue(state.AddPlant("seaweed"));
            Assert.IsFalse(state.AddPlant("kelp")); // 3 basic slots full

            // 100 m = 64 pts * 1.2 (Hard mode) = 76
            state.AddDistanceUnits(100f);
            Assert.AreEqual(76, state.Score);

            // Boss P1 -> P2 enrage in Hard mode
            bool enragedFired = false;
            state.OnBossEnragedStarted += () => enragedFired = true;
            Assert.IsFalse(state.DamageBoss(1));
            Assert.IsFalse(state.DamageBoss(1));
            Assert.IsTrue(state.DamageBoss(1));
            Assert.IsTrue(state.BossEnraged);
            Assert.IsTrue(enragedFired);
        }

        [Test]
        public void SaveService_PersistsProgressAchievementsAndShopUpgrades()
        {
            using (var save = new SaveService(_tempSaveDir))
            {
                var state = new GameStateService(_gameConfig, rngSeed: 42);
                save.Bind(state);

                state.BeginReady(GameMode.Normal);
                state.CommitReady();
                state.AddDistanceUnits(320f);
                state.AddPlant("kelp");
                state.EndRun("fell_into_chasm");

                Assert.IsTrue(save.IsAchievementUnlocked("ach_dive_300m"));
                Assert.AreEqual(1, save.GetIngredientCount("kelp"));
                Assert.AreEqual(1, save.Progress.chasmCount);

                save.AddShellCoins(150);
                Assert.IsTrue(save.UpgradeShopTrack("cooler"));
                Assert.AreEqual(1, save.Progress.coolerUpgradeLv);
                Assert.AreEqual(4, save.Progress.coolerCapacity);
                Assert.AreEqual(60, save.Progress.shellCoins);

                save.SetActiveMealBuff("burger");
                Assert.AreEqual("burger", save.Progress.activeMealBuff);
            }

            // Reload from JSON on disk
            using (var reloaded = new SaveService(_tempSaveDir))
            {
                Assert.IsTrue(reloaded.IsAchievementUnlocked("ach_dive_300m"));
                Assert.AreEqual(1, reloaded.GetIngredientCount("kelp"));
                Assert.AreEqual(1, reloaded.Progress.coolerUpgradeLv);
                Assert.AreEqual(60, reloaded.Progress.shellCoins);
                Assert.AreEqual("burger", reloaded.Progress.activeMealBuff);
            }
        }
    }
}
