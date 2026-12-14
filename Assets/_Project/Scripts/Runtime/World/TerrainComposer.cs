using System;
using System.Collections.Generic;
using ChubbyWhale.Config;
using UnityEngine;

namespace ChubbyWhale.World
{
    /// <summary>
    /// Procedural terrain chunk builder mirrored 1:1 from TerrainComposer.gd.
    /// Produces solid obstacle chunks and broken chasm chunks that must still pass SolvabilityChecker.
    /// </summary>
    public static class TerrainComposer
    {
        public const int PlatMin = 2;
        public const int PlatMax = 4;
        public const int DipMin = 1;
        public const int DipMax = 5;
        public const int DeepDipFromTier = 0;
        public const float DeepDipChance = 0.45f;
        public const int FragUnitsMin = 2;
        public const int FragUnitsMax = 3;
        public const int FragPlatMin = 2;
        public const int FragPlatMax = 4;
        public const float FragChance = 0.35f;
        public const int OverheadMin = 2;
        public const int OverheadMax = 4;
        public const float OverheadChance = 0.38f;
        public const float TallLowShareOfGround = 0.42f;
        public const float MoundChance = 0.36f;
        public const float ConvexChance = 0.30f;
        public const float BrokenShiftChance = 0.62f;
        public const int MinElevLevel = -3;
        public const int BandSlack = 4;
        public const int R4MarginCols = 1;
        public const int MaxCols = 80;

        public const int BrokenColsMin = 20;
        public const int BrokenColsMax = 48;
        public const int BrokenRhythmTight = 0;
        public const int BrokenRhythmMix = 1;
        public const int BrokenRhythmCalm = 2;
        public const float BrokenObstacleChance = 0.30f;
        public const int BrokenGapCap = 5;

        public const int MaxSolidRun = 23;
        public const int MaxSolidRunWithLibrary = MaxSolidRun + 19;

        private struct BrokenRhythmStyle
        {
            public int platMin;
            public int platMax;
            public float tight;
            public float breather;
            public float wide;
        }

        private static readonly string[] BrokenRhythmTag = { "t", "m", "c" };
        private static readonly BrokenRhythmStyle[] BrokenStyles =
        {
            new BrokenRhythmStyle { platMin = 2, platMax = 3, tight = 0.34f, breather = 0.06f, wide = 0.88f },
            new BrokenRhythmStyle { platMin = 3, platMax = 5, tight = 0.22f, breather = 0.18f, wide = 0.55f },
            new BrokenRhythmStyle { platMin = 5, platMax = 9, tight = 0.04f, breather = 0.30f, wide = 0.22f }
        };

