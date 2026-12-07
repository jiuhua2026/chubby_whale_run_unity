using System;
using System.Collections.Generic;
using System.IO;
using ChubbyWhale.CameraSystem;
using ChubbyWhale.Config;
using ChubbyWhale.Player;
using ChubbyWhale.Services;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ChubbyWhale.Editor
{
    /// <summary>
    /// Bakes player frame JSON metadata into WhaleSkinAnimationSO assets, creates Player.prefab,
    /// and builds the P2_GreyboxTest.unity playtest scene.
    /// </summary>
    public static class P2AssetCreator
    {
        private const string SkinsConfigRoot = "Assets/_Project/Configs/Skins";
        private const string PrefabsRoot = "Assets/_Project/Prefabs";
        private const string GreyboxScenePath = "Assets/_Project/Scenes/P2_GreyboxTest.unity";

        [Serializable]
        private sealed class JsonFrameDto
        {
            public string file;
            public float w;
            public float h;
            public float anchorX;
            public float anchorY;
        }

        [Serializable]
        private sealed class JsonClipDto
        {
            public bool uniformHeight = true;
            public JsonFrameDto[] frames;
        }

        [MenuItem("ChubbyWhale/Setup/Create P2 Player & Greybox Scene")]
        public static void CreateP2AssetsAndGreybox()
        {
            EnsureFolder(SkinsConfigRoot);
            EnsureFolder(PrefabsRoot);

            WhaleSkinAnimationSO defaultSkin = BakeSkinAsset("default", "Assets/_Project/Art", $"{SkinsConfigRoot}/SkinAnim_default.asset");
            WhaleSkinAnimationSO cozySkin = BakeSkinAsset("cozy_knit", "Assets/_Project/Art/skins/cozy_knit", $"{SkinsConfigRoot}/SkinAnim_cozy_knit.asset");

            GameObject playerPrefab = CreateOrUpdatePlayerPrefab(defaultSkin);
            BuildGreyboxScene(playerPrefab, defaultSkin, cozySkin);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[ChubbyWhale P2] Baked 2 skin animation assets, created Player.prefab, and built P2_GreyboxTest.unity.");
        }

        private static WhaleSkinAnimationSO BakeSkinAsset(string skinId, string baseArtDir, string outputAssetPath)
        {
            WhaleSkinAnimationSO asset = AssetDatabase.LoadAssetAtPath<WhaleSkinAnimationSO>(outputAssetPath);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<WhaleSkinAnimationSO>();
                AssetDatabase.CreateAsset(asset, outputAssetPath);
            }

            asset.skinId = skinId;
            asset.run = BakeClip("run", baseArtDir);
            asset.jump = BakeClip("jump", baseArtDir);
            asset.slide = BakeClip("slide", baseArtDir);

            EditorUtility.SetDirty(asset);
            return asset;
        }

        private static WhaleAnimClipData BakeClip(string action, string baseArtDir)
        {
            string dir = $"{baseArtDir}/{action}";
            string jsonAssetPath = $"{dir}/{action}.json";
            string fullJsonPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", jsonAssetPath));
            if (!File.Exists(fullJsonPath))
            {
                dir = $"Assets/_Project/Art/{action}";
                jsonAssetPath = $"{dir}/{action}.json";
                fullJsonPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", jsonAssetPath));
            }

            string jsonText = File.ReadAllText(fullJsonPath);
            JsonClipDto dto = JsonUtility.FromJson<JsonClipDto>(jsonText);

            var clip = new WhaleAnimClipData
            {
                action = action,
                uniformHeight = dto != null ? dto.uniformHeight : true
            };

            if (dto?.frames == null || dto.frames.Length == 0)
            {
                return clip;
            }

            var frames = new List<WhaleAnimFrame>(dto.frames.Length);
            var heights = new List<float>(dto.frames.Length);

            foreach (JsonFrameDto f in dto.frames)
            {
                string spritePath = $"{dir}/{f.file}";
                Sprite sp = AssetDatabase.LoadAssetAtPath<Sprite>(spritePath);
                if (sp == null)
                {
                    Debug.LogWarning($"[ChubbyWhale P2] Missing frame sprite: {spritePath}");
                    continue;
                }

                float h = sp.texture != null ? sp.texture.height : f.h;
                float w = sp.texture != null ? sp.texture.width : f.w;
                heights.Add(h);
                frames.Add(new WhaleAnimFrame
                {
                    sprite = sp,
                    widthPx = w,
                    heightPx = h,
                    anchorXPx = f.anchorX,
                    anchorYPx = f.anchorY
                });
            }

            clip.frames = frames.ToArray();
            clip.medianHeightPx = ComputeMedian(heights);
            return clip;
        }

        private static float ComputeMedian(List<float> values)
        {
            if (values.Count == 0) return 0f;
            values.Sort();
            int mid = values.Count / 2;
            return values.Count % 2 == 1
                ? values[mid]
                : (values[mid - 1] + values[mid]) * 0.5f;
        }

        private static GameObject CreateOrUpdatePlayerPrefab(WhaleSkinAnimationSO defaultSkin)
        {
            string prefabPath = $"{PrefabsRoot}/Player.prefab";
            var root = new GameObject("Player");
            int playerLayer = LayerMask.NameToLayer("Player");
            root.layer = playerLayer >= 0 ? playerLayer : 6;

            var col = root.AddComponent<BoxCollider2D>();
            col.size = new Vector2(44f / 64f, 104f / 64f);
            col.offset = new Vector2(0f, (104f / 64f) * 0.5f);

            var rb = root.AddComponent<Rigidbody2D>();
            rb.bodyType = RigidbodyType2D.Kinematic;
            rb.gravityScale = 0f;
            rb.useFullKinematicContacts = true;
            rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            rb.constraints = RigidbodyConstraints2D.FreezeRotation;

            var spriteGo = new GameObject("Sprite");
            spriteGo.transform.SetParent(root.transform, false);
            var sr = spriteGo.AddComponent<SpriteRenderer>();
            sr.sortingLayerName = "Player";
            sr.sortingOrder = 2;
            if (defaultSkin != null && defaultSkin.run.frames.Length > 0)
            {
                sr.sprite = defaultSkin.run.frames[0].sprite;
            }

            var controller = root.AddComponent<PlayerController>();
            GameConfigSO gameCfg = AssetDatabase.LoadAssetAtPath<GameConfigSO>("Assets/_Project/Configs/GameConfig.asset");
            DifficultyConfigSO diffCfg = AssetDatabase.LoadAssetAtPath<DifficultyConfigSO>("Assets/_Project/Configs/DifficultyConfig.asset");

            var so = new SerializedObject(controller);
            so.FindProperty("gameConfig").objectReferenceValue = gameCfg;
            so.FindProperty("difficultyConfig").objectReferenceValue = diffCfg;
            so.FindProperty("spriteRenderer").objectReferenceValue = sr;
            so.FindProperty("defaultSkin").objectReferenceValue = defaultSkin;
            so.ApplyModifiedPropertiesWithoutUndo();

            GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            UnityEngine.Object.DestroyImmediate(root);
            return saved;
        }

        private static void BuildGreyboxScene(GameObject playerPrefab, WhaleSkinAnimationSO defaultSkin, WhaleSkinAnimationSO cozySkin)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            GameConfigSO gameCfg = AssetDatabase.LoadAssetAtPath<GameConfigSO>("Assets/_Project/Configs/GameConfig.asset");
            DifficultyConfigSO diffCfg = AssetDatabase.LoadAssetAtPath<DifficultyConfigSO>("Assets/_Project/Configs/DifficultyConfig.asset");
            AudioCatalogSO audioCfg = AssetDatabase.LoadAssetAtPath<AudioCatalogSO>("Assets/_Project/Configs/AudioCatalog.asset");

            // Camera
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            camGo.transform.position = new Vector3(4f, FollowCamera2D.DefaultYOffsetUnits, -10f);
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = FollowCamera2D.ReferenceOrthoSize;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color32(10, 22, 38, 255);
            camGo.AddComponent<AudioListener>();
            var followCam = camGo.AddComponent<FollowCamera2D>();

            // DashFx in world space
            var dashGo = new GameObject("DashFx");
            var dashPool = dashGo.AddComponent<DashAfterimagePool>();

            // AudioService
            var audioGo = new GameObject("AudioService");
            var audioSvc = audioGo.AddComponent<AudioService>();

            // Player instance
            var playerGo = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab);
            playerGo.transform.position = Vector3.zero;
            var playerCtrl = playerGo.GetComponent<PlayerController>();

            // Greybox Platforms (repeating loop track across 0..220 u)
            var worldRoot = new GameObject("GreyboxTrack");
            Sprite squareSprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/_Project/Art/terrain/fill_seamless.png");

            // Start runway: [-10 .. 26] at y = 0
            CreateGroundBlock(worldRoot.transform, "Runway_Start", 8f, -1f, 36f, 2f, squareSprite, new Color(0.24f, 0.42f, 0.56f));
            // 3u chasm: [26 .. 29], landing [29 .. 45]
            CreateGroundBlock(worldRoot.transform, "Platform_After3uChasm", 37f, -1f, 16f, 2f, squareSprite, new Color(0.24f, 0.42f, 0.56f));
            // Overhead beam (66px = 1.03125u clearance above y=0) at x = 36
            CreateHazardBlock(worldRoot.transform, "Overhead_66px", 36f, 1.03125f + 1f, 2f, 2f, squareSprite, new Color(0.95f, 0.45f, 0.25f), "greybox_overhead");
            CreateNearMissGate(worldRoot.transform, "Gate_Overhead", 36f, 0.5f, 1.5f, 1.0f);

            // 4u chasm: [45 .. 49], landing [49 .. 80]
            CreateGroundBlock(worldRoot.transform, "Platform_After4uChasm", 64.5f, -1f, 31f, 2f, squareSprite, new Color(0.24f, 0.42f, 0.56f));
            // Low hazard 1x1 at x = 60
            CreateHazardBlock(worldRoot.transform, "LowHazard_1u", 60f, 0.5f, 1f, 1f, squareSprite, new Color(0.95f, 0.28f, 0.28f), "greybox_low");
            CreateNearMissGate(worldRoot.transform, "Gate_Low", 60f, 1.55f, 1.2f, 1.0f);

            // Elevated +1u step [80 .. 110] and long runway [110 .. 220]
            CreateGroundBlock(worldRoot.transform, "Platform_StepUp1u", 95f, -0.5f, 30f, 3f, squareSprite, new Color(0.28f, 0.48f, 0.62f));
            CreateGroundBlock(worldRoot.transform, "Runway_Long", 165f, -1f, 110f, 2f, squareSprite, new Color(0.24f, 0.42f, 0.56f));

            // HUD Canvas
            var canvasGo = new GameObject("GreyboxCanvas");
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingLayerName = "UI";
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1.0f;

            var textGo = new GameObject("StatusText");
            textGo.transform.SetParent(canvasGo.transform, false);
            var rt = textGo.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(24f, -20f);
            rt.sizeDelta = new Vector2(-48f, 120f);
            var tmp = textGo.AddComponent<TextMeshProUGUI>();
            tmp.fontSize = 22f;
            tmp.color = Color.white;
            TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/_Project/Fonts/LXGWMarkerGothic-Regular SDF.asset");
            if (font != null) tmp.font = font;

            // Harness
            var harnessGo = new GameObject("P2GreyboxHarness");
            var harness = harnessGo.AddComponent<P2GreyboxHarness>();
            var so = new SerializedObject(harness);
            so.FindProperty("gameConfig").objectReferenceValue = gameCfg;
            so.FindProperty("difficultyConfig").objectReferenceValue = diffCfg;
            so.FindProperty("audioCatalog").objectReferenceValue = audioCfg;
            so.FindProperty("defaultSkin").objectReferenceValue = defaultSkin;
            so.FindProperty("cozyKnitSkin").objectReferenceValue = cozySkin;
            so.FindProperty("player").objectReferenceValue = playerCtrl;
            so.FindProperty("followCamera").objectReferenceValue = followCam;
            so.FindProperty("dashFx").objectReferenceValue = dashPool;
            so.FindProperty("audioService").objectReferenceValue = audioSvc;
            so.FindProperty("statusText").objectReferenceValue = tmp;
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.SaveScene(scene, GreyboxScenePath);
        }

        private static void CreateGroundBlock(Transform parent, string blockName, float cx, float cy, float w, float h, Sprite sprite, Color tint)
        {
            var go = new GameObject(blockName);
            go.layer = 0; // Default ground layer matching PlayerController.worldGroundMask
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(cx, cy, 0f);
            Vector2 unitSize = sprite != null ? (Vector2)sprite.bounds.size : Vector2.one;
            go.transform.localScale = new Vector3(w / unitSize.x, h / unitSize.y, 1f);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.color = tint;
            sr.sortingLayerName = "TerrainFill";
            go.AddComponent<BoxCollider2D>();
        }

        private static void CreateHazardBlock(Transform parent, string blockName, float cx, float cy, float w, float h, Sprite sprite, Color tint, string kind)
        {
            var go = new GameObject(blockName);
            int hazardLayer = LayerMask.NameToLayer("Hazard");
            go.layer = hazardLayer >= 0 ? hazardLayer : 7;
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(cx, cy, 0f);
            Vector2 unitSize = sprite != null ? (Vector2)sprite.bounds.size : Vector2.one;
            go.transform.localScale = new Vector3(w / unitSize.x, h / unitSize.y, 1f);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.color = tint;
            sr.sortingLayerName = "Hazards";
            var col = go.AddComponent<BoxCollider2D>();
            col.isTrigger = true;
            var trigger = go.AddComponent<P2GreyboxHazardTrigger>();
            var so = new SerializedObject(trigger);
            so.FindProperty("hazardKind").stringValue = kind;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void CreateNearMissGate(Transform parent, string gateName, float cx, float cy, float w, float h)
        {
            var go = new GameObject(gateName);
            int hazardLayer = LayerMask.NameToLayer("Hazard");
            go.layer = hazardLayer >= 0 ? hazardLayer : 7;
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(cx, cy, 0f);
            var col = go.AddComponent<BoxCollider2D>();
            col.isTrigger = true;
            col.size = new Vector2(w, h);
            var trigger = go.AddComponent<P2GreyboxHazardTrigger>();
            var so = new SerializedObject(trigger);
            so.FindProperty("hazardKind").stringValue = "nearmiss_gate";
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void EnsureFolder(string folderPath)
        {
            if (AssetDatabase.IsValidFolder(folderPath)) return;
            string[] parts = folderPath.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = $"{current}/{parts[i]}";
                if (!AssetDatabase.IsValidFolder(next))
                {
                    AssetDatabase.CreateFolder(current, parts[i]);
                }
                current = next;
            }
        }
    }
}
