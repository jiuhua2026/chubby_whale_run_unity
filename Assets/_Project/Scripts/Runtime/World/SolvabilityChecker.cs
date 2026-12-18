using System;
using System.Collections.Generic;
using ChubbyWhale.Config;
using UnityEngine;

namespace ChubbyWhale.World
{
    public sealed class SolvabilityResult
    {
        public bool Ok => Errors.Count == 0;
        public readonly List<string> Errors = new List<string>();
        public readonly List<string> Warnings = new List<string>();
    }

    /// <summary>
    /// Solvability admission gate validating terrain chunks (with preceding seam context)
    /// against physics-derived movement envelopes (R1..R8 from Solvability.gd).
    /// </summary>
    public static class SolvabilityChecker
    {
        // Special chunks have multi-level/timed surfaces. Check them separately from the column rules.
        public static bool SpecialFits(SpecialKind kind, GameConfigSO cfg)
        {
            if (cfg == null || cfg.gravity <= 0 || !cfg.doubleJumpEnabled || cfg.tileSizeUnits != 1f) return false;
            // Semi-implicit 50 Hz integration, including the lost half step on each upward impulse.
            float v = cfg.jumpVelocity * 64, g = cfg.gravity * 64;
            float Peak(float speed) => Mathf.Max(0, speed * speed / (2 * g) - speed * .01f);
            float one = Peak(v), two = one + Peak(v * cfg.doubleJumpVelocityMult);
            float range = cfg.JumpDistanceUnits(cfg.runSpeedStart) * 64;
            float halfFoot = cfg.standWidth * GameConfigSO.PixelsPerUnit * .5f;
            bool BoardFits(bool bridge) => 2 * halfFoot >= SpecialLayout.MinFootOverlap &&
                2 * SpecialLayout.LandingReach(bridge, halfFoot) >=
                (cfg.runSpeedStart + cfg.runSpeedBonusMax) * cfg.dashSpeedMult * 64 * .02f;
            switch (kind)
            {
                case SpecialKind.Ship:
                    return one < SpecialLayout.DeckY && two > SpecialLayout.DeckY &&
                        cfg.standHeight * 64 > SpecialLayout.MastBottom &&
                        cfg.standHeight * cfg.slideHeightRatio * 64 < SpecialLayout.MastBottom;
                case SpecialKind.Bubble:
                    float lowCrest = SpecialLayout.BubbleY + (SpecialLayout.BubbleRadiusY +
                        SpecialLayout.BubblePadding) * (1 - SpecialLayout.BubbleBreath);
                    return two > 192 && Peak(v * SpecialLayout.BounceMultiplier) + lowCrest > 192;
                case SpecialKind.Ice: return BoardFits(false) && range > 260 && cfg.runSpeedStart * 64 * .35f >= 150;
                case SpecialKind.Volcano:
                    // The last step starts the lava timer and suspends the surge. The lip
                    // must be reachable at base speed before the 1.25 s overflow deadline.
                    float approach = SpecialLayout.Crater - 40 - SpecialLayout.LastStep;
                    return BoardFits(true) && approach > 0 && approach < cfg.runSpeedStart * 64 * SpecialLayout.LipWait &&
                        one > 90 && one < 165 && two > 165 + 20 && range > 240;
                default: return false;
            }
        }

