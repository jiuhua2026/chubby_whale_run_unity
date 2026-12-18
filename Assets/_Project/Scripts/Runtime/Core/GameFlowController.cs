using System;
using ChubbyWhale.CameraSystem;
using ChubbyWhale.Chase;
using ChubbyWhale.Config;
using ChubbyWhale.Player;
using ChubbyWhale.Services;
using ChubbyWhale.UI;
using ChubbyWhale.World;
using UnityEngine;

namespace ChubbyWhale.Core
{
    /// <summary>
    /// Top-level scene coordinator for Main.unity mirroring Godot's Main.gd.
    /// Owns SaveService, GameStateService, 1.25s Temple-Run Ready Cameo choreography,
    /// pause/audio/camera orchestration, biome progression, and all UGUI views.
    /// </summary>
    [DefaultExecutionOrder(-20)]
    public sealed class GameFlowController : MonoBehaviour
    {
        private const float StartPosXUnits = 320f / 64f; // 5.0u = 320px
        private const float ReadyDurationSec = 1.25f;
        private const float FallKillDepthUnits = 150f / 64f; // 2.34375u

        [Header("Configs")]
        [SerializeField] private GameConfigSO gameConfig;
        [SerializeField] private DifficultyConfigSO difficultyConfig;
        [SerializeField] private BiomeCatalogSO biomeCatalog;
        [SerializeField] private AudioCatalogSO audioCatalog;
        [SerializeField] private FxCatalogSO fxCatalog;
        [SerializeField] private UiSpriteCatalogSO uiCatalog;
        [SerializeField] private WhaleSkinAnimationSO defaultSkin;
        [SerializeField] private WhaleSkinAnimationSO cozyKnitSkin;

        [Header("World & Gameplay Rig")]
        [SerializeField] private PlayerController player;
        [SerializeField] private FollowCamera2D followCamera;
        [SerializeField] private DashAfterimagePool dashFx;
        [SerializeField] private TerrainGenerator terrainGenerator;
        [SerializeField] private BiomeBackdropController backdrop;
        [SerializeField] private AmbientSeaFxController ambientFx;
        [SerializeField] private AudioService audioService;
        [SerializeField] private DeathWallController deathWall;
        [SerializeField] private ChaserController chaser;
        [SerializeField] private BossProjectilePool projectilePool;
        [SerializeField] private ChaseDirector chaseDirector;

        [Header("UGUI Overlay Views")]
        [SerializeField] private ChaseVignetteFx chaseVignette;
        [SerializeField] private HudView hudView;
        [SerializeField] private MainMenuView mainMenuView;
        [SerializeField] private OpeningIntroView openingIntroView;
        [SerializeField] private PauseView pauseView;
        [SerializeField] private SettingsView settingsView;
        [SerializeField] private ShopView shopView;
        [SerializeField] private WardrobeView wardrobeView;
        [SerializeField] private AchievementsView achievementsView;
        [SerializeField] private AchievementToastView toastView;
        [SerializeField] private TransitionCurtain transitionCurtain;

        private SaveService _save;
        private GameStateService _gameState;

        private float _readyTimer = -1f;
        private bool _readyTaunted;
        private bool _cameFromReady;
        private float _lastPlayerX;
        private float _vignetteSmoothed;
        private float _pauseIgnoreTimer;
        private bool _settingsOpenedFromPause;
        private string _returnModalAfterAchievements = string.Empty;

        private void Awake()
        {
            _save = new SaveService();
            _save.LoadAll();

            _gameState = new GameStateService(gameConfig);
            _save.Bind(_gameState);

            ApplySettingsToRuntime();
            InitializeWorldSystems();
            InitializeUiViews();
            BindEvents();
        }

