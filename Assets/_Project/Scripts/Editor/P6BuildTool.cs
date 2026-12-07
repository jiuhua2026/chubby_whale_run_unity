using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.U2D;
using UnityEngine;
using UnityEngine.U2D;

namespace ChubbyWhale.Editor
{
    /// <summary>
    /// P6 Production tooling: packs SpriteAtlas assets for GPU batching, enforces 1280x720
    /// standalone window settings, and exports Windows x64 Desktop (.exe) & WebGL builds.
    /// </summary>
    public static class P6BuildTool
    {
        private const string AtlasDir = "Assets/_Project/Configs/Atlases";
        private const string WindowsBuildExe = "Builds/Windows/大肥鱼快跑/大肥鱼快跑.exe";
        private const string WebGlBuildDir = "Builds/WebGL";

        [MenuItem("ChubbyWhale/Setup/Create P6 SpriteAtlas Assets")]
        public static void CreateSpriteAtlases()
        {
            if (!EnsureNotPlaying("Create P6 SpriteAtlas Assets")) return;
            if (!AssetDatabase.IsValidFolder(AtlasDir))
            {
                AssetDatabase.CreateFolder("Assets/_Project/Configs", "Atlases");
            }

            EditorSettings.spritePackerMode = SpritePackerMode.AlwaysOnAtlas;

            var atlases = new List<SpriteAtlas>(3)
            {
                // Keep manual-UV tiled ground/wall/top/bg textures standalone (never pack into Atlas).
                // Only SpriteRenderer hazards & plants go into TerrainAndBiomes.spriteatlas.
                BuildAtlasAsset("TerrainAndBiomes.spriteatlas",
                    "Assets/_Project/Art/hazard",
                    "Assets/_Project/Art/plants",
                    "Assets/_Project/Art/biomes/bioluminescent/hazard",
                    "Assets/_Project/Art/biomes/glacial/hazard",
                    "Assets/_Project/Art/biomes/thermal/hazard"),

                BuildAtlasAsset("ActorsAndFx.spriteatlas",
                    "Assets/_Project/Art/run",
                    "Assets/_Project/Art/jump",
                    "Assets/_Project/Art/slide",
                    "Assets/_Project/Art/skins/cozy_knit/run",
                    "Assets/_Project/Art/skins/cozy_knit/jump",
                    "Assets/_Project/Art/skins/cozy_knit/slide",
                    "Assets/_Project/Art/chaser_run",
                    "Assets/_Project/Art/chaser_bite",
                    "Assets/_Project/Art/chaser_cast",
                    "Assets/_Project/Art/boss_proj"),

                BuildAtlasAsset("UiAndShop.spriteatlas",
                    "Assets/_Project/Art/ui",
                    "Assets/_Project/Art/shop")
            };

            SpriteAtlasUtility.PackAtlases(atlases.ToArray(), EditorUserBuildSettings.activeBuildTarget);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[P6BuildTool] Packed 3 SpriteAtlas assets (AlwaysOnAtlas enabled).");
        }

        [MenuItem("ChubbyWhale/Build/Build Windows x64 Desktop (1280x720)")]
        public static void BuildWindowsDesktop()
        {
            if (!EnsureNotPlaying("Build Windows x64 Desktop (1280x720)")) return;
            P5AssetCreator.CreateP5CatalogAndMainScene();
            CreateSpriteAtlases();
            ConfigureStandaloneSettings();

            string dir = Path.GetDirectoryName(WindowsBuildExe);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            var options = new BuildPlayerOptions
            {
                scenes = new[] { P5AssetCreator.MainScenePath },
                locationPathName = WindowsBuildExe,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result == BuildResult.Succeeded)
            {
                ulong mb = report.summary.totalSize / (1024UL * 1024UL);
                Debug.Log($"[P6BuildTool] Windows x64 build SUCCEEDED ({mb} MB): {Path.GetFullPath(WindowsBuildExe)}");
                EditorUtility.RevealInFinder(Path.GetFullPath(WindowsBuildExe));
            }
            else
            {
                Debug.LogError($"[P6BuildTool] Windows x64 build FAILED: {report.summary.result} (errors={report.summary.totalErrors})");
            }
        }

        [MenuItem("ChubbyWhale/Build/Build WebGL")]
        public static void BuildWebGl()
        {
            if (!EnsureNotPlaying("Build WebGL")) return;
            EnsureWebGlAssetOverrides();
            P5AssetCreator.CreateP5CatalogAndMainScene();
            CreateSpriteAtlases();
            Directory.CreateDirectory(WebGlBuildDir);
            string templateDataDir = Path.Combine(WebGlBuildDir, "TemplateData");
            if (Directory.Exists(templateDataDir))
            {
                Directory.Delete(templateDataDir, true);
            }

            ConfigureWebGlSettings();

            var options = new BuildPlayerOptions
            {
                scenes = new[] { P5AssetCreator.MainScenePath },
                locationPathName = WebGlBuildDir,
                target = BuildTarget.WebGL,
                options = BuildOptions.None
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result == BuildResult.Succeeded)
            {
                File.WriteAllText(Path.Combine(WebGlBuildDir, ".nojekyll"), string.Empty);
                Debug.Log($"[P6BuildTool] WebGL build SUCCEEDED: {Path.GetFullPath(WebGlBuildDir)}");
                EditorUtility.RevealInFinder(Path.GetFullPath(WebGlBuildDir));
            }
            else
            {
                Debug.LogError($"[P6BuildTool] WebGL build FAILED: {report.summary.result} (errors={report.summary.totalErrors})");
            }
        }

