using System.Collections.Generic;
using ChubbyWhale.Config;
using UnityEditor;
using UnityEngine;

namespace ChubbyWhale.Editor
{
    /// <summary>
    /// Creates and populates P1 ScriptableObject assets under Assets/_Project/Configs/
    /// using the exact constants, colors, and sprite bindings from the Godot source.
    /// </summary>
    public static class P1AssetCreator
    {
        private const string ConfigsRoot = "Assets/_Project/Configs";
        private const string BiomesRoot = "Assets/_Project/Configs/Biomes";
        private const string ArtRoot = "Assets/_Project/Art";
        private const string AudioRoot = "Assets/_Project/Audio";

        private static readonly (string key, string relPath)[] SfxBindings =
        {
            ("jump", "sfx/sfx_jump.wav"),
            ("heavy_land", "sfx/sfx_heavy_land.ogg"),
            ("near_miss", "sfx_near_miss.wav"),
            ("dash_ready", "sfx_dash_ready.wav"),
            ("dash", "sfx_dash.wav"),
            ("hit", "sfx/sfx_hit.ogg"),
            ("fall", "sfx/sfx_fall.ogg"),
            ("chase_warning", "chase_warning.wav"),
            ("chase_heartbeat", "chase_heartbeat.wav"),
            ("chase_bite", "sfx/chase_bite.ogg"),
            ("ui_move", "sfx/ui_move.wav"),
            ("ui_confirm", "sfx/ui_confirm.wav"),
            ("intro_buildup", "intro_buildup.wav"),
            ("intro_whoosh", "intro_whoosh.wav"),
            ("intro_impact", "intro_impact.wav"),
            ("shop_cook", "sfx/shop_cook.wav"),
            ("shop_crisp", "sfx/shop_crisp.wav"),
            ("shop_serve", "sfx/shop_serve.wav"),
            ("shop_coin", "sfx/shop_coin.wav"),
            ("shop_zone_cue", "sfx/shop_zone_cue.wav"),
            ("shield_break", "sfx/sfx_shield_break.wav"),
            ("harvest", "sfx/sfx_harvest.wav"),
            ("counter", "sfx/sfx_counter.wav"),
            ("bubble_spring", "sfx/sfx_bubble_spring.wav"),
            ("ice_break", "sfx/sfx_ice_break.wav"),
            ("vent", "sfx/sfx_vent.wav"),
            ("abyss", "sfx/sfx_abyss.wav"),
            ("record", "sfx/sfx_record.wav"),
            ("shop_ticket", "sfx/sfx_shop_ticket.wav"),
            ("shop_fry", "sfx/sfx_shop_fry.wav"),
            ("shop_meal", "sfx/sfx_shop_meal.wav"),
            ("biome_shift", "sfx/sfx_biome_shift.wav")
        };

        private static readonly (string key, string relPath, float baseDb)[] BgmBindings =
        {
            ("menu", "bgm/bgm_menu.mp3", -15.0f),
            ("run", "bgm/bgm_run.mp3", -9.2f),
            ("chase", "bgm/bgm_chase.ogg", -13.6f),
            ("enrage_intro", "bgm/bgm_enrage_intro.wav", -12.3f),
            ("enrage", "bgm/bgm_enrage_loop.wav", -12.3f),
            ("shop", "bgm/bgm_shop.wav", -7.3f)
        };

        private static readonly string[] ClassicLowPaths =
        {
            $"{ArtRoot}/hazard/hazard_low_shiprib.png",
            $"{ArtRoot}/hazard/hazard_low_anchor.png",
            $"{ArtRoot}/hazard/hazard_low_barrels.png",
            $"{ArtRoot}/hazard/hazard_low_crate.png"
        };

        private static readonly string[] ClassicOverPaths =
        {
            $"{ArtRoot}/hazard/hazard_over_mast.png",
            $"{ArtRoot}/hazard/hazard_over_ribs.png",
            $"{ArtRoot}/hazard/hazard_over_chain.png",
            $"{ArtRoot}/hazard/hazard_over_hoist.png"
        };