        private void Start()
        {
            EnterMenuWorld();

            if (_save != null && !_save.Settings.introSeen && openingIntroView != null)
            {
                if (mainMenuView != null)
                {
                    mainMenuView.ShowMenu();
                    mainMenuView.SetIntroBlocking(true);
                }
                openingIntroView.Play(false);
            }
            else
            {
                audioService?.SetBgmMuffled(false, fadeSec: 0f);
                audioService?.PlayBgm("menu", 0.6f);
                if (mainMenuView != null)
                {
                    mainMenuView.ShowMenu();
                    mainMenuView.SetIntroBlocking(false);
                }
            }
        }

        private void OnDestroy()
        {
            Time.timeScale = 1f;
            UnbindEvents();
            _save?.Dispose();
        }

        private void ApplySettingsToRuntime()
        {
            if (audioService != null && audioCatalog != null)
            {
                audioService.Initialize(audioCatalog);
                if (_save != null)
                {
                    audioService.SetBusVolumes(_save.Settings.bgmVolume, _save.Settings.sfxVolume);
                }
            }

            if (_save != null)
            {
                Screen.fullScreen = _save.Settings.fullscreen;
                if (followCamera != null)
                {
                    followCamera.ShakeScale = _save.Settings.shakeScale;
                }
            }
        }

        private void InitializeWorldSystems()
        {
            WhaleSkinAnimationSO activeSkin = ResolveSkinAsset(_save != null ? _save.Progress.equippedSkin : "default");

            dashFx?.SetCatalogs(fxCatalog, uiCatalog);

            if (player != null)
            {
                player.Terrain = terrainGenerator;
                player.Initialize(gameConfig, difficultyConfig, _gameState, audioService, activeSkin, dashFx);
            }

            if (terrainGenerator != null)
            {
                terrainGenerator.Initialize(gameConfig, difficultyConfig, biomeCatalog, fxCatalog, _gameState, audioService);
            }

            backdrop?.Initialize(biomeCatalog);
            ambientFx?.Initialize(biomeCatalog, fxCatalog);
            if (followCamera != null)
            {
                followCamera.Initialize(gameConfig, player != null ? player.transform : null);
                followCamera.Terrain = terrainGenerator;
                followCamera.ManualStepOnly = true;
            }

            deathWall?.Initialize(gameConfig, difficultyConfig, fxCatalog, player, _gameState);
            chaser?.Initialize(gameConfig, fxCatalog, player, _gameState, audioService);
            projectilePool?.Initialize(gameConfig, fxCatalog, player, terrainGenerator, _gameState, audioService, terrainGenerator != null ? terrainGenerator.transform : null);
            chaseDirector?.Initialize(gameConfig, fxCatalog, deathWall, chaser, terrainGenerator, player, projectilePool, _gameState, audioService);
        }

        private void InitializeUiViews()
        {
            hudView?.Initialize(_gameState, _save, biomeCatalog, audioService, uiCatalog);
            mainMenuView?.Initialize(_gameState, _save, audioService, uiCatalog);
            openingIntroView?.Initialize(_save, audioService, uiCatalog);
            pauseView?.Initialize(_gameState, audioService, uiCatalog);
            settingsView?.Initialize(_save, audioService, followCamera, uiCatalog, allowAchievements: true, allowIntroReplay: true);
            shopView?.Initialize(_save, audioService, uiCatalog, fxCatalog);
            wardrobeView?.Initialize(_save, audioService, uiCatalog);
            achievementsView?.Initialize(_save, audioService, uiCatalog);
            toastView?.Initialize(_save, audioService, uiCatalog, _gameState);
            transitionCurtain?.Initialize(fxCatalog);
        }