        public static TerrainPattern BuildSolid(
            System.Random rng,
            GameConfigSO gameConfig,
            DifficultyConfigSO diffConfig,
            int tier,
            float speedUnits,
            IReadOnlyList<int> tailB,
            int tailFlatRun,
            float tailGapUnits,
            float fragChance = FragChance,
            int startLevel = 0)
        {
            float tile = gameConfig.tileSizeUnits;
            float minSpaceUnits = diffConfig.MinHazardSpacingUnitsFor(gameConfig, speedUnits);
            float safeGapUnits = diffConfig.MaxSafeGapUnitsFor(gameConfig, speedUnits);
            int bandBefore = Mathf.Max(1, Mathf.CeilToInt(minSpaceUnits / tile)) + R4MarginCols;
            int bandAfter = Mathf.Max(1, Mathf.CeilToInt(diffConfig.DipAfterClearanceUnitsFor(gameConfig, speedUnits) / tile));
            int minGapCols = bandBefore;
            int maxGapTiles = Mathf.FloorToInt(safeGapUnits / tile);

            int want = RollObstacleTarget(rng, tier);
            var spans = new List<int>(want);
            var kinds = new List<int>(want);
            int overHi = tier == 0 ? 3 : OverheadMax;

            for (int i = 0; i < want; i++)
            {
                if (NextFloat(rng) < OverheadChance)
                {
                    kinds.Add(TerrainPatterns.Overhead);
                    spans.Add(NextRange(rng, OverheadMin, overHi));
                }
                else
                {
                    bool useTall = gameConfig != null && gameConfig.doubleJumpEnabled
                        && NextFloat(rng) < TallLowShareOfGround;
                    kinds.Add(useTall ? TerrainPatterns.TallLow : TerrainPatterns.Low);
                    spans.Add(1);
                }
            }

            while (want > 0 && MinLen(want, spans, bandBefore, bandAfter) > MaxCols)
            {
                want--;
                spans.RemoveRange(want, spans.Count - want);
                kinds.RemoveRange(want, kinds.Count - want);
            }

            int minLv = gameConfig != null && gameConfig.doubleJumpEnabled ? MinElevLevel : -2;
            int curLv = Mathf.Clamp(startLevel, minLv, 0);
            var h = new List<int>(64);
            var obsAt = new List<int>(want);

            int head = Mathf.Max(
                Mathf.Max(NextRange(rng, PlatMin, PlatMax), TailClearance(tailB, bandAfter)),
                LandingCols(gameConfig, diffConfig, speedUnits, tailGapUnits));
            AppendLevel(h, curLv, head);

            int carry = tailFlatRun;
            if (want == 0)
            {
                if (curLv == 0)
                {
                    int nParts = NextRange(rng, 2, 3);
                    for (int i = 0; i < nParts; i++)
                    {
                        if (NextFloat(rng) < 0.5f)
                        {
                            AppendConvexMound(h, rng);
                        }
                        else
                        {
                            AppendFragmentZone(h, rng, gameConfig, diffConfig, tier, maxGapTiles, speedUnits);
                        }
                    }
                }
                else
                {
                    AppendLevel(h, curLv, NextRange(rng, 3, 5));
                    curLv++;
                    AppendLevel(h, curLv, NextRange(rng, 4, 6));
                }
            }
            else
            {
                for (int k = 0; k < want; k++)
                {
                    if (k > 0)
                    {
                        AppendLevel(h, curLv, bandAfter);
                    }

                    int run = carry + TrailingFlat(h);
                    bool forceCrack = curLv == 0 && run >= MaxSolidRun;
                    float roll = NextFloat(rng);
                    float crackP = fragChance * 0.48f;
                    float moundP = crackP + MoundChance;
                    bool crack = forceCrack || (curLv == 0 && roll < crackP);
                    bool wantMound = !crack && curLv == 0 && roll < moundP;
                    bool wantConvex = !crack && !wantMound && curLv > minLv &&
                        (curLv == 0 ? roll < moundP + ConvexChance : NextFloat(rng) < ConvexChance);

                    if (crack)
                    {
                        carry = 0;
                        int credit = AppendFragmentZone(h, rng, gameConfig, diffConfig, tier, maxGapTiles, speedUnits, NextRange(rng, 1, 2));
                        if (NextFloat(rng) < 0.30f)
                        {
                            credit = AppendConvexMound(h, rng, Mathf.Max(4, credit));
                        }
                        AppendLevel(h, 0, Mathf.Max(1, bandBefore - credit + NextRange(rng, 0, BandSlack)));
                    }
                    else if (wantMound)
                    {
                        int needMPre = k > 0 ? 4 : Mathf.Max(4, TailClearance(tailB, 5));
                        int haveMPre = TrailingSameLevel(h, 0);
                        if (haveMPre < needMPre)
                        {
                            AppendLevel(h, 0, needMPre - haveMPre);
                        }
                        int creditM = AppendConvexMound(h, rng);
                        AppendLevel(h, 0, Mathf.Max(1, bandBefore - creditM + NextRange(rng, 0, BandSlack)));
                    }
                    else
                    {
                        bool moved = false;
                        if (curLv < 0 && (run >= MaxSolidRun || NextFloat(rng) < 0.44f))
                        {
                            if (TrailingSameLevel(h, curLv) >= 4)
                            {
                                curLv = Mathf.Min(0, curLv + 1);
                                moved = true;
                                int padDown = k > 0 ? Mathf.Max(4, bandBefore - bandAfter) : Mathf.Max(4, bandBefore);
                                AppendLevel(h, curLv, padDown + NextRange(rng, 0, BandSlack));
                            }
                        }
                        else if (wantConvex)
                        {
                            int needPre = k > 0 ? 5 : Mathf.Max(5, TailClearance(tailB, 5));
                            int havePre = TrailingSameLevel(h, curLv);
                            if (havePre < needPre)
                            {
                                AppendLevel(h, curLv, needPre - havePre);
                            }
                            curLv = Mathf.Max(minLv, curLv - 1);
                            moved = true;
                            int minTop = k == 0 ? Mathf.Max(4, bandBefore - 1) : 4;
                            AppendLevel(h, curLv, minTop + NextRange(rng, 0, BandSlack));
                        }

                        if (!moved)
                        {
                            if (k > 0)
                            {
                                AppendLevel(h, curLv, Mathf.Max(1, bandBefore - bandAfter + NextRange(rng, 0, BandSlack)));
                            }
                            else
                            {
                                AppendLevel(h, curLv, bandBefore + NextRange(rng, 0, BandSlack));
                            }
                        }
                    }

                    obsAt.Add(h.Count);
                    AppendLevel(h, curLv, spans[k]);
                }

                AppendLevel(h, curLv, bandAfter);
            }

            if (curLv < 0 && NextFloat(rng) < 0.55f && TrailingSameLevel(h, curLv) >= 3)
            {
                curLv++;
                AppendLevel(h, curLv, NextRange(rng, 3, PlatMax + 1));
            }
            else
            {
                AppendLevel(h, curLv, NextRange(rng, PlatMin, PlatMax));
            }

            if (obsAt.Count > 0)
            {
                int need = TailClearance(tailB, minGapCols);
                if (obsAt[0] < need)
                {
                    int pad = need - obsAt[0];
                    int h0 = h[0];
                    for (int i = 0; i < pad; i++) h.Insert(0, h0);
                    for (int k = 0; k < obsAt.Count; k++) obsAt[k] += pad;
                }
            }

            int[] b = new int[h.Count];
            for (int k = 0; k < obsAt.Count; k++)
            {
                int pos = obsAt[k];
                int span = spans[k];
                int kind = kinds[k];
                for (int i = 0; i < span; i++)
                {
                    b[pos + i] = kind;
                }
            }

            return new TerrainPattern($"proc_o{obsAt.Count}", tier, h.ToArray(), b);
        }

