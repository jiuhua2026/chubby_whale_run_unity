using System;
using System.Collections.Generic;

namespace ChubbyWhale.Config
{
    public readonly struct PlantCost
    {
        public readonly int Kelp;
        public readonly int Nori;
        public readonly int Seaweed;
        public readonly int StarAlgae;

        public PlantCost(int kelp = 0, int nori = 0, int seaweed = 0, int starAlgae = 0)
        {
            Kelp = kelp;
            Nori = nori;
            Seaweed = seaweed;
            StarAlgae = starAlgae;
        }
    }

    public sealed class DishDef
    {
        public readonly string Id;
        public readonly string Name;
        public readonly string Station;
        public readonly PlantCost Cost;
        public readonly int Price;
        public readonly float CookSec;
        public readonly string BuffId;
        public readonly string BuffName;
        public readonly string BuffDesc;

        public DishDef(string id, string name, string station, PlantCost cost, int price, float cookSec, string buffId, string buffName, string buffDesc)
        {
            Id = id;
            Name = name;
            Station = station;
            Cost = cost;
            Price = price;
            CookSec = cookSec;
            BuffId = buffId;
            BuffName = buffName;
            BuffDesc = buffDesc;
        }
    }

    public sealed class ShopUpgradeDef
    {
        public readonly string Id;
        public readonly string Name;
        public readonly int MaxLevel;
        public readonly int[] Costs;
        public readonly string[] Descriptions;

        public ShopUpgradeDef(string id, string name, int maxLevel, int[] costs, string[] descriptions)
        {
            Id = id;
            Name = name;
            MaxLevel = maxLevel;
            Costs = costs;
            Descriptions = descriptions;
        }
    }

    public sealed class ArtworkDef
    {
        public readonly string Id;
        public readonly string Name;
        public readonly string Desc;
        public readonly int UnlockAchievements;
        public readonly bool Playable;

        public ArtworkDef(string id, string name, string desc, int unlockAchievements, bool playable)
        {
            Id = id;
            Name = name;
            Desc = desc;
            UnlockAchievements = unlockAchievements;
            Playable = playable;
        }
    }

    public sealed class AchievementDef
    {
        public readonly string Id;
        public readonly string Name;
        public readonly string Desc;
        public readonly string Tag;
        public readonly string StatKey;
        public readonly int Target;
        public readonly int SubTarget;
        public readonly string Unit;

        public AchievementDef(string id, string name, string desc, string tag, string statKey, int target, string unit, int subTarget = 0)
        {
            Id = id;
            Name = name;
            Desc = desc;
            Tag = tag;
            StatKey = statKey;
            Target = target;
            Unit = unit;
            SubTarget = subTarget;
        }
    }

    public sealed class ShopCustomerDef
    {
        public readonly string Id;
        public readonly string Name;
        public readonly string SlotTag; // "window", "booth", "any"
        public readonly int MinDecorLv;
        public readonly float YOffset;
        public readonly string[] Preferred;
        public readonly float Patience;
        public readonly float TipMult;
        public readonly float CrispMult;
        public readonly float RushBonus;
        public readonly float DoubleOrderProb;
        public readonly string[] LinesWait;
        public readonly string[] LinesWaitCrew;
        public readonly string[] LinesEat;
        public readonly string[] LinesEatPlain;

        public ShopCustomerDef(
            string id, string name, string slotTag, int minDecorLv, float yOffset,
            string[] preferred, float patience, float tipMult,
            float crispMult = 1.0f, float rushBonus = 0.0f, float doubleOrderProb = 0.0f,
            string[] linesWait = null, string[] linesWaitCrew = null,
            string[] linesEat = null, string[] linesEatPlain = null)
        {
            Id = id;
            Name = name;
            SlotTag = slotTag;
            MinDecorLv = minDecorLv;
            YOffset = yOffset;
            Preferred = preferred ?? Array.Empty<string>();
            Patience = patience;
            TipMult = tipMult;
            CrispMult = crispMult;
            RushBonus = rushBonus;
            DoubleOrderProb = doubleOrderProb;
            LinesWait = linesWait ?? Array.Empty<string>();
            LinesWaitCrew = linesWaitCrew ?? Array.Empty<string>();
            LinesEat = linesEat ?? Array.Empty<string>();
            LinesEatPlain = linesEatPlain ?? Array.Empty<string>();
        }
    }