        private void BindEvents()
        {
            if (_save != null)
            {
                _save.OnSkinChanged += HandleSkinChanged;
            }

            if (_gameState != null)
            {
                _gameState.OnReadyStarted += HandleReadyStarted;
                _gameState.OnRunStarted += HandleRunStarted;
                _gameState.OnRunEnded += HandleRunEnded;
                _gameState.OnChaseStarted += HandleChaseStarted;
                _gameState.OnChaseEnded += HandleChaseEnded;
                _gameState.OnMenuOpened += HandleMenuOpened;
            }

            if (player != null)
            {
                player.OnVolcano += HandleVolcano;
                player.OnHitTaken += HandlePlayerHitTaken;
            }

            if (mainMenuView != null)
            {
                mainMenuView.OnModeChosen += HandlePickerChoice;
                mainMenuView.OnShopRequested += OpenShopFromMenu;
                mainMenuView.OnWardrobeRequested += OpenWardrobeFromMenu;
                mainMenuView.OnSettingsRequested += OpenSettingsFromMenu;
            }

            if (openingIntroView != null)
            {
                openingIntroView.OnRevealReady += HandleIntroRevealReady;
                openingIntroView.OnFinished += HandleIntroFinished;
            }

            if (pauseView != null)
            {
                pauseView.OnResumed += HandlePauseResumed;
                pauseView.OnSettingsRequested += OpenSettingsFromPause;
                pauseView.OnMenuRequested += HandlePauseMenuRequested;
            }

            if (settingsView != null)
            {
                settingsView.OnClosed += HandleSettingsClosed;
                settingsView.OnAchievementsRequested += OpenAchievementsFromSettings;
                settingsView.OnReplayIntroRequested += HandleReplayIntroRequested;
            }

            if (shopView != null)
            {
                shopView.OnStartRunRequested += OpenShopModePicker;
                shopView.OnClosed += HandleShopClosed;
            }

            if (wardrobeView != null)
            {
                wardrobeView.OnClosed += HandleWardrobeClosed;
            }

            if (achievementsView != null)
            {
                achievementsView.OnClosed += HandleAchievementsClosed;
            }

            if (hudView != null)
            {
                hudView.OnRetryRequested += HandleRetryRequested;
                hudView.OnShopRequested += HandleEndShopRequested;
                hudView.OnMenuRequested += HandleEndMenuRequested;
            }
        }

        private void UnbindEvents()
        {
            if (mainMenuView != null) mainMenuView.OnModeChosen -= HandlePickerChoice;
            if (shopView != null) shopView.OnStartRunRequested -= OpenShopModePicker;
            if (_save != null) _save.OnSkinChanged -= HandleSkinChanged;
            if (_gameState != null)
            {
                _gameState.OnReadyStarted -= HandleReadyStarted;
                _gameState.OnRunStarted -= HandleRunStarted;
                _gameState.OnRunEnded -= HandleRunEnded;
                _gameState.OnChaseStarted -= HandleChaseStarted;
                _gameState.OnChaseEnded -= HandleChaseEnded;
                _gameState.OnMenuOpened -= HandleMenuOpened;
            }
            if (player != null) player.OnVolcano -= HandleVolcano;
            if (player != null) player.OnHitTaken -= HandlePlayerHitTaken;
        }

        private WhaleSkinAnimationSO ResolveSkinAsset(string skinId)
        {
            if (skinId == "cozy_knit" && cozyKnitSkin != null)
            {
                return cozyKnitSkin;
            }
            return defaultSkin;
        }

        private void HandleSkinChanged(string skinId)
        {
            if (player != null)
            {
                player.SetSkin(ResolveSkinAsset(skinId));
            }
        }

        private void HandleVolcano() => followCamera?.TriggerHitShake(1.4f);

        private void HandlePlayerHitTaken(string _)
        {
            followCamera?.TriggerHitShake(1.0f);
        }

        private void HandleChaseStarted(int _)
        {
            audioService?.PlaySfx("chase_warning", 1.0f);
            audioService?.PlayBgm("chase", 0.45f);
        }

        private void HandleChaseEnded(int _)
        {
            if (_gameState != null && _gameState.IsRunning)
            {
                audioService?.PlayBgm(_gameState.BossEnraged ? "enrage" : "run", 0.9f);
            }
        }

        private void OpenShopModePicker()
        {
            if (_gameState.IsMenu && shopView.IsOpen && !shopView.IsTransitioning) mainMenuView.OpenModePicker(shopView);
        }