        private static void ConfigureWebGlSettings()
        {
            PlayerSettings.productName = "大肥鱼快跑";
            PlayerSettings.companyName = "ChubbyWhale";
            PlayerSettings.defaultWebScreenWidth = 1280;
            PlayerSettings.defaultWebScreenHeight = 720;
            PlayerSettings.runInBackground = true;
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Brotli;
            PlayerSettings.WebGL.decompressionFallback = true;
            if (Directory.Exists("Assets/WebGLTemplates/ChubbyWhale"))
            {
                PlayerSettings.WebGL.template = "PROJECT:ChubbyWhale";
            }
        }

        private static void EnsureWebGlAssetOverrides()
        {
            string[] texGuids = AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/_Project/Art" });
            for (int i = 0; i < texGuids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(texGuids[i]);
                if (!TextureImportPostprocessor.ShouldCompressOnWebGl(path)) continue;
                if (AssetImporter.GetAtPath(path) is TextureImporter ti)
                {
                    TextureImporterPlatformSettings w = ti.GetPlatformTextureSettings("WebGL");
                    int targetMax = path.EndsWith("/intro/title_splash_2x.png", System.StringComparison.OrdinalIgnoreCase)
                        ? 1024
                        : 4096;
                    if (!w.overridden || w.maxTextureSize != targetMax || !w.crunchedCompression)
                    {
                        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                    }
                }
            }

            string[] audioGuids = AssetDatabase.FindAssets("t:AudioClip", new[] { "Assets/_Project/Audio" });
            for (int i = 0; i < audioGuids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(audioGuids[i]);
                if (AssetImporter.GetAtPath(path) is AudioImporter ai)
                {
                    if (!ai.ContainsSampleSettingsOverride("WebGL"))
                    {
                        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                    }
                }
            }
        }

        private static bool EnsureNotPlaying(string actionName)
        {
            if (!EditorApplication.isPlaying && !EditorApplication.isPlayingOrWillChangePlaymode)
            {
                return true;
            }
            EditorUtility.DisplayDialog(
                "请先退出运行模式 (Play Mode)",
                $"检测到 Unity 当前正处于运行状态 (Play Mode)。\n请先点击顶部停止运行按钮 (▶) 退出后再执行「{actionName}」。",
                "知道了");
            Debug.LogWarning($"[P6BuildTool] Please stop Play Mode before running '{actionName}'.");
            return false;
        }

        private static SpriteAtlas BuildAtlasAsset(string fileName, params string[] folderPaths)
        {
            string assetPath = $"{AtlasDir}/{fileName}";
            SpriteAtlas atlas = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(assetPath);
            if (atlas == null)
            {
                atlas = new SpriteAtlas();
                AssetDatabase.CreateAsset(atlas, assetPath);
            }

            atlas.SetPackingSettings(new SpriteAtlasPackingSettings
            {
                blockOffset = 1,
                enableRotation = false,
                enableTightPacking = false,
                padding = 4
            });
            atlas.SetTextureSettings(new SpriteAtlasTextureSettings
            {
                readable = false,
                generateMipMaps = false,
                sRGB = true,
                filterMode = FilterMode.Point
            });

            bool compressWebGlAtlas = string.Equals(fileName, "UiAndShop.spriteatlas", System.StringComparison.OrdinalIgnoreCase);
            TextureImporterPlatformSettings webglAtlas = atlas.GetPlatformSettings("WebGL");
            webglAtlas.name = "WebGL";
            webglAtlas.overridden = compressWebGlAtlas;
            if (compressWebGlAtlas)
            {
                webglAtlas.maxTextureSize = 2048;
                webglAtlas.format = TextureImporterFormat.Automatic;
                webglAtlas.textureCompression = TextureImporterCompression.Compressed;
                webglAtlas.crunchedCompression = true;
                webglAtlas.compressionQuality = 85;
            }
            atlas.SetPlatformSettings(webglAtlas);

            UnityEngine.Object[] existing = atlas.GetPackables();
            if (existing != null && existing.Length > 0)
            {
                atlas.Remove(existing);
            }

            var toAdd = new List<UnityEngine.Object>(folderPaths.Length);
            for (int i = 0; i < folderPaths.Length; i++)
            {
                if (AssetDatabase.IsValidFolder(folderPaths[i]))
                {
                    UnityEngine.Object folderObj = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(folderPaths[i]);
                    if (folderObj != null) toAdd.Add(folderObj);
                }
            }
            if (toAdd.Count > 0)
            {
                atlas.Add(toAdd.ToArray());
            }

            EditorUtility.SetDirty(atlas);
            return atlas;
        }

        private static void ConfigureStandaloneSettings()
        {
            PlayerSettings.productName = "大肥鱼快跑";
            PlayerSettings.companyName = "ChubbyWhale";
            PlayerSettings.defaultIsNativeResolution = false;
            PlayerSettings.defaultScreenWidth = 1280;
            PlayerSettings.defaultScreenHeight = 720;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.allowFullscreenSwitch = true;
            PlayerSettings.runInBackground = true;

            Texture2D iconTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Project/Art/icon/icon.png");
            if (iconTex != null)
            {
                int[] sizes = PlayerSettings.GetIconSizes(NamedBuildTarget.Standalone, IconKind.Application);
                if (sizes != null && sizes.Length > 0)
                {
                    var icons = new Texture2D[sizes.Length];
                    for (int i = 0; i < icons.Length; i++) icons[i] = iconTex;
                    PlayerSettings.SetIcons(NamedBuildTarget.Standalone, icons, IconKind.Application);
                }
            }
        }
    }
}
