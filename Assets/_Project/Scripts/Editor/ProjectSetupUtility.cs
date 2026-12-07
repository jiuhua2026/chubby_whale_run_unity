using System;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;

namespace ChubbyWhale.Editor
{
    /// <summary>
    /// Automates P0 project setup: TMP Essential Resources import, dynamic Chinese TMP_FontAsset
    /// generation, Sorting Layer verification, and Main.unity baseline creation.
    /// </summary>
    public static class ProjectSetupUtility
    {
        private const string FontsFolder = "Assets/_Project/Fonts";
        private const string MainScenePath = "Assets/_Project/Scenes/Main.unity";
        private const float CameraOrthoSize = 5.625f;

        private static readonly string[] RequiredSortingLayers =
        {
            "Backdrop",
            "AmbientBg",
            "TerrainFill",
            "TerrainTop",
            "WorldProps",
            "Hazards",
            "Player",
            "ChaseBoss",
            "VFXForeground",
            "UI"
        };

        [MenuItem("ChubbyWhale/Setup/Run P0 Setup")]
        public static void RunP0Setup()
        {
            bool importedTmpNow = ImportTmpEssentialResourcesIfNeeded();
            if (importedTmpNow || Shader.Find("TextMeshPro/Mobile/Distance Field") == null)
            {
                Debug.Log("[ChubbyWhale P0] TMP Essential Resources imported; scheduling font & scene setup after asset refresh...");
                EditorApplication.delayCall += CompleteP0Setup;
                return;
            }

            CompleteP0Setup();
        }

        private static void CompleteP0Setup()
        {
            if (Shader.Find("TextMeshPro/Mobile/Distance Field") == null)
            {
                Debug.LogError("[ChubbyWhale P0] TMP shader 'TextMeshPro/Mobile/Distance Field' not ready yet. Please click 'ChubbyWhale -> Setup -> Run P0 Setup' once more.");
                return;
            }

            EnsureChineseFontAsset(
                $"{FontsFolder}/LXGWMarkerGothic-Regular.ttf",
                $"{FontsFolder}/LXGWMarkerGothic-Regular SDF.asset");
            EnsureChineseFontAsset(
                $"{FontsFolder}/ZCOOLKuaiLe-Regular.ttf",
                $"{FontsFolder}/ZCOOLKuaiLe-Regular SDF.asset");

            ConfigureTmpFallback();
            EnsureMainScene();
            VerifyP0Baseline();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[ChubbyWhale P0] Setup and verification completed successfully.");
        }

        private static bool ImportTmpEssentialResourcesIfNeeded()
        {
            if (AssetDatabase.IsValidFolder("Assets/TextMesh Pro"))
            {
                return false;
            }

            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string packageCache = Path.Combine(projectRoot, "Library", "PackageCache");
            if (!Directory.Exists(packageCache))
            {
                Debug.LogWarning("[ChubbyWhale P0] PackageCache directory not found.");
                return false;
            }

            string[] pkgMatches = Directory.GetFiles(
                packageCache,
                "TMP Essential Resources.unitypackage",
                SearchOption.AllDirectories);

            if (pkgMatches.Length == 0)
            {
                Debug.LogWarning("[ChubbyWhale P0] TMP Essential Resources.unitypackage not found.");
                return false;
            }

            AssetDatabase.ImportPackage(pkgMatches[0], false);
            AssetDatabase.Refresh();
            Debug.Log("[ChubbyWhale P0] Imported TMP Essential Resources.");
            return true;
        }

        private static void EnsureChineseFontAsset(string ttfAssetPath, string outputAssetPath)
        {
            if (AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(outputAssetPath) != null)
            {
                return;
            }

            Font sourceFont = AssetDatabase.LoadAssetAtPath<Font>(ttfAssetPath);
            if (sourceFont == null)
            {
                throw new InvalidOperationException($"Source font not found at {ttfAssetPath}");
            }

            TMP_FontAsset fontAsset = TMP_FontAsset.CreateFontAsset(
                sourceFont,
                90,
                9,
                GlyphRenderMode.SDFAA,
                1024,
                1024,
                AtlasPopulationMode.Dynamic,
                true);

            if (fontAsset == null)
            {
                throw new InvalidOperationException($"Failed to create TMP_FontAsset from {ttfAssetPath}");
            }

            string baseName = Path.GetFileNameWithoutExtension(ttfAssetPath);
            fontAsset.name = $"{baseName} SDF";

            AssetDatabase.CreateAsset(fontAsset, outputAssetPath);

            if (fontAsset.atlasTextures != null && fontAsset.atlasTextures.Length > 0 && fontAsset.atlasTextures[0] != null)
            {
                fontAsset.atlasTextures[0].name = $"{baseName} Atlas";
                AssetDatabase.AddObjectToAsset(fontAsset.atlasTextures[0], fontAsset);
            }

            if (fontAsset.material != null)
            {
                fontAsset.material.name = $"{baseName} Material";
                AssetDatabase.AddObjectToAsset(fontAsset.material, fontAsset);
            }

            EditorUtility.SetDirty(fontAsset);
            AssetDatabase.SaveAssets();
            Debug.Log($"[ChubbyWhale P0] Created dynamic TMP_FontAsset: {outputAssetPath}");
        }

