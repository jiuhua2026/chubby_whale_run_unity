using System;
using System.Collections.Generic;
using ChubbyWhale.Config;
using ChubbyWhale.FX;
using ChubbyWhale.Player;
using ChubbyWhale.Services;
using UnityEngine;

namespace ChubbyWhale.Chase
{
    /// <summary>
    /// Chaser entity (黑鲸娘): lurks left of the screen edge, reveals with a dark explosion,
    /// stalks closer with 16 orbiting ink-mist wisps, lunges when the player takes damage,
    /// shifts pose on each boss HP loss (P1 -> P2 enrage), and plays a 0.37s hit-stop bite on catch.
    /// </summary>
    public sealed class ChaserController : MonoBehaviour
    {
        private const float Ppu = GameConfigSO.PixelsPerUnit;
        private const float HoverUnits = 26f / Ppu;
        private const float CatchMarginDefaultUnits = 6f / Ppu;
        private const float BiteTargetXUnits = 6f / Ppu;
        private const float BiteMouthFromBottomUnits = 48f / Ppu;
        private const float BiteLungeDuration = 0.09f;
        private const float BiteImpactScale = 1.06f;
        private const float RunFps = 8.0f;
        private const float RunCycleUnits = 210f / Ppu;
        private const float BobAmpUnits = 6f / Ppu;
        private const float BobPeriod = 2.4f;
        private const float SwayAmpUnits = 2f / Ppu;
        private const float SwayPeriod = 3.1f;
        private const int MistCount = 16;
        private const int MaxBubbles = 36;
        private const int MaxGhosts = 6;
        private const float FogRadiusMult = 1.5f;
        private const float KnockbackSpeedUnits = 620f / Ppu;

        private static readonly int OutlineColorId = Shader.PropertyToID("_OutlineColor");
        private static readonly int OutlinePxId = Shader.PropertyToID("_OutlinePx");

        private static readonly (int frameIndex, float duration)[] BitePlan =
        {
            (1, 0.09f),
            (2, 0.09f),
            (2, 0.10f),
            (3, 0.09f),
        };

        private struct MistWisp
        {
            public float ang;
            public float spin;
            public float rad;
            public float breathe;
            public float r;
            public float a;
            public float t;
        }

        private struct BubbleParticle
        {
            public bool active;
            public Vector2 off;
            public Vector2 vel;
            public float t;
            public float life;
            public float r;
            public float a;
            public bool dust;
            public bool flameColorAlt;
        }

        private struct EnrageGhost
        {
            public bool active;
            public Vector2 anchorPos;
            public float tw;
            public float th;
            public float t;
            public float life;
            public Sprite sprite;
        }

        [Header("Dependencies & Sprites")]
        [SerializeField] private GameConfigSO gameConfig;
        [SerializeField] private FxCatalogSO fxCatalog;
        [SerializeField] private Material outlineMaterial;
        [SerializeField] private Sprite[] runSprites = new Sprite[8];
        [SerializeField] private Sprite[] biteSprites = new Sprite[4];
        [SerializeField] private Sprite[] castSprites = new Sprite[4];
        [SerializeField] private Sprite bubbleSprite;
        [SerializeField] private Sprite dustSprite;

        private PlayerController _player;
        private GameStateService _gameState;
        private AudioService _audio;
        private Camera _mainCamera;

        private float _catchMarginUnits = CatchMarginDefaultUnits;
        private float _biteTotal;

        private bool _active;
        private float _x;
        private float _fade;
        private float _fadeTarget;
        private bool _revealed;
        private float _leaveGap;

        private float _animTime;
        private float _animDistUnits;
        private float _biteTime = -1f;
        private float _tauntTime = -1f;
        private float _tauntDuration = 0.22f;
        private float _castTime = -1f;
        private float _castDuration = 0.60f;
        private float _rushBoostTime;
        private int _poseStage;
        private float _knockbackRem;
        private float _hitFlashTime;
        private float _lastPlayerX;
        private float _stallTime;
        private float _lungeRem;
        public float GroundY { get; set; }
        private float _yOff;
        private float _heartbeatTime;
        private float _spawnAccum;
        private float _ghostAccum;
        private float _enrageStartGap;
        private float _enrageCinematicTime = -1f;
        private const float EnrageCinematicDuration = EnrageTimeline.Duration;
        private const float EnrageGrowEndTime = 1.90f;
        private const float EnrageShatterTime = EnrageTimeline.Split;

        private float _biteStartX;
        private float _biteTargetX;
        private float _biteStartY;
        private float _biteTargetY;

        private readonly MistWisp[] _mist = new MistWisp[MistCount];
        private bool _hasMist;
        private readonly BubbleParticle[] _bubbles = new BubbleParticle[MaxBubbles];
        private readonly EnrageGhost[] _ghosts = new EnrageGhost[MaxGhosts];

        private PixelFxPlayer _darkBurstFx;
        private PixelFxPlayer _biteClawFx;

        // Visual hierarchy
        private bool _visualsBuilt;
        private bool _visible;
        private Transform _visualRoot;
        private Transform _bodyPivot;
        private SpriteRenderer _bodyRenderer;
        private SpriteRenderer _enrageGiantEchoRenderer;
        private SpriteRenderer _enrageGiantRenderer;
        private SpriteRenderer _backFogRenderer;
        private readonly SpriteRenderer[] _mistRimRenderers = new SpriteRenderer[MistCount];
        private readonly SpriteRenderer[] _mistBodyRenderers = new SpriteRenderer[MistCount];
        private readonly SpriteRenderer[] _bubbleRenderers = new SpriteRenderer[MaxBubbles];
        private readonly SpriteRenderer[] _ghostRenderers = new SpriteRenderer[MaxGhosts];
        private readonly LineRenderer[] _streakRenderers = new LineRenderer[3];
        private Material _spriteDefaultMat;
        private Material _outlineMatInstance;
        private Material _enrageGiantMat;
        private Texture2D _glowTex;
        private Sprite _glowSprite;

        public float X => _x;
        public bool IsActive => _active;
        public float Opacity => _fade;
        public bool IsBiting => _biteTime >= 0f;
        public float GapUnits => _player != null ? (_player.transform.position.x - _x) : 0f;
        public int PoseStage => _poseStage;

        public void Initialize(
            GameConfigSO config,
            FxCatalogSO fx,
            PlayerController player,
            GameStateService gameState,
            AudioService audio,
            Camera cam = null)
        {
            gameConfig = config;
            fxCatalog = fx;

            if (_player != null)
            {
                _player.OnHitTaken -= HandlePlayerHit;
            }

            _player = player;
            _gameState = gameState;
            _audio = audio;
            _mainCamera = cam != null ? cam : Camera.main;

            if (_player != null)
            {
                _player.OnHitTaken += HandlePlayerHit;
            }

            _biteTotal = 0f;
            for (int i = 0; i < BitePlan.Length; i++)
            {
                _biteTotal += BitePlan[i].duration;
            }

            EnsureVisualsBuilt();
            _fade = 0f;
            SetVisualsVisible(false);
        }

