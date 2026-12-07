using ChubbyWhale.CameraSystem;
using ChubbyWhale.Chase;
using ChubbyWhale.Config;
using ChubbyWhale.Player;
using ChubbyWhale.Services;
using ChubbyWhale.UI;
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
    /// Builds Assets/_Project/Scenes/P4_ChaseTest.unity with DeathWall, Chaser,
    /// BossProjectilePool, ChaseDirector, ChaseVignetteFx, TerrainGenerator, and Player wired.
    /// </summary>
    public static class P4AssetCreator
    {
        private const string P4ScenePath = "Assets/_Project/Scenes/P4_ChaseTest.unity";
        private const string ChaserOutlineMatPath = "Assets/_Project/Shaders/ChaserOutline.mat";

        [MenuItem("ChubbyWhale/Setup/Create P4 Chase Test Scene")]
        public static void CreateP4TestScene()
        {
            AssetDatabase.ImportAsset("Assets/_Project/Art/fx/dust.png", ImportAssetOptions.ForceUpdate);
            AssetDatabase.ImportAsset("Assets/_Project/Art/fx/bubble.png", ImportAssetOptions.ForceUpdate);
            AssetDatabase.ImportAsset("Assets/_Project/Art/fx/chase/dark_explosion.png", ImportAssetOptions.ForceUpdate);
            AssetDatabase.ImportAsset("Assets/_Project/Art/fx/wall/pressure_wave.png", ImportAssetOptions.ForceUpdate);
            AssetDatabase.ImportAsset("Assets/_Project/Art/fx/action/obstacle_break.png", ImportAssetOptions.ForceUpdate);
            AssetDatabase.ImportAsset("Assets/_Project/Art/intro/title_splash_2x.png", ImportAssetOptions.ForceUpdate);
            Material outlineMat = EnsureChaserOutlineMaterial();

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            GameConfigSO gameCfg = AssetDatabase.LoadAssetAtPath<GameConfigSO>("Assets/_Project/Configs/GameConfig.asset");
            DifficultyConfigSO diffCfg = AssetDatabase.LoadAssetAtPath<DifficultyConfigSO>("Assets/_Project/Configs/DifficultyConfig.asset");
            BiomeCatalogSO biomeCfg = AssetDatabase.LoadAssetAtPath<BiomeCatalogSO>("Assets/_Project/Configs/BiomeCatalog.asset");
            AudioCatalogSO audioCfg = AssetDatabase.LoadAssetAtPath<AudioCatalogSO>("Assets/_Project/Configs/AudioCatalog.asset");
            FxCatalogSO fxCfg = AssetDatabase.LoadAssetAtPath<FxCatalogSO>("Assets/_Project/Configs/FxCatalog.asset");
            WhaleSkinAnimationSO defaultSkin = AssetDatabase.LoadAssetAtPath<WhaleSkinAnimationSO>("Assets/_Project/Configs/Skins/SkinAnim_default.asset");
            GameObject playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Player.prefab");

            // Camera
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

            // Backdrop, Ambient, Terrain, DashFX, Audio
            var backdropGo = new GameObject("BiomeBackdrop");
            var backdrop = backdropGo.AddComponent<BiomeBackdropController>();

            var ambientGo = new GameObject("AmbientSeaFx");
            var ambient = ambientGo.AddComponent<AmbientSeaFxController>();

            var terrainGo = new GameObject("TerrainGenerator");
            var terrain = terrainGo.AddComponent<TerrainGenerator>();
            Sprite starAlgae = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/_Project/Art/plants/star_algae.png");
            terrain.SetPlantSprites(
                AssetDatabase.LoadAssetAtPath<Sprite>("Assets/_Project/Art/plants/kelp.png"),
                AssetDatabase.LoadAssetAtPath<Sprite>("Assets/_Project/Art/plants/nori.png"),
                AssetDatabase.LoadAssetAtPath<Sprite>("Assets/_Project/Art/plants/seaweed.png"),
                starAlgae);

            var dashGo = new GameObject("DashFx");
            var dashPool = dashGo.AddComponent<DashAfterimagePool>();

            var audioGo = new GameObject("AudioService");
            var audioSvc = audioGo.AddComponent<AudioService>();

            // Player
            var playerGo = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab);
            playerGo.transform.position = Vector3.zero;
            var playerCtrl = playerGo.GetComponent<PlayerController>();

            // P4 Chase Entities
            var wallGo = new GameObject("DeathWall");
            var deathWall = wallGo.AddComponent<DeathWallController>();

            var chaserGo = new GameObject("Chaser");
            var chaser = chaserGo.AddComponent<ChaserController>();
            chaser.SetSprites(
                LoadSpriteSeries("Assets/_Project/Art/chaser_run/chaser_run", 8),
                LoadSpriteSeries("Assets/_Project/Art/chaser_bite/chaser_bite", 4),
                LoadSpriteSeries("Assets/_Project/Art/chaser_cast/chaser_cast", 4),
                AssetDatabase.LoadAssetAtPath<Sprite>("Assets/_Project/Art/fx/bubble.png"),
                AssetDatabase.LoadAssetAtPath<Sprite>("Assets/_Project/Art/fx/dust.png"));
            chaser.SetOutlineMaterial(outlineMat);

            var projGo = new GameObject("BossProjectilePool");
            var projPool = projGo.AddComponent<BossProjectilePool>();
            projPool.SetSprites(
                AssetDatabase.LoadAssetAtPath<Sprite>("Assets/_Project/Art/boss_proj/proj_low.png"),
                AssetDatabase.LoadAssetAtPath<Sprite>("Assets/_Project/Art/boss_proj/proj_mid.png"),
                AssetDatabase.LoadAssetAtPath<Sprite>("Assets/_Project/Art/boss_proj/proj_high.png"),
                starAlgae);

            var directorGo = new GameObject("ChaseDirector");
            var director = directorGo.AddComponent<ChaseDirector>();

            // UI + Chase Vignette
            var canvasGo = new GameObject("P4Canvas");
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingLayerName = "UI";
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1.0f;

            var vigGo = new GameObject("ChaseVignette");
            vigGo.transform.SetParent(canvasGo.transform, false);
            var vigRt = vigGo.AddComponent<RectTransform>();
            vigRt.anchorMin = Vector2.zero;
            vigRt.anchorMax = Vector2.one;
            vigRt.offsetMin = Vector2.zero;
            vigRt.offsetMax = Vector2.zero;
            var vignette = vigGo.AddComponent<ChaseVignetteFx>();

            TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/_Project/Fonts/LXGWMarkerGothic-Regular SDF.asset");

            var hudGo = new GameObject("HudText");
            hudGo.transform.SetParent(canvasGo.transform, false);
            var hudRt = hudGo.AddComponent<RectTransform>();
            hudRt.anchorMin = new Vector2(0f, 1f);
            hudRt.anchorMax = new Vector2(1f, 1f);
            hudRt.pivot = new Vector2(0f, 1f);
            hudRt.anchoredPosition = new Vector2(20f, -16f);
            hudRt.sizeDelta = new Vector2(-40f, 120f);
            var hudTmp = hudGo.AddComponent<TextMeshProUGUI>();
            hudTmp.fontSize = 20f;
            hudTmp.color = Color.white;
            if (font != null) hudTmp.font = font;

            var bannerGo = new GameObject("BannerText");
            bannerGo.transform.SetParent(canvasGo.transform, false);
            var banRt = bannerGo.AddComponent<RectTransform>();
            banRt.anchorMin = new Vector2(0.5f, 1f);
            banRt.anchorMax = new Vector2(0.5f, 1f);
            banRt.pivot = new Vector2(0.5f, 1f);
            banRt.anchoredPosition = new Vector2(0f, -135f);
            banRt.sizeDelta = new Vector2(680f, 54f);
            var banTmp = bannerGo.AddComponent<TextMeshProUGUI>();
            banTmp.fontSize = 28f;
            banTmp.alignment = TextAlignmentOptions.Center;
            banTmp.color = new Color(1.0f, 0.36f, 0.56f, 1f);
            if (font != null) banTmp.font = font;

            // Harness
            var harnessGo = new GameObject("P4ChaseTestHarness");
            var harness = harnessGo.AddComponent<P4ChaseTestHarness>();
            var so = new SerializedObject(harness);
            so.FindProperty("gameConfig").objectReferenceValue = gameCfg;
            so.FindProperty("difficultyConfig").objectReferenceValue = diffCfg;
            so.FindProperty("biomeCatalog").objectReferenceValue = biomeCfg;
            so.FindProperty("audioCatalog").objectReferenceValue = audioCfg;
            so.FindProperty("fxCatalog").objectReferenceValue = fxCfg;
            so.FindProperty("defaultSkin").objectReferenceValue = defaultSkin;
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
            so.FindProperty("hudText").objectReferenceValue = hudTmp;
            so.FindProperty("bannerText").objectReferenceValue = banTmp;
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.SaveScene(scene, P4ScenePath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[ChubbyWhale P4] Built P4_ChaseTest.unity.");
        }

        private static Material EnsureChaserOutlineMaterial()
        {
            Shader shader = Shader.Find("ChubbyWhale/ChaserOutline");
            if (shader == null)
            {
                Debug.LogWarning("[ChubbyWhale P4] ChubbyWhale/ChaserOutline shader not found yet.");
                return null;
            }

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(ChaserOutlineMatPath);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, ChaserOutlineMatPath);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
                EditorUtility.SetDirty(mat);
            }
            return mat;
        }

        private static Sprite[] LoadSpriteSeries(string prefixPath, int count)
        {
            var result = new Sprite[count];
            for (int i = 0; i < count; i++)
            {
                string path = $"{prefixPath}_{i + 1:D2}.png";
                result[i] = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                if (result[i] == null)
                {
                    Debug.LogWarning($"[ChubbyWhale P4] Missing sprite: {path}");
                }
            }
            return result;
        }
    }
}