        public static TerrainPattern BuildBroken(
            System.Random rng,
            GameConfigSO gameConfig,
            DifficultyConfigSO diffConfig,
            float speedUnits,
            IReadOnlyList<int> tailB,
            float tailGapUnits,
            int colsMax = -1,
            int startLevel = 0,
            int tailGapDelta = 0)
        {
            float tile = gameConfig.tileSizeUnits;
            int bandAfter = Mathf.Max(1, Mathf.CeilToInt(diffConfig.DipAfterClearanceUnitsFor(gameConfig, speedUnits) / tile));
            int bandBefore = Mathf.Max(1, Mathf.CeilToInt(diffConfig.MinHazardSpacingUnitsFor(gameConfig, speedUnits) / tile)) + R4MarginCols;

            int rhythm = RollBrokenRhythm(rng);
            int minLv = gameConfig != null && gameConfig.doubleJumpEnabled ? MinElevLevel : -2;
            int curLv = Mathf.Clamp(startLevel, minLv, 0);
            var h = new List<int>(48);
            int head = Mathf.Max(
                Mathf.Max(BrokenPlatformStyle(rng, rhythm), TailClearance(tailB, bandAfter)),
                LandingColsBetween(gameConfig, diffConfig, speedUnits, tailGapUnits, tailGapDelta));
            AppendLevel(h, curLv, head);

            int obsAt = -1;
            int obsSpan = 0;
            int obsKind = 0;
            int obsSlot = -1;
            if (NextFloat(rng) < BrokenObstacleChance)
            {
                if (NextFloat(rng) < OverheadChance)
                {
                    obsKind = TerrainPatterns.Overhead;
                    obsSpan = NextRange(rng, OverheadMin, OverheadMax);
                }
                else
                {
                    bool useTall = gameConfig != null && gameConfig.doubleJumpEnabled
                        && NextFloat(rng) < TallLowShareOfGround;
                    obsKind = useTall ? TerrainPatterns.TallLow : TerrainPatterns.Low;
                    obsSpan = 1;
                }
                obsSlot = NextRange(rng, 1, 2);
            }

            int hi = colsMax < 0 ? BrokenColsMax : Mathf.Min(colsMax, BrokenColsMax);
            int target = NextRange(rng, Mathf.Min(BrokenColsMin, hi), hi);
            int hard = colsMax >= 0 ? hi : -1;
            BrokenRhythmStyle style = BrokenStyles[rhythm];
            int placed = 0;

            while (h.Count < target && (hard < 0 || h.Count < hard))
            {
                int nextLv = curLv;
                if (NextFloat(rng) < BrokenShiftChance)
                {
                    Span<int> choices = stackalloc int[4];
                    int count = 0;
                    if (curLv > minLv) choices[count++] = curLv - 1;
                    if (gameConfig != null && gameConfig.doubleJumpEnabled && curLv - 2 >= minLv) choices[count++] = curLv - 2;
                    if (curLv < 0) choices[count++] = curLv + 1;
                    if (gameConfig != null && gameConfig.doubleJumpEnabled && curLv + 2 <= 0) choices[count++] = curLv + 2;
                    if (count > 0) nextLv = choices[rng.Next(0, count)];
                }

                int gapCols = AppendBrokenChasm(h, rng, gameConfig, diffConfig, speedUnits, curLv, nextLv, style.wide);
                if (gapCols <= 0)
                {
                    nextLv = curLv;
                    gapCols = AppendBrokenChasm(h, rng, gameConfig, diffConfig, speedUnits, curLv, nextLv, style.wide);
                }
                if (gapCols <= 0)
                {
                    break;
                }

                float gapUnits = gapCols * tile;
                int stepDelta = nextLv - curLv;
                curLv = nextLv;
                placed++;

                if (obsSlot == placed - 1 && obsSpan > 0)
                {
                    int needLand = LandingColsBetween(gameConfig, diffConfig, speedUnits, gapUnits, stepDelta);
                    AppendLevel(h, curLv, Mathf.Max(bandBefore, needLand));
                    obsAt = h.Count;
                    AppendLevel(h, curLv, obsSpan);
                    AppendLevel(h, curLv, bandAfter);
                    obsSlot = -1;
                }
                else
                {
                    AppendLevel(h, curLv, Mathf.Max(
                        BrokenPlatformStyle(rng, rhythm),
                        LandingColsBetween(gameConfig, diffConfig, speedUnits, gapUnits, stepDelta)));
                }
            }

            if (placed == 0)
            {
                return null;
            }

            int[] b = new int[h.Count];
            if (obsAt >= 0)
            {
                for (int i = 0; i < obsSpan; i++)
                {
                    b[obsAt + i] = obsKind;
                }
            }

            return new TerrainPattern($"proc_brk{placed}{BrokenRhythmTag[rhythm]}", 0, h.ToArray(), b);
        }

