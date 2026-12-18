using System;
using ChubbyWhale.Config;
using ChubbyWhale.Services;
using ChubbyWhale.World;
using UnityEngine;

namespace ChubbyWhale.Player
{
    public enum PlayerState
    {
        Run = 0,
        Air = 1,
        Slide = 2,
        Stun = 3,
        Land = 4
    }

    public struct PlayerInputFrame
    {
        public bool jumpPressed;
        public bool jumpReleased;
        public bool slidePressed;
        public bool slideHeld;
        public bool dashPressed;
    }

    /// <summary>
    /// Chubby Whale runner controller with Godot-parity physics: variable jump height,
    /// coyote time (0.10s), jump + slide buffers (0.12s), fastfall, 40% hit slowdown,
    /// near-miss dash charges, and bubble shield.
    /// </summary>
    [RequireComponent(typeof(BoxCollider2D))]
    [RequireComponent(typeof(Rigidbody2D))]
    public sealed class PlayerController : MonoBehaviour
    {
        private const float FloorSnapUnits = 8f / GameConfigSO.PixelsPerUnit;
        private const float SkinWidthUnits = 0.02f;

        public event Action<string> OnHitTaken;
        public event Action OnBubbleShieldBroken;

        [Header("Dependencies")]
        [SerializeField] private GameConfigSO gameConfig;
        [SerializeField] private DifficultyConfigSO difficultyConfig;
        [SerializeField] private LayerMask worldGroundMask = 1; // Default layer
        [SerializeField] private SpriteRenderer spriteRenderer;
        [SerializeField] private WhaleSkinAnimationSO defaultSkin;
        [SerializeField] private DashAfterimagePool dashFx;

        private BoxCollider2D _boxCollider;
        private Rigidbody2D _rb;
        private WhaleAnimatorBridge _animator;
        private GameStateService _gameState;
        private AudioService _audio;
        private readonly RaycastHit2D[] _castHits = new RaycastHit2D[4];
        private ContactFilter2D _groundFilter;

        private static readonly int ModulatePropId = Shader.PropertyToID("_Modulate");

        private LineRenderer _shieldOuterLine;
        private LineRenderer _shieldInnerLine;
        private LineRenderer _shieldGlintLine;
        private SpriteRenderer _shieldFillRenderer;
        private Sprite _shieldCircleSprite;
        private Texture2D _shieldCircleTex;
        private Material _shieldMaterial;
        private Material _hdrSpriteMat;
        private MaterialPropertyBlock _mpb;

        private Vector2 _velocity;
        private bool _isOnFloor;
        private float _coyoteTimer;
        private float _jumpBufferTimer;
        private float _slideBufferTimer;
        private float _slideElapsed;
        private float _stunTimer;
        private float _invulnTimer;
        private bool _recovering;
        private float _strideAccumUnits;
        private float _apexDistUnits = -1f;
        private float _landTimer;
        private float _preLandVy;
        private bool _landedOnIce;
        private bool _fastfallUsed;
        private int _airJumpsRemaining = 1;
        private float _doubleJumpFlipTimer;
        private float _doubleJumpFlipDuration = 0.34f;
        private bool _doubleJumpGhost1Spawned;
        private bool _doubleJumpGhost2Spawned;
        private float _prevSnappedFps = -1f;

        private float _nearMissLastAwardX = -1e9f;
        private float _slideStartedX = -1e9f;
        private int _hitSerial;
        private float _dashTimer;
        private float _dashTotalDuration = 1.5f;
        private float _shieldAnimTime;

        private PlayerInputFrame _queuedInput;
        private bool _useExternalInput;
        private PlayerInputFrame _externalInput;

        public float SpeedUnits { get; private set; }
        public Vector2 Velocity => _velocity;
        public PlayerState State { get; private set; } = PlayerState.Run;
        public bool Alive { get; private set; } = true;
        public float BodyHeightPx => _boxCollider.size.y * GameConfigSO.PixelsPerUnit;
        public float FootHalfWidthPx => _boxCollider.size.x * GameConfigSO.PixelsPerUnit * .5f;
        public bool IsOnFloor => _isOnFloor;
        public bool IsSliding => State == PlayerState.Slide;
        public bool IsDashing => _dashTimer > 0f;
        public int AirJumpsRemaining => _airJumpsRemaining;
        public bool IsDoubleJumpFlipping => _doubleJumpFlipTimer > 0f;
        public int DashCharge { get; private set; }
        public int DashCount { get; private set; }
        public int BubbleShield { get; private set; }
        public int HitSerial => _hitSerial;
        public float SlideStartedX => _slideStartedX;
        public float DashRatio => _dashTotalDuration > 0.001f
            ? Mathf.Clamp01(_dashTimer / _dashTotalDuration)
            : 0f;
        public float StrideDistanceUnits => _strideAccumUnits;
        public string CurrentAnimAction => _animator != null ? _animator.CurrentAction : string.Empty;
        public bool IsRecovering => _recovering;

        public void Initialize(
            GameConfigSO config,
            DifficultyConfigSO diffConfig,
            GameStateService gameState,
            AudioService audio,
            WhaleSkinAnimationSO skin,
            DashAfterimagePool fxPool = null)
        {
            gameConfig = config;
            difficultyConfig = diffConfig;
            _gameState = gameState;
            _audio = audio;
            if (skin != null) defaultSkin = skin;
            if (fxPool != null) dashFx = fxPool;

            EnsureSetup();
            if (dashFx != null)
            {
                dashFx.Initialize(transform, spriteRenderer);
            }
        }

        public void SetSkin(WhaleSkinAnimationSO skin)
        {
            if (skin == null) return;
            defaultSkin = skin;
            EnsureSetup();
            _animator.SetSkin(skin);
        }

        public TerrainGenerator Terrain { get; set; }
        public event Action OnVolcano;
        public void VolcanoShake() => OnVolcano?.Invoke();

        public void Bounce()
        {
            DoJump(playSound: false);
            _velocity.y = gameConfig.jumpVelocity * SpecialLayout.BounceMultiplier;
            _airJumpsRemaining = 1;
            _slideBufferTimer = 0;
        }