        private static readonly string[] ClassicOverExtPaths =
        {
            $"{ArtRoot}/hazard/hazard_over_mast_ext.png",
            $"{ArtRoot}/hazard/hazard_over_ribs_ext.png",
            $"{ArtRoot}/hazard/hazard_over_chain_ext.png",
            $"{ArtRoot}/hazard/hazard_over_hoist_ext.png"
        };

        [MenuItem("ChubbyWhale/Setup/Create P1 Config Assets")]
        public static void CreateP1ConfigAssets()
        {
            EnsureFolder(ConfigsRoot);
            EnsureFolder(BiomesRoot);

            GameConfigSO gameConfig = LoadOrCreateAsset<GameConfigSO>($"{ConfigsRoot}/GameConfig.asset");
            EditorUtility.SetDirty(gameConfig);

            DifficultyConfigSO diffConfig = LoadOrCreateAsset<DifficultyConfigSO>($"{ConfigsRoot}/DifficultyConfig.asset");
            EditorUtility.SetDirty(diffConfig);

            var biomes = new List<BiomeConfigSO>
            {
                BuildClassicBiome(),
                BuildBioluminescentBiome(),
                BuildGlacialBiome(),
                BuildThermalBiome()
            };

            BiomeCatalogSO catalog = LoadOrCreateAsset<BiomeCatalogSO>($"{ConfigsRoot}/BiomeCatalog.asset");
            catalog.zoneSpanMeters = 550;
            catalog.zoneSpanCols = 550;
            catalog.classicId = "classic";
            catalog.biomes = biomes;
            EditorUtility.SetDirty(catalog);

            BuildAudioCatalog();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[ChubbyWhale P1] Created/updated GameConfig, DifficultyConfig, 4 BiomeConfig assets, BiomeCatalog, and AudioCatalog.");
        }

        private static void BuildAudioCatalog()
        {
            AudioCatalogSO audio = LoadOrCreateAsset<AudioCatalogSO>($"{ConfigsRoot}/AudioCatalog.asset");
            audio.sfxEntries = new List<SfxEntry>(SfxBindings.Length);
            foreach ((string key, string relPath) in SfxBindings)
            {
                string fullPath = $"{AudioRoot}/{relPath}";
                AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(fullPath);
                if (clip == null)
                {
                    Debug.LogWarning($"[ChubbyWhale P1] Missing SFX clip: {fullPath}");
                }
                audio.sfxEntries.Add(new SfxEntry { key = key, clip = clip });
            }

            audio.bgmEntries = new List<BgmEntry>(BgmBindings.Length);
            foreach ((string key, string relPath, float baseDb) in BgmBindings)
            {
                string fullPath = $"{AudioRoot}/{relPath}";
                AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(fullPath);
                if (clip == null)
                {
                    Debug.LogWarning($"[ChubbyWhale P1] Missing BGM clip: {fullPath}");
                }
                audio.bgmEntries.Add(new BgmEntry { key = key, clip = clip, baseDb = baseDb });
            }

            EditorUtility.SetDirty(audio);
        }

