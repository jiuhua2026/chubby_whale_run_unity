using System.Collections.Generic;
using ChubbyWhale.CameraSystem;
using ChubbyWhale.Config;
using ChubbyWhale.Player;
using ChubbyWhale.Services;
using ChubbyWhale.World;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ChubbyWhale.Editor
{
    /// <summary>
    /// Creates FxCatalog.asset (20 sprite-sheet specs) and builds the P3_BiomeTest.unity acceptance scene.
    /// </summary>
    public static class P3AssetCreator
    {
        private const string FxCatalogPath = "Assets/_Project/Configs/FxCatalog.asset";
        private const string P3ScenePath = "Assets/_Project/Scenes/P3_BiomeTest.unity";

        private static readonly FxSpecSeed[] FxSeeds =
        {
            new FxSpecSeed("ambient/fish_school", "Assets/_Project/Art/fx/ambient/fish_school.png", 136, 80, 72, 7, 15f, true, 68f, 40f),
            new FxSpecSeed("ambient/jellyfish", "Assets/_Project/Art/fx/ambient/jellyfish.png", 96, 120, 48, 8, 15f, true, 48f, 38f),
            new FxSpecSeed("ambient/bubbles", "Assets/_Project/Art/fx/ambient/bubbles.png", 104, 112, 60, 9, 15f, true, 52f, 104f),
            new FxSpecSeed("ambient/manta_ray", "Assets/_Project/Art/fx/ambient/manta_ray.png", 140, 84, 48, 6, 15f, true, 70f, 42f),
            new FxSpecSeed("ambient/distant_whale", "Assets/_Project/Art/fx/ambient/distant_whale.png", 164, 72, 72, 6, 15f, true, 82f, 36f),
            new FxSpecSeed("ambient/sea_turtle", "Assets/_Project/Art/fx/ambient/sea_turtle.png", 96, 64, 42, 6, 15f, true, 48f, 32f),
            new FxSpecSeed("ambient/sea_angel", "Assets/_Project/Art/fx/ambient/sea_angel.png", 80, 96, 36, 7, 15f, true, 40f, 46f),
            new FxSpecSeed("ambient/glow_squid", "Assets/_Project/Art/fx/ambient/glow_squid.png", 116, 72, 36, 5, 15f, true, 58f, 36f),
            new FxSpecSeed("ambient/anglerfish", "Assets/_Project/Art/fx/ambient/anglerfish.png", 104, 76, 42, 6, 15f, true, 52f, 40f),
            new FxSpecSeed("action/dash_poof", "Assets/_Project/Art/fx/action/dash_poof.png", 112, 92, 49, 7, 30f, false, 56f, 80f),
            new FxSpecSeed("action/heavy_landing", "Assets/_Project/Art/fx/action/heavy_landing.png", 176, 80, 49, 5, 30f, false, 88f, 60f),
            new FxSpecSeed("action/crit_hit", "Assets/_Project/Art/fx/action/crit_hit.png", 216, 136, 28, 5, 30f, false, 84f, 106f),
            new FxSpecSeed("chase/claw_swipe", "Assets/_Project/Art/fx/chase/claw_swipe.png", 128, 96, 28, 5, 30f, false, 36f, 84f),
            new FxSpecSeed("chase/dark_explosion", "Assets/_Project/Art/fx/chase/dark_explosion.png", 280, 248, 77, 9, 20f, false, 140f, 206f),
            new FxSpecSeed("ui/pixel_dissolve", "Assets/_Project/Art/fx/ui/pixel_dissolve.png", 320, 180, 45, 6, 20f, false, 0f, 0f),
            new FxSpecSeed("wall/pressure_wave", "Assets/_Project/Art/fx/wall/pressure_wave.png", 320, 180, 96, 8, 8f, true, 160f, 170f),
            new FxSpecSeed("action/obstacle_break", "Assets/_Project/Art/fx/action/obstacle_break.png", 260, 240, 109, 11, 30f, false, 130f, 206f),
            new FxSpecSeed("action/bubble_shield_break", "Assets/_Project/Art/fx/action/bubble_shield_break.png", 148, 104, 34, 5, 30f, false, 40f, 88f),
            new FxSpecSeed("action/dash_shockwave", "Assets/_Project/Art/fx/action/dash_shockwave.png", 200, 112, 31, 5, 30f, false, 100f, 96f),
            new FxSpecSeed("chase/wall_retreat", "Assets/_Project/Art/fx/chase/wall_retreat.png", 224, 104, 97, 7, 30f, false, 112f, 86f),
            new FxSpecSeed("chase/skill_warning", "Assets/_Project/Art/fx/chase/skill_warning.png", 84, 104, 43, 8, 30f, false, 42f, 92f),
            new FxSpecSeed("chase/proj_orb", "Assets/_Project/Art/fx/chase/proj_orb.png", 168, 160, 96, 10, 30f, true, 84f, 150f),
            new FxSpecSeed("chase/proj_lance", "Assets/_Project/Art/fx/chase/proj_lance.png", 176, 64, 24, 3, 30f, true, 146f, 32f),
            new FxSpecSeed("shop/coin_burst", "Assets/_Project/Art/fx/shop/coin_burst.png", 112, 108, 42, 7, 30f, false, 56f, 94f),
            new FxSpecSeed("shop/customer_happy", "Assets/_Project/Art/fx/shop/customer_happy.png", 56, 60, 36, 7, 30f, true, 28f, 52f),
            new FxSpecSeed("shop/confetti", "Assets/_Project/Art/fx/shop/confetti.png", 200, 140, 103, 9, 30f, false, 100f, 126f)
        };

        private readonly struct FxSpecSeed
        {
            public readonly string key;
            public readonly string path;
            public readonly int fw;
            public readonly int fh;
            public readonly int frames;
            public readonly int cols;
            public readonly float fps;
            public readonly bool loop;
            public readonly Vector2 origin;

            public FxSpecSeed(string key, string path, int fw, int fh, int frames, int cols, float fps, bool loop, float ox, float oy)
            {
                this.key = key;
                this.path = path;
                this.fw = fw;
                this.fh = fh;
                this.frames = frames;
                this.cols = cols;
                this.fps = fps;
                this.loop = loop;
                origin = new Vector2(ox, oy);
            }
        }

        [MenuItem("ChubbyWhale/Setup/Switch Color Space to Gamma")]
        public static void SwitchColorSpaceToGamma()
        {
            if (PlayerSettings.colorSpace != ColorSpace.Gamma)
            {
                PlayerSettings.colorSpace = ColorSpace.Gamma;
                AssetDatabase.SaveAssets();
            }
            Debug.Log($"[ChubbyWhale] ColorSpace is now {PlayerSettings.colorSpace}.");
        }

        [MenuItem("ChubbyWhale/Setup/Create P3 FxCatalog & Biome Test Scene")]
        public static void CreateP3AssetsAndScene()
        {
            FxCatalogSO fxCatalog = BuildFxCatalog();
            BuildP3TestScene(fxCatalog);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[ChubbyWhale P3] Created FxCatalog.asset and built P3_BiomeTest.unity.");
        }

        private static FxCatalogSO BuildFxCatalog()
        {
            FxCatalogSO catalog = AssetDatabase.LoadAssetAtPath<FxCatalogSO>(FxCatalogPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<FxCatalogSO>();
                AssetDatabase.CreateAsset(catalog, FxCatalogPath);
            }

            catalog.entries = new List<FxSpecEntry>(FxSeeds.Length);
            foreach (FxSpecSeed seed in FxSeeds)
            {
                Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(seed.path);
                if (tex == null)
                {
                    Debug.LogWarning($"[ChubbyWhale P3] Missing FX texture: {seed.path}");
                }

                catalog.entries.Add(new FxSpecEntry
                {
                    key = seed.key,
                    texture = tex,
                    frameWidth = seed.fw,
                    frameHeight = seed.fh,
                    frameCount = seed.frames,
                    columns = seed.cols,
                    fps = seed.fps,
                    loop = seed.loop,
                    originPx = seed.origin
                });
            }

            EditorUtility.SetDirty(catalog);
            return catalog;
        }

        private static void BuildP3TestScene(FxCatalogSO fxCatalog)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            GameConfigSO gameCfg = AssetDatabase.LoadAssetAtPath<GameConfigSO>("Assets/_Project/Configs/GameConfig.asset");
            DifficultyConfigSO diffCfg = AssetDatabase.LoadAssetAtPath<DifficultyConfigSO>("Assets/_Project/Configs/DifficultyConfig.asset");
            BiomeCatalogSO biomeCfg = AssetDatabase.LoadAssetAtPath<BiomeCatalogSO>("Assets/_Project/Configs/BiomeCatalog.asset");
            AudioCatalogSO audioCfg = AssetDatabase.LoadAssetAtPath<AudioCatalogSO>("Assets/_Project/Configs/AudioCatalog.asset");
            WhaleSkinAnimationSO defaultSkin = AssetDatabase.LoadAssetAtPath<WhaleSkinAnimationSO>("Assets/_Project/Configs/Skins/SkinAnim_default.asset");
            GameObject playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Player.prefab");

            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            camGo.transform.position = new Vector3(4f, FollowCamera2D.DefaultYOffsetUnits, -10f);
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = FollowCamera2D.ReferenceOrthoSize;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color32(4, 10, 20, 255);
            camGo.AddComponent<AudioListener>();
            var followCam = camGo.AddComponent<FollowCamera2D>();

            var backdropGo = new GameObject("BiomeBackdrop");
            var backdrop = backdropGo.AddComponent<BiomeBackdropController>();

            var ambientGo = new GameObject("AmbientSeaFx");
            var ambient = ambientGo.AddComponent<AmbientSeaFxController>();

            var terrainGo = new GameObject("TerrainGenerator");
            var terrain = terrainGo.AddComponent<TerrainGenerator>();
            terrain.SetPlantSprites(
                AssetDatabase.LoadAssetAtPath<Sprite>("Assets/_Project/Art/plants/kelp.png"),
                AssetDatabase.LoadAssetAtPath<Sprite>("Assets/_Project/Art/plants/nori.png"),
                AssetDatabase.LoadAssetAtPath<Sprite>("Assets/_Project/Art/plants/seaweed.png"),
                AssetDatabase.LoadAssetAtPath<Sprite>("Assets/_Project/Art/plants/star_algae.png"));

            var dashGo = new GameObject("DashFx");
            var dashPool = dashGo.AddComponent<DashAfterimagePool>();

            var audioGo = new GameObject("AudioService");
            var audioSvc = audioGo.AddComponent<AudioService>();

            var playerGo = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab);
            playerGo.transform.position = Vector3.zero;
            var playerCtrl = playerGo.GetComponent<PlayerController>();

            // HUD
            var canvasGo = new GameObject("P3Canvas");
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingLayerName = "UI";
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1.0f;

            TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/_Project/Fonts/LXGWMarkerGothic-Regular SDF.asset");

            var hudGo = new GameObject("HudText");
            hudGo.transform.SetParent(canvasGo.transform, false);
            var hudRt = hudGo.AddComponent<RectTransform>();
            hudRt.anchorMin = new Vector2(0f, 1f);
            hudRt.anchorMax = new Vector2(1f, 1f);
            hudRt.pivot = new Vector2(0f, 1f);
            hudRt.anchoredPosition = new Vector2(20f, -16f);
            hudRt.sizeDelta = new Vector2(-40f, 110f);
            var hudTmp = hudGo.AddComponent<TextMeshProUGUI>();
            hudTmp.fontSize = 20f;
            hudTmp.color = Color.white;
            if (font != null) hudTmp.font = font;

            var ribbonGo = new GameObject("BiomeRibbonText");
            ribbonGo.transform.SetParent(canvasGo.transform, false);
            var ribRt = ribbonGo.AddComponent<RectTransform>();
            ribRt.anchorMin = new Vector2(0.5f, 1f);
            ribRt.anchorMax = new Vector2(0.5f, 1f);
            ribRt.pivot = new Vector2(0.5f, 1f);
            ribRt.anchoredPosition = new Vector2(0f, -120f);
            ribRt.sizeDelta = new Vector2(520f, 54f);
            var ribTmp = ribbonGo.AddComponent<TextMeshProUGUI>();
            ribTmp.fontSize = 28f;
            ribTmp.alignment = TextAlignmentOptions.Center;
            ribTmp.color = new Color(0.35f, 0.88f, 0.98f, 1f);
            if (font != null) ribTmp.font = font;

            var harnessGo = new GameObject("P3BiomeTestHarness");
            var harness = harnessGo.AddComponent<P3BiomeTestHarness>();
            var so = new SerializedObject(harness);
            so.FindProperty("gameConfig").objectReferenceValue = gameCfg;
            so.FindProperty("difficultyConfig").objectReferenceValue = diffCfg;
            so.FindProperty("biomeCatalog").objectReferenceValue = biomeCfg;
            so.FindProperty("audioCatalog").objectReferenceValue = audioCfg;
            so.FindProperty("fxCatalog").objectReferenceValue = fxCatalog;
            so.FindProperty("defaultSkin").objectReferenceValue = defaultSkin;
            so.FindProperty("player").objectReferenceValue = playerCtrl;
            so.FindProperty("followCamera").objectReferenceValue = followCam;
            so.FindProperty("dashFx").objectReferenceValue = dashPool;
            so.FindProperty("terrainGenerator").objectReferenceValue = terrain;
            so.FindProperty("backdrop").objectReferenceValue = backdrop;
            so.FindProperty("ambientFx").objectReferenceValue = ambient;
            so.FindProperty("audioService").objectReferenceValue = audioSvc;
            so.FindProperty("hudText").objectReferenceValue = hudTmp;
            so.FindProperty("biomeRibbonText").objectReferenceValue = ribTmp;
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.SaveScene(scene, P3ScenePath);
        }
    }
}
