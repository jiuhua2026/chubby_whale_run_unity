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
        private const float GapBankReactionSec = 0.12f;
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
            if (player != null) player.Terrain = terrain;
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

        private void StepSpecial(SpecialSegment segment, float dt)
        {
            float x = segment.LocalX(_player.transform.position.x);
            float y = (_player.transform.position.y - segment.BaseY) * 64;
            float speed = _player.SpeedUnits * 64;
            bool jump = false, slide = false, second = false;
            if (_player.IsOnFloor)
            {
                _wantDoubleJump = false;
                switch (segment.Kind)
                {
                    case SpecialKind.Ship:
                        float reach = SpecialLayout.MastHalfWidth + _player.FootHalfWidthPx;
                        slide = y < SpecialLayout.MastBottom && x > SpecialLayout.Mast - reach - 87 &&
                            x < SpecialLayout.Mast + reach + 26;
                        break;
                    case SpecialKind.Bubble:
                        jump = y < 20 && x >= SpecialLayout.BubbleX - speed * .54f && x < SpecialLayout.Ledge;
                        second = x > SpecialLayout.BubbleX + SpecialLayout.BubbleRadiusX + SpecialLayout.BubblePadding;
                        break;
                    case SpecialKind.Ice:
                        if (x < SpecialLayout.IceStart)
                            jump = x >= Mathf.Min(605, segment.Center(0) - speed * .70f);
                        else if (x < SpecialLayout.IceEnd)
                            jump = x < 1100 ? x >= segment.Center(1) - speed * .66f :
                                x >= segment.Center(1) - SpecialLayout.BoardHalfWidth(false) + 10;
                        break;
                    case SpecialKind.Volcano:
                        if (y < 260)
                            jump = x >= 1024 + Mathf.RoundToInt(y / 90) * 164 - speed * .25f;
                        else if (y < 740)
                        {
                            int target = y < 350 ? 0 : y < 510 ? 1 : 2;
                            float cx = target < 2 ? segment.Center(target) : SpecialLayout.Summit + 50;
                            float limit = target == 0 ? SpecialLayout.Crater - 28 : segment.Center(target-1) + SpecialLayout.BoardHalfWidth(true) - 36;
                            jump = x >= Mathf.Min(limit, cx - speed * .67f);
                            second = true;
                        }
                        break;
                }
                if (jump && second)
                {
                    _wantDoubleJump = true;
                    _doubleJumpDelay = .22f;
                }
            }
            else if (_wantDoubleJump && (_doubleJumpDelay -= dt) <= 0)
            {
                jump = true;
                _wantDoubleJump = false;
            }
            if (jump) Jumps++;
            if (slide && !_sliding) Slides++;
            _player.SetExternalInput(new PlayerInputFrame
            {
                jumpPressed = jump, slideHeld = slide, slidePressed = slide && !_sliding
            });
            _sliding = slide;
            _jumpHold = 0;
            _slideUntilX = -1;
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

            var special = _terrain.SpecialAt(_player.transform.position.x);
            if (special != null)
            {
                StepSpecial(special, dt);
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
            float leadStepHi = speed * 0.34f;

            float spanUnits = jumpDist + SlideLeadUnits;
            int spanCols = Mathf.CeilToInt(spanUnits / tile) + 3;
            int startCol = Mathf.FloorToInt((px - tile * 2f) / tile);

            bool jumpNow = false;
            bool needDoubleJump = false;
            bool jumpAcrossGap = false;
            bool secondJumpAcrossGap = false;
            float stepAheadX = float.PositiveInfinity;
            int prevLv = TerrainSequencePlanner.LevelUnloaded;

            for (int i = 0; i <= spanCols; i++)
            {
                int col = startCol + i;
                float cx = col * tile;
                float d = cx - px;

                int lv = _terrain.LevelAtWorldX(cx, out bool openGap);
                if (lv <= TerrainSequencePlanner.LevelUnloaded)
                {
                    break;
                }

                if (openGap)
                {
                    // Look through the whole opening before reacting to obstacles or steps on the far bank.
                    int bankLevel;
                    bool gapContinues;
                    do
                    {
                        i++;
                        bankLevel = _terrain.LevelAtWorldX((startCol + i) * tile, out gapContinues);
                    }
                    while (gapContinues && i <= spanCols);

                    float bankX = (startCol + i) * tile;
                    if (gapContinues || bankLevel <= TerrainSequencePlanner.LevelUnloaded) break;
                    if (bankX <= px)
                    {
                        prevLv = bankLevel;
                        i--;
                        continue;
                    }

                    float bankY = _terrain.BaseAt(bankX) - bankLevel * tile;
                    float climb = bankY - _player.transform.position.y;
                    float footHalfWidth = _player.FootHalfWidthPx / GameConfigSO.PixelsPerUnit;
                    float timeToBank = Mathf.Max(0f, bankX - px - footHalfWidth) / speed;
                    if (_player.IsOnFloor)
                    {
                        // A short gap with a raised bank needs more vertical lead than a level gap.
                        float timeToClear = climb >= tile * 1.5f ? riseTime * .9f : climb > tile * .5f ? riseTime * .45f : 0f;
                        float takeoffLead = Mathf.Max(speed * dt * 2f, speed * timeToClear - (bankX - cx - footHalfWidth));
                        jumpAcrossGap = d <= takeoffLead;
                    }
                    else if (_config.doubleJumpEnabled && _player.AirJumpsRemaining > 0)
                    {
                        float vy = _player.Velocity.y;
                        float timeToApex = Mathf.Min(timeToBank, Mathf.Max(0f, vy / grav));
                        float fallTime = timeToBank - timeToApex;
                        float rise = vy * timeToApex - .5f * grav * timeToApex * timeToApex;
                        float fall = Mathf.Min(vy, 0f) * fallTime - .5f * grav * _config.fallGravityMult * fallTime * fallTime;
                        float clearance = 4f / GameConfigSO.PixelsPerUnit;
                        bool nearBank = timeToBank <= GapBankReactionSec;
                        secondJumpAcrossGap = (nearBank || (d <= 0f && vy <= jumpVel * .38f)) &&
                            rise + fall < climb + clearance;
                    }
                    break;
                }

                int hazard = _terrain.HazardAtWorldX(cx);
                int plv = prevLv <= TerrainSequencePlanner.LevelUnloaded ? lv : prevLv;
                prevLv = lv;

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

                if (lv > plv && lv > 0 && d >= 20f / 64f && d <= jumpDist * LeadPitRatioMax)
                {
                    jumpNow = true;
                }
            }

            if (_player.IsOnFloor)
            {
                _wantDoubleJump = false;
                _doubleJumpDelay = 0f;
            }

            bool slideNow = px < _slideUntilX && !jumpAcrossGap && !secondJumpAcrossGap;
            bool triggerJump = false;
            bool releaseJump = false;

            if (jumpAcrossGap || secondJumpAcrossGap)
            {
                triggerJump = true;
                _wantDoubleJump = false;
                _jumpHold = JumpHoldSec;
                Jumps++;
            }
            else if (_wantDoubleJump && !_player.IsOnFloor && _player.AirJumpsRemaining > 0)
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
            bool dashPressed = (_director == null || _director.EnrageTime < 0) && _player.DashCharge >= needCharge && !_player.IsDashing && bossInRange;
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