        private static BiomeConfigSO BuildClassicBiome()
        {
            BiomeConfigSO b = LoadOrCreateAsset<BiomeConfigSO>($"{BiomesRoot}/Biome_Classic.asset");
            b.id = "classic";
            b.displayName = "沉船蓝渊";
            b.subtitle = "深海礁岩 · 沉船遗迹";
            b.rockTint = new Color(0.92f, 1.00f, 1.12f, 1f);
            b.fallbackRockTint = b.rockTint;
            b.silTint = Color.white;
            b.fallbackSilTint = Color.white;
            b.hazeColor = new Color(0.012f, 0.031f, 0.063f, 1f);
            b.abyssColor = new Color(0.008f, 0.020f, 0.043f, 1f);
            b.fillTint = Color.white;
            b.fallbackFillTint = Color.white;
            b.topTint = Color.white;
            b.fallbackTopTint = Color.white;
            b.ambientFishTint = new Color(0.58f, 0.76f, 0.88f, 1f);
            b.ambientJellyTint = new Color(0.54f, 0.74f, 0.88f, 1f);
            b.ambientBubbleTint = new Color(0.55f, 0.75f, 0.89f, 1f);
            b.ambientMoteColor = new Color(0.45f, 0.85f, 1.00f, 0.0f);
            b.ambientMoteStyle = AmbientMoteStyle.None;
            b.bannerAccent = new Color(0.35f, 0.88f, 0.98f, 1f);
            BindBiomeSprites(b, customDir: null);
            EditorUtility.SetDirty(b);
            return b;
        }

        private static BiomeConfigSO BuildBioluminescentBiome()
        {
            BiomeConfigSO b = LoadOrCreateAsset<BiomeConfigSO>($"{BiomesRoot}/Biome_Bioluminescent.asset");
            b.id = "bioluminescent";
            b.displayName = "荧光藻海沟";
            b.subtitle = "幽光浮游 · 荧光藻带";
            b.rockTint = new Color(0.94f, 1.00f, 1.08f, 1f);
            b.fallbackRockTint = new Color(0.76f, 0.90f, 1.18f, 1f);
            b.silTint = new Color(0.96f, 1.02f, 1.06f, 1f);
            b.fallbackSilTint = new Color(0.74f, 0.98f, 1.05f, 1f);
            b.hazeColor = new Color(0.012f, 0.038f, 0.070f, 1f);
            b.abyssColor = new Color(0.007f, 0.022f, 0.048f, 1f);
            b.fillTint = Color.white;
            b.fallbackFillTint = new Color(0.86f, 0.92f, 1.08f, 1f);
            b.topTint = Color.white;
            b.fallbackTopTint = new Color(0.74f, 1.12f, 0.98f, 1f);
            b.ambientFishTint = new Color(0.46f, 0.90f, 0.84f, 1f);
            b.ambientJellyTint = new Color(0.54f, 1.00f, 0.84f, 1f);
            b.ambientBubbleTint = new Color(0.44f, 0.94f, 0.88f, 1f);
            b.ambientMoteColor = new Color(0.38f, 1.00f, 0.82f, 0.62f);
            b.ambientMoteStyle = AmbientMoteStyle.Spores;
            b.bannerAccent = new Color(0.32f, 0.96f, 0.80f, 1f);
            BindBiomeSprites(b, $"{ArtRoot}/biomes/bioluminescent");
            EditorUtility.SetDirty(b);
            return b;
        }

        private static BiomeConfigSO BuildGlacialBiome()
        {
            BiomeConfigSO b = LoadOrCreateAsset<BiomeConfigSO>($"{BiomesRoot}/Biome_Glacial.asset");
            b.id = "glacial";
            b.displayName = "寒流冰晶渊";
            b.subtitle = "极光寒流 · 冰晶断崖";
            b.rockTint = new Color(0.95f, 1.02f, 1.08f, 1f);
            b.fallbackRockTint = new Color(0.84f, 0.98f, 1.16f, 1f);
            b.silTint = new Color(0.98f, 1.02f, 1.06f, 1f);
            b.fallbackSilTint = new Color(0.86f, 1.02f, 1.15f, 1f);
            b.hazeColor = new Color(0.016f, 0.039f, 0.070f, 1f);
            b.abyssColor = new Color(0.010f, 0.025f, 0.050f, 1f);
            b.fillTint = Color.white;
            b.fallbackFillTint = new Color(0.92f, 1.02f, 1.12f, 1f);
            b.topTint = Color.white;
            b.fallbackTopTint = new Color(0.88f, 1.08f, 1.16f, 1f);
            b.ambientFishTint = new Color(0.68f, 0.88f, 1.00f, 1f);
            b.ambientJellyTint = new Color(0.72f, 0.92f, 1.00f, 1f);
            b.ambientBubbleTint = new Color(0.76f, 0.95f, 1.00f, 1f);
            b.ambientMoteColor = new Color(0.78f, 0.96f, 1.00f, 0.60f);
            b.ambientMoteStyle = AmbientMoteStyle.Crystals;
            b.bannerAccent = new Color(0.62f, 0.92f, 1.00f, 1f);
            BindBiomeSprites(b, $"{ArtRoot}/biomes/glacial");
            EditorUtility.SetDirty(b);
            return b;
        }