        public static int LeadingFlat(IReadOnlyList<int> a)
        {
            int n = 0;
            for (int i = 0; i < a.Count; i++)
            {
                if (a[i] > 0) break;
                n++;
            }
            return n;
        }

        public static int TailClearance(IReadOnlyList<int> tailB, int minGapCols)
        {
            if (tailB == null) return 1;
            for (int i = tailB.Count - 1; i >= 0; i--)
            {
                if (tailB[i] != 0)
                {
                    return Mathf.Max(0, minGapCols - (tailB.Count - i));
                }
            }
            return 1;
        }

        private static int RollBrokenRhythm(System.Random rng)
        {
            float r = NextFloat(rng);
            if (r < 0.33f) return BrokenRhythmTight;
            if (r < 0.73f) return BrokenRhythmMix;
            return BrokenRhythmCalm;
        }

        private static int AppendBrokenChasm(
            List<int> h,
            System.Random rng,
            GameConfigSO gameConfig,
            DifficultyConfigSO diffConfig,
            float speedUnits,
            int hFrom,
            int hTo,
            float wide)
        {
            float tile = gameConfig.tileSizeUnits;
            int maxSpan = Mathf.FloorToInt(diffConfig.MaxSafeGapUnitsBetween(gameConfig, speedUnits, hFrom, hTo) / tile);
            int spanCap = Mathf.Min(maxSpan, hTo < hFrom ? 4 : BrokenGapCap);
            int kMax = spanCap - 1;
            if (kMax < 1) return 0;

            int kMin = (hTo < hFrom || kMax < 2) ? 1 : 2;
            int k = kMin;
            if (kMax > kMin)
            {
                k = Mathf.Clamp(kMin - 1 + BiasedWidth(rng, kMax - kMin + 1, wide), kMin, kMax);
            }
            for (int i = 0; i < k; i++) h.Add(1);
            return k;
        }