        private static void ConfigureTmpFallback()
        {
            TMP_FontAsset primary = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(
                $"{FontsFolder}/LXGWMarkerGothic-Regular SDF.asset");
            TMP_FontAsset secondary = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(
                $"{FontsFolder}/ZCOOLKuaiLe-Regular SDF.asset");

            TMP_Settings settings = TMP_Settings.instance != null
                ? TMP_Settings.instance
                : AssetDatabase.LoadAssetAtPath<TMP_Settings>("Assets/TextMesh Pro/Resources/TMP Settings.asset");

            if (primary != null && settings != null)
            {
                SerializedObject so = new SerializedObject(settings);
                SerializedProperty defaultFontProp = so.FindProperty("m_defaultFontAsset");
                if (defaultFontProp != null)
                {
                    defaultFontProp.objectReferenceValue = primary;
                    so.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(settings);
                }
            }

            if (primary != null && secondary != null)
            {
                if (primary.fallbackFontAssetTable == null)
                {
                    primary.fallbackFontAssetTable = new System.Collections.Generic.List<TMP_FontAsset>();
                }

                if (!primary.fallbackFontAssetTable.Contains(secondary))
                {
                    primary.fallbackFontAssetTable.Add(secondary);
                    EditorUtility.SetDirty(primary);
                }
            }
        }

        private static void EnsureMainScene()
        {
            if (File.Exists(Path.GetFullPath(Path.Combine(Application.dataPath, "..", MainScenePath))))
            {
                return;
            }

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            GameObject camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            camGo.transform.position = new Vector3(0f, 0f, -10f);
            Camera cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = CameraOrthoSize;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color32(10, 22, 38, 255);
            camGo.AddComponent<AudioListener>();

            GameObject canvasGo = new GameObject("MainCanvas");
            Canvas canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingLayerName = "UI";
            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1.0f;
            canvasGo.AddComponent<GraphicRaycaster>();

            EditorSceneManager.SaveScene(scene, MainScenePath);
            Debug.Log($"[ChubbyWhale P0] Created baseline scene: {MainScenePath}");
        }

        [MenuItem("ChubbyWhale/Setup/Verify P0 Baseline")]
        public static void VerifyP0Baseline()
        {
            foreach (string layerName in RequiredSortingLayers)
            {
                int id = SortingLayer.NameToID(layerName);
                if (id == 0 && !string.Equals(layerName, "Default", StringComparison.Ordinal))
                {
                    throw new InvalidOperationException($"Missing Sorting Layer: {layerName}");
                }
            }

            string[] sampleSprites =
            {
                "Assets/_Project/Art/terrain/top_01.png",
                "Assets/_Project/Art/biomes/bioluminescent/terrain/top_01.png",
                "Assets/_Project/Art/biomes/glacial/terrain/top_01.png",
                "Assets/_Project/Art/biomes/thermal/terrain/top_01.png"
            };

            foreach (string spritePath in sampleSprites)
            {
                Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(spritePath);
                if (sprite == null)
                {
                    throw new InvalidOperationException($"Sprite failed to load: {spritePath}");
                }

                if (Mathf.Abs(sprite.pixelsPerUnit - 64f) > 0.01f)
                {
                    throw new InvalidOperationException($"Sprite PPU mismatch at {spritePath}: {sprite.pixelsPerUnit}");
                }

                if (sprite.texture.filterMode != FilterMode.Point)
                {
                    throw new InvalidOperationException($"Sprite filterMode mismatch at {spritePath}: {sprite.texture.filterMode}");
                }

                if (Mathf.Abs(sprite.bounds.size.x - 1f) > 0.01f || Mathf.Abs(sprite.bounds.size.y - 1f) > 0.01f)
                {
                    Debug.Log($"[ChubbyWhale P0] Note: {spritePath} bounds = {sprite.bounds.size}");
                }
            }

            TMP_FontAsset primary = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(
                $"{FontsFolder}/LXGWMarkerGothic-Regular SDF.asset");
            if (primary == null)
            {
                throw new InvalidOperationException("Primary Chinese TMP_FontAsset missing.");
            }

            const string testChars = "沉船蓝渊荧光藻海沟寒流冰晶渊深渊热泉裂谷";
            bool added = primary.TryAddCharacters(testChars, out string missing);
            if (!added || !string.IsNullOrEmpty(missing))
            {
                throw new InvalidOperationException($"TMP Chinese glyph verification failed. Missing: {missing}");
            }

            // Keep dynamic asset clean after verification or save verified glyphs.
            Debug.Log("[ChubbyWhale P0] Verified Sorting Layers (10), PPU=64 Point sprites, and Chinese TMP glyph coverage.");
        }
    }
}