    /// <summary>
    /// Authoritative static definitions mirrored from ShopCatalog.gd and SkinCatalog.gd.
    /// </summary>
    public static class CoreCatalogs
    {
        public static readonly string[] BasicPlantIds = { "kelp", "nori", "seaweed" };
        public static readonly string[] AllPlantIds = { "kelp", "nori", "seaweed", "star_algae" };

        public static string GetPlantName(string plantId)
        {
            return plantId switch
            {
                "kelp" => "嫩海带",
                "nori" => "深海紫菜",
                "seaweed" => "脆海藻",
                "star_algae" => "星光藻",
                _ => plantId ?? string.Empty
            };
        }

        public static readonly IReadOnlyList<DishDef> Dishes = new[]
        {
            new DishDef("burger", "脆藻双层堡", "fryer", new PlantCost(kelp: 2, seaweed: 1), 12, 3.0f, "shield", "防撞护体", "下局开局自带 1 层水泡护盾，抵消 1 次碰障减速"),
            new DishDef("fries", "海苔咔嚓长条", "fryer", new PlantCost(nori: 2), 7, 2.6f, "power_dash", "冲刺增压", "下局 Space 冲刺冲击波对一阶段黑鲸娘造成 2 格伤害"),
            new DishDef("nuggets", "海藻脆脆块", "fryer", new PlantCost(seaweed: 2), 8, 2.6f, "fast_charge", "快充势能", "下局擦身势能上限降为 2 格，更快攒满 Space 冲刺"),
            new DishDef("wrap", "双拼海带海草卷", "board", new PlantCost(kelp: 2, nori: 2, seaweed: 1), 18, 3.0f, "streamline", "流线身法", "下局滑铲更轻快，碰障后的速度恢复更快"),
            new DishDef("soda", "星光藻皇特饮", "soda", new PlantCost(seaweed: 2, starAlgae: 1), 26, 3.2f, "star_luck", "星光眷顾", "下局二阶段星光藻掉率提至 22%，且跑酷得分 +20%"),
            new DishDef("supreme", "星光海藻至尊堡", "board", new PlantCost(kelp: 2, nori: 2, seaweed: 2, starAlgae: 1), 36, 3.5f, "supreme_surge", "王牌深潜", "下局自带 1 层水泡护盾 + 冲刺时长延长至 1.35 秒")
        };

        public static readonly IReadOnlyList<ShopUpgradeDef> ShopUpgrades = new[]
        {
            new ShopUpgradeDef("fryer", "厨房炸锅升级", 2, new[] { 120, 280 }, new[]
            {
                "升至双联恒温炸锅：可同时烹饪 2 份油炸菜，金脆完美区大幅拓宽",
                "升至大师金脆双锅：金脆区扩至半程超好拍中，全金脆菜品售价再 +10%"
            }),
            new ShopUpgradeDef("decor", "店面珊瑚装潢", 2, new[] { 100, 240 }, new[]
            {
                "暖光珊瑚雅座：全菜品小费 +10%，解锁灯笼鱼夜潜客与更多稀客",
                "金牌霓虹鲸堡：全菜品小费 +20%，顾客耐心 +20%，黑鲸娘高频微服私访"
            }),
            new ShopUpgradeDef("cooler", "深海鲸尾兜扩容", 3, new[] { 90, 180, 320 }, new[]
            {
                "解锁 +1 格星光藻专属位（3 常规 + 1 星光藻，共 4 格）",
                "扩容 +2 格常规植物位（5 常规 + 1 星光藻，共 6 格）",
                "再扩 +1 格星光藻专属位（5 常规 + 2 星光藻，共 7 格满配）"
            })
        };