        public void SetSprites(
            Sprite[] run,
            Sprite[] bite,
            Sprite[] cast,
            Sprite bubble,
            Sprite dust)
        {
            if (run != null && run.Length > 0) runSprites = run;
            if (bite != null && bite.Length > 0) biteSprites = bite;
            if (cast != null && cast.Length > 0) castSprites = cast;
            if (bubble != null) bubbleSprite = bubble;
            if (dust != null) dustSprite = dust;
        }

        public void SetOutlineMaterial(Material mat)
        {
            outlineMaterial = mat;
        }

        public float Pressure()
        {
            if (_player == null || !_active || gameConfig == null)
            {
                return 0f;
            }

            float span = Mathf.Max(0.01f, gameConfig.chaserStartGap - gameConfig.chaserMinGap);
            return Mathf.Clamp01(1f - (GapUnits - gameConfig.chaserMinGap) / span);
        }

        public void Begin(float playerXUnits)
        {
            EnsureVisualsBuilt();
            ClearFx();

            float startGap = gameConfig != null ? gameConfig.chaserStartGap : 492f / Ppu;
            _x = playerXUnits - startGap;
            _active = true;
            _animTime = 0f;
            _animDistUnits = 0f;
            _heartbeatTime = 0.6f;
            _biteTime = -1f;
            _tauntTime = -1f;
            _castTime = -1f;
            _rushBoostTime = 0f;

            int bossLostHp = _gameState != null ? (_gameState.BossMaxHp - _gameState.BossHp) : 0;
            _poseStage = Mathf.Clamp(bossLostHp, 0, 3);
            if (_gameState != null && _gameState.BossEnraged)
            {
                _poseStage = 3;
            }

            _stallTime = 0f;
            _lastPlayerX = playerXUnits;
            _knockbackRem = 0f;
            _hitFlashTime = 0f;
            _lungeRem = 0f;
            _yOff = GroundY;
            ClearParticlesAndGhosts();

            _fade = 0f;
            _fadeTarget = 1f;
            _revealed = false;
            SetVisualsVisible(true);
            InitMist();
            RefreshVisuals();
        }

        public void BeginCameo(float initialXUnits)
        {
            EnsureVisualsBuilt();
            ClearFx();
            _x = initialXUnits;
            _active = false;
            _animTime = 0f;
            _animDistUnits = 0f;
            _biteTime = -1f;
            _tauntTime = -1f;
            _castTime = -1f;
            _rushBoostTime = 0f;
            _poseStage = 0;
            _knockbackRem = 0f;
            _hitFlashTime = 0f;
            _lungeRem = 0f;
            _yOff = GroundY;
            ClearParticlesAndGhosts();

            _fade = 0.35f;
            _fadeTarget = 1f;
            _revealed = true;
            SetVisualsVisible(true);
            InitMist();
            RefreshVisuals();
        }

        public void TriggerCameoTaunt(float duration = 0.34f)
        {
            _tauntTime = Mathf.Max(0.15f, duration);
            SpawnDarkExplosion();
        }

        public void StepCameo(float dt, float newXUnits, float fadeTarget, float fadeSpeed, bool spawnDust)
        {
            _fadeTarget = fadeTarget;
            _fade = Mathf.MoveTowards(_fade, fadeTarget, fadeSpeed * dt);
            if (_fadeTarget <= 0f && _fade <= 0f)
            {
                SetVisualsVisible(false);
                return;
            }

            float prevX = _x;
            _x = newXUnits;
            _animTime += dt;
            if (_tauntTime > 0f)
            {
                _tauntTime -= dt;
            }
            _poseStage = 0;
            _yOff = _player != null
                ? Mathf.Lerp(_yOff, GroundY + Mathf.Clamp((_player.transform.position.y - GroundY) * 0.45f, -128f / Ppu, 96f / Ppu), Mathf.Clamp01(5f * dt))
                : 0f;
            float moveDx = Mathf.Max(0f, newXUnits - prevX);
            _animDistUnits = Mathf.Repeat(_animDistUnits + moveDx, RunCycleUnits * Mathf.Max(1, runSprites.Length));

            StepBubbles(dt, spawnDust && _fade > 0.20f);
            SyncFxPos();
            RefreshVisuals();
        }

        public void End()
        {
            _active = false;
            _lungeRem = 0f;
            _knockbackRem = 0f;
            _castTime = -1f;
            _leaveGap = GapUnits;
            _fadeTarget = 0f;
        }

        public void TriggerCast(float duration = 0.60f)
        {
            if (_biteTime >= 0f)
            {
                return;
            }

            _castDuration = Mathf.Max(duration, 0.20f);
            _castTime = _castDuration;
        }

        public void RetreatForBarrage()
        {
            _active = false;
            _lungeRem = 0f;
            _knockbackRem = 0f;
            _leaveGap = Mathf.Max(GapUnits, 120f / Ppu);
            _fadeTarget = 0f;
        }

        public void Knockback(float distUnits)
        {
            if (!_active || _biteTime >= 0f)
            {
                return;
            }

            _knockbackRem += Mathf.Max(distUnits, 0f);
            _hitFlashTime = 0.26f;
            _rushBoostTime = gameConfig != null ? gameConfig.bossPostHitRushSec : 1.80f;

            int bossLostHp = _gameState != null ? (_gameState.BossMaxHp - _gameState.BossHp) : 1;
            _poseStage = Mathf.Clamp(bossLostHp, 1, 3);
            if (_gameState != null && _gameState.BossEnraged)
            {
                _poseStage = 3;
            }

            _lungeRem = 0f;
            _audio?.PlayCounter(parry: false);
        }

        public void PlayEnrageBurst()
        {


            _enrageCinematicTime = 0f;
            _enrageStartGap = GapUnits;
            _knockbackRem = _tauntTime = 0f;
            _hitFlashTime = 0f;
            _fade = 1f;
            _fadeTarget = 1f;
            SetVisualsVisible(true);
        }

        public void SnapHidden()
        {
            ClearFx();
            _active = false;
            _fade = 0f;
            _fadeTarget = 0f;
            _revealed = false;
            _biteTime = -1f;
            _tauntTime = -1f;
            _castTime = -1f;
            _enrageCinematicTime = -1f;
            _rushBoostTime = 0f;
            _poseStage = 0;
            _knockbackRem = 0f;
            _hitFlashTime = 0f;
            _lungeRem = 0f;
            _stallTime = 0f;
            _yOff = GroundY;
            _hasMist = false;
            ClearParticlesAndGhosts();
            SetVisualsVisible(false);
        }

