using UnityEngine;

namespace ChubbyWhale.Config
{
    /// <summary>
    /// Difficulty curve and terrain solvability safety margins (single source of truth matching Difficulty.gd).
    /// All distance and speed parameters are in Unity Units (1 Unit = 64 px = 1 m).
    /// </summary>
    [CreateAssetMenu(fileName = "DifficultyConfig", menuName = "ChubbyWhale/Config/DifficultyConfig")]
    public sealed class DifficultyConfigSO : ScriptableObject
    {
        [Header("Tier & Rubberband")]
        [Tooltip("6000 px = 93.75 m per terrain difficulty tier (0..3)")]
        public float tierStepDistanceUnits = 6000f / GameConfigSO.PixelsPerUnit;
        [Tooltip("700 px max rubberband gap clamp")]
        public float wallMaxCatchupDeltaUnits = 700f / GameConfigSO.PixelsPerUnit;

        [Header("Pit & Step Safety Margins")]
        [Range(0.4f, 1.0f)]
        public float pitSafety = 0.78f;
        [Range(0.4f, 1.0f)]
        public float pitSafetyUp = 0.70f;
        [Range(0.4f, 1.0f)]
        public float maxSafeStepApexRatio = 0.72f;

        [Header("Hazard Spacing Margins")]
        public float minReactionTimeSec = 0.55f;
        public float minSpacingJumpMult = 1.15f;
        public float dipAfterJumpMult = 0.45f;
        public float dipAfterExtraTiles = 2.0f;

        public int GetTier(float distanceUnits)
        {
            if (tierStepDistanceUnits <= 0.01f)
            {
                return 0;
            }

            int t = Mathf.FloorToInt(distanceUnits / tierStepDistanceUnits);
            return Mathf.Clamp(t, 0, 3);
        }

        public float GetPlayerTargetSpeed(GameConfigSO cfg, float distanceUnits, float speedOverrideUnits = -1f)
        {
            if (speedOverrideUnits > 0f)
            {
                return speedOverrideUnits;
            }

            return cfg.runSpeedStart + Mathf.Min(distanceUnits * cfg.runSpeedGain, cfg.runSpeedBonusMax);
        }

        public float GetWallBaseSpeed(GameConfigSO cfg, float distanceUnits)
        {
            return cfg.wallSpeedBase + Mathf.Min(distanceUnits * cfg.wallSpeedGain, cfg.wallSpeedBonusMax);
        }

        public float GetWallSpeed(GameConfigSO cfg, float distanceUnits, float gapUnits)
        {
            float catchup = Mathf.Clamp(gapUnits - cfg.wallComfortGap, 0f, wallMaxCatchupDeltaUnits) * cfg.wallCatchupK;
            return GetWallBaseSpeed(cfg, distanceUnits) + catchup;
        }

        public float GetEquilibriumGap(GameConfigSO cfg, float distanceUnits, float speedOverrideUnits = -1f)
        {
            if (cfg.wallCatchupK <= 0f)
            {
                return cfg.wallComfortGap;
            }

            float target = GetPlayerTargetSpeed(cfg, distanceUnits, speedOverrideUnits);
            return cfg.wallComfortGap + (target - GetWallBaseSpeed(cfg, distanceUnits)) / cfg.wallCatchupK;
        }

        /// <summary>
        /// Jump horizontal coverage when moving from hFrom to hTo (in Godot level convention: lower level number = higher ground;
        /// stepDeltaTiles = hTo - hFrom, negative means jumping upward).
        /// </summary>
        public float JumpDistanceDeltaUnits(GameConfigSO cfg, float speedUnits, int stepDeltaTiles)
        {
            if (stepDeltaTiles == 0)
            {
                return cfg.JumpDistanceUnits(speedUnits);
            }

            float apex = cfg.JumpApexHeightUnits();
            float climbUnits = -stepDeltaTiles * cfg.tileSizeUnits;
            if (stepDeltaTiles == -2 && cfg.doubleJumpEnabled)
            {
                float djMult = Mathf.Clamp(cfg.doubleJumpVelocityMult, 0.5f, 1.05f);
                float apex2 = apex * (1f + djMult * djMult);
                float fallDist2 = apex2 - climbUnits;
                if (fallDist2 <= (2.0f / GameConfigSO.PixelsPerUnit))
                {
                    return 0f;
                }
                float tRise1 = (Mathf.Abs(cfg.jumpVelocity) / cfg.gravity) * 0.85f;
                float tRise2 = Mathf.Abs(cfg.jumpVelocity * djMult) / cfg.gravity;
                float tFall2 = Mathf.Sqrt(2.0f * fallDist2 / (cfg.gravity * cfg.fallGravityMult));
                return speedUnits * (tRise1 + tRise2 + tFall2);
            }

            float fallDist = apex - climbUnits;
            if (fallDist <= (2.0f / GameConfigSO.PixelsPerUnit))
            {
                return 0f;
            }

            float tRise = Mathf.Abs(cfg.jumpVelocity) / cfg.gravity;
            float tFall = Mathf.Sqrt(2.0f * fallDist / (cfg.gravity * cfg.fallGravityMult));
            return speedUnits * (tRise + tFall);
        }

        public float MaxSafeGapUnitsBetween(GameConfigSO cfg, float speedUnits, int hFrom, int hTo)
        {
            int stepDelta = hTo - hFrom;
            int minStep = cfg != null && cfg.doubleJumpEnabled ? -2 : -1;
            if (stepDelta < minStep)
            {
                return 0f;
            }

            float safety = stepDelta < 0 ? pitSafetyUp : pitSafety;
            return JumpDistanceDeltaUnits(cfg, speedUnits, stepDelta) * safety;
        }

        public float MinLandingUnitsBetween(GameConfigSO cfg, float speedUnits, float gapUnits, int hFrom, int hTo)
        {
            return Mathf.Max(0f, JumpDistanceDeltaUnits(cfg, speedUnits, hTo - hFrom) - gapUnits);
        }

        public float MaxSafeGapUnitsFor(GameConfigSO cfg, float speedUnits)
        {
            return cfg.JumpDistanceUnits(speedUnits) * pitSafety;
        }

        public int MaxSafeGapTiles(GameConfigSO cfg, float speedUnits)
        {
            return Mathf.FloorToInt(MaxSafeGapUnitsFor(cfg, speedUnits) / cfg.tileSizeUnits);
        }

        public float MinLandingUnitsFor(GameConfigSO cfg, float speedUnits, float gapUnits)
        {
            return Mathf.Max(0f, cfg.JumpDistanceUnits(speedUnits) - gapUnits);
        }

        public float MaxSafeStepUnits(GameConfigSO cfg)
        {
            return cfg.JumpApexHeightUnits() * maxSafeStepApexRatio;
        }

        public int MaxSafeStepTiles(GameConfigSO cfg)
        {
            return Mathf.Max(1, Mathf.FloorToInt(MaxSafeStepUnits(cfg) / cfg.tileSizeUnits));
        }

        public float MinHazardSpacingUnitsFor(GameConfigSO cfg, float speedUnits)
        {
            return Mathf.Max(speedUnits * minReactionTimeSec, cfg.JumpDistanceUnits(speedUnits) * minSpacingJumpMult);
        }

        public float DipAfterClearanceUnitsFor(GameConfigSO cfg, float speedUnits)
        {
            return cfg.JumpDistanceUnits(speedUnits) * dipAfterJumpMult + dipAfterExtraTiles * cfg.tileSizeUnits;
        }
    }
}