        private static int BiasedWidth(System.Random rng, int wmax, float wide)
        {
            if (wmax <= 1) return 1;
            float t = NextFloat(rng);
            float tilt = (0.5f - wide) * 2.4f;
            float e = tilt >= 0f ? 1f + tilt : 1f / (1f - tilt);
            t = Mathf.Pow(t, e);
            return Mathf.Clamp(1 + Mathf.RoundToInt(t * (wmax - 1)), 1, wmax);
        }

        private static int BrokenPlatformStyle(System.Random rng, int rhythm)
        {
            BrokenRhythmStyle s = BrokenStyles[rhythm];
            float r = NextFloat(rng);
            if (r < s.tight) return 2;
            if (r < 1f - s.breather) return NextRange(rng, s.platMin, s.platMax);
            return NextRange(rng, 6, 9);
        }

        private static int LandingCols(GameConfigSO gameConfig, DifficultyConfigSO diffConfig, float speedUnits, float gapUnits)
            => LandingColsBetween(gameConfig, diffConfig, speedUnits, gapUnits, 0);

        private static int LandingColsBetween(GameConfigSO gameConfig, DifficultyConfigSO diffConfig, float speedUnits, float gapUnits, int stepDelta)
        {
            if (gapUnits <= 0f) return 0;
            return Mathf.CeilToInt(diffConfig.MinLandingUnitsBetween(gameConfig, speedUnits, gapUnits, 0, stepDelta) / gameConfig.tileSizeUnits);
        }

        private static int TrailingFlat(List<int> a)
        {
            int n = 0;
            for (int i = a.Count - 1; i >= 0; i--)
            {
                if (a[i] > 0) break;
                n++;
            }
            return n;
        }

        private static int TrailingSameLevel(List<int> a, int lv)
        {
            int n = 0;
            for (int i = a.Count - 1; i >= 0; i--)
            {
                if (a[i] != lv) break;
                n++;
            }
            return n;
        }

        private static void AppendLevel(List<int> h, int lv, int count)
        {
            int n = Mathf.Max(1, count);
            for (int i = 0; i < n; i++) h.Add(lv);
        }

        private static int AppendFragmentZone(
            List<int> h,
            System.Random rng,
            GameConfigSO gameConfig,
            DifficultyConfigSO diffConfig,
            int tier,
            int maxGapTiles,
            float speedUnits,
            int units = -1)
        {
            int tailFlat = 0;
            int n = units > 0 ? units : NextRange(rng, FragUnitsMin, FragUnitsMax);
            for (int i = 0; i < n; i++)
            {
                int depth = 1;
                if (tier >= DeepDipFromTier && NextFloat(rng) < DeepDipChance)
                {
                    depth = 2;
                }
                int w = DipWidth(rng, depth, maxGapTiles);
                if (w <= 0)
                {
                    depth = 1;
                    w = DipWidth(rng, 1, maxGapTiles);
                }

                float gapUnits = 0f;
                if (w > 0)
                {
                    AppendDip(h, depth, w);
                    gapUnits = (depth == 1 ? w + 1 : w + 3) * gameConfig.tileSizeUnits;
                }

                tailFlat = Mathf.Max(
                    NextRange(rng, FragPlatMin, FragPlatMax),
                    LandingCols(gameConfig, diffConfig, speedUnits, gapUnits));
                AppendLevel(h, 0, tailFlat);
            }
            return tailFlat;
        }