        public void StepChaser(float dt)
        {
            StepFade(dt);
            StepBubbles(dt, false);

            if (_player == null)
            {
                return;
            }

            if (_gameState != null && !_gameState.IsRunning)
            {
                return;
            }

            if (!_active)
            {
                if (_fade > 0f)
                {
                    float leaveRate = gameConfig != null ? gameConfig.chaserLeaveRate : 150f / Ppu;
                    _leaveGap += leaveRate * dt;
                    _x = _player.transform.position.x - _leaveGap;
                    RefreshVisuals();
                }
                return;
            }

            float animMult = 1f;
            if (_lungeRem > 0f || _rushBoostTime > 0f)
            {
                animMult = 1.45f;
            }
            else if (_gameState != null && _gameState.BossEnraged)
            {
                animMult = 1.25f;
            }

            _animTime += dt * animMult;
            if (_tauntTime > 0f)
            {
                _tauntTime -= dt;
            }

            if (_rushBoostTime > 0f)
            {
                _rushBoostTime = Mathf.Max(0f, _rushBoostTime - dt);
            }

            if (_enrageCinematicTime >= 0f)
            {
                if (_enrageCinematicTime < EnrageShatterTime && _enrageCinematicTime + dt >= EnrageShatterTime)
                {
                    SpawnDarkExplosion();
                    SpawnBiteClaw(HoverUnits + _yOff + 84f / Ppu);
                }
                _enrageCinematicTime += dt;
                if (_enrageCinematicTime >= EnrageCinematicDuration)
                {
                    _enrageCinematicTime = -1f;
                }
            }

            if (_castTime > 0f)
            {
                _castTime -= dt;
                if (_castTime <= 0f)
                {
                    _castTime = -1f;
                }
            }

            if (_hitFlashTime > 0f)
            {
                _hitFlashTime = Mathf.Max(0f, _hitFlashTime - dt);
            }

            StepGhosts(dt);

            if (Mathf.Abs(_player.transform.position.x - _lastPlayerX) < (12f / Ppu) * dt)
            {
                _stallTime += dt;
            }
            else
            {
                _stallTime = 0f;
            }
            _lastPlayerX = _player.transform.position.x;

            if (_fade > 0.05f && _biteTime < 0f)
            {
                _heartbeatTime -= dt;
                if (_heartbeatTime <= 0f)
                {
                    float pr = Pressure();
                    _heartbeatTime = Mathf.Lerp(1.15f, 0.42f, pr);
                    float volDb = Mathf.Lerp(-6.0f, 1.5f, pr);
                    _audio?.PlaySfx("chase_heartbeat", volDb);
                }
            }

            bool enraged = _gameState != null && _gameState.BossEnraged;
            float closeRatio = enraged
                ? (gameConfig != null ? gameConfig.bossP2CloseRatio : 1.28f)
                : (gameConfig != null ? gameConfig.chaserCloseRatio : 1.18f);
            float minGap = enraged
                ? (gameConfig != null ? gameConfig.bossP2MinGap : 76f / Ppu)
                : (gameConfig != null ? gameConfig.chaserMinGap : 102f / Ppu);

            if (_rushBoostTime > 0f)
            {
                float postHitRatio = gameConfig != null ? gameConfig.bossPostHitCloseRatio : 1.42f;
                closeRatio = Mathf.Max(closeRatio, postHitRatio);
                minGap = Mathf.Min(minGap, 82f / Ppu);
            }

            float v = _player.SpeedUnits;
            if (_stallTime > 0.60f)
            {
                v = Mathf.Max(_player.SpeedUnits, 540f / Ppu) * 1.38f;
            }
            else
            {
                float room = GapUnits - minGap;
                if (room > 0f)
                {
                    float extra = (_player.SpeedUnits * closeRatio - _player.SpeedUnits) * dt;
                    v = _player.SpeedUnits + Mathf.Min(extra, room) / Mathf.Max(dt, 0.0001f);
                }
            }

            float lungeSpeed = gameConfig != null ? gameConfig.chaserLungeSpeed : 300f / Ppu;
            float lungeStep = 0f;
            if (_lungeRem > 0f)
            {
                lungeStep = Mathf.Min(_lungeRem, lungeSpeed * dt);
                _lungeRem -= lungeStep;
            }

            float kbStep = 0f;
            if (_knockbackRem > 0f)
            {
                kbStep = Mathf.Min(_knockbackRem, KnockbackSpeedUnits * dt);
                _knockbackRem -= kbStep;
            }

            if (_enrageCinematicTime >= 0f)
            {
                // Follow actual movement during the reveal, including a player blocked by a ledge.
                float t = _enrageCinematicTime;
                float gap = Mathf.SmoothStep(_enrageStartGap, _enrageStartGap + 120f / Ppu, t / .28f);
                gap = Mathf.SmoothStep(gap, 152f / Ppu, Mathf.InverseLerp(.28f, 1.1f, t));
                gap = Mathf.SmoothStep(gap, 92f / Ppu, Mathf.InverseLerp(2.1f, 2.4f, t));
                _x = _player.transform.position.x - gap;
            }
            else _x += v * dt + lungeStep - kbStep;
            float targetY = GroundY + Mathf.Clamp((_player.transform.position.y - GroundY) * 0.45f, -128f / Ppu, 96f / Ppu);
            _yOff = Mathf.Lerp(_yOff, targetY, Mathf.Clamp01(5f * dt));
            _animDistUnits = Mathf.Repeat(_animDistUnits + v * dt + lungeStep, RunCycleUnits * Mathf.Max(1, runSprites.Length));

            SyncFxPos();
            RefreshVisuals();

            if (_enrageCinematicTime < 0 && _player.Alive && (_player.transform.position.x - _x) <= _catchMarginUnits)
            {
                StartBite();
            }
        }

        private void Update()
        {
            // Hit-stop bite animation runs even after GameState transitions to Ended.
            if (_biteTime < 0f || _biteTime > _biteTotal + 0.8f)
            {
                return;
            }

            _biteTime += Time.unscaledDeltaTime;
            float lp = Mathf.Clamp01(_biteTime / BiteLungeDuration);
            float easeLp = 1f - Mathf.Pow(1f - lp, 2f);
            _x = Mathf.Lerp(_biteStartX, _biteTargetX, easeLp);
            _yOff = Mathf.Lerp(_biteStartY, _biteTargetY, easeLp);
            RefreshVisuals();
        }

        private void OnDestroy()
        {
            if (_player != null)
            {
                _player.OnHitTaken -= HandlePlayerHit;
            }

            SafeDestroy(_outlineMatInstance);
            SafeDestroy(_enrageGiantMat);
            SafeDestroy(_spriteDefaultMat);
            SafeDestroy(_glowSprite);
            SafeDestroy(_glowTex);
        }

        private static void SafeDestroy(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }

        private void HandlePlayerHit(string _)
        {
            if (_enrageCinematicTime >= 0f || !_active || _player == null)
            {
                return;
            }

            _lungeRem += gameConfig != null ? gameConfig.chaserHitLunge : 60f / Ppu;
            if (_darkBurstFx == null || !_darkBurstFx.gameObject.activeInHierarchy)
            {
                SpawnDarkExplosion();
            }
        }