        public void SetExternalInput(PlayerInputFrame inputFrame, bool enabled = true)
        {
            _useExternalInput = enabled;
            _externalInput = inputFrame;
        }

        public void ResetPlayer(Vector2 worldPos)
        {
            EnsureSetup();
            transform.position = new Vector3(worldPos.x, worldPos.y, 0f);
            SpeedUnits = gameConfig != null ? gameConfig.runSpeedStart : (470f / 64f);
            _velocity = Vector2.zero;
            State = PlayerState.Run;
            Alive = true;
            _isOnFloor = true;

            _coyoteTimer = 0f;
            _jumpBufferTimer = 0f;
            _slideBufferTimer = 0f;
            _slideElapsed = 0f;
            _stunTimer = 0f;
            _invulnTimer = 0f;
            _recovering = false;
            _strideAccumUnits = 0f;
            _apexDistUnits = -1f;
            _landTimer = 0f;
            _preLandVy = 0f;
            _fastfallUsed = false;
            _airJumpsRemaining = (gameConfig == null || gameConfig.doubleJumpEnabled) ? 1 : 0;
            _doubleJumpFlipTimer = 0f;
            _doubleJumpFlipDuration = gameConfig != null && gameConfig.doubleJumpFlipTime > 0.05f ? gameConfig.doubleJumpFlipTime : 0.34f;
            _doubleJumpGhost1Spawned = false;
            _doubleJumpGhost2Spawned = false;
            _prevSnappedFps = -1f;

            _hitSerial = 0;
            _nearMissLastAwardX = -1e9f;
            _slideStartedX = -1e9f;
            DashCharge = 0;
            _dashTimer = 0f;
            DashCount = 0;

            string buff = _gameState != null ? _gameState.ActiveRunBuff : string.Empty;
            BubbleShield = (buff == "shield" || buff == "supreme_surge") ? 1 : 0;
            _shieldAnimTime = 0f;
            _queuedInput = default;

            if (dashFx != null) dashFx.ClearAll();
            _animator?.ClearFlipPose();
            ApplySpriteModulate(Vector4.one);
            ApplyStandShape();
            UpdateShieldVisuals();
        }

        public void StepReadyMotion(float speedUnits, float dt)
        {
            if (!Alive) return;
            SpeedUnits = speedUnits;
            State = PlayerState.Run;
            _velocity = new Vector2(speedUnits, -0.94f);
            MoveAndSlide2D(dt);
        }

        public void StepPhysics(float dt, PlayerInputFrame? overrideInput = null)
        {
            if (!Alive || (_gameState != null && !_gameState.IsRunning))
            {
                TickAnimation(dt);
                return;
            }

            PlayerInputFrame input = overrideInput ?? ConsumeInputFrame();

            UpdateTimers(dt);
            ProcessInput(input);
            ApplyHorizontal(dt);
            ApplyGravity(dt);
            MoveAndSlide2D(dt);
            UpdateState(input.slideHeld);
            TickAnimation(dt);
            UpdateShieldVisuals();
        }

        public void TakeHit(string kind)
        {
            if (!Alive || (_gameState != null && !_gameState.IsRunning)) return;
            if (_invulnTimer > 0f) return;

            bool ignoreHazard = gameConfig == null || gameConfig.dashIgnoresHazard;
            if (IsDashing && ignoreHazard) return;

            float invulnDur = gameConfig != null ? gameConfig.hitInvuln : 0.80f;

            if (BubbleShield > 0)
            {
                BubbleShield--;
                _invulnTimer = invulnDur;
                _hitSerial++;

                if (dashFx != null)
                {
                    bool slidingNow = IsSliding;
                    Vector2 centerOffset = slidingNow
                        ? new Vector2(-6f / 64f, 32f / 64f)
                        : new Vector2(-4f / 64f, 56f / 64f);
                    float radius = (slidingNow ? 54f : 70f) / GameConfigSO.PixelsPerUnit;
                    float sx = slidingNow ? 1.22f : 1.0f;
                    dashFx.SpawnShieldBreak((Vector2)transform.position + centerOffset, radius, sx);
                }

                _audio?.PlaySfx("shield_break", -2f);
                OnBubbleShieldBroken?.Invoke();
                UpdateShieldVisuals();
                return;
            }

            SpeedUnits *= (gameConfig != null ? gameConfig.hitSpeedMult : 0.40f);
            _stunTimer = gameConfig != null ? gameConfig.hitStun : 0.22f;
            CancelDoubleJumpFlip();
            _invulnTimer = invulnDur;
            _recovering = true;
            _hitSerial++;

            if (gameConfig == null || gameConfig.dashChargeLoseOnHit)
            {
                DashCharge = 0;
                _dashTimer = 0f;
                dashFx?.StopDash();
            }

            _audio?.PlaySfx("hit", 0f);
            dashFx?.SpawnHitBurst((Vector2)transform.position + new Vector2(16f / 64f, 14f / 64f));
            string dropped = _gameState != null ? _gameState.DropRandomPlant() : string.Empty;
            if (!string.IsNullOrEmpty(dropped))
            {
                dashFx?.SpawnPlantDrop(
                    (Vector2)transform.position + new Vector2(-18f / GameConfigSO.PixelsPerUnit, 34f / GameConfigSO.PixelsPerUnit),
                    dropped);
            }
            OnHitTaken?.Invoke(kind);
            _gameState?.NotifyPlayerHit(kind);
        }

        public bool AwardNearMiss()
        {
            if (!Alive || (_gameState != null && !_gameState.IsRunning)) return false;
            if (IsDashing) return false;

            int maxCharge = _gameState != null
                ? _gameState.EffectiveDashChargeMax()
                : (gameConfig != null ? gameConfig.dashChargeMax : 3);
            if (DashCharge >= maxCharge) return false;

            float tileUnits = gameConfig != null ? gameConfig.tileSizeUnits : 1f;
            if (transform.position.x < _nearMissLastAwardX + tileUnits) return false;

            _nearMissLastAwardX = transform.position.x;
            DashCharge++;
            _gameState?.NotifyNearMiss();

            if (DashCharge >= maxCharge)
            {
                _audio?.PlaySfx("dash_ready", -2.0f);
            }
            else
            {
                _audio?.PlaySfx("near_miss", 0f);
            }

            return true;
        }