        private static int AppendConvexMound(List<int> h, System.Random rng, int minPreFlat = 4)
        {
            int have = TrailingSameLevel(h, 0);
            if (have < minPreFlat)
            {
                AppendLevel(h, 0, minPreFlat - have);
            }

            float style = NextFloat(rng);
            if (style < 0.35f)
            {
                // Long smooth 3-step ridge: 0 -> -1 -> -2 -> -3 -> -2 -> -1 -> 0 (strictly <= 1 step per edge)
                AppendLevel(h, -1, NextRange(rng, 3, 5));
                AppendLevel(h, -2, NextRange(rng, 4, 6));
                AppendLevel(h, -3, NextRange(rng, 4, 6));
                AppendLevel(h, -2, NextRange(rng, 3, 4));
                AppendLevel(h, -1, NextRange(rng, 3, 4));
            }
            else if (style < 0.72f)
            {
                // Broad 2-step mesa: 0 -> -1 -> -2 -> -1 -> 0
                AppendLevel(h, -1, NextRange(rng, 4, 5));
                AppendLevel(h, -2, NextRange(rng, 5, 7));
                AppendLevel(h, -1, NextRange(rng, 3, 4));
            }
            else
            {
                // Gentle low terrace: 0 -> -1 -> 0
                AppendLevel(h, -1, NextRange(rng, 5, 8));
            }

            int tailFlat = NextRange(rng, 4, 5);
            AppendLevel(h, 0, tailFlat);
            return tailFlat;
        }

        private static void AppendDip(List<int> h, int depth, int w)
        {
            for (int d = 1; d <= depth; d++) h.Add(d);
            for (int i = 0; i < w; i++) h.Add(depth);
            for (int d = depth - 1; d >= 1; d--) h.Add(d);
        }

        private static int DipWidth(System.Random rng, int depth, int maxGapTiles)
        {
            int overhead = depth == 1 ? 2 : 4;
            int wmax = Mathf.Min(DipMax, maxGapTiles - overhead);
            if (wmax < DipMin) return 0;
            return NextRange(rng, DipMin, wmax);
        }

        private static int RollObstacleTarget(System.Random rng, int tier)
        {
            return tier switch
            {
                0 => Pick(rng, 1, 2, 2, 3, 3, 3),
                1 => Pick(rng, 1, 2, 3, 3, 3, 3),
                2 => Pick(rng, 2, 2, 3, 3, 4, 4),
                _ => Pick(rng, 2, 3, 3, 4, 4, 4)
            };
        }

        private static int Pick(System.Random rng, int a, int b, int c, int d, int e, int f)
        {
            return rng.Next(0, 6) switch
            {
                0 => a,
                1 => b,
                2 => c,
                3 => d,
                4 => e,
                _ => f
            };
        }

        private static int MinLen(int want, List<int> spans, int bandBefore, int bandAfter)
        {
            int t = PlatMin * 2 + bandAfter;
            int lim = Mathf.Min(want, spans.Count);
            for (int i = 0; i < lim; i++)
            {
                t += bandBefore + spans[i];
            }
            t += Mathf.Max(0, want - 1) * 4;
            return t;
        }

        private static float NextFloat(System.Random rng) => (float)rng.NextDouble();
        private static int NextRange(System.Random rng, int min, int maxInclusive)
            => min >= maxInclusive ? min : rng.Next(min, maxInclusive + 1);
    }
}