        private bool IsSpriteInView()
        {
            if (_player == null)
            {
                return true;
            }

            float ratio = gameConfig != null ? gameConfig.cameraPlayerScreenRatio : 0.30f;
            float vw = GetViewWidthUnits();
            float leftEdge = _player.transform.position.x - ratio * vw;
            return _x >= leftEdge;
        }

        private void StepFade(float dt)
        {
            if (_fadeTarget > 0f && !_revealed)
            {
                if (!IsSpriteInView())
                {
                    return;
                }

                _revealed = true;
                SpawnDarkExplosion();
            }

            bool enraged = _gameState != null && _gameState.BossEnraged;
            float fadeInSpd = enraged
                ? (gameConfig != null ? gameConfig.bossP2FadeInSpeed : 1.35f)
                : (gameConfig != null ? gameConfig.chaserFadeInSpeed : 0.7f);
            float fadeOutSpd = gameConfig != null ? gameConfig.chaserFadeOutSpeed : 1.1f;
            float speed = _fadeTarget > 0f ? fadeInSpd : fadeOutSpd;

            _fade = Mathf.MoveTowards(_fade, _fadeTarget, speed * dt);
            if (_fadeTarget <= 0f && _fade <= 0f)
            {
                SetVisualsVisible(false);
                _revealed = false;
            }
        }

        private void StartBite()
        {
            if (_biteTime >= 0f || _player == null)
            {
                return;
            }

            _biteTime = 0f;
            _lungeRem = 0f;
            _tauntTime = -1f;
            _biteTargetX = _player.transform.position.x + BiteTargetXUnits;
            _biteStartX = Mathf.Max(_x, _player.transform.position.x - 36f / Ppu);
            _x = _biteStartX;
            _biteStartY = _yOff;

            float playerCenterOffset = (_player.IsSliding ? 28f : 52f) / Ppu;
            float playerCy = _player.transform.position.y + playerCenterOffset;
            float targetY = playerCy - HoverUnits - BiteMouthFromBottomUnits;
            _biteTargetY = Mathf.Max(targetY, _player.transform.position.y - HoverUnits);

            _fade = 1f;
            SetVisualsVisible(true);
            SpawnBiteClaw(playerCy);
            RefreshVisuals();
            _audio?.PlaySfx("chase_bite", 2.0f);
            _player.Kill("caught_by_chaser");
        }

        private void InitMist()
        {
            for (int i = 0; i < MistCount; i++)
            {
                _mist[i] = new MistWisp
                {
                    ang = UnityEngine.Random.Range(0f, Mathf.PI * 2f),
                    spin = UnityEngine.Random.Range(-0.9f, 0.9f),
                    rad = UnityEngine.Random.Range(0.72f, 1.15f),
                    breathe = UnityEngine.Random.Range(0f, Mathf.PI * 2f),
                    r = UnityEngine.Random.Range(44f, 80f) / Ppu,
                    a = UnityEngine.Random.Range(0.34f, 0.60f),
                    t = 0f,
                };
            }
            _hasMist = true;
        }

        private void ClearParticlesAndGhosts()
        {
            for (int i = 0; i < _bubbles.Length; i++) _bubbles[i].active = false;
            for (int i = 0; i < _ghosts.Length; i++) _ghosts[i].active = false;
        }

        private void StepGhosts(float dt)
        {
            for (int i = 0; i < _ghosts.Length; i++)
            {
                if (!_ghosts[i].active) continue;
                _ghosts[i].t += dt;
                if (_ghosts[i].t >= _ghosts[i].life)
                {
                    _ghosts[i].active = false;
                }
            }

            bool enragedOrStage3 = (_gameState != null && _gameState.BossEnraged) || _poseStage >= 3;
            if (!enragedOrStage3 || _biteTime >= 0f || _fade <= 0.20f)
            {
                return;
            }

            _ghostAccum += dt;
            if (_ghostAccum < 0.045f)
            {
                return;
            }

            _ghostAccum -= 0.045f;
            (Sprite tex, float mul) = SelectDrawSprite();
            if (tex == null) return;

            float tw = (tex.rect.width / Ppu) * mul;
            float th = (tex.rect.height / Ppu) * mul;
            float bob = Mathf.Sin(_animTime * (Mathf.PI * 2f) / BobPeriod) * BobAmpUnits;
            float sway = Mathf.Sin(_animTime * (Mathf.PI * 2f) / SwayPeriod) * SwayAmpUnits;
            Vector2 anchor = new Vector2(_x + sway - tw * 0.5f, HoverUnits + _yOff + bob);

            int slot = -1;
            float oldestT = -1f;
            for (int i = 0; i < _ghosts.Length; i++)
            {
                if (!_ghosts[i].active)
                {
                    slot = i;
                    break;
                }
                if (_ghosts[i].t > oldestT)
                {
                    oldestT = _ghosts[i].t;
                    slot = i;
                }
            }

            if (slot >= 0)
            {
                _ghosts[slot] = new EnrageGhost
                {
                    active = true,
                    anchorPos = anchor,
                    tw = tw,
                    th = th,
                    t = 0f,
                    life = 0.24f,
                    sprite = tex,
                };
            }
        }

