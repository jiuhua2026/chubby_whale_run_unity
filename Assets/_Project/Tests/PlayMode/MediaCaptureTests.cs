using System;
using System.Collections;
using System.IO;
using ChubbyWhale.CameraSystem;
using ChubbyWhale.Chase;
using ChubbyWhale.Config;
using ChubbyWhale.Core;
using ChubbyWhale.Player;
using ChubbyWhale.Services;
using ChubbyWhale.UI;
using ChubbyWhale.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ChubbyWhale.PlayModeTests
{
    /// <summary>
    /// On-demand PlayMode capture harness generating fresh 1280x720 showcase screenshots
    /// and sequential Boss-chase frames under Builds/MediaSnapshots/ for README media/.
    /// Marked [Explicit] so normal Test Runner "Run All" stays fast.
    /// </summary>
    [Explicit("Media capture run only")]
    public sealed class MediaCaptureTests
    {
        private static T FindAsset<T>(string nameContains = null) where T : Object
        {
            T[] all = Resources.FindObjectsOfTypeAll<T>();
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] == null) continue;
                if (string.IsNullOrEmpty(nameContains) || all[i].name.IndexOf(nameContains, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return all[i];
                }
            }
            return all.Length > 0 ? all[0] : null;
        }

        private static IEnumerator CapturePng(string dir, string fileName)
        {
            yield return new WaitForEndOfFrame();
            Texture2D tex = null;
            try
            {
                tex = ScreenCapture.CaptureScreenshotAsTexture();
                if (tex != null && tex.width > 16 && tex.height > 16)
                {
                    File.WriteAllBytes(Path.Combine(dir, fileName), tex.EncodeToPNG());
                }
            }
            finally
            {
                if (tex != null) Object.Destroy(tex);
            }
        }

        [UnityTest]
        public IEnumerator Capture_Shop_Wardrobe_And_MainMenu_Media()
        {
            Screen.SetResolution(1280, 720, FullScreenMode.Windowed);
            AsyncOperation loadOp = SceneManager.LoadSceneAsync("Main", LoadSceneMode.Single);
            while (!loadOp.isDone) yield return null;
            yield return null;
            yield return null;

            GameFlowController flow = Object.FindObjectOfType<GameFlowController>(true);
            OpeningIntroView intro = Object.FindObjectOfType<OpeningIntroView>(true);
            MainMenuView mainMenu = Object.FindObjectOfType<MainMenuView>(true);
            WardrobeView wardrobe = Object.FindObjectOfType<WardrobeView>(true);
            ShopView shop = Object.FindObjectOfType<ShopView>(true);
            HudView hud = Object.FindObjectOfType<HudView>(true);

            GameConfigSO cfg = FindAsset<GameConfigSO>();
            FxCatalogSO fxCat = FindAsset<FxCatalogSO>();
            UiSpriteCatalogSO uiCat = FindAsset<UiSpriteCatalogSO>();

            if (flow != null) flow.enabled = false;
            if (intro != null) intro.gameObject.SetActive(false);
            if (hud != null) hud.gameObject.SetActive(false);

            string outDir = Path.Combine(Directory.GetCurrentDirectory(), "Builds", "MediaSnapshots");
            Directory.CreateDirectory(outDir);

            string tempSaveDir = Path.Combine(Path.GetTempPath(), "ChubbyMediaSave_" + Path.GetRandomFileName());
            Directory.CreateDirectory(tempSaveDir);
            var tempSave = new SaveService(tempSaveDir);
            tempSave.BeginTestSandbox();

            try
            {
                var dummyState = new GameStateService(cfg);
                tempSave.Bind(dummyState);

                // Populate natural showcase progression (>=10 achievements -> cozy_knit / snow_ice / academy unlocked)
                dummyState.StartRun(GameMode.Normal);
                dummyState.AddDistanceUnits(1600f);
                for (int i = 0; i < 25; i++) dummyState.NotifyNearMiss();
                for (int i = 0; i < 16; i++) dummyState.NotifyDashStarted();
                dummyState.EndRun("caught_by_wall");

                tempSave.AddShellCoins(1850);
                tempSave.RefundIngredients(new PlantCost(39, 18, 21, 13));
                tempSave.UpgradeShopTrack("fryer");
                tempSave.UpgradeShopTrack("decor");
                tempSave.UpgradeShopTrack("decor");
                tempSave.RecordShiftResult(12, 320, 1, 5);
                tempSave.SetEquippedSkin("cozy_knit");

                // 1) Main Menu
                mainMenu.ShowMenu();
                mainMenu.SetIntroBlocking(false);
                yield return null;
                yield return null;
                yield return CapturePng(outDir, "menu.png");

                // 2) Wardrobe View (selected index = 3 academy or cozy_knit)
                wardrobe.Initialize(tempSave, null, uiCat);
                wardrobe.Open();
                yield return new WaitForSecondsRealtime(0.25f);
                yield return CapturePng(outDir, "wardrobe_preview.png");
                wardrobe.Close(true);

                // 3) Shop View during lively 1:00 shift with customers, dish-icon bubbles & cooking progress
                shop.Initialize(tempSave, null, uiCat, fxCat);
                shop.Open();
                yield return null;

                Button shiftBtn = shop.transform.Find("ShopStageBox/TopBar/ShiftBtn")?.GetComponent<Button>();
                Button dish1Btn = shop.transform.Find("ShopStageBox/KitchenDeck/LeftMenuBox/DishGrid/Dish_fries")?.GetComponent<Button>();
                Button dish2Btn = shop.transform.Find("ShopStageBox/KitchenDeck/LeftMenuBox/DishGrid/Dish_burger")?.GetComponent<Button>();
                Button dish3Btn = shop.transform.Find("ShopStageBox/KitchenDeck/LeftMenuBox/DishGrid/Dish_wrap")?.GetComponent<Button>();

                shiftBtn?.onClick.Invoke();
                yield return new WaitForSecondsRealtime(0.2f);
                dish1Btn?.onClick.Invoke();
                yield return new WaitForSecondsRealtime(1.9f);
                dish2Btn?.onClick.Invoke();
                yield return new WaitForSecondsRealtime(0.95f);
                dish3Btn?.onClick.Invoke();
                yield return new WaitForSecondsRealtime(0.65f);

                yield return CapturePng(outDir, "shop_preview.png");
                shop.Close(true);
            }
            finally
            {
                tempSave.Dispose();
                if (Directory.Exists(tempSaveDir)) Directory.Delete(tempSaveDir, true);
            }
        }

        [UnityTest]
        public IEnumerator Capture_Shield_Biome_And_Chase_Webp_Frames()
        {
            Screen.SetResolution(1280, 720, FullScreenMode.Windowed);
            AsyncOperation loadOp = SceneManager.LoadSceneAsync("Main", LoadSceneMode.Single);
            while (!loadOp.isDone) yield return null;
            yield return null;

            GameFlowController flow = Object.FindObjectOfType<GameFlowController>(true);
            if (flow != null) Object.DestroyImmediate(flow.gameObject);

            foreach (Canvas c in Object.FindObjectsOfType<Canvas>(true))
            {
                if (c.GetComponent<HudView>() == null && c.GetComponent<ChaseVignetteFx>() == null
                    && c.transform.GetComponentInChildren<ChaseVignetteFx>(true) == null)
                {
                    c.gameObject.SetActive(false);
                }
            }

            GameConfigSO cfg = FindAsset<GameConfigSO>();
            DifficultyConfigSO diffCfg = FindAsset<DifficultyConfigSO>();
            BiomeCatalogSO bioCat = FindAsset<BiomeCatalogSO>();
            FxCatalogSO fxCat = FindAsset<FxCatalogSO>();
            UiSpriteCatalogSO uiCat = FindAsset<UiSpriteCatalogSO>();
            WhaleSkinAnimationSO defaultSkin = FindAsset<WhaleSkinAnimationSO>("default");
            WhaleSkinAnimationSO cozySkin = FindAsset<WhaleSkinAnimationSO>("cozy_knit");

            PlayerController player = Object.FindObjectOfType<PlayerController>(true);
            FollowCamera2D followCam = Object.FindObjectOfType<FollowCamera2D>(true);
            DashAfterimagePool dashFx = Object.FindObjectOfType<DashAfterimagePool>(true);
            TerrainGenerator terrain = Object.FindObjectOfType<TerrainGenerator>(true);
            BiomeBackdropController backdrop = Object.FindObjectOfType<BiomeBackdropController>(true);
            AmbientSeaFxController ambientFx = Object.FindObjectOfType<AmbientSeaFxController>(true);
            DeathWallController wall = Object.FindObjectOfType<DeathWallController>(true);
            ChaserController chaser = Object.FindObjectOfType<ChaserController>(true);
            BossProjectilePool projPool = Object.FindObjectOfType<BossProjectilePool>(true);
            ChaseDirector director = Object.FindObjectOfType<ChaseDirector>(true);
            HudView hud = Object.FindObjectOfType<HudView>(true);
            ChaseVignetteFx vignette = Object.FindObjectOfType<ChaseVignetteFx>(true);

            Assert.IsNotNull(player);
            Assert.IsNotNull(terrain);
            Assert.IsNotNull(director);
            Assert.IsNotNull(chaser);

            string outDir = Path.Combine(Directory.GetCurrentDirectory(), "Builds", "MediaSnapshots");
            string framesDir = Path.Combine(outDir, "chase_frames");
            Directory.CreateDirectory(outDir);
            Directory.CreateDirectory(framesDir);

            string tempSaveDir = Path.Combine(Path.GetTempPath(), "ChubbyMediaSave2_" + Path.GetRandomFileName());
            Directory.CreateDirectory(tempSaveDir);
            var save = new SaveService(tempSaveDir);
            save.BeginTestSandbox();

            var state = new GameStateService(cfg);
            save.Bind(state);

            dashFx?.SetCatalogs(fxCat, uiCat);
            if (followCam != null)
            {
                followCam.Initialize(cfg, player.transform);
                followCam.ManualStepOnly = false;
            }
            terrain.Initialize(cfg, diffCfg, bioCat, fxCat, state, null);
            backdrop?.Initialize(bioCat);
            ambientFx?.Initialize(bioCat, fxCat);
            wall?.Initialize(cfg, diffCfg, fxCat, player, state);
            chaser.Initialize(cfg, fxCat, player, state, null);
            projPool?.Initialize(cfg, fxCat, player, terrain, state, null, terrain.transform);
            director.Initialize(cfg, fxCat, wall, chaser, terrain, player, projPool, state, null);
            hud?.Initialize(state, save, bioCat, null, uiCat);

            var pilot = new AutoPilotAgent();
            pilot.Initialize(player, terrain, cfg, state, director, chaser);
            pilot.Enabled = true;

            void StepWorld(float dt, float prevPx, ref float nextPrevX)
            {
                float px = player.transform.position.x;
                state.AddDistanceUnits(Mathf.Max(0f, px - prevPx));
                nextPrevX = px;
                director.StepDirector(dt);
                wall?.StepWall(dt);
                chaser.StepChaser(dt);
                projPool?.StepProjectiles(dt);
                terrain.StepFor(px, state.DistanceUnits);
                if (followCam != null)
                {
                    float p = chaser.Pressure();
                    followCam.ChasePressure = p;
                    Vector2 camPos = followCam.BasePosition;
                    backdrop?.Follow(camPos.x, camPos.y);
                    ambientFx?.Follow(camPos.x);
                    if (vignette != null)
                    {
                        vignette.Strength = p * (cfg != null ? cfg.chaseVignetteMax : 0.85f);
                        vignette.EnrageBlend = state.BossEnraged ? 1f : 0f;
                    }
                }
                hud?.UpdateLive(player, director);
                pilot.Step(dt);
            }

            float prevTimeScale = Time.timeScale;
            try
            {
                // ---- Shot A: Bioluminescent Biome + Cozy Knit Skin + Bubble Shield ----
                save.SetActiveMealBuff("burger");
                player.Initialize(cfg, diffCfg, state, null, cozySkin != null ? cozySkin : defaultSkin, dashFx);
                state.StartRun(GameMode.Normal);
                terrain.AllowBiomeSwitch = false;
                terrain.ResetGenerator(flatOnly: false, sandboxMode: false, biomeOverride: BiomeIds.Bioluminescent);
                backdrop?.SnapBiome(BiomeIds.Bioluminescent);
                ambientFx?.SnapBiome(BiomeIds.Bioluminescent);
                state.SetBiome(BiomeIds.Bioluminescent, "荧光藻海沟", "幽光珊瑚林", 550, silent: true);
                player.ResetPlayer(new Vector2(5f, 0f));
                wall?.DisableWall();
                chaser.SnapHidden();
                followCam?.SnapToTarget();
                if (vignette != null) { vignette.Strength = 0f; vignette.EnrageBlend = 0f; }

                Time.timeScale = 1f;
                float prevX = player.transform.position.x;
                for (int f = 0; f < 170; f++)
                {
                    yield return new WaitForFixedUpdate();
                    StepWorld(Time.fixedDeltaTime, prevX, ref prevX);
                    if (f == 135) player.GrantFullDashCharge();
                }
                yield return CapturePng(outDir, "shield_biome.png");

                // ---- Shot B: Hard Mode Enraged P2 Boss Barrage -> Chase -> Dash Parry Shockwave Frames ----
                save.SetActiveMealBuff("supreme");
                player.Initialize(cfg, diffCfg, state, null, cozySkin != null ? cozySkin : defaultSkin, dashFx);
                state.StartRun(GameMode.Hard);
                terrain.AllowBiomeSwitch = false;
                terrain.ResetGenerator(flatOnly: false, sandboxMode: false, biomeOverride: BiomeIds.Classic);
                backdrop?.SnapBiome(BiomeIds.Classic);
                ambientFx?.SnapBiome(BiomeIds.Classic);
                state.SetBiome(BiomeIds.Classic, "沉船蓝渊", string.Empty, 0, silent: true);
                player.ResetPlayer(new Vector2(5f, 0f));
                wall?.ResetWall(5f);
                chaser.SnapHidden();
                projPool?.ResetAll();
                director.ResetDirector();
                followCam?.SnapToTarget();
                if (vignette != null) { vignette.Strength = 0f; vignette.EnrageBlend = 0f; }

                foreach (string oldPng in Directory.GetFiles(framesDir, "*.png"))
                {
                    File.Delete(oldPng);
                }

                prevX = player.transform.position.x;
                for (int f = 0; f < 50; f++)
                {
                    yield return new WaitForFixedUpdate();
                    StepWorld(Time.fixedDeltaTime, prevX, ref prevX);
                }

                int settle = 0;
                while (player.IsDashing && settle++ < 100)
                {
                    yield return new WaitForFixedUpdate();
                    StepWorld(Time.fixedDeltaTime, prevX, ref prevX);
                }

                // Part 1: Trigger Hard Mode P2 Enraged barrage across 3 staggered lanes + Space Dash Parry
                state.DamageBoss(3);
                wall?.DisableWall(); // This isolated barrage shot skips the full transformation.
                director.ForceTriggerBarrage();

                int frameIdx = 0;
                for (int f = 0; f <= 114; f++)
                {
                    if (f == 0) projPool?.SpawnAttack(1);
                    else if (f == 16) projPool?.SpawnAttack(2);
                    else if (f == 32) projPool?.SpawnAttack(0);

                    yield return new WaitForFixedUpdate();
                    StepWorld(Time.fixedDeltaTime, prevX, ref prevX);

                    if (f == 76)
                    {
                        player.GrantFullDashCharge();
                        player.SetExternalInput(new PlayerInputFrame { dashPressed = true }, true);
                    }

                    if (f >= 45 && (f % 3 == 0))
                    {
                        yield return CapturePng(framesDir, $"chase_{frameIdx:D3}.png");
                        frameIdx++;
                    }
                }

                settle = 0;
                while (player.IsDashing && settle++ < 100)
                {
                    yield return new WaitForFixedUpdate();
                    StepWorld(Time.fixedDeltaTime, prevX, ref prevX);
                }

                // Part 2: Enraged Black Whale full-frame approach + Space Dash Shockwave knockback
                director.ForceTriggerChase();
                int approach = 0;
                while (chaser.GapUnits > 4.65f && approach++ < 240)
                {
                    yield return new WaitForFixedUpdate();
                    StepWorld(Time.fixedDeltaTime, prevX, ref prevX);
                }

                bool triggeredChaseDash = false;
                for (int f = 0; f <= 78; f++)
                {
                    yield return new WaitForFixedUpdate();
                    StepWorld(Time.fixedDeltaTime, prevX, ref prevX);

                    if (!triggeredChaseDash && (chaser.GapUnits <= 3.60f || f == 27))
                    {
                        triggeredChaseDash = true;
                        player.GrantFullDashCharge();
                        player.SetExternalInput(new PlayerInputFrame { dashPressed = true }, true);
                    }

                    if (f % 3 == 0)
                    {
                        yield return CapturePng(framesDir, $"chase_{frameIdx:D3}.png");
                        frameIdx++;
                    }
                }
            }
            finally
            {
                Time.timeScale = prevTimeScale;
                pilot.Reset();
                save.Dispose();
                if (Directory.Exists(tempSaveDir)) Directory.Delete(tempSaveDir, true);
            }
        }

        [UnityTest]
        public IEnumerator Capture_Special_Terrains_Media()
        {
            Screen.SetResolution(1280, 720, FullScreenMode.Windowed);
            AsyncOperation loadOp = SceneManager.LoadSceneAsync("Main", LoadSceneMode.Single);
            while (!loadOp.isDone) yield return null;
            yield return null;

            GameFlowController flow = Object.FindObjectOfType<GameFlowController>(true);
            if (flow != null) Object.DestroyImmediate(flow.gameObject);

            foreach (Canvas c in Object.FindObjectsOfType<Canvas>(true))
            {
                if (c.GetComponent<HudView>() == null && c.GetComponent<ChaseVignetteFx>() == null
                    && c.transform.GetComponentInChildren<ChaseVignetteFx>(true) == null)
                {
                    c.gameObject.SetActive(false);
                }
            }

            GameConfigSO cfg = FindAsset<GameConfigSO>();
            DifficultyConfigSO diffCfg = FindAsset<DifficultyConfigSO>();
            BiomeCatalogSO bioCat = FindAsset<BiomeCatalogSO>();
            FxCatalogSO fxCat = FindAsset<FxCatalogSO>();
            UiSpriteCatalogSO uiCat = FindAsset<UiSpriteCatalogSO>();
            WhaleSkinAnimationSO defaultSkin = FindAsset<WhaleSkinAnimationSO>("default");
            WhaleSkinAnimationSO cozySkin = FindAsset<WhaleSkinAnimationSO>("cozy_knit");

            PlayerController player = Object.FindObjectOfType<PlayerController>(true);
            FollowCamera2D followCam = Object.FindObjectOfType<FollowCamera2D>(true);
            DashAfterimagePool dashFx = Object.FindObjectOfType<DashAfterimagePool>(true);
            TerrainGenerator terrain = Object.FindObjectOfType<TerrainGenerator>(true);
            BiomeBackdropController backdrop = Object.FindObjectOfType<BiomeBackdropController>(true);
            AmbientSeaFxController ambientFx = Object.FindObjectOfType<AmbientSeaFxController>(true);
            HudView hud = Object.FindObjectOfType<HudView>(true);

            string outDir = Path.Combine(Directory.GetCurrentDirectory(), "Builds", "MediaSnapshots");
            Directory.CreateDirectory(outDir);

            string tempSaveDir = Path.Combine(Path.GetTempPath(), "ChubbyMediaSave3_" + Path.GetRandomFileName());
            Directory.CreateDirectory(tempSaveDir);
            var save = new SaveService(tempSaveDir);
            save.BeginTestSandbox();

            var state = new GameStateService(cfg);
            save.Bind(state);

            dashFx?.SetCatalogs(fxCat, uiCat);
            if (followCam != null)
            {
                followCam.Terrain = terrain;
                followCam.Initialize(cfg, player.transform);
                followCam.ManualStepOnly = false;
            }
            terrain.Initialize(cfg, diffCfg, bioCat, fxCat, state, null);
            backdrop?.Initialize(bioCat);
            ambientFx?.Initialize(bioCat, fxCat);
            hud?.Initialize(state, save, bioCat, null, uiCat);

            var pilot = new AutoPilotAgent();
            pilot.Initialize(player, terrain, cfg, state);
            pilot.Enabled = true;

            IEnumerator CaptureBiomeShot(string biomeId, float captureX, string fileName, string mealBuff, bool cozy, int basicPlants)
            {
                pilot.Reset();
                save.SetActiveMealBuff(mealBuff);
                player.Initialize(cfg, diffCfg, state, null, cozy && cozySkin != null ? cozySkin : defaultSkin, dashFx);
                state.StartRun(GameMode.Normal);
                for (int i = 0; i < basicPlants; i++)
                    state.AddPlant(CoreCatalogs.BasicPlantIds[i % CoreCatalogs.BasicPlantIds.Length]);
                terrain.AllowBiomeSwitch = false;
                terrain.Preview = SpecialLayout.Kind(biomeId);
                terrain.ResetGenerator(flatOnly: false, sandboxMode: false, biomeOverride: biomeId);
                state.SetBiome(biomeId, string.Empty, string.Empty, 0, silent: true);
                player.ResetPlayer(new Vector2(5f, 0f));
                if (followCam != null) followCam.SnapToTarget();
                if (backdrop != null)
                {
                    backdrop.transform.position = Vector3.up * terrain.BackdropY;
                    backdrop.SnapBiome(biomeId);
                }
                if (ambientFx != null)
                {
                    ambientFx.GroundY = terrain.BackdropY;
                    ambientFx.SnapBiome(biomeId);
                }

                float prevPx = player.transform.position.x;
                int steps = 0;
                while (player.transform.position.x < captureX && steps++ < 600)
                {
                    yield return new WaitForFixedUpdate();
                    float dt = Time.fixedDeltaTime;
                    float px = player.transform.position.x;
                    state.AddDistanceUnits(Mathf.Max(0f, px - prevPx));
                    prevPx = px;
                    terrain.StepFor(px, state.DistanceUnits);
                    terrain.StepEvents(player, dt);
                    pilot.Step(dt);
                    if (followCam != null && backdrop != null)
                    {
                        backdrop.transform.position = Vector3.up * terrain.BackdropY;
                        Vector2 camPos = followCam.BasePosition;
                        backdrop.Follow(camPos.x, camPos.y);
                        if (ambientFx != null)
                        {
                            ambientFx.GroundY = terrain.BackdropY;
                            ambientFx.Follow(camPos.x);
                        }
                    }
                    hud?.UpdateLive(player, null);
                }
                player.GrantFullDashCharge();
                hud?.UpdateLive(player, null);
                yield return CapturePng(outDir, fileName);
            }

            float prevTimeScale = Time.timeScale;
            try
            {
                Time.timeScale = 1f;
                // Thermal volcano surging lava + suspension bridges (crater ~50u, summit ~67.8u)
                yield return CaptureBiomeShot(BiomeIds.Thermal, 59.5f, "thermal_volcano.png", "supreme", cozy: false, basicPlants: 5);
                // Classic sunken galleon wreck (deck ~35..47u, mast ~41.2u)
                yield return CaptureBiomeShot(BiomeIds.Classic, 40.5f, "classic_shipwreck.png", "fries", cozy: true, basicPlants: 3);
                // Glacial cracking ice bridge (bridge ~34..49u)
                yield return CaptureBiomeShot(BiomeIds.Glacial, 42.5f, "glacial_ice_bridge.png", "nuggets", cozy: false, basicPlants: 4);
            }
            finally
            {
                Time.timeScale = prevTimeScale;
                pilot.Reset();
                save.Dispose();
                if (Directory.Exists(tempSaveDir)) Directory.Delete(tempSaveDir, true);
            }
        }
    }
}
