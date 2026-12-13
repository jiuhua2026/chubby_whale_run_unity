using System;
using System.Collections.Generic;
using UnityEngine;

namespace ChubbyWhale.UI
{
    /// <summary>
    /// Decoupled Raw Plant -> Prepped Semi-Finished -> Dish Assembly definitions
    /// for the Papa-style Whale Burger Shop. Designed so v1's pre-shift quick-prep
    /// can upgrade seamlessly into a persistent Prep Room inventory later.
    /// </summary>
    public static class PapaShopRecipes
    {
        public sealed class PrepStepDef
        {
            public readonly string PlantId;
            public readonly string RawName;
            public readonly string PreppedName;
            public readonly string ActionVerb;
            public readonly string PreppedLayerKey;
            public readonly int TapsRequired;
            public readonly Color AccentColor;

            public PrepStepDef(
                string plantId,
                string rawName,
                string preppedName,
                string actionVerb,
                string preppedLayerKey,
                int tapsRequired,
                Color accentColor)
            {
                PlantId = plantId;
                RawName = rawName;
                PreppedName = preppedName;
                ActionVerb = actionVerb;
                PreppedLayerKey = preppedLayerKey;
                TapsRequired = tapsRequired;
                AccentColor = accentColor;
            }
        }

        public sealed class BuildLayerDef
        {
            public readonly string Label;
            public readonly string LayerKey;
            public readonly float Scale;
            public readonly float OffsetX;
            public readonly float OffsetY; // Positive = UP in UGUI (relative to cutting board anchor)
            public readonly bool IsAutoBase;
            public readonly bool IsFrontMask;
            public readonly bool IsLiquidFill;
            public readonly bool CollapsesPreviousIntoSelf;
            public readonly string OverlayLayerKey; // e.g., snack_box_front drawn right after fries_pile

            public BuildLayerDef(
                string label,
                string layerKey,
                float scale,
                float offsetX,
                float offsetY,
                bool isAutoBase = false,
                bool isFrontMask = false,
                bool isLiquidFill = false,
                bool collapsesPreviousIntoSelf = false,
                string overlayLayerKey = null)
            {
                Label = label;
                LayerKey = layerKey;
                Scale = scale;
                OffsetX = offsetX;
                OffsetY = offsetY;
                IsAutoBase = isAutoBase;
                IsFrontMask = isFrontMask;
                IsLiquidFill = isLiquidFill;
                CollapsesPreviousIntoSelf = collapsesPreviousIntoSelf;
                OverlayLayerKey = overlayLayerKey;
            }
        }

        public sealed class DishRecipeDef
        {
            public readonly string DishId;
            public readonly bool NeedsFry;
            public readonly string FryItemName;
            public readonly string FryRawLayerKey;
            public readonly string FryCookedLayerKey;
            public readonly float FryDurationSec;
            public readonly string BasePackHint;
            public readonly BuildLayerDef[] BuildLayers;

            public DishRecipeDef(
                string dishId,
                bool needsFry,
                string fryItemName,
                string fryRawLayerKey,
                string fryCookedLayerKey,
                float fryDurationSec,
                string basePackHint,
                BuildLayerDef[] buildLayers)
            {
                DishId = dishId;
                NeedsFry = needsFry;
                FryItemName = fryItemName;
                FryRawLayerKey = fryRawLayerKey;
                FryCookedLayerKey = fryCookedLayerKey;
                FryDurationSec = fryDurationSec;
                BasePackHint = basePackHint;
                BuildLayers = buildLayers;
            }
        }

        public sealed class ShopPrepState
        {
            public readonly Dictionary<string, bool> PreppedPlants = new Dictionary<string, bool>(4);
            public bool HandPreppedAll;
            public float FreshTipBonus => HandPreppedAll ? 0.10f : 0f;

            public void Reset()
            {
                PreppedPlants.Clear();
                HandPreppedAll = false;
            }

            public void MarkPrepped(string plantId)
            {
                if (!string.IsNullOrEmpty(plantId))
                {
                    PreppedPlants[plantId] = true;
                }
            }
        }

        public static readonly PrepStepDef[] PrepSteps =
        {
            new PrepStepDef("kelp", "嫩海带", "翡翠海带叶", "快切", "kelp_leaf", 3, new Color(0.28f, 0.86f, 0.62f, 1f)),
            new PrepStepDef("seaweed", "脆海藻", "珊瑚生排 / 藻块", "压模", "patty_raw", 3, new Color(0.96f, 0.56f, 0.24f, 1f)),
            new PrepStepDef("nori", "深海紫菜", "烤紫菜片 / 紫菜条", "烘烤", "nori_sheet", 2, new Color(0.68f, 0.44f, 0.92f, 1f)),
            new PrepStepDef("star_algae", "星光藻", "靛蓝星光原液", "摇匀", "star_sauce", 2, new Color(0.36f, 0.72f, 1.00f, 1f))
        };