        private void StepBubbles(float dt, bool forceSpawn)
        {
            if (_hasMist)
            {
                for (int i = 0; i < MistCount; i++)
                {
                    _mist[i].t += dt;
                    _mist[i].ang += _mist[i].spin * dt;
                }

                if (_fade <= 0.01f)
                {
                    _hasMist = false;
                }
            }

            int activeCount = 0;
            for (int i = 0; i < _bubbles.Length; i++)
            {
                if (!_bubbles[i].active) continue;
                _bubbles[i].t += dt;
                if (_bubbles[i].t >= _bubbles[i].life)
                {
                    _bubbles[i].active = false;
                    continue;
                }

                _bubbles[i].off += _bubbles[i].vel * dt;
                if (!_bubbles[i].dust)
                {
                    _bubbles[i].vel.y += (6f / Ppu) * dt;
                    _bubbles[i].vel.x += Mathf.Sin((_bubbles[i].t + _bubbles[i].r * Ppu) * 7f) * (10f / Ppu) * dt;
                }
                activeCount++;
            }

            if (!forceSpawn && (!_active || _biteTime >= 0f || _player == null))
            {
                return;
            }

            bool enragedOrStage3 = (_gameState != null && _gameState.BossEnraged) || _poseStage >= 3;
            float rate = forceSpawn
                ? 8f
                : (Mathf.Lerp(4f, 9f, Pressure()) + (_lungeRem > 0f ? 10f : 0f));
            if (enragedOrStage3)
            {
                rate += 16f;
            }

            _spawnAccum += dt * rate;
            while (_spawnAccum >= 1f)
            {
                _spawnAccum -= 1f;
                int slot = -1;
                float oldest = -1f;
                for (int i = 0; i < _bubbles.Length; i++)
                {
                    if (!_bubbles[i].active)
                    {
                        slot = i;
                        break;
                    }
                    if (_bubbles[i].t > oldest)
                    {
                        oldest = _bubbles[i].t;
                        slot = i;
                    }
                }

                if (slot < 0) break;

                bool flame = enragedOrStage3;
                var b = new BubbleParticle
                {
                    active = true,
                    dust = !flame,
                    off = new Vector2(-UnityEngine.Random.Range(0f, 150f) / Ppu, UnityEngine.Random.Range(30f, 195f) / Ppu),
                    t = 0f,
                };

                if (flame)
                {
                    b.r = UnityEngine.Random.Range(4f, 9f) / Ppu;
                    b.a = UnityEngine.Random.Range(0.42f, 0.72f);
                    b.life = UnityEngine.Random.Range(0.32f, 0.62f);
                    b.vel = new Vector2(UnityEngine.Random.Range(-240f, -110f) / Ppu, UnityEngine.Random.Range(-26f, 42f) / Ppu);
                    b.flameColorAlt = ((int)(b.r * Ppu * 10f) % 2) == 0;
                }
                else
                {
                    b.r = UnityEngine.Random.Range(3f, 6f) / Ppu;
                    b.a = UnityEngine.Random.Range(0.20f, 0.35f);
                    b.life = UnityEngine.Random.Range(0.9f, 1.7f);
                    b.vel = new Vector2(UnityEngine.Random.Range(-16f, -6f) / Ppu, UnityEngine.Random.Range(4f, 14f) / Ppu);
                }

                _bubbles[slot] = b;
            }
        }

        private void SpawnBiteClaw(float playerCenterY)
        {
            if (fxCatalog == null || _player == null) return;
            if (_biteClawFx != null)
            {
                Destroy(_biteClawFx.gameObject);
                _biteClawFx = null;
            }

            var go = new GameObject("BiteClawFx");
            go.transform.SetParent(transform, false);
            go.transform.position = new Vector3(_player.transform.position.x - 74f / Ppu, playerCenterY - 33f / Ppu, 0f);
            go.transform.localScale = new Vector3(1.85f, 1.85f, 1f);
            var fx = go.AddComponent<PixelFxPlayer>();
            if (fx.Play(fxCatalog, "chase/claw_swipe", oneShot: true, speedScale: 1.65f, normalizedPhase: 0.02f, autoDestroy: true, sortingLayer: "ChaseBoss", sortingOrder: 14))
            {
                fx.Renderer.color = new Color(1f, 1f, 1f, 0.96f);
                _biteClawFx = fx;
            }
            else
            {
                Destroy(go);
            }
        }

        private void SpawnDarkExplosion()
        {
            if (fxCatalog == null) return;
            if (_darkBurstFx != null)
            {
                SafeDestroy(_darkBurstFx.gameObject);
                _darkBurstFx = null;
            }

            var go = new GameObject("DarkExplosionFx");
            go.transform.SetParent(transform, false);
            go.transform.localScale = new Vector3(1.15f, 1.15f, 1f);
            var fx = go.AddComponent<PixelFxPlayer>();
            if (fx.Play(fxCatalog, "chase/dark_explosion", oneShot: true, speedScale: 1.80f, normalizedPhase: 0.13f, autoDestroy: true, sortingLayer: "ChaseBoss", sortingOrder: 6))
            {
                fx.Renderer.color = new Color(0.75f, 0.90f, 1.0f, 0.48f);
                _darkBurstFx = fx;
                SyncFxPos();
            }
            else
            {
                SafeDestroy(go);
            }
        }

        private void SyncFxPos()
        {
            if (_biteClawFx != null && _enrageCinematicTime >= EnrageShatterTime)
                _biteClawFx.transform.position = new Vector3(_x - 82f / Ppu, HoverUnits + _yOff + 54f / Ppu, 0f);
            if (_darkBurstFx != null)
            {
                _darkBurstFx.transform.position = new Vector3(_x - 84f / Ppu, HoverUnits + _yOff + 22f / Ppu, 0f);
            }
        }

        private void ClearFx()
        {
            if (_biteClawFx != null)
            {
                SafeDestroy(_biteClawFx.gameObject);
                _biteClawFx = null;
            }
            if (_darkBurstFx != null)
            {
                SafeDestroy(_darkBurstFx.gameObject);
                _darkBurstFx = null;
            }
        }

        private (int frameIdx, bool impact) GetBiteFrame()
        {
            float t = _biteTime;
            for (int i = 0; i < BitePlan.Length; i++)
            {
                float dur = BitePlan[i].duration;
                if (t < dur)
                {
                    int frame = BitePlan[i].frameIndex;
                    return (frame, frame == 2);
                }
                t -= dur;
            }

            int lastFrame = BitePlan[BitePlan.Length - 1].frameIndex;
            return (lastFrame, false);
        }

        private (Sprite sprite, float scaleMul) SelectDrawSprite()
        {
            if (_enrageCinematicTime >= 0 && _enrageCinematicTime < EnrageTimeline.Swallow && castSprites.Length > 0)
                return (castSprites[0], 1f);

            if (_tauntTime > 0f && _biteTime < 0f && biteSprites.Length >= 2)
            {
                float ph = 1f - _tauntTime / Mathf.Max(_tauntDuration, 0.001f);
                return (ph < 0.62f ? biteSprites[1] : biteSprites[0], 1f);
            }

            if (_biteTime >= 0f)
            {
                if (_gameState != null && _gameState.BossEnraged && castSprites.Length >= 3)
                {
                    return (castSprites[2], BiteImpactScale);
                }

                if (biteSprites.Length > 0)
                {
                    (int frameIdx, bool impact) = GetBiteFrame();
                    Sprite s = biteSprites[Mathf.Abs(frameIdx) % biteSprites.Length];
                    return (s, impact ? BiteImpactScale : 1f);
                }
            }

            bool enragedOrStage3 = (_gameState != null && _gameState.BossEnraged) || _poseStage >= 3;
            if ((_castTime >= 0f || enragedOrStage3) && castSprites.Length >= 2)
            {
                return (castSprites[1], 1f);
            }

            if (_poseStage == 2 && castSprites.Length >= 1)
            {
                return (castSprites[0], 1f);
            }

            if (_poseStage == 1 && castSprites.Length >= 4)
            {
                return (castSprites[3], 1f);
            }

            if (runSprites.Length > 0)
            {
                int idx = Mathf.FloorToInt(_animTime * RunFps) % runSprites.Length;
                if (idx < 0) idx += runSprites.Length;
                return (runSprites[idx], 1f);
            }

            return (null, 1f);
        }