        public static SolvabilityResult Validate(
            IReadOnlyList<int> h,
            IReadOnlyList<int> b,
            GameConfigSO gameConfig,
            DifficultyConfigSO diffConfig,
            float speedUnits,
            int contextCols = 0,
            bool broken = false)
        {
            var result = new SolvabilityResult();
            int cols = h?.Count ?? 0;
            if (cols == 0 || b == null || b.Count != cols)
            {
                result.Errors.Add("长度不一致或为空");
                return result;
            }

            float tile = gameConfig.tileSizeUnits;
            float safeGapUnits = diffConfig.MaxSafeGapUnitsFor(gameConfig, speedUnits);
            float minSpaceUnits = diffConfig.MinHazardSpacingUnitsFor(gameConfig, speedUnits);

            // R1: Adjacent solid column level difference must stay <= 1 (no 2-tile vertical brick walls)
            for (int i = Mathf.Max(1, contextCols); i < cols; i++)
            {
                if (broken && (h[i - 1] > 0 || h[i] > 0))
                {
                    continue;
                }
                if (Mathf.Abs(h[i] - h[i - 1]) > 1)
                {
                    result.Errors.Add($"R1 第{i}列层高落差>1 ({h[i - 1]}->{h[i]})");
                }
            }

            // R2: Pits / chasms must be clearable within safe jump distance
            if (broken)
            {
                int bi = Mathf.Max(0, contextCols - 1);
                while (bi < cols)
                {
                    if (h[bi] <= 0)
                    {
                        bi++;
                        continue;
                    }
                    int p0 = bi;
                    while (bi < cols && h[bi] > 0)
                    {
                        bi++;
                    }
                    if (bi <= contextCols)
                    {
                        continue;
                    }
                    if (p0 == 0 || bi >= cols)
                    {
                        result.Errors.Add($"R2 第{p0}列断崖未在块内闭合");
                        continue;
                    }
                    int hFrom = h[p0 - 1];
                    int hTo = h[bi];
                    int maxChasmClimb = gameConfig != null && gameConfig.doubleJumpEnabled ? 2 : 1;
                    if (hFrom - hTo > maxChasmClimb)
                    {
                        result.Errors.Add($"R2 第{p0}列断崖对岸抬升>{maxChasmClimb}格 ({hFrom}->{hTo})");
                        continue;
                    }
                    float spanUnits = (bi - (p0 - 1)) * tile;
                    float gapLim = diffConfig.MaxSafeGapUnitsBetween(gameConfig, speedUnits, hFrom, hTo);
                    if (spanUnits > gapLim)
                    {
                        result.Errors.Add($"R2 第{p0}列断崖跨距{spanUnits:F2}u > 安全跳距{gapLim:F2}u ({hFrom}->{hTo})");
                    }
                }
            }
            else
            {
                int i = Mathf.Max(0, contextCols - 1);
                while (i < cols - 1)
                {
                    if (h[i + 1] > h[i])
                    {
                        int lvl = h[i];
                        int hDrop = h[i + 1];
                        if (hDrop <= 0)
                        {
                            int m = i + 1;
                            while (m < cols && h[m] >= h[m - 1] && h[m] <= 0)
                            {
                                m++;
                            }
                            int hLow = h[m - 1];
                            int flatLen = 0;
                            int kFlat = m - 1;
                            while (kFlat >= i + 1 && h[kFlat] == hLow)
                            {
                                flatLen++;
                                kFlat--;
                            }
                            if (hLow <= 0 && (flatLen >= 3 || (m >= cols && flatLen >= 2)))
                            {
                                i = m - 1;
                                continue;
                            }
                        }

                        int j = i + 1;
                        while (j < cols && h[j] > lvl)
                        {
                            j++;
                        }
                        if (j >= cols)
                        {
                            result.Errors.Add($"R2 第{i}列起的下坡在块内没回到原层高");
                            break;
                        }
                        float gapUnits = (j - i) * tile;
                        if (gapUnits > safeGapUnits)
                        {
                            result.Warnings.Add($"R2 第{i}列起坑宽{gapUnits:F2}u > 安全跳距{safeGapUnits:F2}u");
                        }
                        i = j;
                    }
                    else
                    {
                        i++;
                    }
                }
            }

            // R3 & R6: Hazard placement on flat segments, not on first column or last two columns
            for (int c = 0; c < cols; c++)
            {
                if (b[c] == 0 || c < contextCols)
                {
                    continue;
                }
                if (c >= cols - 2)
                {
                    result.Errors.Add($"R6 第{c}列的障碍离块末列太近");
                }
                if (c == contextCols)
                {
                    result.Errors.Add($"R6 第{c}列的障碍就是块的首列");
                }
                if (c - 1 < 0 || c + 1 >= cols || h[c - 1] != h[c] || h[c + 1] != h[c])
                {
                    result.Errors.Add($"R3 第{c}列的障碍不在连续平地上");
                }
            }

            // R4: Spacing between hazard groups >= reaction/jump distance
            var groups = new List<Vector2Int>();
            int c2 = 0;
            while (c2 < cols)
            {
                if (b[c2] == 0)
                {
                    c2++;
                    continue;
                }
                int s = c2;
                while (c2 + 1 < cols && b[c2 + 1] != 0)
                {
                    c2++;
                }
                groups.Add(new Vector2Int(s, c2));
                c2++;
            }

            for (int k = 1; k < groups.Count; k++)
            {
                if (groups[k].x < contextCols)
                {
                    continue;
                }
                float gap = (groups[k].x - groups[k - 1].y) * tile;
                if (gap < minSpaceUnits)
                {
                    result.Errors.Add($"R4 障碍组间距{gap:F2}u < 反应距离{minSpaceUnits:F2}u");
                }
            }

            // R5: Overhead span >= 2 columns
            int run = 0;
            for (int c = 0; c <= cols; c++)
            {
                bool isOver = c < cols && b[c] == TerrainPatterns.Overhead;
                if (isOver)
                {
                    run++;
                }
                else
                {
                    if (run > 0 && run < 2 && c > contextCols)
                    {
                        result.Errors.Add($"R5 第{c - run}列起的悬顶段仅{run}列，太短");
                    }
                    run = 0;
                }
            }

            // R7: Post-pit landing platform length >= jump_distance - pit_width
            int ci = 0;
            while (ci < cols)
            {
                if (h[ci] <= 0)
                {
                    ci++;
                    continue;
                }
                int pitStart = ci;
                int hFrom = pitStart > 0 ? h[pitStart - 1] : 0;
                while (ci < cols && h[ci] > 0)
                {
                    ci++;
                }
                float gapUnits = (ci - pitStart) * tile;
                int hTo = ci < cols ? h[ci] : 0;

                int k = ci;
                while (k < cols && h[k] == hTo)
                {
                    k++;
                }
                if (k >= cols || k < contextCols)
                {
                    continue;
                }

                float platUnits = (k - ci) * tile;
                float landNeedUnits = diffConfig.MinLandingUnitsBetween(gameConfig, speedUnits, gapUnits, hFrom, hTo);
                if (platUnits + (1f / GameConfigSO.PixelsPerUnit) < landNeedUnits)
                {
                    result.Errors.Add($"R7 第{pitStart}列坑之后只有{platUnits:F2}u 落点，需要{landNeedUnits:F2}u");
                }
            }

            // R8: Step-up clearance before and after elevated platforms (solid chunks only)
            if (!broken)
            {
                for (int c = Mathf.Max(1, contextCols); c < cols; c++)
                {
                    if (!(h[c] < h[c - 1] && h[c - 1] <= 0))
                    {
                        continue;
                    }

                    bool preOk = c >= 3;
                    if (preOk)
                    {
                        for (int p = c - 3; p < c; p++)
                        {
                            if (h[p] != h[c - 1] || b[p] != 0)
                            {
                                preOk = false;
                                break;
                            }
                        }
                    }

                    if (preOk && c >= 4 && b[c - 4] == TerrainPatterns.Overhead)
                    {
                        preOk = false;
                    }

                    if (!preOk)
                    {
                        result.Errors.Add($"R8 第{c}列上台阶({h[c - 1]}->{h[c]})前助跑平地/净空不足");
                        continue;
                    }

                    int topEnd = c;
                    while (topEnd < cols && h[topEnd] == h[c])
                    {
                        topEnd++;
                    }
                    int topLen = topEnd - c;
                    if (topLen < 2)
                    {
                        result.Errors.Add($"R8 第{c}列高台顶面仅{topLen}列");
                    }

                    for (int t = c; t < Mathf.Min(cols, c + 3); t++)
                    {
                        if (h[t] == h[c] && b[t] != 0)
                        {
                            result.Errors.Add($"R8 第{c}列上台阶后第{t}列太早出现障碍");
                            break;
                        }
                    }
                }
            }

            return result;
        }
    }
}
