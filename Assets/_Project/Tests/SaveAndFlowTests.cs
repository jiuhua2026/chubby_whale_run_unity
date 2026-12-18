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
        public void AudioCatalog_ClipsAreBoundOnceAndMatchGameplayTiming()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<AudioCatalogSO>("Assets/_Project/Configs/AudioCatalog.asset");
            Assert.IsNotNull(catalog);
            var keys = new HashSet<string>();
            foreach (var entry in catalog.sfxEntries)
                Assert.IsTrue(keys.Add(entry.key), entry.key);
            foreach (string key in new[] { "shield_break", "harvest", "counter", "bubble_spring",
                "ice_break", "vent", "abyss", "record", "shop_ticket", "shop_fry", "shop_meal" })
            {
                Assert.IsTrue(catalog.TryGetSfx(key, out AudioClip clip), key);
                Assert.AreEqual("sfx_" + key, clip.name);
                Assert.AreEqual(1, clip.channels, key);
                if (key == "abyss") Assert.AreEqual(ChubbyWhale.Chase.EnrageTimeline.Duration, clip.length, .01f);
                if (key == "ice_break")
                {
                    // Validate the strongest 10 ms window, independent of the recording's tail.
                    Assert.That(clip.length, Is.InRange(.35f, 1f));
                    var samples = new float[clip.samples];
                    Assert.IsTrue(clip.GetData(samples, 0), "Ice SFX must be readable on load");
                    int window = clip.frequency / 100;
                    double peak = 0;
                    int strongest = 0;
                    for (int start = 0; start + window <= samples.Length; start += window)
                    {
                        double power = 0;
                        for (int j = start; j < start + window; j++) power += samples[j] * samples[j];
                        if (power <= peak) continue;
                        peak = power;
                        strongest = start;
                    }
                    Assert.Greater(peak, 0);
                    Assert.AreEqual(.35f, (float)strongest / clip.frequency, .05f);
                }
            }
        }

        [Test]
        public void MusicCatalog_ContainsFiveThemesAndOneBarIntro()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<AudioCatalogSO>("Assets/_Project/Configs/AudioCatalog.asset");
            var gains = new Dictionary<string, float>
            {
                { "menu", -15f }, { "run", -9.2f }, { "chase", -13.6f },
                { "shop", -7.3f }, { "enrage_intro", -12.3f }, { "enrage", -12.3f }
            };
            Assert.AreEqual(gains.Count, catalog.bgmEntries.Count);
            foreach (var pair in gains)
            {
                Assert.IsTrue(catalog.TryGetBgm(pair.Key, out var entry), pair.Key);
                Assert.AreEqual(pair.Value, entry.baseDb, .01f);
            }
            catalog.TryGetBgm("enrage_intro", out var intro);
            catalog.TryGetBgm("enrage", out var loop);
            Assert.AreEqual(4f * 60 / 168, intro.clip.length, .01f);
            Assert.AreEqual(60 * intro.clip.length, loop.clip.length, .05f);
        }

        [Test]
        public void Porthole_AttachesRendererBeforeStencilIsEnabled()
        {
            var go = new GameObject("ShopPorthole", typeof(RectTransform));
            try
            {
                var graphic = go.AddComponent<ChubbyWhale.UI.PortholeGraphic>();
                Assert.IsNotNull(graphic.canvasRenderer);
                var mask = go.AddComponent<UnityEngine.UI.Mask>();
                mask.showMaskGraphic = false;
                graphic.SetOpening(.5f, false);
                Assert.IsTrue(graphic.canvasRenderer.hasPopInstruction);
                mask.enabled = false;
                graphic.SetOpening(.5f, true);
                Assert.IsTrue(graphic.raycastTarget);
                Assert.IsFalse(graphic.canvasRenderer.hasPopInstruction);
            }
            finally { Object.DestroyImmediate(go); }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void WhaleTail_TracksFoodSeparatelyFromStarsAndDash(bool useAtlasRegions)
        {
            var state = new GameStateService(_config, () => 3, () => "nuggets");
            var root = new GameObject("TestHud", typeof(RectTransform));
            var actor = new GameObject("TestRunner");
            var atlas = useAtlasRegions ? new Texture2D(1024, 1024) : null;
            UiSpriteCatalogSO atlasUi = null;
            try
            {
                var hud = root.AddComponent<ChubbyWhale.UI.HudView>();
                var player = actor.AddComponent<ChubbyWhale.Player.PlayerController>();
                var ui = AssetDatabase.LoadAssetAtPath<UiSpriteCatalogSO>("Assets/_Project/Configs/UiSpriteCatalog.asset");
                if (atlas != null)
                {
                    // Reproducible nonzero sprite origins on a common backing texture.
                    atlasUi = Object.Instantiate(ui);
                    atlasUi.whaleHud = Sprite.Create(atlas, new Rect(200, 300, 512, 512), Vector2.zero, 64, 0, SpriteMeshType.FullRect);
                    atlasUi.dashTubeBase = Sprite.Create(atlas, new Rect(40, 50, 136, 26), Vector2.zero, 64, 0, SpriteMeshType.FullRect);
                    atlasUi.dashTubeOverlay = Sprite.Create(atlas, new Rect(80, 90, 136, 26), Vector2.zero, 64, 0, SpriteMeshType.FullRect);
                    ui = atlasUi;
                }
                hud.Initialize(state, null, null, null, ui);
                state.StartRun(GameMode.Normal);
                var left = root.transform.Find("HudTopLeft");
                var food = left.Find("Cooler").GetComponent<TMPro.TMP_Text>();
                hud.UpdateLive(player, null);
                Assert.AreEqual("0/5", food.text);
                Assert.AreEqual(2, state.EffectiveDashChargeMax());
                Assert.IsTrue(left.Find("RowDash/ChargeTube/Divider1").gameObject.activeSelf);
                Assert.IsFalse(left.Find("RowDash/ChargeTube/Divider2").gameObject.activeSelf);
                if (atlas != null)
                {
                    void AssertSlice(string path, Rect expected)
                    {
                        var image = left.Find(path).GetComponent<UnityEngine.UI.RawImage>();
                        Assert.AreSame(atlas, image.texture, path);
                        var uv = image.uvRect;
                        Assert.AreEqual(expected, new Rect(uv.x*1024, uv.y*1024, uv.width*1024, uv.height*1024), path);
                    }
                    AssertSlice("WhaleTail", new Rect(200, 764, 64, 48));
                    AssertSlice("RowDash/ChargeTube/Body", new Rect(50, 50, 28, 26));
                    AssertSlice("RowDash/ChargeTube/Divider1", new Rect(126, 90, 4, 26));
                    AssertSlice("PickupBubble", new Rect(546, 592, 20, 20));
                    AssertSlice("Status/Shield", new Rect(586, 592, 20, 20));
                    player.GrantFullDashCharge();
                    hud.UpdateLive(player, null);
                    AssertSlice("RowDash/ChargeTube/Water0", new Rect(296, 542, 80, 14));
                }
                state.AddPlant("star_algae");
                Assert.AreEqual("1/2", left.Find("Status/Stars").GetComponent<TMPro.TMP_Text>().text);
                Assert.AreEqual("0/5", food.text);
                state.StartRun(GameMode.Normal);
                for (int i = 0; i < 5; i++) Assert.IsTrue(state.AddPlant("kelp"));
                Assert.AreEqual("5/5", food.text);
                Assert.AreEqual("kelp", state.DropRandomPlant(true));
                Assert.AreEqual("4/5", food.text);
                state.StartRun(GameMode.Normal);
                Assert.AreEqual("0/5", food.text);
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(actor);
                if (atlasUi != null)
                {
                    Object.DestroyImmediate(atlasUi.whaleHud);
                    Object.DestroyImmediate(atlasUi.dashTubeBase);
                    Object.DestroyImmediate(atlasUi.dashTubeOverlay);
                    Object.DestroyImmediate(atlasUi);
                    Object.DestroyImmediate(atlas);
                }
            }
        }

        [Test]
        public void UiSpriteCatalog_AllRequiredSpritesAndFontsArePopulated()
        {
            UiSpriteCatalogSO cat = AssetDatabase.LoadAssetAtPath<UiSpriteCatalogSO>("Assets/_Project/Configs/UiSpriteCatalog.asset");
            Assert.IsNotNull(cat, "UiSpriteCatalog.asset missing! Run ChubbyWhale -> Setup -> Create P5 UiSpriteCatalog & Main Scene first.");

            Assert.IsNotNull(cat.whaleHud);
            Assert.AreEqual(512, cat.whaleHud.rect.width);
            Assert.AreEqual(512, cat.whaleHud.rect.height);
            Assert.AreEqual(FilterMode.Point, cat.whaleHud.texture.filterMode);
            Assert.AreEqual(64f, cat.whaleHud.pixelsPerUnit);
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

        [Test]
        public void ThermalPity_SharedAcrossModesAndConsumedOnlyOnArrival()
        {
            var state = new GameStateService(_config);
            using (var save = new SaveService(_tempDir))
            {
                save.Bind(state);
                foreach (var mode in new[] { GameMode.Normal, GameMode.Hard })
                {
                    state.StartRun(mode);
                    state.NotifyThermalVisit(false);
                    state.EndRun("caught_by_wall");
                }
                Assert.AreEqual(2, state.ThermalMisses);
                state.StartRun(GameMode.Practice);
                state.NotifyThermalVisit(true);
                state.EndRun("fell_into_chasm");
                state.StartRun(GameMode.Normal);
                state.EndRun("caught_by_wall");
            }
            using var reload = new SaveService(_tempDir);
            reload.Bind(state);
            Assert.AreEqual(2, state.ThermalMisses);
            state.StartRun(GameMode.Hard);
            state.NotifyThermalVisit(true);
            state.EndRun("caught_by_lava");
            Assert.AreEqual(0, new SaveService(_tempDir).Progress.thermalMisses);
        }
    }
}