        private void EnsureVisualsBuilt()
        {
            if (_visualsBuilt)
            {
                return;
            }

            _visualsBuilt = true;
            _spriteDefaultMat = new Material(Shader.Find("Sprites/Default"));
            if (outlineMaterial != null)
            {
                _outlineMatInstance = new Material(outlineMaterial);
            }
            else
            {
                Shader outlineShader = Shader.Find("ChubbyWhale/ChaserOutline");
                if (outlineShader != null)
                {
                    _outlineMatInstance = new Material(outlineShader);
                }
            }

            _glowTex = BuildRadialGlowTexture(64);
            _glowSprite = Sprite.Create(_glowTex, new Rect(0, 0, 64, 64), new Vector2(0.5f, 0.5f), Ppu);

            var rootGo = new GameObject("Visuals");
            rootGo.transform.SetParent(transform, false);
            _visualRoot = rootGo.transform;

            // Smooth radial back glow
            _backFogRenderer = CreateChildSpriteRenderer(_visualRoot, "BackFog", "ChaseBoss", 5);
            _backFogRenderer.sprite = _glowSprite;

            // Ghost trails
            for (int i = 0; i < MaxGhosts; i++)
            {
                _ghostRenderers[i] = CreateChildSpriteRenderer(_visualRoot, $"Ghost_{i}", "ChaseBoss", 6);
            }

            // Back + Front mist renderers
            for (int i = 0; i < MistCount; i++)
            {
                bool front = (i % 2) == 1;
                int rimOrder = front ? 12 : 7;
                int bodyOrder = front ? 13 : 8;
                _mistRimRenderers[i] = CreateChildSpriteRenderer(_visualRoot, $"MistRim_{i}", "ChaseBoss", rimOrder);
                _mistBodyRenderers[i] = CreateChildSpriteRenderer(_visualRoot, $"MistBody_{i}", "ChaseBoss", bodyOrder);
            }

            // Bubbles / embers
            for (int i = 0; i < MaxBubbles; i++)
            {
                _bubbleRenderers[i] = CreateChildSpriteRenderer(_visualRoot, $"Particle_{i}", "ChaseBoss", 9);
            }

            // Speed streaks
            for (int i = 0; i < 3; i++)
            {
                var lineGo = new GameObject($"Streak_{i}");
                lineGo.transform.SetParent(_visualRoot, false);
                var lr = lineGo.AddComponent<LineRenderer>();
                lr.useWorldSpace = true;
                lr.positionCount = 2;
                lr.sharedMaterial = _spriteDefaultMat;
                lr.sortingLayerName = "ChaseBoss";
                lr.sortingOrder = 9;
                lr.enabled = false;
                _streakRenderers[i] = lr;
            }

            // Body pivot (rotated/squashed around bottom-center)
            var pivotGo = new GameObject("BodyPivot");
            pivotGo.transform.SetParent(_visualRoot, false);
            _bodyPivot = pivotGo.transform;

            _bodyRenderer = CreateChildSpriteRenderer(_bodyPivot, "Body", "ChaseBoss", 11);
            if (_outlineMatInstance != null)
            {
                _bodyRenderer.sharedMaterial = _outlineMatInstance;
            }

            // Solid deep-crimson giant afterimage layers (v9 enrage cinematic)
            Shader giantShader = Resources.Load<Shader>("Shaders/SpriteDashGlow")
                ?? Shader.Find("ChubbyWhale/SpriteDashGlow");
            if (giantShader != null)
            {
                _enrageGiantMat = new Material(giantShader);
                _enrageGiantMat.SetFloat("_Silhouette", 1f);
            }

            _enrageGiantEchoRenderer = CreateChildSpriteRenderer(_visualRoot, "EnrageGiantEcho", "ChaseBoss", 14);
            _enrageGiantRenderer = CreateChildSpriteRenderer(_visualRoot, "EnrageGiantMain", "ChaseBoss", 15);
            if (_enrageGiantMat != null)
            {
                _enrageGiantEchoRenderer.sharedMaterial = _enrageGiantMat;
                _enrageGiantRenderer.sharedMaterial = _enrageGiantMat;
            }
        }

        private SpriteRenderer CreateChildSpriteRenderer(Transform parent, string name, string sortingLayer, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sharedMaterial = _spriteDefaultMat;
            sr.sortingLayerName = sortingLayer;
            sr.sortingOrder = order;
            sr.enabled = false;
            return sr;
        }

        private void SetVisualsVisible(bool visible)
        {
            _visible = visible;
            if (_visualRoot != null)
            {
                _visualRoot.gameObject.SetActive(visible);
            }
        }

