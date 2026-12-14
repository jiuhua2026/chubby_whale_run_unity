using System;
using UnityEngine;

namespace ChubbyWhale.Config
{
    /// <summary>
    /// Single source of truth for Chubby Whale Run gameplay constants, converted to Unity Units (PPU = 64, 1 Unit = 64 px = 1 m).
    /// </summary>
    [CreateAssetMenu(fileName = "GameConfig", menuName = "ChubbyWhale/Config/GameConfig")]
    public sealed class GameConfigSO : ScriptableObject
    {
        public const float PixelsPerUnit = 64f;

        [Header("Grid & Scale")]
        [Tooltip("1 Unity Unit = 64 px = 1 m")]
        public float tileSizeUnits = 1f;
        public float characterScale = 0.85f;

        [Header("Player Horizontal Speed (u/s, u/s^2)")]
        [Tooltip("470 px/s")]
        public float runSpeedStart = 470f / PixelsPerUnit;
        [Tooltip("Dimensionless speed gain per unit of distance (0.010)")]
        public float runSpeedGain = 0.010f;
        [Tooltip("185 px/s max bonus -> 655 px/s (10.234375 u/s) top speed")]
        public float runSpeedBonusMax = 185f / PixelsPerUnit;
        [Tooltip("420 px/s^2 normal recovery acceleration")]
        public float accelNormal = 420f / PixelsPerUnit;

        [Header("Player Jump & Gravity (u/s, u/s^2)")]
        [Tooltip("760 px/s upward initial jump velocity")]
        public float jumpVelocity = 760f / PixelsPerUnit;
        [Tooltip("2100 px/s^2 downward gravity")]
        public float gravity = 2100f / PixelsPerUnit;
        public float fallGravityMult = 1.0f;
        [Tooltip("1500 px/s max fall speed")]
        public float maxFallSpeed = 1500f / PixelsPerUnit;
        [Range(0.1f, 1f)]
        public float jumpCutMult = 0.42f;
        public float coyoteTime = 0.10f;
        public float jumpBuffer = 0.12f;

        [Header("Player Double Jump")]
        public bool doubleJumpEnabled = true;
        [Range(0.5f, 1.05f)]
        [Tooltip("Second jump velocity ratio relative to primary jump (0.80 -> ~608 px/s)")]
        public float doubleJumpVelocityMult = 0.80f;
        [Tooltip("Duration of the 360-degree forward flip animation (0.34s golden timing)")]
        public float doubleJumpFlipTime = 0.34f;

        [Header("Player Collision & Slide")]
        [Tooltip("44 px = 0.6875 u")]
        public float standWidth = 44f / PixelsPerUnit;
        [Tooltip("104 px = 1.625 u")]
        public float standHeight = 104f / PixelsPerUnit;
        [Tooltip("66 px = 1.03125 u overhead clearance")]
        public float overheadClearance = 66f / PixelsPerUnit;
        public float slideHeightRatio = 0.52f;
        public float slideMinTime = 0.32f;
        public float slideMaxTime = 0.70f;
        public float slideSpeedMult = 1.06f;
        public bool airFastfallEnabled = true;
        [Tooltip("900 px/s fastfall boost")]
        public float airFastfallBoost = 900f / PixelsPerUnit;
        [Tooltip("2400 px downward ground probe")]
        public float rayProbeLen = 2400f / PixelsPerUnit;

        [Header("Animation & Timing")]
        public float jumpApexFrameRatio = 0.5f;
        public float jumpFallCurve = 0.5f;
        public int jumpLandingFrames = 3;
        public float jumpLandingTime = 0.14f;
        [Tooltip("210 px per 8-frame run cycle")]
        public float runCycleUnitsDefault = 210f / PixelsPerUnit;
        public bool animFpsSnap = true;
        public float animFpsHysteresis = 0.12f;
        public bool animUniformHeight = true;
        public float slideAnimTime = 0.70f;

        [Header("Near Miss & Dash")]
        [Tooltip("48 px clearance above 64 px low hazard")]
        public float nearMissMargin = 48f / PixelsPerUnit;
        [Tooltip("150 px slide lead before overhead hazard")]
        public float nearMissSlideLead = 150f / PixelsPerUnit;
        public int dashChargeMax = 3;
        public float dashSpeedMult = 1.35f;
        public float dashTime = 1.5f;
        public bool dashIgnoresHazard = true;
        public bool dashChargeLoseOnHit = true;

        [Header("Test Sandbox Speeds (u/s)")]
        public float testSpeedMin = 0f;
        public float testSpeedMax = 655f / PixelsPerUnit;
        public float testSpeedStep = 60f / PixelsPerUnit;
        public float testSpeedDefault = 420f / PixelsPerUnit;

        [Header("Hit & Recovery")]
        public float hitSpeedMult = 0.40f;
        public float hitStun = 0.22f;
        public float hitInvuln = 0.80f;
        [Tooltip("240 px/s^2 post-hit recovery acceleration")]
        public float accelRecover = 240f / PixelsPerUnit;
        public float hitPlantDropChance = 0.20f;
        [Tooltip("8 px camera shake on hazard hit")]
        public float hitShakeUnits = 8f / PixelsPerUnit;