        private static readonly Dictionary<string, DishRecipeDef> RecipeMap = new Dictionary<string, DishRecipeDef>(6)
        {
            ["burger"] = new DishRecipeDef(
                "burger",
                needsFry: true,
                fryItemName: "珊瑚藻肉排",
                fryRawLayerKey: "patty_raw",
                fryCookedLayerKey: "patty_cooked",
                fryDurationSec: 3.4f,
                basePackHint: "小店免费常备：烘烤鲸堡底包",
                buildLayers: new[]
                {
                    new BuildLayerDef("鲸堡底包（常备）", "bun_bottom", 1.00f, 0f, 0f, isAutoBase: true),
                    new BuildLayerDef("金脆珊瑚排 (1)", "patty_cooked", 1.00f, 0f, 24f),
                    new BuildLayerDef("翡翠海带叶", "kelp_leaf", 1.02f, 0f, 46f),
                    new BuildLayerDef("金脆珊瑚排 (2)", "patty_cooked", 1.00f, 0f, 68f),
                    new BuildLayerDef("鲸鱼旗顶包", "bun_top", 1.00f, 0f, 112f)
                }),

            ["fries"] = new DishRecipeDef(
                "fries",
                needsFry: true,
                fryItemName: "深紫紫菜长条",
                fryRawLayerKey: "fries_pile",
                fryCookedLayerKey: "fries_pile",
                fryDurationSec: 2.9f,
                basePackHint: "小店免费常备：蓝白条纹薯条盒 + 蘸酱小盒",
                buildLayers: new[]
                {
                    new BuildLayerDef("蓝白薯条盒（常备）", "snack_box", 0.92f, -36f, 16f, isAutoBase: true),
                    new BuildLayerDef("酥脆深紫菜条", "fries_pile", 0.86f, -36f, 68f, overlayLayerKey: "snack_box_front"),
                    new BuildLayerDef("配餐小蘸酱盒", "dip_cup", 0.66f, 98f, -12f)
                }),

            ["nuggets"] = new DishRecipeDef(
                "nuggets",
                needsFry: true,
                fryItemName: "金脆珊瑚藻块",
                fryRawLayerKey: "nuggets_pile",
                fryCookedLayerKey: "nuggets_pile",
                fryDurationSec: 2.9f,
                basePackHint: "小店免费常备：深海粉红贝壳盒 + 蘸酱小盒",
                buildLayers: new[]
                {
                    new BuildLayerDef("粉红贝壳盒（常备）", "shell_box", 1.02f, -40f, 40f, isAutoBase: true),
                    new BuildLayerDef("金脆珊瑚藻块", "nuggets_pile", 0.84f, -40f, 10f),
                    new BuildLayerDef("配餐小蘸酱盒", "dip_cup", 0.66f, 108f, -16f)
                }),

            ["wrap"] = new DishRecipeDef(
                "wrap",
                needsFry: true,
                fryItemName: "手卷酥脆藻块",
                fryRawLayerKey: "nuggets_pile",
                fryCookedLayerKey: "nuggets_pile",
                fryDurationSec: 2.8f,
                basePackHint: "深紫紫菜皮打底，卷入翡翠海带与脆藻块",
                buildLayers: new[]
                {
                    new BuildLayerDef("烤紫菜皮铺底", "wrap_flat", 1.04f, 0f, 6f, isAutoBase: true),
                    new BuildLayerDef("翡翠海带叶", "kelp_leaf", 0.92f, 0f, 24f),
                    new BuildLayerDef("金脆藻块内馅", "nuggets_pile", 0.78f, 0f, 42f),
                    new BuildLayerDef("卷成海藻手卷！", "wrap_rolled", 0.96f, 0f, 54f, collapsesPreviousIntoSelf: true)
                }),

            ["soda"] = new DishRecipeDef(
                "soda",
                needsFry: false,
                fryItemName: string.Empty,
                fryRawLayerKey: string.Empty,
                fryCookedLayerKey: string.Empty,
                fryDurationSec: 0f,
                basePackHint: "小店免费常备：海螺高脚玻璃杯",
                buildLayers: new[]
                {
                    new BuildLayerDef("海螺高脚杯（常备）", "cup_empty", 0.88f, 0f, 68f, isAutoBase: true),
                    new BuildLayerDef("注入星光气泡冰液", "cup_ice_liquid", 0.88f, 0f, 68f, isLiquidFill: true),
                    new BuildLayerDef("双海星泡沫顶饰", "cup_topper", 0.78f, 0f, 148f)
                }),

            ["supreme"] = new DishRecipeDef(
                "supreme",
                needsFry: true,
                fryItemName: "双层珊瑚藻排",
                fryRawLayerKey: "patty_raw",
                fryCookedLayerKey: "patty_cooked",
                fryDurationSec: 3.8f,
                basePackHint: "小店免费常备：烘烤鲸堡底包 + 星尘顶包",
                buildLayers: new[]
                {
                    new BuildLayerDef("鲸堡底包（常备）", "bun_bottom", 1.00f, 0f, -4f, isAutoBase: true),
                    new BuildLayerDef("金脆珊瑚排 (1)", "patty_cooked", 1.00f, 0f, 20f),
                    new BuildLayerDef("翡翠海带叶", "kelp_leaf", 1.02f, 0f, 42f),
                    new BuildLayerDef("深紫烤紫菜片", "nori_sheet", 0.96f, 0f, 58f),
                    new BuildLayerDef("金脆珊瑚排 (2)", "patty_cooked", 1.00f, 0f, 78f),
                    new BuildLayerDef("靛蓝星光秘酱", "star_sauce", 0.94f, 0f, 96f),
                    new BuildLayerDef("星尘至尊顶包", "supreme_bun_top", 1.00f, 0f, 124f)
                })
        };

        public static DishRecipeDef GetRecipe(string dishId)
        {
            if (!string.IsNullOrEmpty(dishId) && RecipeMap.TryGetValue(dishId, out DishRecipeDef def))
            {
                return def;
            }
            return RecipeMap["burger"];
        }
    }
}