        private void RefreshVisuals()
        {
            if (!_visible || _visualRoot == null)
            {
                return;
            }

            (Sprite tex, float mul) = SelectDrawSprite();
            if (tex == null)
            {
                return;
            }

            float fadeK = Mathf.Clamp01(_fade);
            float rawW = tex.rect.width / Ppu;
            float rawH = tex.rect.height / Ppu;
            float tw = rawW * mul;
            float th = rawH * mul;

            bool enraged = _gameState != null && _gameState.BossEnraged;
            bool enrAnim = (enraged || _poseStage >= 3) && _biteTime < 0f;

            float settle = _biteTime >= 0f ? Mathf.Clamp01(1f - _biteTime / 0.1f) : 1f;
            float bob = Mathf.Sin(_animTime * (Mathf.PI * 2f) / BobPeriod) * BobAmpUnits * settle;
            float sway = Mathf.Sin(_animTime * (Mathf.PI * 2f) / SwayPeriod) * SwayAmpUnits * settle;

            float breath = 1f;
            float scaleX = mul;
            float scaleY = mul;
            if (enrAnim)
            {
                breath = 1f + 0.042f * Mathf.Sin(_animTime * 14f);
                scaleX *= breath;
                scaleY *= (2f - breath);
                tw *= breath;
                th *= (2f - breath);
            }

            float bottomY = HoverUnits + _yOff + bob;
            float rightX = _x + sway;
            float centerX = rightX - tw * 0.5f;
            float centerY = bottomY + th * 0.5f;

            // BodyPivot anchored at bottom-center of Chaser sprite
            _bodyPivot.position = new Vector3(centerX, bottomY, 0f);
            float tiltRad = enrAnim ? (0.065f + 0.025f * Mathf.Sin(_animTime * 14f)) : 0f;
            _bodyPivot.localEulerAngles = new Vector3(0f, 0f, -tiltRad * Mathf.Rad2Deg);

            float bodyVis = 1f;
            float giantScale = 0f;
            float giantAlpha = 0f;
            if (_enrageCinematicTime >= 0f && _biteTime < 0f)
            {
                float t = _enrageCinematicTime;
                if (t < EnrageGrowEndTime)
                {

                    bodyVis = 1f - Mathf.InverseLerp(.58f, EnrageTimeline.Swallow, t);
                    float pu = Mathf.InverseLerp(EnrageTimeline.Swallow, EnrageGrowEndTime, t);
                    float easeGrow = 1f - Mathf.Pow(1f - pu, 1.9f);
                    giantScale = 1.02f + 0.46f * easeGrow;
                    giantAlpha = 0.96f * easeGrow;
                }
                else if (t < EnrageShatterTime)
                {

                    bodyVis = 0f;
                    float pk = (t - EnrageGrowEndTime) / (EnrageShatterTime - EnrageGrowEndTime);
                    giantScale = 1.48f + 0.04f * Mathf.Sin(pk * Mathf.PI);
                    giantAlpha = 0.98f;
                }
                else
                {

                    float shT = Mathf.Clamp01((t - EnrageShatterTime) / 1.20f);
                    float easeShrink = shT * shT * (3f - 2f * shT);
                    giantScale = Mathf.Lerp(1.52f, 1.00f, easeShrink);
                    giantAlpha = 0.98f * (1f - easeShrink);

                    float matT = Mathf.Clamp01((t - EnrageShatterTime) / .25f);
                    bodyVis = matT * matT * (3f - 2f * matT);
                }
            }

            float effBodyAlpha = fadeK * bodyVis;
            Vector3 bottomAlignedLocal = ComputeBottomCenterLocalOffset(tex, scaleX, scaleY);
            _bodyRenderer.sprite = tex;
            _bodyRenderer.enabled = effBodyAlpha > 0.002f;
            _bodyRenderer.transform.localPosition = bottomAlignedLocal;
            _bodyRenderer.transform.localScale = new Vector3(scaleX, scaleY, 1f);
            Color bodyCol = _hitFlashTime > 0f
                ? new Color(1.45f, 1.80f, 2.0f, effBodyAlpha)
                : new Color(1f, 1f, 1f, effBodyAlpha);
            _bodyRenderer.color = bodyCol;

            RefreshEnrageGiantVisuals(tex, new Vector2(centerX, centerY), scaleX, scaleY, tiltRad, giantScale, giantAlpha * fadeK);

            // Single-pass outer rim (Option A): clean silhouette in P1, flash crimson on hit, sustained crimson in P2 enrage
            Color rimCol = new Color(0f, 0f, 0f, 0f);
            float rimPx = 0f;
            if (enraged || _poseStage >= 3)
            {
                rimCol = new Color(1.0f, 0.16f, 0.42f, 0.72f);
                rimPx = 2.0f;
            }
            else if (_hitFlashTime > 0f)
            {
                float flashK = Mathf.Clamp01(_hitFlashTime / 0.26f);
                rimCol = new Color(1.0f, 0.28f, 0.36f, 0.75f * flashK);
                rimPx = 1.8f;
            }

            if (_outlineMatInstance != null)
            {
                _outlineMatInstance.SetColor(OutlineColorId, rimCol);
                _outlineMatInstance.SetFloat(OutlinePxId, rimPx);
            }

            fadeK *= bodyVis;
            // Smooth back radial glow
            RefreshBackFogVisual(new Vector2(centerX, centerY), Mathf.Max(tw, th) * 0.5f * FogRadiusMult, enraged, fadeK);

            // Orbiting ink mist
            RefreshMistVisuals(new Vector2(centerX, centerY), tw, th, fadeK);

            // Ghosts
            RefreshGhostVisuals(fadeK);

            // Bubbles / embers
            RefreshBubbleVisuals(fadeK, enraged);

            // Streaks
            RefreshStreakVisuals(rightX - tw, fadeK, enraged);
        }

        private void RefreshEnrageGiantVisuals(
            Sprite sprite,
            Vector2 center,
            float baseScaleX,
            float baseScaleY,
            float tiltRad,
            float giantScale,
            float giantAlpha)
        {
            if (_enrageGiantRenderer == null || _enrageGiantEchoRenderer == null)
            {
                return;
            }

            if (sprite == null || giantAlpha <= 0.005f || giantScale <= 0.01f)
            {
                _enrageGiantRenderer.enabled = false;
                _enrageGiantEchoRenderer.enabled = false;
                return;
            }

            float rotZ = -tiltRad * Mathf.Rad2Deg;
            float w = sprite.rect.width;
            float h = sprite.rect.height;
            // Offset from sprite visual center to its pivot so scaling expands cleanly around character center
            Vector2 pivotOffsetFromCenter = new Vector2((sprite.pivot.x - 0.5f * w) / Ppu, (sprite.pivot.y - 0.5f * h) / Ppu);

            float sxMain = baseScaleX * giantScale;
            float syMain = baseScaleY * giantScale;
            _enrageGiantRenderer.sprite = sprite;
            _enrageGiantRenderer.enabled = true;
            _enrageGiantRenderer.transform.position = new Vector3(
                center.x + pivotOffsetFromCenter.x * sxMain,
                center.y + pivotOffsetFromCenter.y * syMain,
                0f);
            _enrageGiantRenderer.transform.localScale = new Vector3(sxMain, syMain, 1f);
            _enrageGiantRenderer.transform.localEulerAngles = new Vector3(0f, 0f, rotZ);
            _enrageGiantRenderer.color = new Color(0.86f, 0.09f, 0.27f, 0.72f * giantAlpha);

            float sxEcho = sxMain * 1.07f;
            float syEcho = syMain * 1.07f;
            _enrageGiantEchoRenderer.sprite = sprite;
            _enrageGiantEchoRenderer.enabled = true;
            _enrageGiantEchoRenderer.transform.position = new Vector3(
                center.x + pivotOffsetFromCenter.x * sxEcho - 6f / Ppu,
                center.y + pivotOffsetFromCenter.y * syEcho,
                0f);
            _enrageGiantEchoRenderer.transform.localScale = new Vector3(sxEcho, syEcho, 1f);
            _enrageGiantEchoRenderer.transform.localEulerAngles = new Vector3(0f, 0f, rotZ);
            _enrageGiantEchoRenderer.color = new Color(0.68f, 0.06f, 0.20f, 0.32f * giantAlpha);
        }

        private static Vector3 ComputeBottomCenterLocalOffset(Sprite sprite, float scaleX, float scaleY)
        {
            float w = sprite.rect.width;
            float h = sprite.rect.height;
            float ox = ((sprite.pivot.x - 0.5f * w) / Ppu) * scaleX;
            float oy = (sprite.pivot.y / Ppu) * scaleY;
            return new Vector3(ox, oy, 0f);
        }

        private void RefreshBackFogVisual(Vector2 center, float baseRadius, bool enraged, float fadeK)
        {
            if (_backFogRenderer == null || _glowSprite == null)
            {
                return;
            }

            if (fadeK <= 0.002f || baseRadius <= 0.01f)
            {
                _backFogRenderer.enabled = false;
                return;
            }

            float sprDiam = Mathf.Max(0.01f, _glowSprite.rect.width / Ppu);
            float sc = (baseRadius * 2.0f) / sprDiam;
            _backFogRenderer.enabled = true;
            _backFogRenderer.transform.position = new Vector3(center.x, center.y, 0f);
            _backFogRenderer.transform.localScale = new Vector3(sc, sc, 1f);
            _backFogRenderer.color = enraged
                ? new Color(0.85f, 0.14f, 0.34f, 0.42f * fadeK)
                : new Color(0.30f, 0.58f, 0.85f, 0.28f * fadeK);
        }