        [Header("Death Wall")]
        [Tooltip("620 px behind player at start")]
        public float wallStartGap = 620f / PixelsPerUnit;
        [Tooltip("560 px cruise target gap")]
        public float wallComfortGap = 560f / PixelsPerUnit;
        public float wallCatchupK = 0.85f;
        [Tooltip("455 px/s base wall speed")]
        public float wallSpeedBase = 455f / PixelsPerUnit;
        public float wallSpeedGain = 0.0095f;
        [Tooltip("175 px/s max bonus -> 630 px/s < 655 px/s player max")]
        public float wallSpeedBonusMax = 175f / PixelsPerUnit;
        public bool wallSoftPush = true;

        [Header("Chase & Boss P1/P2")]
        [Tooltip("7680 px = 120 m")]
        public float chaseFirstAt = 7680f / PixelsPerUnit;
        [Tooltip("11520 px = 180 m")]
        public float chaseInterval = 11520f / PixelsPerUnit;
        [Tooltip("2600 px")]
        public float chaseSegmentLen = 2600f / PixelsPerUnit;
        [Tooltip("492 px")]
        public float chaserStartGap = 492f / PixelsPerUnit;
        [Tooltip("102 px")]
        public float chaserMinGap = 102f / PixelsPerUnit;
        public float chaserCloseRatio = 1.18f;
        [Tooltip("60 px")]
        public float chaserHitLunge = 60f / PixelsPerUnit;
        [Tooltip("300 px/s")]
        public float chaserLungeSpeed = 300f / PixelsPerUnit;
        public float chaserTauntTime = 0.22f;
        [Tooltip("6 px")]
        public float chaseShakeUnits = 6f / PixelsPerUnit;
        public float chaseVignetteMax = 0.85f;
        public float chaserFadeInSpeed = 0.7f;
        public float chaserFadeOutSpeed = 1.1f;
        [Tooltip("150 px/s")]
        public float chaserLeaveRate = 150f / PixelsPerUnit;

        [Header("Boss Combat & Cooler")]
        public int bossMaxHp = 3;
        [Tooltip("240 px")]
        public float bossDashHitRange = 240f / PixelsPerUnit;
        [Tooltip("160 px")]
        public float bossDashKnockback = 160f / PixelsPerUnit;
        public float bossPostHitRushSec = 1.80f;
        public float bossPostHitCloseRatio = 1.42f;
        public float chaseFirstDelaySec = 15.0f;
        public float chaseIntervalSec = 18.0f;
        public float chaseSegmentSec = 5.0f;
        public float bossP2WaveIntervalSec = 6.5f;
        public float bossP2ChaseSec = 5.2f;
        public float bossP2FadeInSpeed = 1.35f;
        public float bossP2CloseRatio = 1.28f;
        [Tooltip("76 px")]
        public float bossP2MinGap = 76f / PixelsPerUnit;
        public float bossProjWarnTime = 0.95f;
        [Tooltip("460 px/s")]
        public float bossProjWorldSpeed = 460f / PixelsPerUnit;
        public float bossProjStarDropChance = 0.12f;
        public int bossP2BarrageCount = 3;
        public float bossProjInterval = 2.05f;

        [Header("Camera & Terrain Generator")]
        public float cameraPlayerScreenRatio = 0.30f;
        public float cameraYSmooth = 6.0f;
        public int chunkCols = 12;
        public int levelCount = 3;
        [Tooltip("2600 px ahead")]
        public float generateAhead = 2600f / PixelsPerUnit;
        [Tooltip("900 px behind")]
        public float recycleBehind = 900f / PixelsPerUnit;

        public float JumpApexHeightUnits()
        {
            return (jumpVelocity * jumpVelocity) / (2.0f * gravity);
        }

        public float JumpAirTime()
        {
            float rise = Mathf.Abs(jumpVelocity) / gravity;
            float fall = Mathf.Sqrt(2.0f * JumpApexHeightUnits() / (gravity * fallGravityMult));
            return rise + fall;
        }

        public float JumpDistanceUnits(float speedUnits = -1f)
        {
            float s = speedUnits > 0f ? speedUnits : runSpeedStart;
            return s * JumpAirTime();
        }

        public static Vector2Int CoolerCapsForLevel(int upgradeLevel)
        {
            if (upgradeLevel <= 0) return new Vector2Int(3, 0);
            if (upgradeLevel == 1) return new Vector2Int(3, 1);
            if (upgradeLevel == 2) return new Vector2Int(5, 1);
            return new Vector2Int(5, 2);
        }

        public float SnapAnimFps(float rawFps, float displayRefreshRate, ref float prevSnappedFps)
        {
            if (!animFpsSnap || rawFps <= 0f)
            {
                prevSnappedFps = -1f;
                return rawFps;
            }

            float refresh = (displayRefreshRate < 30f || displayRefreshRate > 360f) ? 60f : displayRefreshRate;
            float best = refresh;
            float bestDelta = float.PositiveInfinity;

            for (int n = 1; n <= 12; n++)
            {
                float candidate = refresh / n;
                float delta = Mathf.Abs(candidate - rawFps);
                if (delta < bestDelta)
                {
                    bestDelta = delta;
                    best = candidate;
                }
            }

            if (prevSnappedFps > 0f
                && prevSnappedFps <= best * 1.4f
                && prevSnappedFps >= best * 0.7f
                && Mathf.Abs(rawFps - prevSnappedFps) <= Mathf.Abs(rawFps - best) * (1.0f + animFpsHysteresis))
            {
                return prevSnappedFps;
            }

            prevSnappedFps = best;
            return best;
        }
    }
}