        /// <summary>
        /// Grants full dash charges immediately (for sandbox / test harnesses).
        /// </summary>
        public void GrantFullDashCharge()
        {
            int maxCharge = _gameState != null
                ? _gameState.EffectiveDashChargeMax()
                : (gameConfig != null ? gameConfig.dashChargeMax : 3);
            DashCharge = maxCharge;
        }

        public void Kill(string reason)
        {
            if (!Alive) return;
            Alive = false;
            SpeedUnits = 0f;
            _velocity = Vector2.zero;
            UpdateShieldVisuals();
            _gameState?.EndRun(reason);
        }

        private void Awake()
        {
            EnsureSetup();
        }

        private void OnDestroy()
        {
            if (_shieldMaterial != null)
            {
                Destroy(_shieldMaterial);
                _shieldMaterial = null;
            }
            if (_shieldCircleSprite != null)
            {
                Destroy(_shieldCircleSprite);
                _shieldCircleSprite = null;
            }
            if (_shieldCircleTex != null)
            {
                Destroy(_shieldCircleTex);
                _shieldCircleTex = null;
            }
            if (_hdrSpriteMat != null)
            {
                Destroy(_hdrSpriteMat);
                _hdrSpriteMat = null;
            }
        }

        private void Update()
        {
            if (_useExternalInput) return;

            if (Input.GetKeyDown(KeyCode.Space)) _queuedInput.dashPressed = true;
            if (Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.W)) _queuedInput.jumpPressed = true;
            if (Input.GetKeyUp(KeyCode.UpArrow) || Input.GetKeyUp(KeyCode.W)) _queuedInput.jumpReleased = true;
            if (Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.S)) _queuedInput.slidePressed = true;
            _queuedInput.slideHeld = Input.GetKey(KeyCode.DownArrow) || Input.GetKey(KeyCode.S);
        }

        private void FixedUpdate()
        {
            if (_gameState == null)
            {
                // Standalone sandbox / greybox scene fallback
                StepStandalone(Time.fixedDeltaTime);
                return;
            }

            StepPhysics(Time.fixedDeltaTime);
        }

        private void StepStandalone(float dt)
        {
            PlayerInputFrame input = ConsumeInputFrame();
            UpdateTimers(dt);
            ProcessInput(input);
            ApplyHorizontal(dt);
            ApplyGravity(dt);
            MoveAndSlide2D(dt);
            UpdateState(input.slideHeld);
            TickAnimation(dt);
            UpdateShieldVisuals();
        }

        private PlayerInputFrame ConsumeInputFrame()
        {
            if (_useExternalInput)
            {
                PlayerInputFrame ext = _externalInput;
                _externalInput.jumpPressed = false;
                _externalInput.jumpReleased = false;
                _externalInput.slidePressed = false;
                _externalInput.dashPressed = false;
                return ext;
            }

            PlayerInputFrame frame = _queuedInput;
            _queuedInput.jumpPressed = false;
            _queuedInput.jumpReleased = false;
            _queuedInput.slidePressed = false;
            _queuedInput.dashPressed = false;
            return frame;
        }

        private void UpdateTimers(float dt)
        {
            _coyoteTimer = Mathf.Max(0f, _coyoteTimer - dt);
            _jumpBufferTimer = Mathf.Max(0f, _jumpBufferTimer - dt);
            _slideBufferTimer = Mathf.Max(0f, _slideBufferTimer - dt);
            _landTimer = Mathf.Max(0f, _landTimer - dt);
            _stunTimer = Mathf.Max(0f, _stunTimer - dt);
            _invulnTimer = Mathf.Max(0f, _invulnTimer - dt);

            if (BubbleShield > 0)
            {
                _shieldAnimTime += dt;
            }

            bool wasDashing = _dashTimer > 0f;
            _dashTimer = Mathf.Max(0f, _dashTimer - dt);
            if (dashFx != null)
            {
                if (_dashTimer > 0f)
                {
                    dashFx.SetDashRemaining(_dashTimer);
                }
                else if (wasDashing)
                {
                    dashFx.StopDash();
                }
            }

            if (IsSliding)
            {
                _slideElapsed += dt;
            }

            if (_doubleJumpFlipTimer > 0f)
            {
                _doubleJumpFlipTimer = Mathf.Max(0f, _doubleJumpFlipTimer - dt);
                float u = 1f - (_doubleJumpFlipTimer / Mathf.Max(_doubleJumpFlipDuration, 0.05f));
                if (!_doubleJumpGhost1Spawned && u >= 0.22f)
                {
                    _doubleJumpGhost1Spawned = true;
                    dashFx?.SpawnDoubleJumpGhost(0.30f);
                }
                if (!_doubleJumpGhost2Spawned && u >= 0.56f)
                {
                    _doubleJumpGhost2Spawned = true;
                    dashFx?.SpawnDoubleJumpGhost(0.24f);
                }
                if (_doubleJumpFlipTimer <= 0f)
                {
                    _animator?.ClearFlipPose();
                }
            }

            if (spriteRenderer != null)
            {
                if (_invulnTimer > 0f)
                {
                    bool blink = Mathf.Repeat(_invulnTimer, 0.12f) < 0.06f;
                    ApplySpriteModulate(blink ? new Vector4(1.6f, 1.2f, 1.2f, 1f) : Vector4.one);
                }
                else if (_dashTimer > 0f)
                {
                    // Smoothly ease the blue-white HDR highlight back to neutral over the final 0.25s
                    float fadeT = Mathf.Clamp01(_dashTimer / 0.25f);
                    fadeT = fadeT * fadeT * (3f - 2f * fadeT);
                    ApplySpriteModulate(Vector4.Lerp(Vector4.one, new Vector4(1.25f, 1.45f, 1.65f, 1f), fadeT));
                }
                else
                {
                    ApplySpriteModulate(Vector4.one);
                }
            }
        }

        private void ProcessInput(PlayerInputFrame input)
        {
            int maxCharge = _gameState != null
                ? _gameState.EffectiveDashChargeMax()
                : (gameConfig != null ? gameConfig.dashChargeMax : 3);

            if (input.dashPressed && DashCharge >= maxCharge && !IsDashing)
            {
                StartDash();
            }

            float jumpBuf = gameConfig != null ? gameConfig.jumpBuffer : 0.12f;
            if (input.jumpPressed)
            {
                _jumpBufferTimer = jumpBuf;
            }

            if (input.jumpReleased && _velocity.y > 0f)
            {
                float cutMult = gameConfig != null ? gameConfig.jumpCutMult : 0.42f;
                _velocity.y *= cutMult;
            }

            if (_jumpBufferTimer > 0f && (_coyoteTimer > 0f || _isOnFloor))
            {
                DoJump();
            }
            else if (input.jumpPressed
                && !_isOnFloor
                && _coyoteTimer <= 0f
                && (gameConfig == null || gameConfig.doubleJumpEnabled)
                && _airJumpsRemaining > 0)
            {
                DoDoubleJump();
            }

            if (input.slidePressed)
            {
                if (_isOnFloor)
                {
                    StartSlide();
                }
                else
                {
                    _slideBufferTimer = jumpBuf;
                    CancelDoubleJumpFlip();
                    if (gameConfig == null || gameConfig.airFastfallEnabled)
                    {
                        float boost = gameConfig != null ? gameConfig.airFastfallBoost : (900f / 64f);
                        _velocity.y -= boost;
                        _fastfallUsed = true;
                    }
                }
            }

            float slideMin = gameConfig != null ? gameConfig.slideMinTime : 0.32f;
            float slideMax = gameConfig != null && gameConfig.slideMaxTime > slideMin ? gameConfig.slideMaxTime : 0.70f;
            if (IsSliding && (_slideElapsed >= slideMax || (!input.slideHeld && _slideElapsed >= slideMin)))
            {
                EndSlide();
            }
        }

        private void DoJump(bool playSound = true)
        {
            float jumpVel = gameConfig != null ? gameConfig.jumpVelocity : (760f / 64f);
            _velocity.y = jumpVel;
            _isOnFloor = false;
            _jumpBufferTimer = 0f;
            _coyoteTimer = 0f;
            _apexDistUnits = -1f;
            _landTimer = 0f;
            _fastfallUsed = false;
            CancelDoubleJumpFlip();
            if (IsSliding)
            {
                EndSlide();
            }
            State = PlayerState.Air;
            if (playSound) _audio?.PlaySfxPitched("jump", -8.0f);
        }

        private void DoDoubleJump()
        {
            _airJumpsRemaining = Mathf.Max(0, _airJumpsRemaining - 1);
            float jumpVel = gameConfig != null ? gameConfig.jumpVelocity : (760f / 64f);
            float mult = gameConfig != null ? gameConfig.doubleJumpVelocityMult : 0.80f;
            _velocity.y = jumpVel * mult;
            _isOnFloor = false;
            _jumpBufferTimer = 0f;
            _coyoteTimer = 0f;
            _apexDistUnits = -1f;
            _landTimer = 0f;
            _fastfallUsed = false;
            if (IsSliding)
            {
                EndSlide();
            }
            State = PlayerState.Air;

            _doubleJumpFlipDuration = gameConfig != null && gameConfig.doubleJumpFlipTime > 0.05f
                ? gameConfig.doubleJumpFlipTime
                : 0.34f;
            _doubleJumpFlipTimer = _doubleJumpFlipDuration;
            _doubleJumpGhost1Spawned = false;
            _doubleJumpGhost2Spawned = false;

            dashFx?.SpawnDoubleJumpFx(transform.position, _doubleJumpFlipDuration);
            _audio?.PlaySfx("jump", -6.5f, UnityEngine.Random.Range(1.22f, 1.30f));
        }

        private void CancelDoubleJumpFlip()
        {
            if (_doubleJumpFlipTimer <= 0f) return;
            _doubleJumpFlipTimer = 0f;
            _animator?.ClearFlipPose();
            dashFx?.CancelDoubleJumpArc();
        }

        private void StartSlide()
        {
            if (IsSliding) return;
            State = PlayerState.Slide;
            _slideStartedX = transform.position.x;
            _slideElapsed = 0f;
            ApplySlideShape();
        }

        private void EndSlide()
        {
            if (!IsSliding) return;
            State = PlayerState.Run;
            ApplyStandShape();
        }

        private void StartDash()
        {
            CancelDoubleJumpFlip();
            DashCharge = 0;
            float baseDashTime = gameConfig != null ? gameConfig.dashTime : 1.5f;
            bool supreme = _gameState != null && _gameState.ActiveRunBuff == "supreme_surge";
            _dashTimer = baseDashTime * (supreme ? 1.35f : 1.0f);
            _dashTotalDuration = Mathf.Max(_dashTimer, 0.001f);
            DashCount++;
            _gameState?.NotifyDashStarted();
            dashFx?.StartDash();
            dashFx?.SetDashRemaining(_dashTimer);
            _audio?.PlaySfx("dash", 2.0f);
        }

        private void ApplyHorizontal(float dt)
        {
            bool streamBuff = _gameState != null && _gameState.ActiveRunBuff == "streamline";
            float baseSlideMult = gameConfig != null ? gameConfig.slideSpeedMult : 1.06f;
            baseSlideMult = SpecialLayout.SlideMultiplier(_gameState?.CurrentBiomeId, baseSlideMult);
            float slideMult = baseSlideMult + (streamBuff ? 0.08f : 0f);
            float mult = IsSliding ? slideMult : 1.0f;
            if (_dashTimer > 0f)
            {
                mult *= gameConfig != null ? gameConfig.dashSpeedMult : 1.35f;
            }

            float baseTarget = ComputeTargetSpeed();
            float target = baseTarget * mult;

            if (_stunTimer > 0f)
            {
                _velocity.x = SpeedUnits;
                return;
            }

            float recAccel = (gameConfig != null ? gameConfig.accelRecover : (240f / 64f)) * (streamBuff ? 1.28f : 1f);
            float normAccel = gameConfig != null ? gameConfig.accelNormal : (420f / 64f);
            float accel = _recovering ? recAccel : normAccel;

            SpeedUnits = Mathf.MoveTowards(SpeedUnits, target, accel * dt);
            if (_recovering && SpeedUnits >= baseTarget - (1f / GameConfigSO.PixelsPerUnit))
            {
                _recovering = false;
            }
            _velocity.x = SpeedUnits;
        }

        private void ApplyGravity(float dt)
        {
            float g = gameConfig != null ? gameConfig.gravity : (2100f / 64f);
            float fallMult = gameConfig != null ? gameConfig.fallGravityMult : 1.0f;
            float maxFall = gameConfig != null ? gameConfig.maxFallSpeed : (1500f / 64f);

            if (_velocity.y < 0f)
            {
                g *= fallMult;
            }
            _velocity.y = Mathf.Max(_velocity.y - g * dt, -maxFall);
        }

        private void MoveAndSlide2D(float dt)
        {
            Vector2 pos = transform.position;
            float startX = pos.x;
            _landedOnIce = false;
            _preLandVy = _velocity.y;
            bool wasOnFloor = _isOnFloor;

            Vector2 size = _boxCollider.size;
            Vector2 offset = _boxCollider.offset;

            // Horizontal sweep (bottom margin 0.04u avoids snagging on adjacent chunk seams)
            float dx = _velocity.x * dt;
            if (Mathf.Abs(dx) > 1e-6f)
            {
                float bottomTrim = 0.04f;
                float topTrim = 0.02f;
                float hBoxH = Mathf.Max(0.05f, size.y - bottomTrim - topTrim);
                Vector2 hCenter = pos + new Vector2(offset.x, bottomTrim + hBoxH * 0.5f);
                Vector2 boxSize = new Vector2(Mathf.Max(0.05f, size.x - SkinWidthUnits), hBoxH);
                int hitCount = Physics2D.BoxCast(hCenter, boxSize, 0f, new Vector2(Mathf.Sign(dx), 0f), _groundFilter, _castHits, Mathf.Abs(dx) + SkinWidthUnits);
                if (hitCount > 0)
                {
                    float allowed = Mathf.Max(0f, _castHits[0].distance - SkinWidthUnits);
                    pos.x += Mathf.Sign(dx) * allowed;
                    _velocity.x = 0f;
                }
                else
                {
                    pos.x += dx;
                }
            }

            // Vertical sweep
            float dy = _velocity.y * dt;
            _isOnFloor = false;

            if (dy <= 0f)
            {
                const float probeLift = 0.10f;
                float probeH = 0.60f;
                float probeW = Mathf.Max(0.05f, size.x - SkinWidthUnits * 2f);
                Vector2 probeCenter = pos + new Vector2(offset.x, probeLift + probeH * 0.5f);
                float maxSnap = wasOnFloor ? FloorSnapUnits : SkinWidthUnits;
                float castDist = probeLift + Mathf.Abs(dy) + maxSnap;

                int hitCount = Physics2D.BoxCast(probeCenter, new Vector2(probeW, probeH), 0f, Vector2.down, _groundFilter, _castHits, castDist);
                if (hitCount > 0)
                {
                    float deltaToFloor = _castHits[0].distance - probeLift;
                    if (deltaToFloor <= Mathf.Abs(dy) + (wasOnFloor ? FloorSnapUnits : 0.01f))
                    {
                        pos.y -= deltaToFloor;
                        _velocity.y = 0f;
                        _isOnFloor = true;
                    }
                    else
                    {
                        pos.y += dy;
                    }
                }
                else
                {
                    pos.y += dy;
                }
            }
            else
            {
                Vector2 vertBoxSize = new Vector2(Mathf.Max(0.05f, size.x - SkinWidthUnits * 2f), Mathf.Max(0.05f, size.y - SkinWidthUnits));
                int hitCount = Physics2D.BoxCast(pos + offset, vertBoxSize, 0f, Vector2.up, _groundFilter, _castHits, dy + SkinWidthUnits);
                if (hitCount > 0)
                {
                    float allowed = Mathf.Max(0f, _castHits[0].distance - SkinWidthUnits);
                    pos.y += allowed;
                    _velocity.y = 0f;
                }
                else
                {
                    pos.y += dy;
                }
            }

            if (Terrain != null)
            {
                SpecialSegment segment = Terrain.SpecialAt(pos.x);
                if (segment != null && segment.ResolveMotion(this, transform.position, ref pos, wasOnFloor))
                {
                    _landedOnIce = segment.Kind == SpecialKind.Ice;
                    _velocity.y = 0;
                    _isOnFloor = true;
                }
            }
            transform.position = new Vector3(pos.x, pos.y, 0f);
            if (_isOnFloor)
            {
                _coyoteTimer = gameConfig != null ? gameConfig.coyoteTime : 0.10f;
                _airJumpsRemaining = (gameConfig == null || gameConfig.doubleJumpEnabled) ? 1 : 0;
                CancelDoubleJumpFlip();
            }
            _strideAccumUnits += Mathf.Abs(pos.x - startX);
        }

        private void UpdateState(bool slideHeld)
        {
            if (_stunTimer > 0f)
            {
                if (IsSliding) EndSlide();
                State = PlayerState.Stun;
                return;
            }

            if (!_isOnFloor)
            {
                if (State != PlayerState.Slide)
                {
                    State = PlayerState.Air;
                }
                return;
            }

            if (State == PlayerState.Stun) State = PlayerState.Run;
            if (State == PlayerState.Air)
            {
                State = PlayerState.Land;
                _landTimer = gameConfig != null ? gameConfig.jumpLandingTime : 0.14f;
                ApplyStandShape();
                _apexDistUnits = -1f;

                if (_fastfallUsed && !_landedOnIce)
                {
                    _audio?.PlaySfxPitched("heavy_land", -7.0f, 0.08f);
                }

                float heavyThreshold = 420f / GameConfigSO.PixelsPerUnit;
                if (dashFx != null && (_fastfallUsed || _preLandVy <= -heavyThreshold))
                {
                    float intensity = Mathf.Clamp(Mathf.Abs(_preLandVy) / (760f / GameConfigSO.PixelsPerUnit), 0.72f, 1.0f);
                    dashFx.SpawnLandingDust(transform.position, intensity);
                }

                _fastfallUsed = false;

                if (_slideBufferTimer > 0f || slideHeld)
                {
                    _slideBufferTimer = 0f;
                    StartSlide();
                }
            }
            else if (State == PlayerState.Land && _landTimer <= 0f)
            {
                State = PlayerState.Run;
            }
        }

        private void TickAnimation(float dt)
        {
            if (_animator == null || !_animator.IsLoaded) return;

            if (IsSliding && _animator.HasClip("slide"))
            {
                _animator.ClearFlipPose();
                int n = _animator.FrameCount("slide");
                int idx;
                if (n >= 8)
                {
                    float slideMin = gameConfig != null ? gameConfig.slideMinTime : 0.32f;
                    float slideMax = gameConfig != null && gameConfig.slideMaxTime > slideMin ? gameConfig.slideMaxTime : 0.70f;
                    float riseStart = Mathf.Max(0.24f, slideMax - 0.16f);
                    // 3-beat slide animation synced to [0 .. slideMax]:
                    // 0.00..0.10s duck-in (0->1) -> 0.10..0.54s low crouch loop (2->3->4->3) -> 0.54..0.70s crisp stand-up (5->6->7)
                    if (_slideElapsed < 0.05f)
                    {
                        idx = 0;
                    }
                    else if (_slideElapsed < 0.10f)
                    {
                        idx = 1;
                    }
                    else if (_slideElapsed < riseStart)
                    {
                        int step = Mathf.FloorToInt((_slideElapsed - 0.10f) * 10f) % 4;
                        idx = step == 0 ? 2 : (step == 1 ? 3 : (step == 2 ? 4 : 3));
                    }
                    else
                    {
                        float riseU = Mathf.Clamp01((_slideElapsed - riseStart) / Mathf.Max(slideMax - riseStart, 0.05f));
                        idx = 5 + Mathf.Clamp(Mathf.FloorToInt(riseU * 3f), 0, 2);
                    }
                }
                else
                {
                    float slideAnimTime = gameConfig != null ? gameConfig.slideAnimTime : 0.70f;
                    float t = Mathf.Clamp01(_slideElapsed / Mathf.Max(slideAnimTime, 0.05f));
                    idx = Mathf.FloorToInt(t * (n - 1));
                }
                _animator.Play("slide", dt, 0f, Mathf.Clamp(idx, 0, n - 1));
                return;
            }

            if (State == PlayerState.Land && _animator.HasClip("jump"))
            {
                _animator.ClearFlipPose();
                int n = _animator.FrameCount("jump");
                int landFrames = Mathf.Min(gameConfig != null ? gameConfig.jumpLandingFrames : 3, n);
                int first = n - landFrames;
                float landTotal = gameConfig != null ? gameConfig.jumpLandingTime : 0.14f;
                float t = 1f - Mathf.Clamp01(_landTimer / Mathf.Max(landTotal, 0.001f));
                int idx = first + Mathf.Clamp(Mathf.FloorToInt(t * landFrames), 0, landFrames - 1);
                _animator.Play("jump", dt, 0f, idx);
                return;
            }

            bool readyPhase = _gameState != null && _gameState.IsReadyPhase;
            if (!readyPhase && !_isOnFloor && _animator.HasClip("jump"))
            {
                if (_doubleJumpFlipTimer > 0f)
                {
                    int n = _animator.FrameCount("jump");
                    float u = Mathf.Clamp01(1f - (_doubleJumpFlipTimer / Mathf.Max(_doubleJumpFlipDuration, 0.05f)));
                    float ease = 1f - Mathf.Pow(1f - u, 2.15f);
                    float angleDeg = -360f * ease;

                    Vector2 squash;
                    if (u < 0.14f)
                    {
                        float k = u / 0.14f;
                        squash = Vector2.Lerp(new Vector2(1.05f, 0.94f), new Vector2(0.94f, 1.07f), k);
                    }
                    else if (u < 0.78f)
                    {
                        squash = new Vector2(0.95f, 0.96f);
                    }
                    else
                    {
                        float k = (u - 0.78f) / 0.22f;
                        squash = Vector2.Lerp(new Vector2(0.95f, 0.96f), Vector2.one, k);
                    }

                    int flipFrameIdx = u < 0.82f
                        ? Mathf.Clamp(4, 0, n - 1)
                        : Mathf.Clamp(2, 0, n - 1);

                    _animator.SetFlipPose(angleDeg, squash, 52f / GameConfigSO.PixelsPerUnit);
                    _animator.Play("jump", dt, 0f, flipFrameIdx);
                    return;
                }

                _animator.ClearFlipPose();
                int ji = ComputeJumpFrameIndex();
                _animator.Play("jump", dt, 0f, ji);
                return;
            }

            _animator.ClearFlipPose();

            float readyMinSpeed = 220f / GameConfigSO.PixelsPerUnit;
            float animSpd = readyPhase ? Mathf.Max(SpeedUnits, readyMinSpeed) : SpeedUnits;
            int nRun = _animator.FrameCount("run");
            float cycleUnits = gameConfig != null ? gameConfig.runCycleUnitsDefault : (210f / 64f);
            float fpsRaw = animSpd * nRun / Mathf.Max(cycleUnits, 0.02f);
            float fps = gameConfig != null
                ? gameConfig.SnapAnimFps(fpsRaw, (float)Screen.currentResolution.refreshRateRatio.value, ref _prevSnappedFps)
                : fpsRaw;
            _animator.Play("run", dt, fps, -1, fpsRaw);
        }

        private int ComputeJumpFrameIndex()
        {
            int n = _animator.FrameCount("jump");
            if (n <= 1) return 0;

            float apexRatio = Mathf.Clamp(gameConfig != null ? gameConfig.jumpApexFrameRatio : 0.5f, 0.1f, 0.9f);
            int apexFrame = Mathf.FloorToInt((n - 1) * apexRatio);

            if (_velocity.y > 0f)
            {
                float jumpVel = gameConfig != null ? gameConfig.jumpVelocity : (760f / 64f);
                float t = 1f - Mathf.Clamp01(_velocity.y / Mathf.Max(Mathf.Abs(jumpVel), 0.05f));
                return Mathf.FloorToInt(t * apexFrame);
            }

            float d = DistanceToGroundUnits();
            if (_apexDistUnits <= 0f)
            {
                _apexDistUnits = Mathf.Max(d, 1f / GameConfigSO.PixelsPerUnit);
            }

            float prog = 1f - Mathf.Clamp01(d / _apexDistUnits);
            float curve = gameConfig != null ? gameConfig.jumpFallCurve : 0.5f;
            prog = Mathf.Pow(prog, Mathf.Max(curve, 0.05f));

            int landFrames = gameConfig != null ? gameConfig.jumpLandingFrames : 3;
            int airborneLast = Mathf.Max(apexFrame, n - 1 - landFrames);
            int span = airborneLast - apexFrame;
            return Mathf.Clamp(apexFrame + Mathf.RoundToInt(prog * span), 0, airborneLast);
        }

        private float DistanceToGroundUnits()
        {
            float probeLen = gameConfig != null ? gameConfig.rayProbeLen : (2400f / 64f);
            int hitCount = Physics2D.Raycast(transform.position, Vector2.down, _groundFilter, _castHits, probeLen);
            return hitCount > 0 ? _castHits[0].distance : probeLen;
        }

        private float ComputeTargetSpeed()
        {
            if (difficultyConfig != null && gameConfig != null)
            {
                float dist = _gameState != null ? _gameState.DistanceUnits : 0f;
                float ovr = _gameState != null ? _gameState.SpeedOverrideUnits : -1f;
                return difficultyConfig.GetPlayerTargetSpeed(gameConfig, dist, ovr);
            }
            return gameConfig != null ? gameConfig.runSpeedStart : (470f / 64f);
        }

        private void ApplyStandShape()
        {
            float w = gameConfig != null ? gameConfig.standWidth : (44f / 64f);
            float h = gameConfig != null ? gameConfig.standHeight : (104f / 64f);
            _boxCollider.size = new Vector2(w, h);
            _boxCollider.offset = new Vector2(0f, h * 0.5f);
        }

        private void ApplySlideShape()
        {
            float w = gameConfig != null ? gameConfig.standWidth : (44f / 64f);
            float h = gameConfig != null ? gameConfig.standHeight : (104f / 64f);
            float ratio = gameConfig != null ? gameConfig.slideHeightRatio : 0.52f;
            float sh = h * ratio;
            _boxCollider.size = new Vector2(w * 1.25f, sh);
            _boxCollider.offset = new Vector2(0f, sh * 0.5f);
        }

        private void EnsureSetup()
        {
            if (gameObject.layer == 0)
            {
                int playerLayer = LayerMask.NameToLayer("Player");
                gameObject.layer = playerLayer >= 0 ? playerLayer : 6;
            }

            _groundFilter = new ContactFilter2D
            {
                useTriggers = false,
                useLayerMask = true,
                layerMask = worldGroundMask
            };

            if (_boxCollider == null)
            {
                _boxCollider = GetComponent<BoxCollider2D>();
            }

            if (_rb == null)
            {
                _rb = GetComponent<Rigidbody2D>();
            }

            if (_rb != null)
            {
                _rb.bodyType = RigidbodyType2D.Kinematic;
                _rb.gravityScale = 0f;
                _rb.useFullKinematicContacts = true;
                _rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
                _rb.constraints = RigidbodyConstraints2D.FreezeRotation;
            }

            if (spriteRenderer == null)
            {
                Transform child = transform.Find("Sprite");
                if (child == null)
                {
                    var go = new GameObject("Sprite");
                    go.transform.SetParent(transform, false);
                    spriteRenderer = go.AddComponent<SpriteRenderer>();
                }
                else
                {
                    spriteRenderer = child.GetComponent<SpriteRenderer>();
                }
            }

            if (spriteRenderer != null)
            {
                spriteRenderer.sortingLayerName = "Player";
                spriteRenderer.sortingOrder = 2;
                EnsureHdrSpriteMaterial();
            }

            if (_animator == null)
            {
                _animator = new WhaleAnimatorBridge(spriteRenderer, gameConfig, defaultSkin);
            }

            EnsureShieldLines();
        }

        private void EnsureHdrSpriteMaterial()
        {
            if (spriteRenderer == null) return;
            if (_hdrSpriteMat == null)
            {
                Shader sh = Resources.Load<Shader>("Shaders/SpriteHdrModulate")
                    ?? Shader.Find("ChubbyWhale/SpriteHdrModulate");
                if (sh != null)
                {
                    _hdrSpriteMat = new Material(sh);
                }
            }
            if (_hdrSpriteMat != null)
            {
                spriteRenderer.sharedMaterial = _hdrSpriteMat;
            }
        }

        private void ApplySpriteModulate(Vector4 mod)
        {
            if (spriteRenderer == null) return;
            if (_hdrSpriteMat != null)
            {
                if (_mpb == null) _mpb = new MaterialPropertyBlock();
                spriteRenderer.color = Color.white;
                spriteRenderer.GetPropertyBlock(_mpb);
                _mpb.SetVector(ModulatePropId, mod);
                spriteRenderer.SetPropertyBlock(_mpb);
            }
            else
            {
                spriteRenderer.color = new Color(
                    Mathf.Clamp01(mod.x),
                    Mathf.Clamp01(mod.y),
                    Mathf.Clamp01(mod.z),
                    Mathf.Clamp01(mod.w));
            }
        }

        private void EnsureShieldLines()
        {
            if (_shieldOuterLine != null) return;
            EnsureShieldCircleSprite();
            var fillGo = new GameObject("BubbleShieldFill");
            fillGo.transform.SetParent(transform, false);
            _shieldFillRenderer = fillGo.AddComponent<SpriteRenderer>();
            _shieldFillRenderer.sprite = _shieldCircleSprite;
            _shieldFillRenderer.sortingLayerName = "Player";
            _shieldFillRenderer.sortingOrder = 2;
            fillGo.SetActive(false);

            _shieldOuterLine = CreateShieldRing("BubbleShieldOuter", 3, 0.08f, new Color(0.38f, 0.88f, 1f, 0.28f));
            _shieldInnerLine = CreateShieldRing("BubbleShieldInner", 3, 0.038f, new Color(0.72f, 0.96f, 1f, 0.72f));
            _shieldGlintLine = CreateShieldRing("BubbleShieldGlint", 3, 0.038f, new Color(0.94f, 1f, 1f, 0.72f), loop: false, pointCount: 12);
        }

        private void EnsureShieldCircleSprite()
        {
            if (_shieldCircleSprite != null) return;
            const int sz = 64;
            _shieldCircleTex = new Texture2D(sz, sz, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            for (int y = 0; y < sz; y++)
            {
                float ny = ((y + 0.5f) / sz - 0.5f) * 2f;
                for (int x = 0; x < sz; x++)
                {
                    float nx = ((x + 0.5f) / sz - 0.5f) * 2f;
                    float d = Mathf.Sqrt(nx * nx + ny * ny);
                    float a = d <= 1.0f ? (1f - Mathf.SmoothStep(0.92f, 1.0f, d)) : 0f;
                    // Bottom-right specular dot (+X, -Y in Unity) matching Player.gd
                    float dx = nx - 0.52f;
                    float dy = ny + 0.52f;
                    if (dx * dx + dy * dy <= 0.008f)
                    {
                        a = Mathf.Max(a, 1f);
                    }
                    _shieldCircleTex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            _shieldCircleTex.Apply();
            _shieldCircleSprite = Sprite.Create(_shieldCircleTex, new Rect(0, 0, sz, sz), new Vector2(0.5f, 0.5f), sz * 0.5f);
        }

        private LineRenderer CreateShieldRing(string ringName, int sortingOrder, float width, Color color, bool loop = true, int pointCount = 36)
        {
            if (_shieldMaterial == null)
            {
                Shader sh = Shader.Find("Sprites/Default");
                if (sh != null) _shieldMaterial = new Material(sh);
            }

            var go = new GameObject(ringName);
            go.transform.SetParent(transform, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.loop = loop;
            lr.positionCount = pointCount;
            lr.startWidth = width;
            lr.endWidth = width;
            lr.sortingLayerName = "Player";
            lr.sortingOrder = sortingOrder;
            if (_shieldMaterial != null) lr.sharedMaterial = _shieldMaterial;
            lr.startColor = color;
            lr.endColor = color;
            go.SetActive(false);
            return lr;
        }

        private void UpdateShieldVisuals()
        {
            if (_shieldOuterLine == null || _shieldInnerLine == null) return;

            bool show = BubbleShield > 0 && Alive;
            _shieldOuterLine.gameObject.SetActive(show);
            _shieldInnerLine.gameObject.SetActive(show);
            if (_shieldGlintLine != null) _shieldGlintLine.gameObject.SetActive(show);
            if (_shieldFillRenderer != null) _shieldFillRenderer.gameObject.SetActive(show);
            if (!show) return;

            float pulse = 0.5f + 0.5f * Mathf.Sin(_shieldAnimTime * 4.5f);
            bool sliding = IsSliding;
            Vector2 center = sliding
                ? new Vector2(-6f / 64f, 32f / 64f)
                : new Vector2(-4f / 64f, 56f / 64f);
            float r = (sliding ? 54f : 70f) / GameConfigSO.PixelsPerUnit;
            float sx = sliding ? 1.22f : 1f;

            if (_shieldFillRenderer != null)
            {
                _shieldFillRenderer.transform.localPosition = new Vector3(center.x, center.y, 0f);
                _shieldFillRenderer.transform.localScale = new Vector3(r * sx, r, 1f);
                _shieldFillRenderer.color = new Color(0.28f, 0.80f, 1.0f, 0.09f + 0.04f * pulse);
            }

            UpdateRingPoints(_shieldOuterLine, center, r + (2f / 64f), sx, new Color(0.38f, 0.88f, 1f, 0.22f + 0.08f * pulse));
            UpdateRingPoints(_shieldInnerLine, center, r, sx, new Color(0.66f, 0.96f, 1f, 0.64f + 0.20f * pulse));

            if (_shieldGlintLine != null)
            {
                // Top-left rotating specular arc (+Y is up in Unity, so angles around 0.65*PI..0.90*PI)
                float glintRot = -Mathf.Sin(_shieldAnimTime * 2.1f) * 0.06f;
                float a0 = Mathf.PI * 0.54f + glintRot;
                float a1 = Mathf.PI * 0.90f + glintRot;
                float gr = r * 0.78f;
                Vector2 gCenter = center + new Vector2(-3f / 64f * sx, 3f / 64f);
                _shieldGlintLine.startColor = new Color(0.94f, 1f, 1f, 0.72f);
                _shieldGlintLine.endColor = new Color(0.94f, 1f, 1f, 0.72f);
                int cnt = _shieldGlintLine.positionCount;
                for (int i = 0; i < cnt; i++)
                {
                    float t = cnt > 1 ? i / (float)(cnt - 1) : 0f;
                    float a = Mathf.Lerp(a0, a1, t);
                    _shieldGlintLine.SetPosition(i, new Vector3(gCenter.x + Mathf.Cos(a) * gr * sx, gCenter.y + Mathf.Sin(a) * gr, 0f));
                }
            }
        }

        private static void UpdateRingPoints(LineRenderer lr, Vector2 center, float radius, float scaleX, Color color)
        {
            lr.startColor = color;
            lr.endColor = color;
            int count = lr.positionCount;
            for (int i = 0; i < count; i++)
            {
                float a = (Mathf.PI * 2f * i) / count;
                lr.SetPosition(i, new Vector3(center.x + Mathf.Cos(a) * radius * scaleX, center.y + Mathf.Sin(a) * radius, 0f));
            }
        }
    }
}
