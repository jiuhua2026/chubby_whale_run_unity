using System.Collections.Generic;
using System.IO;
using ChubbyWhale.Config;
using ChubbyWhale.Services;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace ChubbyWhale.Tests
{
    public sealed class SaveAndFlowTests
    {
        private string _tempDir;
        private GameConfigSO _config;

        [SetUp]
        public void SetUp()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "ChubbyWhaleTests_" + Path.GetRandomFileName());
            Directory.CreateDirectory(_tempDir);
            _config = AssetDatabase.LoadAssetAtPath<GameConfigSO>("Assets/_Project/Configs/GameConfig.asset");
            Assert.IsNotNull(_config);
        }

        [TearDown]
        public void TearDown()
        {
            if (!string.IsNullOrEmpty(_tempDir) && Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, recursive: true);
            }
        }

        [Test]
        public void CoreCatalogs_ContainExpectedDishesUpgradesSkinsAchievementsAndCustomers()
        {
            Assert.AreEqual(6, CoreCatalogs.Dishes.Count);
            Assert.AreEqual(3, CoreCatalogs.ShopUpgrades.Count);
            Assert.AreEqual(6, CoreCatalogs.Artworks.Count);
            Assert.AreEqual(26, CoreCatalogs.Achievements.Count);
            Assert.AreEqual(9, CoreCatalogs.ShopCustomers.Count);

            Assert.IsNotNull(CoreCatalogs.GetDish("supreme"));
            Assert.AreEqual("blackwhale", CoreCatalogs.GetCustomer("blackwhale").Id);
        }

        [Test]
        public void UiSpriteCatalog_AllRequiredSpritesAndFontsArePopulated()
        {
            UiSpriteCatalogSO cat = AssetDatabase.LoadAssetAtPath<UiSpriteCatalogSO>("Assets/_Project/Configs/UiSpriteCatalog.asset");
            Assert.IsNotNull(cat, "UiSpriteCatalog.asset missing! Run ChubbyWhale -> Setup -> Create P5 UiSpriteCatalog & Main Scene first.");

            Assert.IsNotNull(cat.displayFont);
            Assert.IsNotNull(cat.bodyFont);
            Assert.IsNotNull(cat.panelFrame);
            Assert.IsNotNull(cat.statSlot);
            Assert.IsNotNull(cat.slotSlate);
            Assert.IsNotNull(cat.slotSlateSelected);
            Assert.IsNotNull(cat.slotSlateEquipped);
            Assert.IsNotNull(cat.stageFrame);
            Assert.IsNotNull(cat.shopBeamWood);
            Assert.IsNotNull(cat.shopTraySlot);
            Assert.IsNotNull(cat.shopTraySlotLit);
            Assert.IsNotNull(cat.shopTraySlotCrisp);
            Assert.IsNotNull(cat.keycapFrame);
            Assert.IsNotNull(cat.keycapCyanFrame);

            Assert.AreEqual(5, cat.buttonFamilies.Count);
            for (int i = 0; i < cat.buttonFamilies.Count; i++)
            {
                Assert.IsNotNull(cat.buttonFamilies[i].normal, cat.buttonFamilies[i].family);
                Assert.IsNotNull(cat.buttonFamilies[i].hover, cat.buttonFamilies[i].family);
                Assert.IsNotNull(cat.buttonFamilies[i].pressed, cat.buttonFamilies[i].family);
            }

            Assert.IsNotNull(cat.titleScreenBg);
            Assert.IsNotNull(cat.titleSplash2x);
            Assert.IsNotNull(cat.introHorizonTex);
            Assert.IsNotNull(cat.fgKelpTex);
            Assert.IsNotNull(cat.introBubbleSprite);
            Assert.IsNotNull(cat.chaserWipeWave);
            Assert.IsNotNull(cat.chaserWipeRush);
            for (int i = 0; i < 8; i++)
            {
                Assert.IsNotNull(cat.introBlueRun[i]);
                Assert.IsNotNull(cat.introBlackRun[i]);
            }

            Assert.AreEqual(6, cat.skinPortraits.Count);
            for (int i = 0; i < 6; i++)
            {
                Assert.IsNotNull(cat.skinPortraits[i].avatar, cat.skinPortraits[i].skinId);
                Assert.IsNotNull(cat.skinPortraits[i].preview, cat.skinPortraits[i].skinId);
            }

            Assert.AreEqual(4, cat.plantIcons.Count);
            Assert.AreEqual(6, cat.dishSprites.Count);
            Assert.AreEqual(9, cat.customerSprites.Count);
            Assert.IsNotNull(cat.shopBg);
            Assert.IsNotNull(cat.crewWelcome);
            Assert.IsNotNull(cat.coinShell);
            Assert.IsNotNull(cat.badgeCrisp);
        }

        [Test]
        public void SaveService_ShopUpgradesMealBuffAndJsonPersistenceRoundTrip()
        {
            var save = new SaveService(_tempDir);
            save.LoadAll();

            Assert.IsTrue(save.GrantShopStarterIfNeeded());
            Assert.IsFalse(save.GrantShopStarterIfNeeded());
            Assert.Greater(save.GetIngredientCount("kelp"), 0);

            DishDef fries = CoreCatalogs.GetDish("fries");
            int noriBefore = save.GetIngredientCount("nori");
            Assert.IsTrue(save.SpendIngredients(fries.Cost));
            Assert.AreEqual(noriBefore - fries.Cost.Nori, save.GetIngredientCount("nori"));
            save.RefundIngredients(fries.Cost);
            Assert.AreEqual(noriBefore, save.GetIngredientCount("nori"));

            save.AddShellCoins(500);
            Assert.IsTrue(save.UpgradeShopTrack("fryer"));
            Assert.AreEqual(1, save.Progress.shopFryerLv);
            Assert.IsTrue(save.UpgradeShopTrack("cooler"));
            Assert.AreEqual(4, save.Progress.coolerCapacity);

            save.SetActiveMealBuff("soda");
            Assert.AreEqual("soda", save.Progress.activeMealBuff);
            Assert.AreEqual("soda", save.ConsumeActiveMealBuff());
            Assert.AreEqual(string.Empty, save.Progress.activeMealBuff);

            save.Settings.bgmVolume = 0.4f;
            save.Settings.introSeen = true;
            save.SaveSettings();

            // Reload from same directory
            var reloaded = new SaveService(_tempDir);
            reloaded.LoadAll();
            Assert.AreEqual(1, reloaded.Progress.shopFryerLv);
            Assert.AreEqual(4, reloaded.Progress.coolerCapacity);
            Assert.AreEqual(290, reloaded.Progress.shellCoins);
            Assert.IsTrue(reloaded.Settings.introSeen);
            Assert.AreEqual(0.4f, reloaded.Settings.bgmVolume, 0.001f);
        }

        [Test]
        public void SaveService_AchievementsUnlockMilestoneSkinAndPracticeIsolationWorks()
        {
            var save = new SaveService(_tempDir);
            save.LoadAll();
            var gameState = new GameStateService(_config);
            save.Bind(gameState);

            var unlockedIds = new List<string>();
            save.OnAchievementUnlocked += (def, _) => unlockedIds.Add(def.Id);

            // Normal run awards distance + achievements
            gameState.StartRun(GameMode.Normal);
            gameState.AddDistanceUnits(650f);
            gameState.EndRun("caught_by_wall");

            Assert.IsTrue(save.IsAchievementUnlocked("ach_dive_300m"));
            Assert.IsTrue(save.IsAchievementUnlocked("ach_dive_600m"));
            Assert.IsTrue(save.IsAchievementUnlocked("ach_easter_wall"));
            Assert.GreaterOrEqual(save.UnlockedAchievementCount, 3);
            Assert.IsTrue(save.IsSkinUnlocked("cozy_knit"));
            Assert.IsTrue(save.CanEquipSkin("cozy_knit"));
            Assert.IsTrue(save.SetEquippedSkin("cozy_knit"));
            Assert.AreEqual("cozy_knit", save.Progress.equippedSkin);

            // Practice run must NOT affect saved records or new achievements
            int prevBest = save.Settings.bestDistanceM;
            int prevAchCount = save.UnlockedAchievementCount;
            gameState.StartRun(GameMode.Practice);
            gameState.AddDistanceUnits(1800f);
            gameState.EndRun("chasm");

            Assert.AreEqual(prevBest, save.Settings.bestDistanceM);
            Assert.AreEqual(prevAchCount, save.UnlockedAchievementCount);

            save.Dispose();
        }
    }
}
