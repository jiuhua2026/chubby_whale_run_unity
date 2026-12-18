using System.Collections.Generic;
using ChubbyWhale.CameraSystem;
using ChubbyWhale.Chase;
using ChubbyWhale.Config;
using ChubbyWhale.Core;
using ChubbyWhale.Player;
using ChubbyWhale.Services;
using ChubbyWhale.UI;
using ChubbyWhale.World;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ChubbyWhale.Editor
{
    /// <summary>
    /// Configures 9-slice UI sprite borders, populates UiSpriteCatalog.asset,
    /// builds Assets/_Project/Scenes/Main.unity, and registers Main.unity as primary build scene.
    /// </summary>
    public static class P5AssetCreator
    {
        public const string UiCatalogPath = "Assets/_Project/Configs/UiSpriteCatalog.asset";
        public const string MainScenePath = "Assets/_Project/Scenes/Main.unity";
        private const string ChaserOutlineMatPath = "Assets/_Project/Shaders/ChaserOutline.mat";

        [MenuItem("ChubbyWhale/Setup/Create P5 UiSpriteCatalog & Main Scene")]
        public static void CreateP5CatalogAndMainScene()
        {
            if (EditorApplication.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorUtility.DisplayDialog(
                    "请先退出运行模式 (Play Mode)",
                    "检测到 Unity 当前正处于运行状态 (Play Mode)。\n请先点击顶部停止运行按钮 (▶) 退出后再执行场景生成。",
                    "知道了");
                Debug.LogWarning("[P5AssetCreator] Please stop Play Mode before running Create P5 UiSpriteCatalog & Main Scene.");
                return;
            }

            ApplyIntroImportSettings();
            ApplyNineSliceBorders();
            ApplyDesktopPlayerSettings();

            UiSpriteCatalogSO uiCatalog = CreateOrUpdateUiCatalog();
            BuildMainScene(uiCatalog);
            EnsureMainSceneInBuildSettings();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[P5AssetCreator] Created/updated UiSpriteCatalog.asset and Assets/_Project/Scenes/Main.unity cleanly.");
        }

        private static void ApplyIntroImportSettings()
        {
            string[] introPaths =
            {
                "Assets/_Project/Art/intro/intro_horizon_bg.png",
                "Assets/_Project/Art/intro/fg_kelp_strip.png",
                "Assets/_Project/Art/intro/title_splash_2x.png"
            };
            for (int i = 0; i < introPaths.Length; i++)
            {
                AssetDatabase.ImportAsset(introPaths[i], ImportAssetOptions.ForceUpdate);
            }
        }

        private static void ApplyNineSliceBorders()
        {
            var specs = new (string path, Vector4 border)[]
            {
                ("Assets/_Project/Art/ui/panel_frame.png", new Vector4(28, 28, 28, 28)),
                ("Assets/_Project/Art/ui/slot_slate.png", new Vector4(10, 10, 10, 10)),
                ("Assets/_Project/Art/ui/slot_slate_selected.png", new Vector4(10, 10, 10, 10)),
                ("Assets/_Project/Art/ui/slot_slate_equipped.png", new Vector4(10, 10, 10, 10)),
                ("Assets/_Project/Art/ui/stat_slot.png", new Vector4(12, 12, 12, 12)),
                ("Assets/_Project/Art/ui/stage_frame.png", new Vector4(14, 14, 14, 14)),
                ("Assets/_Project/Art/ui/shop_beam_wood.png", new Vector4(12, 12, 12, 12)),
                ("Assets/_Project/Art/ui/shop_tray_slot.png", new Vector4(10, 10, 10, 10)),
                ("Assets/_Project/Art/ui/shop_tray_slot_lit.png", new Vector4(10, 10, 10, 10)),
                ("Assets/_Project/Art/ui/shop_tray_slot_crisp.png", new Vector4(10, 10, 10, 10)),
                ("Assets/_Project/Art/ui/keycap_frame.png", new Vector4(10, 12, 10, 10)),
                ("Assets/_Project/Art/ui/keycap_cyan_frame.png", new Vector4(10, 12, 10, 10)),
                ("Assets/_Project/Art/ui/warn_ribbon_amber.png", new Vector4(12, 6, 12, 6)),
                ("Assets/_Project/Art/ui/warn_ribbon_crimson.png", new Vector4(12, 6, 12, 6)),
            };

            for (int i = 0; i < specs.Length; i++)
            {
                SetBorderIfNeeded(specs[i].path, specs[i].border);
            }

            string[] btnFamilies = { "slate", "aqua", "amber", "jade", "crimson" };
            string[] btnStates = { "normal", "hover", "pressed" };
            Vector4 btnBorder = new Vector4(10, 12, 10, 10);
            for (int fi = 0; fi < btnFamilies.Length; fi++)
            {
                for (int si = 0; si < btnStates.Length; si++)
                {
                    string p = $"Assets/_Project/Art/ui/btn_{btnFamilies[fi]}_{btnStates[si]}.png";
                    SetBorderIfNeeded(p, btnBorder);
                }
            }
        }

        private static void SetBorderIfNeeded(string assetPath, Vector4 border)
        {
            if (AssetImporter.GetAtPath(assetPath) is not TextureImporter ti) return;
            if ((ti.spriteBorder - border).sqrMagnitude < 0.01f) return;
            ti.spriteBorder = border;
            ti.SaveAndReimport();
        }

        private static void EnsureClearDynamicDataOnBuild(TMP_FontAsset fontAsset)
        {
            if (fontAsset == null) return;
            var so = new SerializedObject(fontAsset);
            SerializedProperty prop = so.FindProperty("m_ClearDynamicDataOnBuild");
            if (prop != null && !prop.boolValue)
            {
                prop.boolValue = true;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(fontAsset);
            }
        }

        private static UiSpriteCatalogSO CreateOrUpdateUiCatalog()
        {
            UiSpriteCatalogSO cat = AssetDatabase.LoadAssetAtPath<UiSpriteCatalogSO>(UiCatalogPath);
            if (cat == null)
            {
                cat = ScriptableObject.CreateInstance<UiSpriteCatalogSO>();
                AssetDatabase.CreateAsset(cat, UiCatalogPath);
            }

            cat.displayFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/_Project/Fonts/ZCOOLKuaiLe-Regular SDF.asset");
            cat.bodyFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/_Project/Fonts/LXGWMarkerGothic-Regular SDF.asset");
            EnsureClearDynamicDataOnBuild(cat.displayFont);
            EnsureClearDynamicDataOnBuild(cat.bodyFont);
            if (cat.displayFont != null && cat.bodyFont != null)
            {
                if (cat.displayFont.fallbackFontAssetTable == null)
                {
                    cat.displayFont.fallbackFontAssetTable = new List<TMP_FontAsset>();
                }
                if (!cat.displayFont.fallbackFontAssetTable.Contains(cat.bodyFont))
                {
                    cat.displayFont.fallbackFontAssetTable.Add(cat.bodyFont);
                    EditorUtility.SetDirty(cat.displayFont);
                }
            }

            cat.panelFrame = LoadSprite("Assets/_Project/Art/ui/panel_frame.png");
            cat.statSlot = LoadSprite("Assets/_Project/Art/ui/stat_slot.png");
            cat.slotSlate = LoadSprite("Assets/_Project/Art/ui/slot_slate.png");
            cat.slotSlateSelected = LoadSprite("Assets/_Project/Art/ui/slot_slate_selected.png");
            cat.slotSlateEquipped = LoadSprite("Assets/_Project/Art/ui/slot_slate_equipped.png");
            cat.stageFrame = LoadSprite("Assets/_Project/Art/ui/stage_frame.png");
            cat.shopBeamWood = LoadSprite("Assets/_Project/Art/ui/shop_beam_wood.png");
            cat.shopTraySlot = LoadSprite("Assets/_Project/Art/ui/shop_tray_slot.png");
            cat.shopTraySlotLit = LoadSprite("Assets/_Project/Art/ui/shop_tray_slot_lit.png");
            cat.shopTraySlotCrisp = LoadSprite("Assets/_Project/Art/ui/shop_tray_slot_crisp.png");
            cat.keycapFrame = LoadSprite("Assets/_Project/Art/ui/keycap_frame.png");
            cat.keycapCyanFrame = LoadSprite("Assets/_Project/Art/ui/keycap_cyan_frame.png");

            cat.whaleHud = LoadSprite("Assets/_Project/Art/ui/whale_hud.png");
            cat.dashTubeBase = LoadSprite("Assets/_Project/Art/ui/dash_tube_base.png");
            cat.dashTubeOverlay = LoadSprite("Assets/_Project/Art/ui/dash_tube_overlay.png");
            cat.iconWarnAmber = LoadSprite("Assets/_Project/Art/ui/icon_warn_amber.png");
            cat.iconWarnChase = LoadSprite("Assets/_Project/Art/ui/icon_warn_chase.png");
            cat.warnRibbonAmber = LoadSprite("Assets/_Project/Art/ui/warn_ribbon_amber.png");
            cat.warnRibbonCrimson = LoadSprite("Assets/_Project/Art/ui/warn_ribbon_crimson.png");
            cat.badgeBite = LoadSprite("Assets/_Project/Art/ui/badge_bite.png");
            cat.badgeChasm = LoadSprite("Assets/_Project/Art/ui/badge_chasm.png");
            cat.badgeWall = LoadSprite("Assets/_Project/Art/ui/badge_wall.png");

            cat.buttonFamilies.Clear();
            string[] fams = { "slate", "aqua", "amber", "jade", "crimson" };
            for (int i = 0; i < fams.Length; i++)
            {
                string f = fams[i];
                cat.buttonFamilies.Add(new UiButtonFamilySprites
                {
                    family = f,
                    normal = LoadSprite($"Assets/_Project/Art/ui/btn_{f}_normal.png"),
                    hover = LoadSprite($"Assets/_Project/Art/ui/btn_{f}_hover.png"),
                    pressed = LoadSprite($"Assets/_Project/Art/ui/btn_{f}_pressed.png")
                });
            }

            cat.titleScreenBg = LoadSprite("Assets/_Project/Art/title/title_screen_pixel_art.png");
            cat.titleSplash2x = LoadSprite("Assets/_Project/Art/intro/title_splash_2x.png");
            cat.introHorizonTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Project/Art/intro/intro_horizon_bg.png");
            cat.fgKelpTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Project/Art/intro/fg_kelp_strip.png");
            cat.introBubbleSprite = LoadSprite("Assets/_Project/Art/fx/bubble.png");
            cat.chaserWipeWave = LoadSprite("Assets/_Project/Art/intro/chaser_wipe_wave.png");
            cat.chaserWipeRush = LoadSprite("Assets/_Project/Art/intro/chaser_wipe_rush.png");

            cat.introBlueRun = new Sprite[8];
            cat.introCozyRun = new Sprite[8];
            for (int i = 0; i < 8; i++)
            {
                cat.introBlueRun[i] = LoadSprite($"Assets/_Project/Art/run/run_{i:00}.png");
                cat.introCozyRun[i] = LoadSprite($"Assets/_Project/Art/skins/cozy_knit/run/run_{i:00}.png");
            }

            cat.introBlackRun = new Sprite[8];
            for (int i = 0; i < 8; i++)
            {
                cat.introBlackRun[i] = LoadSprite($"Assets/_Project/Art/chaser_run/chaser_run_{i + 1:00}.png");
            }

            cat.skinPortraits.Clear();
            for (int i = 0; i < CoreCatalogs.Artworks.Count; i++)
            {
                string sid = CoreCatalogs.Artworks[i].Id;
                cat.skinPortraits.Add(new SkinPortraitSprites
                {
                    skinId = sid,
                    avatar = LoadSprite($"Assets/_Project/Art/skins/{sid}/avatar.png"),
                    preview = LoadSprite($"Assets/_Project/Art/skins/{sid}/preview.png")
                });
            }

            cat.plantIcons.Clear();
            for (int i = 0; i < CoreCatalogs.AllPlantIds.Length; i++)
            {
                string pk = CoreCatalogs.AllPlantIds[i];
                cat.plantIcons.Add(new KeyedSpriteEntry
                {
                    key = pk,
                    sprite = LoadSprite($"Assets/_Project/Art/plants/{pk}.png")
                });
            }

            cat.shopBg = LoadSprite("Assets/_Project/Art/shop/shop_bg.png");
            cat.shopFgBooth1 = LoadSprite("Assets/_Project/Art/shop/shop_fg_booth1.png");
            cat.shopFgBooth2 = LoadSprite("Assets/_Project/Art/shop/shop_fg_booth2.png");
            cat.shopFgCounter = LoadSprite("Assets/_Project/Art/shop/shop_fg_counter.png");
            cat.shopFgWindow = LoadSprite("Assets/_Project/Art/shop/shop_fg_window.png");
            cat.stationBoard = LoadSprite("Assets/_Project/Art/shop/station_board.png");
            cat.stationFryer1 = LoadSprite("Assets/_Project/Art/shop/station_fryer_1.png");
            cat.stationFryer2 = LoadSprite("Assets/_Project/Art/shop/station_fryer_2.png");
            cat.stationSoda = LoadSprite("Assets/_Project/Art/shop/station_soda.png");
            cat.trayWood = LoadSprite("Assets/_Project/Art/shop/tray_wood.png");
            cat.coinShell = LoadSprite("Assets/_Project/Art/shop/coin_shell.png");
            cat.badgeCrisp = LoadSprite("Assets/_Project/Art/shop/badge_crisp.png");
            cat.crewWelcome = LoadSprite("Assets/_Project/Art/shop/crew_welcome.png");
            cat.crewCook = LoadSprite("Assets/_Project/Art/shop/crew_cook.png");
            cat.crewServe = LoadSprite("Assets/_Project/Art/shop/crew_serve.png");
            cat.crewCheer = LoadSprite("Assets/_Project/Art/shop/crew_cheer.png");

            cat.dishSprites.Clear();
            for (int i = 0; i < CoreCatalogs.Dishes.Count; i++)
            {
                string did = CoreCatalogs.Dishes[i].Id;
                cat.dishSprites.Add(new KeyedSpriteEntry
                {
                    key = did,
                    sprite = LoadSprite($"Assets/_Project/Art/shop/dish_{did}.png")
                });
            }

            cat.customerSprites.Clear();
            for (int i = 0; i < CoreCatalogs.ShopCustomers.Count; i++)
            {
                string cid = CoreCatalogs.ShopCustomers[i].Id;
                cat.customerSprites.Add(new CustomerSpritePair
                {
                    customerId = cid,
                    waitSprite = LoadSprite($"Assets/_Project/Art/shop/cust_{cid}_wait.png"),
                    eatSprite = LoadSprite($"Assets/_Project/Art/shop/cust_{cid}_eat.png")
                });
            }

            cat.shopStationOrder = LoadSprite("Assets/_Project/Art/shop/papa/shop_station_order.png");
            cat.shopStationOrderFg = LoadSprite("Assets/_Project/Art/shop/papa/shop_station_order_fg.png");
            cat.shopStationManagerBg = LoadSprite("Assets/_Project/Art/shop/papa/shop_station_manager_bg.png");
            cat.shopStationManagerFg = LoadSprite("Assets/_Project/Art/shop/papa/shop_station_manager_fg.png");
            cat.shopStationFry = LoadSprite("Assets/_Project/Art/shop/papa/shop_station_fry.png");
            cat.shopStationBuild = LoadSprite("Assets/_Project/Art/shop/papa/shop_station_build.png");
            cat.papaLayerSprites.Clear();
            string[] papaKeys =
            {
                "bun_bottom", "bun_top", "supreme_bun_top",
                "patty_raw", "patty_cooked", "kelp_leaf",
                "nori_sheet", "star_sauce", "wrap_flat", "wrap_rolled",
                "snack_box", "snack_box_front", "fries_pile",
                "shell_box", "nuggets_pile", "dip_cup",
                "cup_empty", "cup_ice_liquid", "cup_topper",
                "serve_tray"
            };
            for (int i = 0; i < papaKeys.Length; i++)
            {
                string key = papaKeys[i];
                cat.papaLayerSprites.Add(new KeyedSpriteEntry
                {
                    key = key,
                    sprite = LoadSprite($"Assets/_Project/Art/shop/papa/layer_{key}.png")
                });
            }

            EditorUtility.SetDirty(cat);
            return cat;
        }

        private static void BuildMainScene(UiSpriteCatalogSO uiCatalog)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            GameConfigSO gameCfg = AssetDatabase.LoadAssetAtPath<GameConfigSO>("Assets/_Project/Configs/GameConfig.asset");
            DifficultyConfigSO diffCfg = AssetDatabase.LoadAssetAtPath<DifficultyConfigSO>("Assets/_Project/Configs/DifficultyConfig.asset");
            BiomeCatalogSO biomeCfg = AssetDatabase.LoadAssetAtPath<BiomeCatalogSO>("Assets/_Project/Configs/BiomeCatalog.asset");
            AudioCatalogSO audioCfg = AssetDatabase.LoadAssetAtPath<AudioCatalogSO>("Assets/_Project/Configs/AudioCatalog.asset");
            FxCatalogSO fxCfg = AssetDatabase.LoadAssetAtPath<FxCatalogSO>("Assets/_Project/Configs/FxCatalog.asset");
            WhaleSkinAnimationSO defaultSkin = AssetDatabase.LoadAssetAtPath<WhaleSkinAnimationSO>("Assets/_Project/Configs/Skins/SkinAnim_default.asset");
            WhaleSkinAnimationSO cozyKnitSkin = AssetDatabase.LoadAssetAtPath<WhaleSkinAnimationSO>("Assets/_Project/Configs/Skins/SkinAnim_cozy_knit.asset");
            GameObject playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Player.prefab");
            Material outlineMat = AssetDatabase.LoadAssetAtPath<Material>(ChaserOutlineMatPath);

            // Camera
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            camGo.transform.position = new Vector3(5f, FollowCamera2D.DefaultYOffsetUnits, -10f);
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = FollowCamera2D.ReferenceOrthoSize;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color32(4, 10, 20, 255);
            camGo.AddComponent<AudioListener>();
            var followCam = camGo.AddComponent<FollowCamera2D>();

            // World & Actors
            var backdrop = new GameObject("BiomeBackdrop").AddComponent<BiomeBackdropController>();
            var ambient = new GameObject("AmbientSeaFx").AddComponent<AmbientSeaFxController>();

            var terrain = new GameObject("TerrainGenerator").AddComponent<TerrainGenerator>();
            Sprite starAlgae = LoadSprite("Assets/_Project/Art/plants/star_algae.png");
            terrain.SetPlantSprites(
                LoadSprite("Assets/_Project/Art/plants/kelp.png"),
                LoadSprite("Assets/_Project/Art/plants/nori.png"),
                LoadSprite("Assets/_Project/Art/plants/seaweed.png"),
                starAlgae);

            var dashPool = new GameObject("DashFx").AddComponent<DashAfterimagePool>();
            var audioSvc = new GameObject("AudioService").AddComponent<AudioService>();

            var playerGo = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab);
            playerGo.transform.position = new Vector3(5f, 0f, 0f);
            var playerCtrl = playerGo.GetComponent<PlayerController>();

            var deathWall = new GameObject("DeathWall").AddComponent<DeathWallController>();

            var chaser = new GameObject("Chaser").AddComponent<ChaserController>();
            chaser.SetSprites(
                LoadSpriteSeries("Assets/_Project/Art/chaser_run/chaser_run", 8),
                LoadSpriteSeries("Assets/_Project/Art/chaser_bite/chaser_bite", 4),
                LoadSpriteSeries("Assets/_Project/Art/chaser_cast/chaser_cast", 4),
                LoadSprite("Assets/_Project/Art/fx/bubble.png"),
                LoadSprite("Assets/_Project/Art/fx/dust.png"));
            if (outlineMat != null) chaser.SetOutlineMaterial(outlineMat);

            var projPool = new GameObject("BossProjectilePool").AddComponent<BossProjectilePool>();
            projPool.SetSprites(
                LoadSprite("Assets/_Project/Art/boss_proj/proj_low.png"),
                LoadSprite("Assets/_Project/Art/boss_proj/proj_mid.png"),
                LoadSprite("Assets/_Project/Art/boss_proj/proj_high.png"),
                starAlgae);

            var director = new GameObject("ChaseDirector").AddComponent<ChaseDirector>();

            // UGUI EventSystem
            var esGo = new GameObject("EventSystem");
            esGo.AddComponent<EventSystem>();
            esGo.AddComponent<StandaloneInputModule>();

            // Vignette Canvas (sortingOrder 5)
            Canvas vigCanvas = CreateScreenCanvas("VignetteCanvas", 5, addRaycaster: false);
            var vigGo = new GameObject("ChaseVignette");
            vigGo.transform.SetParent(vigCanvas.transform, false);
            StretchFull(vigGo.AddComponent<RectTransform>());
            var vignette = vigGo.AddComponent<ChaseVignetteFx>();

            // HUD View (self-managed Canvas sortingOrder 10)
            var hudView = new GameObject("HudView").AddComponent<HudView>();

            // Pause Canvas (sortingOrder 150)
            Canvas pauseCanvas = CreateScreenCanvas("PauseCanvas", 150, addRaycaster: true);
            var pauseGo = new GameObject("PauseView");
            pauseGo.transform.SetParent(pauseCanvas.transform, false);
            StretchFull(pauseGo.AddComponent<RectTransform>());
            var pauseView = pauseGo.AddComponent<PauseView>();

            // Main Menu View (self-managed Canvas sortingOrder 200)
            var mainMenuView = new GameObject("MainMenuView").AddComponent<MainMenuView>();

            // Modal Canvas (sortingOrder 202)
            Canvas modalCanvas = CreateScreenCanvas("ModalCanvas", 202, addRaycaster: true);
            var shopView = CreateFullModalChild<ShopView>("ShopView", modalCanvas.transform);
            var wardrobeView = CreateFullModalChild<WardrobeView>("WardrobeView", modalCanvas.transform);
            var achView = CreateFullModalChild<AchievementsView>("AchievementsView", modalCanvas.transform);
            var settingsView = CreateFullModalChild<SettingsView>("SettingsView", modalCanvas.transform);

            // Self-managed top layers (OpeningIntro=205, AchievementToast=210, TransitionCurtain=220)
            var introView = new GameObject("OpeningIntroView").AddComponent<OpeningIntroView>();
            var toastView = new GameObject("AchievementToastView").AddComponent<AchievementToastView>();
            var curtain = new GameObject("TransitionCurtain").AddComponent<TransitionCurtain>();

            // GameFlowController
            var flowGo = new GameObject("GameFlowController");
            var flow = flowGo.AddComponent<GameFlowController>();

            var so = new SerializedObject(flow);
            so.FindProperty("gameConfig").objectReferenceValue = gameCfg;
            so.FindProperty("difficultyConfig").objectReferenceValue = diffCfg;
            so.FindProperty("biomeCatalog").objectReferenceValue = biomeCfg;
            so.FindProperty("audioCatalog").objectReferenceValue = audioCfg;
            so.FindProperty("fxCatalog").objectReferenceValue = fxCfg;
            so.FindProperty("uiCatalog").objectReferenceValue = uiCatalog;
            so.FindProperty("defaultSkin").objectReferenceValue = defaultSkin;
            so.FindProperty("cozyKnitSkin").objectReferenceValue = cozyKnitSkin;

            so.FindProperty("player").objectReferenceValue = playerCtrl;
            so.FindProperty("followCamera").objectReferenceValue = followCam;
            so.FindProperty("dashFx").objectReferenceValue = dashPool;
            so.FindProperty("terrainGenerator").objectReferenceValue = terrain;
            so.FindProperty("backdrop").objectReferenceValue = backdrop;
            so.FindProperty("ambientFx").objectReferenceValue = ambient;
            so.FindProperty("audioService").objectReferenceValue = audioSvc;
            so.FindProperty("deathWall").objectReferenceValue = deathWall;
            so.FindProperty("chaser").objectReferenceValue = chaser;
            so.FindProperty("projectilePool").objectReferenceValue = projPool;
            so.FindProperty("chaseDirector").objectReferenceValue = director;

            so.FindProperty("chaseVignette").objectReferenceValue = vignette;
            so.FindProperty("hudView").objectReferenceValue = hudView;
            so.FindProperty("mainMenuView").objectReferenceValue = mainMenuView;
            so.FindProperty("openingIntroView").objectReferenceValue = introView;
            so.FindProperty("pauseView").objectReferenceValue = pauseView;
            so.FindProperty("settingsView").objectReferenceValue = settingsView;
            so.FindProperty("shopView").objectReferenceValue = shopView;
            so.FindProperty("wardrobeView").objectReferenceValue = wardrobeView;
            so.FindProperty("achievementsView").objectReferenceValue = achView;
            so.FindProperty("toastView").objectReferenceValue = toastView;
            so.FindProperty("transitionCurtain").objectReferenceValue = curtain;
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.SaveScene(scene, MainScenePath);
        }

        private static void EnsureMainSceneInBuildSettings()
        {
            var list = new List<EditorBuildSettingsScene>
            {
                new EditorBuildSettingsScene(MainScenePath, true)
            };
            EditorBuildSettingsScene[] existing = EditorBuildSettings.scenes;
            for (int i = 0; i < existing.Length; i++)
            {
                if (existing[i].path != MainScenePath && !string.IsNullOrEmpty(existing[i].path))
                {
                    list.Add(existing[i]);
                }
            }
            EditorBuildSettings.scenes = list.ToArray();
        }

        private static void ApplyDesktopPlayerSettings()
        {
            PlayerSettings.productName = "大肥鱼快跑";
            PlayerSettings.defaultIsNativeResolution = false;
            PlayerSettings.defaultScreenWidth = 1280;
            PlayerSettings.defaultScreenHeight = 720;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.allowFullscreenSwitch = true;
            PlayerSettings.runInBackground = true;
        }

        private static Canvas CreateScreenCanvas(string name, int sortOrder, bool addRaycaster)
        {
            var go = new GameObject(name);
            return DeepSeaThemeFactory.ConfigureScreenCanvas(go, sortOrder, addRaycaster);
        }

        private static T CreateFullModalChild<T>(string name, Transform parent) where T : Component
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            StretchFull(go.AddComponent<RectTransform>());
            return go.AddComponent<T>();
        }

        private static void StretchFull(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        private static Sprite LoadSprite(string path) => AssetDatabase.LoadAssetAtPath<Sprite>(path);

        private static Sprite[] LoadSpriteSeries(string prefix, int count)
        {
            var arr = new Sprite[count];
            for (int i = 0; i < count; i++)
            {
                arr[i] = AssetDatabase.LoadAssetAtPath<Sprite>($"{prefix}_{i + 1:00}.png");
            }
            return arr;
        }
    }
}