        public static readonly IReadOnlyList<ArtworkDef> Artworks = new[]
        {
            new ArtworkDef("default", "深海女仆", "经典蓝白女仆装，轻灵畅游深海的初始伙伴。", 0, true),
            new ArtworkDef("cozy_knit", "暖冬针织", "米白麻花毛衣搭配鲸鱼小挎包，温暖柔软的冬日私服。", 3, true),
            new ArtworkDef("snow_cloak", "雪夜冰晶", "深蓝绒领雪花斗篷配毛绒耳罩，如深海星雪般静谧。", 6, false),
            new ArtworkDef("academy_plaid", "英伦学院", "藏青格纹报童帽与奶油白衬衫背带裙，轻快俏皮。", 10, false),
            new ArtworkDef("burger_crew", "鲸堡店员", "红白条纹制服与点餐耳麦，深海全勤打工人的荣耀。", 15, false),
            new ArtworkDef("santa_cloak", "圣夜铃铛", "红白绒边圣诞披风与铃铛结，献给甩尾大师的礼装。", 20, false)
        };

        public static readonly IReadOnlyList<AchievementDef> Achievements = new[]
        {
            new AchievementDef("ach_dive_300m", "初潜突围", "正常模式单局跑满 300 m", "历程", "best_run_dist_m", 300, "m"),
            new AchievementDef("ach_dive_600m", "深海长泳", "正常模式单局跑满 600 m", "历程", "best_run_dist_m", 600, "m"),
            new AchievementDef("ach_dive_1500m", "无底深潜者", "正常模式单局跑满 1500 m", "历程", "best_run_dist_m", 1500, "m"),
            new AchievementDef("ach_nohit_500m", "无伤游侠", "正常模式单局零撞障跑满 500 m", "技巧", "best_no_hit_dist_m", 500, "m"),
            new AchievementDef("ach_nearmiss_20", "贴脸舞者", "正常模式累计「擦身而过」20 次", "技巧", "total_near_misses", 20, "次"),
            new AchievementDef("ach_nearmiss_run_10", "刀尖圆舞曲", "正常模式单局内触发「擦身而过」10 次", "技巧", "best_run_near_misses", 10, "次"),
            new AchievementDef("ach_nearmiss_100", "浪尖舞王", "正常模式累计「擦身而过」100 次", "技巧", "total_near_misses", 100, "次"),
            new AchievementDef("ach_dash_15", "深海疾风", "正常模式累计发动「冲刺」15 次", "技巧", "total_dashes", 15, "次"),
            new AchievementDef("ach_dash_50", "涡轮鲸娘", "正常模式累计发动「冲刺」50 次", "技巧", "total_dashes", 50, "次"),
            new AchievementDef("ach_dash_run_8", "极限推进", "正常模式单局内发动「冲刺」8 次", "技巧", "best_run_dashes", 8, "次"),
            new AchievementDef("ach_master_1000m_5dash", "甩尾大师", "正常模式单局跑满 1000 m 且触发 5 次冲刺", "技巧", "combo_1000m_5dash", 1000, "m", 5),
            new AchievementDef("ach_chase_escape_1", "鲸口逃生", "正常模式首次成功摆脱黑鲸娘追击", "追击", "total_chases_survived", 1, "次"),
            new AchievementDef("ach_chase_escape_5", "追逐大师", "正常模式累计摆脱黑鲸娘追击 5 次", "追击", "total_chases_survived", 5, "次"),
            new AchievementDef("ach_runs_10", "深海常客", "正常模式累计完成跑酷 10 局", "历程", "total_runs", 10, "局"),
            new AchievementDef("ach_runs_30", "不倦旅鱼", "正常模式累计完成跑酷 30 局", "历程", "total_runs", 30, "局"),
            new AchievementDef("ach_total_5000m", "全勤打工鱼", "正常模式累计奔跑 5000 m", "历程", "total_dist_m", 5000, "m"),
            new AchievementDef("ach_total_15000m", "深海马拉松", "正常模式累计奔跑 15000 m", "历程", "total_dist_m", 15000, "m"),
            new AchievementDef("ach_easter_caught", "美味大肥鱼", "首次在正常模式被黑鲸娘追上咬住", "彩蛋", "caught_count", 1, "次"),
            new AchievementDef("ach_easter_chasm", "深渊观光客", "正常模式累计坠入断崖深渊 10 次", "彩蛋", "chasm_count", 10, "次"),
            new AchievementDef("ach_easter_wall", "海底散步家", "首次在正常模式被后方死亡边界吞没", "彩蛋", "wall_count", 1, "次"),
            new AchievementDef("ach_boss_enrage_1", "赤黑激怒者", "在困难模式首次将黑鲸娘打入红转黑锁血狂暴", "Boss", "total_boss_enrages", 1, "次"),
            new AchievementDef("ach_star_algae_1", "星光拾荒者", "在困难模式累计带回 3 份深渊星光藻", "Boss", "total_star_algae", 3, "份"),
            new AchievementDef("ach_proj_dodge_15", "暗流舞步", "累计躲过黑鲸娘二阶段右→左暗影弹幕 15 次", "Boss", "total_proj_dodged", 15, "次"),
            new AchievementDef("ach_shop_serve_10", "深海金牌店长", "在鲸堡小店累计服务 10 位海洋顾客", "小店", "shop_total_served", 10, "位"),
            new AchievementDef("ach_shop_crisp_5", "金脆节奏王", "在鲸堡小店累计做出 5 份★金脆特级菜品", "小店", "total_shop_crisp", 5, "份"),
            new AchievementDef("ach_shop_disguise_1", "墨镜封口费", "在鲸堡小店成功招待神秘「乔装黑鲸娘」", "小店", "shop_disguise_served", 1, "次")
        };

