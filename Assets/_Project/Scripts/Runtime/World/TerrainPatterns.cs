using System;
using System.Collections.Generic;

namespace ChubbyWhale.World
{
    public enum HazardKind
    {
        None = 0,
        Low = 1,
        Overhead = 2,
        TallLow = 3
    }

    public sealed class TerrainPattern
    {
        public readonly string Name;
        public readonly int Tier;
        public readonly int[] Heights;
        public readonly int[] Hazards;
        public int Cols => Heights.Length;

        public TerrainPattern(string name, int tier, int[] heights, int[] hazards)
        {
            Name = name;
            Tier = tier;
            Heights = heights;
            Hazards = hazards;
        }
    }

    /// <summary>
    /// Hand-crafted terrain pattern library mirrored 1:1 from TerrainPatterns.gd,
    /// extended with elevated platforms (-3 'c' / -4 'd') and double-jump tall hazards ('H').
    /// Level convention: 0 = baseline, 1/2 = depressions, -1('a')..-4('d') = raised platforms.
    /// </summary>
    public static class TerrainPatterns
    {
        public const int None = 0;
        public const int Low = 1;
        public const int Overhead = 2;
        public const int TallLow = 3;

        public static bool IsGroundHazard(int kind) => kind == Low || kind == TallLow;

        private static TerrainPattern Make(string name, int tier, string hStr, string bStr)
        {
            if (string.IsNullOrEmpty(hStr) || hStr.Length != bStr.Length)
            {
                return null;
            }

            int len = hStr.Length;
            int[] h = new int[len];
            int[] b = new int[len];

            for (int i = 0; i < len; i++)
            {
                char ch = hStr[i];
                h[i] = ch switch
                {
                    'a' or 'A' => -1,
                    'b' or 'B' => -2,
                    'c' or 'C' => -3,
                    'd' or 'D' => -4,
                    _ => ch - '0'
                };

                b[i] = bStr[i] switch
                {
                    '^' => Low,
                    'v' => Overhead,
                    'H' => TallLow,
                    _ => None
                };
            }

            return new TerrainPattern(name, tier, h, b);
        }

        public static List<TerrainPattern> All()
        {
            var list = new List<TerrainPattern>(24);
            void Add(string name, int tier, string hStr, string bStr)
            {
                TerrainPattern p = Make(name, tier, hStr, bStr);
                if (p != null) list.Add(p);
            }

            // Tier 0
            Add("flat8", 0, "00000000", "........");
            Add("flat10", 0, "0000000000", "..........");
            Add("low1", 0, "0000000000", ".....^....");
            Add("tall1", 0, "000000000000", "......H.....");
            Add("low2_wide", 0, "000000000000000", "..^.........^..");
            Add("mesa_plain", 0, "0000aaaaaa0000", "..............");
            Add("gentle_ridge", 0, "0000aaaabbbbbaaa0000", "....................");

            // Tier 1
            Add("slide1", 1, "0000000000", "....vv....");
            Add("slide1_long", 1, "000000000000", "....vvvv....");
            Add("step_up1", 1, "0000011000", "..........");
            Add("step_down1", 1, "0110000000", "..........");
            Add("low_then_slide", 1, "000000000000000000", "..^.........vv....");
            Add("tall_then_slide", 1, "0000000000000000000", "...H.........vv....");
            Add("valley3", 1, "000121000", ".........");
            Add("mesa_low", 1, "00000aaaaaaa0000", "........^.......");
            Add("mesa_slide", 1, "00000aaaaaaaaa0000", "........vvv.......");
            Add("ridge_step", 1, "0000aaaabbbbbaaa0000", "....................");
            Add("high_spire_ridge", 1, "0000aaaabbbbcccccbbbbaaa0000", "............................");

            // Tier 2
            Add("valley4_low", 2, "0001221000000", "..........^..");
            Add("trench4", 2, "00011000", "........");
            Add("mesa_and_dip", 2, "0000aaaaaaa0000001210000", ".......^................");
            Add("mound_wave", 2, "0000aabbbba00012210000", "......................");
            Add("canyon_wave", 2, "0000aaaabbbbccccbbbbaaaa000012210000", "....................................");
            Add("low_slide_low", 2, "000000000000000000000000000", "..^.........vv..........^..");
            Add("tall_mesa_tall", 2, "0000000000aaaaaaa0000000000", "....H..................H...");

            // Tier 3
            Add("valley4", 3, "0001221000", "..........");
            Add("valley_pair", 3, "0001210000121000", "........^.......");
            Add("dense_combo", 3, "0000000000000000000000000000", "..^.........vvv..........H..");
            Add("steps_and_slide", 3, "000001100000", "..vv........");
            Add("long_gauntlet", 3, "00000000000000000000000000", "..H.........vv.........^..");

            return list;
        }
    }
}