        private void HandlePickerChoice(GameMode mode)
        {
            if (shopView != null && shopView.IsOpen)
            {
                shopView.Close(silent: true, restoreMenuBgm: false);
                RunTransition(() => HandleModeChosen(mode));
                return;
            }
            HandleModeChosen(mode);
        }

        private void HandleModeChosen(GameMode mode)
        {
            if (mode == GameMode.Normal || mode == GameMode.Hard)
            {
                _gameState.BeginReady(mode);
            }
            else
            {
                _gameState.StartRun(mode);
            }
        }

        private void HandleReadyStarted()
        {
            Time.timeScale = 1f;
            if (chaser != null) chaser.GroundY = 0;
            _readyTimer = 0f;
            _readyTaunted = false;
            _cameFromReady = false;
            _vignetteSmoothed = 0f;

            mainMenuView?.BeginFadeOutForReady();

            if (terrainGenerator != null)
            {
                terrainGenerator.AllowBiomeSwitch = true;
                terrainGenerator.ResetGenerator(flatOnly: false, sandboxMode: false, biomeOverride: string.Empty);
                string initBiome = terrainGenerator.CurrentGenBiomeId;
                backdrop?.SnapBiome(initBiome);
                ambientFx?.SnapBiome(initBiome);
                _gameState.SetBiome(initBiome, string.Empty, string.Empty, 0, silent: true);
            }

            if (player != null)
            {
                player.ResetPlayer(new Vector2(StartPosXUnits, 0f));
                player.StepReadyMotion(320f / 64f, 0f);
            }

            if (deathWall != null)
            {
                deathWall.ResetWall(StartPosXUnits);
                deathWall.DisableWall();
            }

            projectilePool?.ResetAll();
            chaseDirector?.ResetDirector();

            audioService?.StopSfx();
            audioService?.SetBgmMuffled(false, fadeSec: 0.25f);
            audioService?.BeginRunMusic(0.55f);

            _lastPlayerX = StartPosXUnits;
            followCamera?.ResetShake();
            followCamera?.SnapToTarget();
            SyncVignette(0f);

            chaser?.BeginCameo(StartPosXUnits - 290f / 64f);
        }

        private void HandleRunStarted()
        {
            Time.timeScale = 1f;
            bool sandbox = _gameState.IsSandbox;

            if (_cameFromReady)
            {
                _cameFromReady = false;
                if (deathWall != null)
                {
                    deathWall.ResetWall(player != null ? player.transform.position.x : StartPosXUnits);
                    if (sandbox) deathWall.DisableWall();
                }
                chaser?.SnapHidden();
                followCamera?.ResetShake();
                if (player != null) _lastPlayerX = player.transform.position.x;
                audioService?.SetBgmMuffled(false, fadeSec: 0.2f);
                return;
            }

            _readyTimer = -1f;
            _vignetteSmoothed = 0f;
            mainMenuView?.HideImmediate();
            if (_gameState != null)
            {
                _gameState.SpeedOverrideUnits = sandbox
                    ? (gameConfig != null ? gameConfig.testSpeedDefault : (420f / 64f))
                    : -1f;
            }

            if (terrainGenerator != null)
            {
                terrainGenerator.AllowBiomeSwitch = !sandbox;
                terrainGenerator.ResetGenerator(
                    flatOnly: sandbox,
                    sandboxMode: sandbox,
                    biomeOverride: sandbox ? BiomeIds.Classic : string.Empty);

                string initBiome = terrainGenerator.CurrentGenBiomeId;
                backdrop?.SnapBiome(initBiome);
                ambientFx?.SnapBiome(initBiome);
                _gameState.SetBiome(initBiome, string.Empty, string.Empty, 0, silent: true);
            }

            if (player != null)
            {
                player.ResetPlayer(new Vector2(StartPosXUnits, 0f));
            }

            if (deathWall != null)
            {
                deathWall.ResetWall(StartPosXUnits);
                if (sandbox) deathWall.DisableWall();
            }

            chaser?.SnapHidden();
            projectilePool?.ResetAll();
            chaseDirector?.ResetDirector();

            audioService?.StopSfx();
            audioService?.SetBgmMuffled(false, fadeSec: 0.25f);
            audioService?.BeginRunMusic(0.5f);

            _lastPlayerX = StartPosXUnits;
            followCamera?.ResetShake();
            followCamera?.SnapToTarget();
            SyncVignette(0f);
        }