        private static BiomeConfigSO BuildThermalBiome()
        {
            BiomeConfigSO b = LoadOrCreateAsset<BiomeConfigSO>($"{BiomesRoot}/Biome_Thermal.asset");
            b.id = "thermal";
            b.displayName = "深渊热泉裂谷";
            b.subtitle = "黑曜玄岩 · 琥珀热泉";
            b.rockTint = new Color(1.02f, 0.95f, 0.98f, 1f);
            b.fallbackRockTint = new Color(1.10f, 0.78f, 0.84f, 1f);
            b.silTint = new Color(1.02f, 0.95f, 0.96f, 1f);
            b.fallbackSilTint = new Color(1.12f, 0.82f, 0.76f, 1f);
            b.hazeColor = new Color(0.034f, 0.018f, 0.030f, 1f);
            b.abyssColor = new Color(0.020f, 0.010f, 0.020f, 1f);
            b.fillTint = Color.white;
            b.fallbackFillTint = new Color(1.04f, 0.88f, 0.90f, 1f);
            b.topTint = Color.white;
            b.fallbackTopTint = new Color(1.10f, 0.88f, 0.72f, 1f);
            b.ambientFishTint = new Color(0.76f, 0.62f, 0.70f, 1f);
            b.ambientJellyTint = new Color(0.88f, 0.70f, 0.52f, 1f);
            b.ambientBubbleTint = new Color(0.98f, 0.74f, 0.42f, 1f);
            b.ambientMoteColor = new Color(1.00f, 0.74f, 0.34f, 0.58f);
            b.ambientMoteStyle = AmbientMoteStyle.Embers;
            b.bannerAccent = new Color(0.98f, 0.74f, 0.36f, 1f);
            BindBiomeSprites(b, $"{ArtRoot}/biomes/thermal");
            EditorUtility.SetDirty(b);
            return b;
        }