        private static Texture2D BuildRadialGlowTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            float half = (size - 1) * 0.5f;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                float dy = (y - half) / half;
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float r2 = dx * dx + dy * dy;
                    float a = r2 >= 1f ? 0f : Mathf.Exp(-3.6f * r2) * (1f - r2);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(a));
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return tex;
        }

        private void RefreshMistVisuals(Vector2 center, float tw, float th, float fadeK)
        {
            if (!_hasMist || dustSprite == null || fadeK <= 0.002f)
            {
                for (int i = 0; i < MistCount; i++)
                {
                    _mistRimRenderers[i].enabled = false;
                    _mistBodyRenderers[i].enabled = false;
                }
                return;
            }

            float rx = tw * 0.5f * 0.74f;
            float ry = th * 0.5f * 0.88f;
            float spriteDiam = Mathf.Max(0.01f, dustSprite.rect.width / Ppu);
            bool enraged = _gameState != null && _gameState.BossEnraged;
            Color rimGlowCol = enraged
                ? new Color(0.92f, 0.20f, 0.48f, 0.28f * fadeK)
                : new Color(0.26f, 0.58f, 0.88f, 0.22f * fadeK);

            for (int i = 0; i < MistCount; i++)
            {
                MistWisp m = _mist[i];
                float br = 1f + 0.12f * Mathf.Sin(m.breathe + m.t * 1.7f);
                Vector3 p = new Vector3(
                    center.x + Mathf.Cos(m.ang) * rx * m.rad * br,
                    center.y + Mathf.Sin(m.ang) * ry * m.rad * br,
                    0f);
                float r = m.r * br;

                SpriteRenderer rim = _mistRimRenderers[i];
                rim.sprite = dustSprite;
                rim.enabled = true;
                rim.transform.position = p;
                float rimScale = (r * 3.1f) / spriteDiam;
                rim.transform.localScale = new Vector3(rimScale, rimScale, 1f);
                rim.color = rimGlowCol;

                SpriteRenderer body = _mistBodyRenderers[i];
                body.sprite = dustSprite;
                body.enabled = true;
                body.transform.position = p;
                float bodyScale = (r * 2.0f) / spriteDiam;
                body.transform.localScale = new Vector3(bodyScale, bodyScale, 1f);
                body.color = new Color(0.04f, 0.07f, 0.12f, m.a * fadeK);
            }
        }

        private void RefreshGhostVisuals(float fadeK)
        {
            for (int i = 0; i < MaxGhosts; i++)
            {
                EnrageGhost g = _ghosts[i];
                SpriteRenderer sr = _ghostRenderers[i];
                if (!g.active || g.sprite == null || fadeK <= 0.002f)
                {
                    sr.enabled = false;
                    continue;
                }

                float gk = 1f - Mathf.Clamp01(g.t / Mathf.Max(g.life, 0.01f));
                float back = (1f - gk) * (32f / Ppu);
                float gs = 0.94f + 0.06f * gk;
                sr.sprite = g.sprite;
                sr.enabled = true;
                sr.transform.localScale = new Vector3(gs, gs, 1f);
                Vector3 bottomOffset = ComputeBottomCenterLocalOffset(g.sprite, gs, gs);
                sr.transform.position = new Vector3(g.anchorPos.x - back, g.anchorPos.y, 0f) + bottomOffset;
                sr.color = new Color(0.98f, 0.20f, 0.52f, 0.42f * gk * fadeK);
            }
        }

        private void RefreshBubbleVisuals(float fadeK, bool enraged)
        {
            bool flameTint = enraged || _poseStage >= 3;
            for (int i = 0; i < MaxBubbles; i++)
            {
                BubbleParticle b = _bubbles[i];
                SpriteRenderer sr = _bubbleRenderers[i];
                Sprite spr = b.dust ? dustSprite : bubbleSprite;
                if (!b.active || spr == null || fadeK <= 0.002f)
                {
                    sr.enabled = false;
                    continue;
                }

                float k = 1f - b.t / Mathf.Max(b.life, 0.001f);
                float r = b.r * (0.75f + 0.25f * k);
                float sprDiam = Mathf.Max(0.01f, spr.rect.width / Ppu);
                float scale = (r * 2f) / sprDiam;

                sr.sprite = spr;
                sr.enabled = true;
                sr.transform.position = new Vector3(_x + b.off.x, b.off.y + _yOff, 0f);
                sr.transform.localScale = new Vector3(scale, scale, 1f);

                Color tint = new Color(1f, 1f, 1f, b.a * k * fadeK);
                if (!b.dust && flameTint)
                {
                    tint = b.flameColorAlt
                        ? new Color(0.95f, 0.26f, 0.68f, b.a * k * fadeK)
                        : new Color(0.40f, 0.92f, 1.0f, b.a * k * fadeK);
                }
                sr.color = tint;
            }
        }

        private void RefreshStreakVisuals(float leftX, float fadeK, bool enraged)
        {
            for (int i = 0; i < 3; i++)
            {
                LineRenderer lr = _streakRenderers[i];
                float ph = _animTime * (1.7f + 0.5f * i) + i * 2.1f;
                float sl = ((70f + 45f * Mathf.Sin(ph)) / Ppu) * ((_lungeRem > 0f || enraged) ? 1.45f : 1f);
                float yy = (48f + i * 42f) / Ppu + _yOff;
                float aa = (0.07f + 0.05f * Mathf.Sin(ph * 1.37f)) * fadeK;

                if (aa <= 0.01f)
                {
                    lr.enabled = false;
                    continue;
                }

                Color col = enraged
                    ? new Color(1.0f, 0.28f, 0.52f, aa * 1.6f)
                    : new Color(0.55f, 0.80f, 0.98f, aa);
                float w = (enraged ? 2.0f : 1.5f) / Ppu;
                lr.enabled = true;
                lr.startWidth = w;
                lr.endWidth = w;
                lr.startColor = col;
                lr.endColor = col;
                lr.SetPosition(0, new Vector3(leftX - 6f / Ppu, yy, 0f));
                lr.SetPosition(1, new Vector3(leftX - 6f / Ppu - sl, yy - 2.5f / Ppu, 0f));
            }
        }

        private float GetViewWidthUnits()
        {
            Camera cam = _mainCamera != null ? _mainCamera : Camera.main;
            if (cam != null && cam.orthographic)
            {
                return 2f * cam.orthographicSize * cam.aspect;
            }
            return 20f;
        }
    }
}