        private void HandleRunEnded(string reason, float distUnits, int score)
        {
            audioService?.CancelTransition();
            audioService?.StopAbyss();
            if (followCamera != null)
            {
                followCamera.ChasePressure = 0f;
                followCamera.ResetShake();
            }

            audioService?.SetBgmMuffled(true, -7.0f, 580.0f, 0.45f);
        }

        private void HandleMenuOpened()
        {
            Time.timeScale = 1f;
            _readyTimer = -1f;
            _cameFromReady = false;
            _vignetteSmoothed = 0f;
            EnterMenuWorld();
            SyncVignette(0f);

            audioService?.SetBgmMuffled(false, fadeSec: 0.35f);
            if (shopView == null || !shopView.IsOpen) audioService?.PlayBgm("menu", 0.6f);

            if (mainMenuView != null)
            {
                mainMenuView.ShowMenu();
                mainMenuView.SetIntroBlocking(false);
            }
        }

        private void EnterMenuWorld()
        {
            if (terrainGenerator != null)
            {
                terrainGenerator.AllowBiomeSwitch = false;
                terrainGenerator.ResetGenerator(flatOnly: true, sandboxMode: true, biomeOverride: BiomeIds.Classic);
                backdrop?.SnapBiome(BiomeIds.Classic);
                ambientFx?.SnapBiome(BiomeIds.Classic);
            }

            if (player != null)
            {
                player.ResetPlayer(new Vector2(StartPosXUnits, 0f));
            }

            if (deathWall != null)
            {
                deathWall.ResetWall(StartPosXUnits);
                deathWall.DisableWall();
            }

            chaser?.SnapHidden();
            projectilePool?.ResetAll();
            chaseDirector?.ResetDirector();

            followCamera?.ResetShake();
            followCamera?.SnapToTarget();
            if (followCamera != null)
            {
                Vector2 camPos = followCamera.BasePosition;
                float baseY = terrainGenerator != null ? terrainGenerator.BackdropY : 0;
                if (backdrop != null) backdrop.transform.position = Vector3.up * baseY;
                if (ambientFx != null) ambientFx.GroundY = baseY;
                backdrop?.Follow(camPos.x, camPos.y);
                ambientFx?.Follow(camPos.x);
            }
        }

        private void Update()
        {
            if (_pauseIgnoreTimer > 0f)
            {
                _pauseIgnoreTimer -= Time.unscaledDeltaTime;
            }

            // ESC to Pause during gameplay
            if (Input.GetKeyDown(KeyCode.Escape) && _pauseIgnoreTimer <= 0f)
            {
                if (_gameState != null && _gameState.IsRunning
                    && (pauseView == null || !pauseView.IsOpen)
                    && (settingsView == null || !settingsView.IsOpen))
                {
                    OpenPauseModal();
                    return;
                }
            }

            // Smooth chase vignette & camera follow feedback
            float targetPressure = 0f;
            if (_gameState != null && _gameState.IsRunning && chaser != null)
            {
                targetPressure = chaser.Pressure();
            }
            _vignetteSmoothed = Mathf.MoveTowards(_vignetteSmoothed, targetPressure, 2.5f * Time.deltaTime);
            SyncVignette(_vignetteSmoothed);

            if (followCamera != null)
            {
                followCamera.ChasePressure = targetPressure;
                followCamera.StepFollow(Time.deltaTime);
                Vector2 camPos = followCamera.BasePosition;
                float baseY = terrainGenerator != null ? terrainGenerator.BackdropY : 0;
                if (backdrop != null) backdrop.transform.position = Vector3.up * baseY;
                if (ambientFx != null) ambientFx.GroundY = baseY;
                backdrop?.Follow(camPos.x, camPos.y);
                ambientFx?.Follow(camPos.x);
            }

            if (_gameState != null && (_gameState.IsRunning || _gameState.IsReadyPhase))
            {
                hudView?.UpdateLive(player, chaseDirector);
            }
        }

