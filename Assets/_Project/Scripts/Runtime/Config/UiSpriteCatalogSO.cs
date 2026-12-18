using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace ChubbyWhale.Config
{
    [Serializable]
    public struct UiButtonFamilySprites
    {
        public string family;
        public Sprite normal;
        public Sprite hover;
        public Sprite pressed;
    }

    [Serializable]
    public struct SkinPortraitSprites
    {
        public string skinId;
        public Sprite avatar;
        public Sprite preview;
    }

    [Serializable]
    public struct KeyedSpriteEntry
    {
        public string key;
        public Sprite sprite;
    }

    [Serializable]
    public struct CustomerSpritePair
    {
        public string customerId;
        public Sprite waitSprite;
        public Sprite eatSprite;
    }

    /// <summary>
    /// Centralized catalog of UI 9-slice frames, fonts, intro illustrations, skin portraits,
    /// and burger-shop sprites populated by Editor asset setup.
    /// </summary>
    [CreateAssetMenu(fileName = "UiSpriteCatalog", menuName = "ChubbyWhale/Config/UiSpriteCatalog")]
    public sealed class UiSpriteCatalogSO : ScriptableObject
    {
        [Header("Fonts")]
        public TMP_FontAsset displayFont;
        public TMP_FontAsset bodyFont;

        [Header("9-Slice Frames & Keycaps")]
        public Sprite panelFrame;
        public Sprite statSlot;
        public Sprite slotSlate;
        public Sprite slotSlateSelected;
        public Sprite slotSlateEquipped;
        public Sprite stageFrame;
        public Sprite shopBeamWood;
        public Sprite shopTraySlot;
        public Sprite shopTraySlotLit;
        public Sprite shopTraySlotCrisp;
        public Sprite keycapFrame;
        public Sprite keycapCyanFrame;

        [Header("HUD Icons & Tubes")]
        public Sprite whaleHud;
        public Sprite dashTubeBase;
        public Sprite dashTubeOverlay;
        public Sprite iconWarnAmber;
        public Sprite iconWarnChase;
        public Sprite warnRibbonAmber;
        public Sprite warnRibbonCrimson;
        public Sprite badgeBite;
        public Sprite badgeChasm;
        public Sprite badgeWall;

        [Header("Button Families (slate, aqua, amber, jade, crimson)")]
        public List<UiButtonFamilySprites> buttonFamilies = new List<UiButtonFamilySprites>();

        [Header("Opening Intro & Title Splash")]
        public Sprite titleScreenBg;
        public Sprite titleSplash2x;
        public Texture2D introHorizonTex;
        public Texture2D fgKelpTex;
        public Sprite introBubbleSprite;
        public Sprite chaserWipeWave;
        public Sprite chaserWipeRush;
        public Sprite[] introBlueRun = new Sprite[8];
        public Sprite[] introCozyRun = new Sprite[8];
        public Sprite[] introBlackRun = new Sprite[8];

        [Header("Skins & Artworks")]
        public List<SkinPortraitSprites> skinPortraits = new List<SkinPortraitSprites>();

        [Header("Plants (UI Icons)")]
        public List<KeyedSpriteEntry> plantIcons = new List<KeyedSpriteEntry>();

        [Header("Burger Shop Sprites")]
        public Sprite shopBg;
        public Sprite shopFgBooth1;
        public Sprite shopFgBooth2;
        public Sprite shopFgCounter;
        public Sprite shopFgWindow;
        public Sprite stationBoard;
        public Sprite stationFryer1;
        public Sprite stationFryer2;
        public Sprite stationSoda;
        public Sprite trayWood;
        public Sprite coinShell;
        public Sprite badgeCrisp;
        public Sprite crewWelcome;
        public Sprite crewCook;
        public Sprite crewServe;
        public Sprite crewCheer;
        public List<KeyedSpriteEntry> dishSprites = new List<KeyedSpriteEntry>();
        public List<CustomerSpritePair> customerSprites = new List<CustomerSpritePair>();

        [Header("Papa Whale Shop Stations & Layers")]
        public Sprite shopStationOrder;
        public Sprite shopStationOrderFg;
        public Sprite shopStationManagerBg;
        public Sprite shopStationManagerFg;
        public Sprite shopStationFry;
        public Sprite shopStationBuild;
        public List<KeyedSpriteEntry> papaLayerSprites = new List<KeyedSpriteEntry>();

        public bool TryGetButtonFamily(string family, out UiButtonFamilySprites result)
        {
            for (int i = 0; i < buttonFamilies.Count; i++)
            {
                if (buttonFamilies[i].family == family)
                {
                    result = buttonFamilies[i];
                    return true;
                }
            }

            if (buttonFamilies.Count > 0)
            {
                result = buttonFamilies[0];
                return true;
            }

            result = default;
            return false;
        }

        public SkinPortraitSprites GetSkinPortrait(string skinId)
        {
            for (int i = 0; i < skinPortraits.Count; i++)
            {
                if (skinPortraits[i].skinId == skinId)
                {
                    return skinPortraits[i];
                }
            }

            return skinPortraits.Count > 0 ? skinPortraits[0] : default;
        }

        public Sprite GetPlantIcon(string plantId)
        {
            for (int i = 0; i < plantIcons.Count; i++)
            {
                if (plantIcons[i].key == plantId) return plantIcons[i].sprite;
            }
            return null;
        }

        public Sprite GetDishSprite(string dishId)
        {
            for (int i = 0; i < dishSprites.Count; i++)
            {
                if (dishSprites[i].key == dishId) return dishSprites[i].sprite;
            }
            return null;
        }

        public CustomerSpritePair GetCustomerSprites(string customerId)
        {
            for (int i = 0; i < customerSprites.Count; i++)
            {
                if (customerSprites[i].customerId == customerId) return customerSprites[i];
            }
            return customerSprites.Count > 0 ? customerSprites[0] : default;
        }

        public Sprite GetPapaLayerSprite(string layerKey)
        {
            for (int i = 0; i < papaLayerSprites.Count; i++)
            {
                if (papaLayerSprites[i].key == layerKey) return papaLayerSprites[i].sprite;
            }
            return null;
        }
    }
}
