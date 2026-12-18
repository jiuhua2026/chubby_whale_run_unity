using UnityEngine;

namespace ChubbyWhale.Config
{
    public enum AmbientMoteStyle
    {
        None = 0,
        Spores = 1,
        Crystals = 2,
        Embers = 3
    }

    /// <summary>
    /// Visual palette, ambient FX style, and bound sprites for a single sea biome.
    /// </summary>
    [CreateAssetMenu(fileName = "Biome_New", menuName = "ChubbyWhale/Config/BiomeConfig")]
    public sealed class BiomeConfigSO : ScriptableObject
    {
        [Header("Identity")]
        public string id = "classic";
        public string displayName = "沉船蓝渊";
        public string subtitle = "深海礁岩 · 沉船遗迹";

        [Header("Backdrop & Water Colors")]
        public Color rockTint = Color.white;
        public Color fallbackRockTint = Color.white;
        public Color silTint = Color.white;
        public Color fallbackSilTint = Color.white;
        public Color hazeColor = new Color(0.012f, 0.031f, 0.063f, 1f);
        public Color abyssColor = new Color(0.008f, 0.020f, 0.043f, 1f);

        [Header("Terrain Colors")]
        public Color fillTint = Color.white;
        public Color fallbackFillTint = Color.white;
        public Color topTint = Color.white;
        public Color fallbackTopTint = Color.white;

        [Header("Ambient FX & UI")]
        public Color ambientFishTint = new Color(0.58f, 0.76f, 0.88f, 1f);
        public Color ambientJellyTint = new Color(0.54f, 0.74f, 0.88f, 1f);
        public Color ambientBubbleTint = new Color(0.55f, 0.75f, 0.89f, 1f);
        public Color ambientMoteColor = new Color(0.45f, 0.85f, 1.00f, 0.0f);
        public AmbientMoteStyle ambientMoteStyle = AmbientMoteStyle.None;
        public Color bannerAccent = new Color(0.35f, 0.88f, 0.98f, 1f);

        [Header("Backdrop Sprites")]
        public Sprite deepRock;
        public Sprite farSilhouettes;
        public bool hasCustomBackdrop = true;

        [Header("Terrain Sprites")]
        public Sprite fill;
        public Sprite[] topVariants = new Sprite[4];
        public Sprite wallL;
        public Sprite wallR;
        public Sprite cornerOutL;
        public Sprite cornerOutR;
        public Sprite cornerInL;
        public Sprite cornerInR;
        public Sprite chasmLipL;
        public Sprite chasmLipR;
        public bool hasCustomTerrain = true;

        [Header("Hazard Sprites (4 Low + 4 Overhead + 4 Overhead Extensions)")]
        public Sprite[] lowHazards = new Sprite[4];
        public Sprite[] overHazards = new Sprite[4];
        public Sprite[] overHazardExts = new Sprite[4];

        [Header("Biome-specific encounters")]
        public Sprite[] specialSprites = System.Array.Empty<Sprite>();

        public Sprite SpecialSprite(string key)
        {
            foreach (var sprite in specialSprites)
                if (sprite != null && sprite.name == key) return sprite;
            return null;
        }

        public Color EffectiveRockTint => hasCustomBackdrop ? rockTint : fallbackRockTint;
        public Color EffectiveSilTint => hasCustomBackdrop ? silTint : fallbackSilTint;
        public Color EffectiveFillTint => hasCustomTerrain ? fillTint : fallbackFillTint;
        public Color EffectiveTopTint => hasCustomTerrain ? topTint : fallbackTopTint;
    }
}