        private void FixedUpdate()
        {
            if (_gameState == null) return;

            float dt = Time.fixedDeltaTime;

            if (_gameState.IsReadyPhase)
            {
                StepReadyCameo(dt);
                return;
            }

            if (!_gameState.IsRunning)
            {
                return;
            }

            if (player != null)
            {
                float px = player.transform.position.x;
                float dx = Mathf.Max(0f, px - _lastPlayerX);
                _gameState.AddDistanceUnits(dx);
                _lastPlayerX = px;

                terrainGenerator?.StepEvents(player, dt);
                float ground = terrainGenerator != null ? terrainGenerator.ActiveBaseY : 0;
                if (chaser != null) chaser.GroundY = ground;
                if (deathWall != null) deathWall.VolcanoPaused = terrainGenerator != null &&
                    terrainGenerator.ShouldPauseWall(deathWall.IsSurge);
                if (player.Alive && player.transform.position.y < ground - FallKillDepthUnits)
                {
                    audioService?.PlaySfx("fall", 1.0f);
                    player.Kill("fell_into_chasm");
                }
            }

            if (!_gameState.IsRunning) return;
            chaseDirector?.StepDirector(dt);
            float beforeSplit = chaseDirector != null ? chaseDirector.EnrageTime : -1f;
            deathWall?.StepWall(dt);
            if (beforeSplit >= 0 && beforeSplit < EnrageTimeline.Split && chaseDirector.EnrageTime >= EnrageTimeline.Split)
                followCamera?.TriggerHitShake(1.35f);
            chaser?.StepChaser(dt);
            projectilePool?.StepProjectiles(dt);

            if (terrainGenerator != null && player != null)
            {
                float px = player.transform.position.x;
                terrainGenerator.StepFor(px, _gameState.DistanceUnits);
                if (terrainGenerator.TryPopReachedBiomeTransition(px, out BiomeTransitionEvent tr))
                {
                    BiomeConfigSO b = biomeCatalog != null ? biomeCatalog.GetBiome(tr.biomeId) : null;
                    string bName = b != null ? b.displayName : tr.biomeId;
                    string bSub = b != null ? b.subtitle : string.Empty;
                    _gameState.SetBiome(tr.biomeId, bName, bSub, tr.meters);
                    backdrop?.TransitionToBiome(tr.biomeId, 3.5f);
                    ambientFx?.TransitionToBiome(tr.biomeId, 3.0f);
                    audioService?.PlaySfx("biome_shift", -2.0f);
                }
            }
        }