        private static void BindBiomeSprites(BiomeConfigSO b, string customDir)
        {
            string special = $"{ArtRoot}/biomes/{b.id}/special";
            if (AssetDatabase.IsValidFolder(special))
            {
                var paths = System.Array.ConvertAll(AssetDatabase.FindAssets("t:Sprite", new[] { special }), AssetDatabase.GUIDToAssetPath);
                System.Array.Sort(paths, System.StringComparer.Ordinal);
                b.specialSprites = System.Array.ConvertAll(paths, path => AssetDatabase.LoadAssetAtPath<Sprite>(path));
            }

            b.deepRock = LoadSprite(customDir != null ? $"{customDir}/bg/deep_rock.png" : null, $"{ArtRoot}/bg/deep_rock.png", out bool customRock);
            b.farSilhouettes = LoadSprite(customDir != null ? $"{customDir}/bg/far_silhouettes.png" : null, $"{ArtRoot}/bg/far_silhouettes.png", out bool customSil);
            b.hasCustomBackdrop = customDir == null || (customRock && customSil);

            b.fill = LoadSprite(customDir != null ? $"{customDir}/terrain/fill.png" : null, $"{ArtRoot}/terrain/fill_seamless.png", out bool customFill);
            b.topVariants = new Sprite[4];
            bool anyCustomTerrain = customFill;
            for (int i = 0; i < 4; i++)
            {
                string slot = $"top_0{i + 1}.png";
                b.topVariants[i] = LoadSprite(customDir != null ? $"{customDir}/terrain/{slot}" : null, $"{ArtRoot}/terrain/{slot}", out bool isCustom);
                anyCustomTerrain |= isCustom;
            }

            b.wallL = LoadSprite(customDir != null ? $"{customDir}/terrain/wall_l.png" : null, $"{ArtRoot}/terrain/wall_l.png", out _);
            b.wallR = LoadSprite(customDir != null ? $"{customDir}/terrain/wall_r.png" : null, $"{ArtRoot}/terrain/wall_r.png", out _);
            b.cornerOutL = LoadSprite(customDir != null ? $"{customDir}/terrain/corner_out_l.png" : null, $"{ArtRoot}/terrain/corner_out_l.png", out _);
            b.cornerOutR = LoadSprite(customDir != null ? $"{customDir}/terrain/corner_out_r.png" : null, $"{ArtRoot}/terrain/corner_out_r.png", out _);
            b.cornerInL = LoadSprite(customDir != null ? $"{customDir}/terrain/corner_in_l.png" : null, $"{ArtRoot}/terrain/corner_in_l.png", out _);
            b.cornerInR = LoadSprite(customDir != null ? $"{customDir}/terrain/corner_in_r.png" : null, $"{ArtRoot}/terrain/corner_in_r.png", out _);
            b.chasmLipL = LoadSprite(customDir != null ? $"{customDir}/terrain/chasm_lip_l.png" : null, $"{ArtRoot}/terrain/chasm_lip_l.png", out _);
            b.chasmLipR = LoadSprite(customDir != null ? $"{customDir}/terrain/chasm_lip_r.png" : null, $"{ArtRoot}/terrain/chasm_lip_r.png", out _);
            b.hasCustomTerrain = customDir == null || anyCustomTerrain;

            b.lowHazards = new Sprite[4];
            for (int i = 0; i < 4; i++)
            {
                b.lowHazards[i] = LoadSprite(customDir != null ? $"{customDir}/hazard/low_0{i + 1}.png" : null, ClassicLowPaths[i], out _);
            }

            b.overHazards = new Sprite[4];
            b.overHazardExts = new Sprite[4];
            for (int i = 0; i < 4; i++)
            {
                b.overHazards[i] = LoadSprite(customDir != null ? $"{customDir}/hazard/over_0{i + 1}.png" : null, ClassicOverPaths[i], out _);
                b.overHazardExts[i] = LoadSprite(customDir != null ? $"{customDir}/hazard/over_0{i + 1}_ext.png" : null, ClassicOverExtPaths[i], out _);
            }
        }

        private static Sprite LoadSprite(string customPath, string fallbackPath, out bool usedCustom)
        {
            if (!string.IsNullOrEmpty(customPath))
            {
                Sprite custom = AssetDatabase.LoadAssetAtPath<Sprite>(customPath);
                if (custom != null)
                {
                    usedCustom = true;
                    return custom;
                }
            }

            usedCustom = false;
            Sprite fallback = AssetDatabase.LoadAssetAtPath<Sprite>(fallbackPath);
            if (fallback == null)
            {
                Debug.LogWarning($"[ChubbyWhale P1] Missing sprite at {customPath ?? fallbackPath}");
            }
            return fallback;
        }

        private static T LoadOrCreateAsset<T>(string assetPath) where T : ScriptableObject
        {
            T existing = AssetDatabase.LoadAssetAtPath<T>(assetPath);
            if (existing != null)
            {
                return existing;
            }

            T created = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(created, assetPath);
            return created;
        }

        private static void EnsureFolder(string folderPath)
        {
            if (AssetDatabase.IsValidFolder(folderPath))
            {
                return;
            }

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
