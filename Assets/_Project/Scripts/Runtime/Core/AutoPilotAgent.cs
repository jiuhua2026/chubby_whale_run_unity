using ChubbyWhale.Chase;
using ChubbyWhale.Config;
using ChubbyWhale.Player;
using ChubbyWhale.Services;
using ChubbyWhale.World;
using UnityEngine;

namespace ChubbyWhale.Core
{
    /// <summary>
    /// Physics-accurate lookahead AutoPilot mirrored from Godot AutoPilot.gd.
    /// Feeds real jump/slide/dash input frames into PlayerController for >2500m PlayMode
    /// solvability verification without bypassing player physics or colliders.
    /// </summary>
    public sealed class AutoPilotAgent
    {
        private const float LeadLowRatioMin = 0.32f;
        private const float LeadLowRatioMax = 0.82f;
        private const float LeadPitRatioMax = 0.45f;
        private const float SlideLeadUnits = 260f / 64f;
        private const float SlideTailUnits = 70f / 64f;
        private const float JumpHoldSec = 0.46f;

        private PlayerController _player;
        private TerrainGenerator _terrain;
        private GameConfigSO _config;
        private GameStateService _gameState;
        private ChaseDirector _director;
        private ChaserController _chaser;

        private float _jumpHold;
        private bool _wantDoubleJump;
        private float _doubleJumpDelay;
        private float _slideUntilX = -1f;
        private bool _sliding;

        public bool Enabled { get; set; }
        public int Jumps { get; private set; }
        public int Slides { get; private set; }
        public int Dashes { get; private set; }

        public void Initialize(
            PlayerController player,
            TerrainGenerator terrain,
            GameConfigSO config,
            GameStateService gameState,
            ChaseDirector director = null,
            ChaserController chaser = null)
        {
            _player = player;
            _terrain = terrain;
            _config = config;
            _gameState = gameState;
            _director = director;
            _chaser = chaser;
            Reset();
        }

        public void Reset()
        {
            _jumpHold = 0f;
            _wantDoubleJump = false;
            _doubleJumpDelay = 0f;
            _slideUntilX = -1f;
            _sliding = false;
            Jumps = 0;
            Slides = 0;
            Dashes = 0;
            _player?.SetExternalInput(default, false);
        }

        public void Step(float dt)
        {
            if (!Enabled || _player == null || _terrain == null || _config == null || _gameState == null)
            {
                return;
            }

            if (!_gameState.IsRunning)
            {
                return;
            }

            float tile = Mathf.Max(0.25f, _config.tileSizeUnits);
            float px = _player.transform.position.x;
            float speed = Mathf.Max(_player.SpeedUnits, 1f);

            float jumpVel = Mathf.Abs(_config.jumpVelocity);
            float grav = Mathf.Max(_config.gravity, 0.1f);
            float riseTime = jumpVel / grav;
            float apexDist = speed * riseTime;
            float airTime = riseTime + Mathf.Sqrt(2f * (jumpVel * riseTime * 0.5f) / Mathf.Max(grav * _config.fallGravityMult, 0.1f));
            float jumpDist = speed * airTime;

            float leadLowLo = apexDist * LeadLowRatioMin;
            float leadLowHi = apexDist * LeadLowRatioMax;
            float leadPitLo = 20f / 64f;
            float leadPitHi = jumpDist * LeadPitRatioMax;
            float leadStepHi = speed * 0.34f;

            float spanUnits = jumpDist + SlideLeadUnits;
            int spanCols = Mathf.CeilToInt(spanUnits / tile) + 3;
            int startCol = Mathf.FloorToInt((px - tile * 2f) / tile);

            bool jumpNow = false;
            bool needDoubleJump = false;
            float stepAheadX = float.PositiveInfinity;
            int prevLv = _terrain.LevelAtWorldX(startCol * tile);

            for (int i = 0; i <= spanCols; i++)
            {
                int col = startCol + i;
                float cx = col * tile;
                float d = cx - px;

                int lv = _terrain.LevelAtWorldX(cx);
                if (lv <= TerrainSequencePlanner.LevelUnloaded)
                {
                    break;
                }

                int hazard = _terrain.HazardAtWorldX(cx);
                int plv = i == 0 ? lv : prevLv;
                prevLv = lv;
                if (plv <= TerrainSequencePlanner.LevelUnloaded) plv = lv;

                if (d > 0f && lv < plv && plv <= 0 && cx < stepAheadX)
                {
                    stepAheadX = cx;
                }

                if (hazard == TerrainPatterns.Overhead && d <= SlideLeadUnits && cx < stepAheadX)
                {
                    _slideUntilX = Mathf.Max(_slideUntilX, cx + tile + SlideTailUnits);
                }

                if (d < 0f) continue;

                if (hazard == TerrainPatterns.Low && d >= leadLowLo && d <= leadLowHi)
                {
                    jumpNow = true;
                }

                if (hazard == TerrainPatterns.TallLow && d >= leadLowLo * 0.9f && d <= leadLowHi * 1.25f)
                {
                    jumpNow = true;
                    needDoubleJump = true;
                }

                if (lv < plv && d >= (4f / 64f) && d <= leadStepHi * (plv - lv >= 2 ? 1.35f : 1f))
                {
                    jumpNow = true;
                    if (plv - lv >= 2)
                    {
                        needDoubleJump = true;
                    }
                }

                if (lv > plv && lv > 0 && d >= leadPitLo && d <= leadPitHi)
                {
                    jumpNow = true;
                }
            }

            if (_player.IsOnFloor)
            {
                _wantDoubleJump = false;
                _doubleJumpDelay = 0f;
            }

            bool slideNow = px < _slideUntilX;
            bool triggerJump = false;
            bool releaseJump = false;

            if (_wantDoubleJump && !_player.IsOnFloor && _player.AirJumpsRemaining > 0)
            {
                _doubleJumpDelay -= dt;
                if (_doubleJumpDelay <= 0f)
                {
                    triggerJump = true;
                    _wantDoubleJump = false;
                    _jumpHold = JumpHoldSec;
                    Jumps++;
                }
            }
            else if (_jumpHold > 0f)
            {
                _jumpHold -= dt;
                if (_jumpHold <= 0f) releaseJump = true;
            }
            else if (jumpNow && _player.IsOnFloor)
            {
                triggerJump = true;
                _jumpHold = JumpHoldSec;
                Jumps++;
                if (needDoubleJump && _config.doubleJumpEnabled)
                {
                    _wantDoubleJump = true;
                    _doubleJumpDelay = riseTime * 0.62f;
                }
            }

            bool slidePressed = slideNow && !_sliding;
            if (slidePressed) Slides++;
            _sliding = slideNow;

            int needCharge = _gameState.EffectiveDashChargeMax();
            bool bossInRange = _director == null || !_director.InChase || (_chaser != null && _chaser.GapUnits <= _config.bossDashHitRange);
            bool dashPressed = _player.DashCharge >= needCharge && !_player.IsDashing && bossInRange;
            if (dashPressed) Dashes++;

            _player.SetExternalInput(new PlayerInputFrame
            {
                jumpPressed = triggerJump,
                jumpReleased = releaseJump,
                slidePressed = slidePressed,
                slideHeld = slideNow,
                dashPressed = dashPressed
            }, true);
        }
    }
}