        private void StepReadyCameo(float delta)
        {
            if (_readyTimer < 0f || player == null) return;

            float dt = Mathf.Min(delta, 0.05f);
            _readyTimer += dt;

            float curSpeedPx;
            if (_readyTimer < 0.40f)
            {
                float s = Mathf.Clamp01(_readyTimer / 0.40f);
                s = s * s * (3f - 2f * s);
                curSpeedPx = Mathf.Lerp(320f, 500f, s);
            }
            else if (_readyTimer < 0.80f)
            {
                float burst = Mathf.Sin((_readyTimer - 0.40f) / 0.40f * Mathf.PI);
                curSpeedPx = 500f + 55f * burst;
            }
            else
            {
                float s2 = Mathf.Clamp01((_readyTimer - 0.80f) / (ReadyDurationSec - 0.80f));
                s2 = s2 * s2 * (3f - 2f * s2);
                float startPx = (gameConfig != null ? gameConfig.runSpeedStart : 470f / 64f) * 64f;
                curSpeedPx = Mathf.Lerp(500f, startPx, s2);
            }

            float curSpeedUnits = curSpeedPx / 64f;
            player.StepReadyMotion(curSpeedUnits, dt);

            float px = player.transform.position.x;
            float dx = Mathf.Max(0f, px - _lastPlayerX);
            _lastPlayerX = px;
            _gameState.AddDistanceUnits(dx);

            if (terrainGenerator != null)
            {
                terrainGenerator.StepFor(px, _gameState.DistanceUnits);
            }

            // Chaser swims smoothly in -> taunts at 0.22s -> naturally falls behind screen left
            float chaserVPx;
            if (_readyTimer < 0.42f)
            {
                float lp = _readyTimer / 0.42f;
                chaserVPx = curSpeedPx + 700f * (1f - lp);
            }
            else
            {
                float dp = Mathf.Clamp01((_readyTimer - 0.42f) / 0.36f);
                dp = dp * dp * (3f - 2f * dp);
                chaserVPx = Mathf.Lerp(curSpeedPx, 125f, dp);
            }

            float newCx = chaser != null ? (chaser.X + (chaserVPx / 64f) * dt) : (px - 4f);
            if (!_readyTaunted && _readyTimer >= 0.22f)
            {
                _readyTaunted = true;
                chaser?.TriggerCameoTaunt(0.34f);
                audioService?.PlaySfx("chase_warning", 1.0f);
                followCamera?.TriggerHitShake(0.48f);
            }

            if (chaser != null)
            {
                float cGap = px - newCx;
                float vw = followCamera != null ? followCamera.GetViewWidthUnits() : 20f;
                float ratio = gameConfig != null ? gameConfig.cameraPlayerScreenRatio : 0.30f;
                float leftEdge = px - ratio * vw;
                float fadeTgt = (newCx < leftEdge - 20f / 64f || _readyTimer >= ReadyDurationSec - 0.22f) ? 0f : 1f;
                chaser.StepCameo(dt, newCx, fadeTgt, 4.2f, cGap < 390f / 64f);
            }

            if (_readyTimer >= ReadyDurationSec)
            {
                _readyTimer = -1f;
                _cameFromReady = true;
                followCamera?.ResetShake();
                chaser?.SnapHidden();
                _gameState.CommitReady();
            }
        }

        private void SyncVignette(float smoothed)
        {
            if (chaseVignette == null) return;
            float maxVig = gameConfig != null ? gameConfig.chaseVignetteMax : 0.85f;
            chaseVignette.Strength = smoothed * maxVig;
            chaseVignette.EnrageBlend = (_gameState != null && _gameState.BossEnraged) ? 1f : 0f;
        }

        private void RunTransition(Action onMid)
        {
            if (transitionCurtain != null)
            {
                transitionCurtain.PlayDissolve(onMid);
            }
            else
            {
                onMid?.Invoke();
            }
        }

        // ---- UI Modal Routing ----

        private void HandleIntroRevealReady()
        {
            audioService?.SetBgmMuffled(false, fadeSec: 0f);
            audioService?.PlayBgm("menu", 0.8f);
            if (mainMenuView != null)
            {
                mainMenuView.ShowMenu();
                mainMenuView.RevealUi(0.45f);
            }
        }

        private void HandleIntroFinished()
        {
            if (_save != null)
            {
                _save.Settings.introSeen = true;
                _save.SaveSettings();
            }
            mainMenuView?.SetIntroBlocking(false);
        }

        private void HandleReplayIntroRequested()
        {
            settingsView?.Close();
            if (_save != null)
            {
                _save.Settings.introReplayCount++;
                _save.SaveSettings();
            }
            audioService?.StopBgm(0.25f);
            mainMenuView?.SetIntroBlocking(true);
            openingIntroView?.Play(true);
        }

        private void OpenPauseModal()
        {
            audioService?.PauseGameplaySfx(true);
            audioService?.PauseEnrageMusic(true);
            followCamera?.ResetShake();
            audioService?.SetBgmMuffled(true, -5.0f, 650.0f, 0.2f);
            Time.timeScale = 0f;
            pauseView?.Open();
        }