        public static readonly IReadOnlyList<ShopCustomerDef> ShopCustomers = new[]
        {
            new ShopCustomerDef("seahorse", "打工小海马", "window", 0, 0f,
                new[] { "fries", "wrap", "nuggets" }, 26f, 1.0f,
                linesWait: new[] { "赶着回珊瑚工位，来份快餐带走！", "脆一点，最好带金脆光泽~" },
                linesEat: new[] { "太香啦！噗噜噜回工位咯~", "满分脆度！明天继续冲！" }),
            new ShopCustomerDef("puffer", "河豚急救员", "window", 0, -2f,
                new[] { "fries", "nuggets" }, 18f, 1.05f, rushBonus: 0.20f,
                linesWait: new[] { "急诊换班就剩几分钟，炸物越快越好！", "耐心剩一半前出餐多给 +20% 加急费！" },
                linesEat: new[] { "呼——吸——吃饱元气满格！", "出餐飞快，加急赏金拿好！" }),
            new ShopCustomerDef("crab", "寄居蟹美食评委", "any", 0, 2f,
                new[] { "fries", "burger", "wrap", "nuggets" }, 26f, 1.0f, crispMult: 1.40f,
                linesWait: new[] { "我只认★金脆水准，火候差一点都不行。", "（推单片眼镜）让我品品你们炸锅功底！" },
                linesEat: new[] { "嗯！！金脆度毫无瑕疵，收下 1.4× 评委赏金！", "外酥内嫩，我宣布本日最佳！" },
                linesEatPlain: new[] { "唔…普通火候而已，小费照原价结咯。", "下次记得看准金区拍 Space！" }),
            new ShopCustomerDef("turtle", "海龟爷爷", "booth", 0, 4f,
                new[] { "burger", "wrap" }, 40f, 1.08f,
                linesWait: new[] { "不急不急，小店主慢慢做就好~", "老伴让我也尝尝鲸堡招牌菜。" },
                linesEat: new[] { "嗯~ 外酥里嫩，牙口真享福！", "慢火好味道，给小店点个赞！" }),
            new ShopCustomerDef("jelly", "水母姐妹", "booth", 0, -14f,
                new[] { "nuggets", "soda", "fries" }, 30f, 1.10f,
                linesWait: new[] { "想要能两个人分着吃的香脆小吃~", "飘呀飘~ 这边好香呀！" },
                linesEat: new[] { "发光啦！！Biu~★", "姐妹干杯！这口脆得像星星！" }),
            new ShopCustomerDef("octopus", "珍珠章鱼大小姐", "booth", 0, 0f,
                new[] { "wrap", "soda", "burger" }, 40f, 1.15f, doubleOrderProb: 0.70f,
                linesWait: new[] { "难得出来逛街，想一次点两份慢慢品尝~", "请替我挑些讲究一点的招牌菜呀。" },
                linesEat: new[] { "太精致了！每一口都在发光呢~", "下次带珊瑚沙龙的闺蜜一起来~" }),
            new ShopCustomerDef("shark", "锤头鲨大叔", "booth", 0, 4f,
                new[] { "burger", "soda", "supreme", "fries" }, 32f, 1.15f, doubleOrderProb: 0.25f,
                linesWait: new[] { "刚巡海锻炼完，挑你们硬菜上！", "别看我凶，其实超爱吃酥炸海藻！" },
                linesEat: new[] { "墨镜底下都在微笑，手艺绝了给你点赞！", "太顶了！下次带整队朋友来！" }),
            new ShopCustomerDef("angler", "深海灯笼鱼夜潜客", "booth", 1, 2f,
                new[] { "soda", "supreme", "nuggets" }, 28f, 1.30f,
                linesWait: new[] { "深海夜潜上岸，想喝点发光的特饮暖暖身…", "灯笼都跟着饿亮啦，来点星光藻料理吧~" },
                linesEat: new[] { "咕噜咕噜~ 头顶灯笼亮得像太阳！", "深海稀客特赏，拿好咯~" }),
            new ShopCustomerDef("blackwhale", "乔装黑鲸娘", "booth", 0, 12f,
                new[] { "fries", "supreme", "burger" }, 28f, 1.50f,
                linesWait: new[] { "……只是顺路视察对手的伙食水准。", "别盯着我尾巴，快上菜就是了！" },
                linesWaitCrew: new[] { "（盯）穿这身红白制服还挺人模鱼样的嘛…", "哼，别以为戴个遮阳帽我就吃你这一套！" },
                linesEat: new[] { "（嚼嚼）…勉强算、算是全深海第二好吃吧！", "这点封口费拿好，不准告诉别人我来过！" })
        };

        public static ShopCustomerDef GetCustomer(string customerId)
        {
            for (int i = 0; i < ShopCustomers.Count; i++)
            {
                if (ShopCustomers[i].Id == customerId) return ShopCustomers[i];
            }
            return ShopCustomers[0];
        }

        public static string FormatCost(PlantCost cost)
        {
            var parts = new List<string>(4);
            if (cost.Kelp > 0) parts.Add($"{GetPlantName("kelp")}×{cost.Kelp}");
            if (cost.Nori > 0) parts.Add($"{GetPlantName("nori")}×{cost.Nori}");
            if (cost.Seaweed > 0) parts.Add($"{GetPlantName("seaweed")}×{cost.Seaweed}");
            if (cost.StarAlgae > 0) parts.Add($"{GetPlantName("star_algae")}×{cost.StarAlgae}");
            return parts.Count > 0 ? string.Join(" · ", parts) : "免费";
        }

        public static ArtworkDef GetNextLockedSkinMilestone(int unlockedAchievementCount)
        {
            for (int i = 0; i < Artworks.Count; i++)
            {
                if (unlockedAchievementCount < Artworks[i].UnlockAchievements)
                {
                    return Artworks[i];
                }
            }
            return null;
        }

        public static DishDef GetDish(string dishId)
        {
            for (int i = 0; i < Dishes.Count; i++)
            {
                if (Dishes[i].Id == dishId) return Dishes[i];
            }
            return null;
        }

        public static ShopUpgradeDef GetUpgrade(string trackId)
        {
            for (int i = 0; i < ShopUpgrades.Count; i++)
            {
                if (ShopUpgrades[i].Id == trackId) return ShopUpgrades[i];
            }
            return null;
        }

        public static ArtworkDef GetArtwork(string artworkId)
        {
            for (int i = 0; i < Artworks.Count; i++)
            {
                if (Artworks[i].Id == artworkId) return Artworks[i];
            }
            return Artworks[0];
        }

        public static AchievementDef GetAchievement(string achId)
        {
            for (int i = 0; i < Achievements.Count; i++)
            {
                if (Achievements[i].Id == achId) return Achievements[i];
            }
            return null;
        }
    }
}