        private void HandlePauseResumed()
        {
            audioService?.PauseGameplaySfx(false);
            audioService?.PauseEnrageMusic(false);
            Time.timeScale = 1f;
            audioService?.SetBgmMuffled(false, fadeSec: 0.2f);
            _pauseIgnoreTimer = 0.2f;
        }

        private void OpenSettingsFromPause()
        {
            _settingsOpenedFromPause = true;
            pauseView?.SetHiddenForChildModal(true);
            settingsView?.Open(allowAchievements: false, allowIntroReplay: false);
        }

        private void HandlePauseMenuRequested()
        {
            audioService?.StopSfx();
            Time.timeScale = 1f;
            _pauseIgnoreTimer = 0.2f;
            RunTransition(() => _gameState.ToMenu());
        }

        private void OpenShopFromMenu()
        {
            if (shopView == null || shopView.IsOpen) return;
            mainMenuView?.SetChildModalOpen(true);
            audioService?.PlayBgm("shop", 0.45f);
            shopView.EnterThroughWindow();
        }

        private void HandleShopClosed()
        {
            if (_gameState != null && _gameState.IsMenu)
            {
                bool restoreMenu = shopView == null || shopView.ShouldRestoreMenuBgm;
                mainMenuView?.SetChildModalOpen(false);
                if (restoreMenu)
                {
                    audioService?.PlayBgm("menu", 0.45f);
                    mainMenuView?.ShowMenu();
                }
            }
        }

        private void OpenWardrobeFromMenu()
        {
            mainMenuView?.SetChildModalOpen(true);
            wardrobeView?.Open();
        }

        private void HandleWardrobeClosed()
        {
            if (_gameState != null && _gameState.IsMenu)
            {
                mainMenuView?.SetChildModalOpen(false);
            }
        }

        private void OpenSettingsFromMenu()
        {
            _settingsOpenedFromPause = false;
            mainMenuView?.SetChildModalOpen(true);
            settingsView?.Open(allowAchievements: true, allowIntroReplay: true);
        }

        private void HandleSettingsClosed()
        {
            if (_settingsOpenedFromPause)
            {
                pauseView?.SetHiddenForChildModal(false);
            }
            else if (achievementsView == null || !achievementsView.IsOpen)
            {
                mainMenuView?.SetChildModalOpen(false);
            }
        }

        private void OpenAchievementsFromSettings()
        {
            _returnModalAfterAchievements = "settings";
            settingsView?.Close();
            mainMenuView?.SetChildModalOpen(true);
            achievementsView?.Open();
        }

        private void HandleAchievementsClosed()
        {
            string ret = _returnModalAfterAchievements;
            _returnModalAfterAchievements = string.Empty;
            if (ret == "wardrobe")
            {
                wardrobeView?.Open();
            }
            else if (ret == "settings")
            {
                OpenSettingsFromMenu();
            }
            else
            {
                mainMenuView?.SetChildModalOpen(false);
            }
        }

        private void HandleRetryRequested()
        {
            GameMode mode = _gameState != null ? _gameState.Mode : GameMode.Normal;
            RunTransition(() => HandleModeChosen(mode));
        }

        private void HandleEndMenuRequested()
        {
            RunTransition(() => _gameState.ToMenu());
        }

        private void HandleEndShopRequested()
        {
            if (shopView == null || shopView.IsOpen || transitionCurtain != null && transitionCurtain.IsPlaying) return;
            // Keep the settlement behind the aperture until fully covered. No menu flash or double wipe.
            hudView.EndInputBlocked = true;
            mainMenuView?.SetChildModalOpen(true);
            audioService?.SetBgmMuffled(false, fadeSec: .35f);
            audioService?.PlayBgm("shop", .45f);
            shopView.EnterThroughWindow(() =>
            {
                _gameState.ToMenu();
                hudView.EndInputBlocked = false;
            });
        }
    }
}
