using ChubbyWhale.CameraSystem;
using ChubbyWhale.Config;
using ChubbyWhale.Player;
using ChubbyWhale.Services;
using ChubbyWhale.UI;
using ChubbyWhale.World;
using TMPro;
using UnityEngine;

namespace ChubbyWhale.Chase
{
    /// <summary>
    /// Interactive P4 verification harness wiring DeathWall, Chaser, BossProjectilePool,
    /// ChaseDirector, ChaseVignetteFx, and TerrainGenerator.
    /// Hotkeys:
    /// - W/Up: Jump | S/Down: Slide | Space: Dash (knocks Boss when gap <= 240px / 3.75u)
    /// - C: Trigger Chase immediately | B: Trigger P2 Barrage immediately
    /// - H: Toggle Normal / Hard (3-HP Boss) | G: Grant Dash Charge
    /// - F: Toggle Autopilot | 1/2: 1x/4x timescale | R: Restart Run
    /// </summary>
    [DefaultExecutionOrder(-10)]
    public sealed class P4ChaseTestHarness : MonoBehaviour
    {
        [SerializeField] private GameConfigSO gameConfig;
        [SerializeField] private DifficultyConfigSO difficultyConfig;
        [SerializeField] private BiomeCatalogSO biomeCatalog;
        [SerializeField] private AudioCatalogSO audioCatalog;
        [SerializeField] private FxCatalogSO fxCatalog;
        [SerializeField] private WhaleSkinAnimationSO defaultSkin;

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
        [SerializeField] private ChaseVignetteFx chaseVignette;

        [SerializeField] private TMP_Text hudText;
        [SerializeField] private TMP_Text bannerText;

        private GameStateService _gameState;
        private GameMode _mode = GameMode.Hard;
        private float _lastPlayerX;
        private float _vignetteSmoothed;
        private float _bannerTimer;
        private string _deathReason = string.Empty;
        private bool _autoPilot;
        private float _requestedSpeed = 1f;

        private void Start()
        {
            _gameState = new GameStateService(gameConfig);
            _gameState.OnRunEnded += (reason, _, _) =>
            {
                _deathReason = reason;
                audioService?.CancelTransition();
                audioService?.StopAbyss();
            };
            _gameState.OnBossEnragedStarted += () => Time.timeScale = 1f;
            _gameState.OnChaseStarted += _ => audioService?.PlayBgm("chase", .45f);
            _gameState.OnChaseEnded += _ => audioService?.PlayBgm(_gameState.BossEnraged ? "enrage" : "run", .9f);

            if (audioService != null && audioCatalog != null)
            {
                audioService.Initialize(audioCatalog);
            }

            if (player != null)
            {
                player.Initialize(gameConfig, difficultyConfig, _gameState, audioService, defaultSkin, dashFx);
                player.OnHitTaken += _ => followCamera?.TriggerHitShake(1f);
            }

            if (terrainGenerator != null)
            {
                // These legacy harnesses do not tick the P7 event simulation.
                terrainGenerator.EnableSpecials = false;
                terrainGenerator.Initialize(gameConfig, difficultyConfig, biomeCatalog, fxCatalog, _gameState, audioService);
            }

            backdrop?.Initialize(biomeCatalog);
            ambientFx?.Initialize(biomeCatalog, fxCatalog);
            followCamera?.Initialize(gameConfig, player != null ? player.transform : null);

            deathWall?.Initialize(gameConfig, difficultyConfig, fxCatalog, player, _gameState);
            chaser?.Initialize(gameConfig, fxCatalog, player, _gameState, audioService);
            projectilePool?.Initialize(gameConfig, fxCatalog, player, terrainGenerator, _gameState, audioService, terrainGenerator != null ? terrainGenerator.transform : null);
            chaseDirector?.Initialize(gameConfig, fxCatalog, deathWall, chaser, terrainGenerator, player, projectilePool, _gameState, audioService);

            RestartRun();
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.V))
            {
                // Exercise the real last dash, transformation and wave handoff on a flat course.
                _mode = GameMode.Hard;
                _autoPilot = true;
                RestartRun(true);
                _gameState.DamageBoss(2);
                chaseDirector.ForceTriggerChase();
            }

            if (Input.GetKeyDown(KeyCode.R))
            {
                RestartRun();
            }

            if (Input.GetKeyDown(KeyCode.H))
            {
                _mode = _mode == GameMode.Hard ? GameMode.Normal : GameMode.Hard;
                RestartRun();
            }

            if (Input.GetKeyDown(KeyCode.C))
            {
                if (player != null && _gameState != null && _gameState.IsRunning)
                {
                    player.GrantFullDashCharge();
                }
                chaseDirector?.ForceTriggerChase();
            }

            if (Input.GetKeyDown(KeyCode.B))
            {
                chaseDirector?.ForceTriggerBarrage();
            }

            if (Input.GetKeyDown(KeyCode.G) && player != null && _gameState != null && _gameState.IsRunning)
            {
                player.GrantFullDashCharge();
            }

            if (Input.GetKeyDown(KeyCode.F))
            {
                _autoPilot = !_autoPilot;
                if (!_autoPilot && player != null)
                {
                    player.SetExternalInput(default, false);
                }
            }

            if (Input.GetKeyDown(KeyCode.Alpha1)) _requestedSpeed = 1f;
            if (Input.GetKeyDown(KeyCode.Alpha2)) _requestedSpeed = 4f;
            // DSP playback is real-time even when this test harness accelerates gameplay.
            Time.timeScale = chaseDirector != null && chaseDirector.EnrageTime >= 0 ? 1f : _requestedSpeed;

            if (chaseDirector != null && chaseDirector.EnrageTime >= 0 && bannerText != null)
            {
                string warning = EnrageTimeline.Warning(chaseDirector.EnrageTime);
                if (warning == null) bannerText.gameObject.SetActive(false);
                else ShowBanner(warning, .52f);
            }
            else if (_bannerTimer > 0f)
            {
                _bannerTimer -= Time.unscaledDeltaTime;
                if (bannerText != null)
                {
                    Color c = bannerText.color;
                    c.a = Mathf.Clamp01(_bannerTimer / 0.5f);
                    bannerText.color = c;
                    if (_bannerTimer <= 0f) bannerText.gameObject.SetActive(false);
                }
            }

            UpdateVignetteAndCamera(Time.deltaTime);
            UpdateHud();
        }

        private void FixedUpdate()
        {
            if (player == null || _gameState == null)
            {
                return;
            }

            if (_autoPilot && _gameState.IsRunning && terrainGenerator != null)
            {
                float px = player.transform.position.x;
                int lvHere = terrainGenerator.LevelAtWorldX(px);
                bool pitAhead = false;
                bool lowAhead = false;
                bool overAhead = false;

                for (float d = 0.6f; d <= 1.9f; d += 0.45f)
                {
                    int hz = terrainGenerator.HazardAtWorldX(px + d);
                    int lv = terrainGenerator.LevelAtWorldX(px + d);
                    if (lv > 0) pitAhead = true;
                    if (hz == TerrainPatterns.Low || lv < lvHere) lowAhead = true;
                    if (hz == TerrainPatterns.Overhead) overAhead = true;
                }

                bool canDashHit = chaseDirector != null && chaseDirector.InChase && chaser != null
                    && chaser.IsActive && chaser.GapUnits <= gameConfig.bossDashHitRange
                    && player.DashCharge >= _gameState.EffectiveDashChargeMax();

                player.SetExternalInput(new PlayerInputFrame
                {
                    jumpPressed = player.IsOnFloor && (pitAhead || lowAhead),
                    slideHeld = overAhead,
                    slidePressed = overAhead && !player.IsSliding,
                    dashPressed = canDashHit
                }, true);
            }

            float dt = Time.fixedDeltaTime;

            if (_gameState.IsRunning)
            {
                float px = player.transform.position.x;
                float dx = Mathf.Max(0f, px - _lastPlayerX);
                _gameState.AddDistanceUnits(dx);
                _lastPlayerX = px;

                chaseDirector?.StepDirector(dt);
                deathWall?.StepWall(dt);
                chaser?.StepChaser(dt);
                projectilePool?.StepProjectiles(dt);

                if (terrainGenerator != null)
                {
                    terrainGenerator.StepFor(px, _gameState.DistanceUnits);
                    if (terrainGenerator.TryPopReachedBiomeTransition(px, out BiomeTransitionEvent tr))
                    {
                        BiomeConfigSO b = biomeCatalog.GetBiome(tr.biomeId);
                        string bName = b != null ? b.displayName : tr.biomeId;
                        string bSub = b != null ? b.subtitle : string.Empty;
                        _gameState.SetBiome(tr.biomeId, bName, bSub, tr.meters);
                        backdrop?.TransitionToBiome(tr.biomeId, 3.5f);
                        ambientFx?.TransitionToBiome(tr.biomeId, 3.0f);
                        audioService?.PlaySfx("biome_shift", -2.0f);
                        ShowBanner($"▶ {bName} · {tr.meters}m", 2.8f);
                    }
                }
            }

            if (followCamera != null)
            {
                Vector2 camPos = followCamera.BasePosition;
                backdrop?.Follow(camPos.x, camPos.y);
                ambientFx?.Follow(camPos.x);
            }
        }

        private void OnDestroy()
        {
            Time.timeScale = 1f;
        }

        private void UpdateVignetteAndCamera(float dt)
        {
            float targetPressure = chaser != null ? chaser.Pressure() : 0f;
            _vignetteSmoothed = Mathf.MoveTowards(_vignetteSmoothed, targetPressure, 2.8f * dt);
            if (chaseVignette != null)
            {
                float maxVig = gameConfig != null ? gameConfig.chaseVignetteMax : 0.85f;
                chaseVignette.Strength = _vignetteSmoothed * maxVig;
                chaseVignette.EnrageBlend = (_gameState != null && _gameState.BossEnraged) ? 1f : 0f;
            }

            if (followCamera != null)
            {
                followCamera.ChasePressure = targetPressure;
            }
        }

        private void RestartRun(bool flat = false)
        {
            Time.timeScale = _requestedSpeed = 1f;
            _deathReason = string.Empty;
            _vignetteSmoothed = 0f;

            audioService?.StopSfx();
            audioService?.BeginRunMusic(.4f);
            _gameState.StartRun(_mode);

            if (terrainGenerator != null)
            {
                terrainGenerator.ResetGenerator(flatOnly: flat);
                backdrop?.SnapBiome(terrainGenerator.CurrentGenBiomeId);
                ambientFx?.SnapBiome(terrainGenerator.CurrentGenBiomeId);
            }

            if (player != null)
            {
                player.ResetPlayer(Vector2.zero);
                player.GrantFullDashCharge();
                _lastPlayerX = player.transform.position.x;
            }

            followCamera?.SnapToTarget();
            deathWall?.ResetWall(_lastPlayerX);
            chaser?.SnapHidden();
            projectilePool?.ResetAll();
            chaseDirector?.ResetDirector();

            if (chaseVignette != null)
            {
                chaseVignette.Strength = 0f;
                chaseVignette.EnrageBlend = 0f;
            }

            ShowBanner(_mode == GameMode.Hard ? "P4 困难 Boss 验证模式 (HP 3)" : "P4 普通追逐验证模式", 2.0f);
        }

        private void ShowBanner(string msg, float dur)
        {
            if (bannerText == null) return;
            bannerText.gameObject.SetActive(true);
            bannerText.text = msg;
            Color c = bannerText.color;
            c.a = 1f;
            bannerText.color = c;
            _bannerTimer = dur;
        }

        private void UpdateHud()
        {
            if (hudText == null || _gameState == null || player == null) return;

            string stateStr = !_gameState.IsRunning
                ? $"已死亡 ({_deathReason})"
                : (chaseDirector != null && chaseDirector.InBarrage
                    ? "P2 召弹试炼"
                    : (chaseDirector != null && chaseDirector.InChase ? "黑鲸娘贴身追击!" : $"水压墙常态 ({chaseDirector?.CountdownSeconds:F1}s 后下波)"));

            string bossStr = _gameState.IsHardMode
                ? (_gameState.BossEnraged ? "狂暴二阶段" : $"Boss HP: {_gameState.BossHp}/{_gameState.BossMaxHp}")
                : "普通模式";

            string switchStr = terrainGenerator != null && terrainGenerator.AllowBiomeSwitch ? "允许切换" : "已锁定(追逐/弹幕中)";
            bool chaserActive = chaser != null && chaser.IsActive;
            float chaserGap = chaserActive ? chaser.GapUnits : 0f;
            string parryHint = chaserActive && chaseDirector != null && chaseDirector.InChase
                && chaserGap <= gameConfig.bossDashHitRange
                ? (chaser.IsBiting ? " 【咬击定格!】" : " 【可按Space近身弹反!】")
                : string.Empty;
            string gapText = chaserActive ? $"{chaserGap:F2}m{parryHint}" : "--";

            hudText.text =
                $"P4 黑鲸娘追击与弹幕验收 | 模式: {(_gameState.IsHardMode ? "困难" : "普通")} | {bossStr} | 距离: {Mathf.FloorToInt(_gameState.DistanceUnits)}m | 势能: {player.DashCharge}/{_gameState.EffectiveDashChargeMax()} | 自动代跑(F): {(_autoPilot ? "开" : "关")}\n" +
                $"阶段: {stateStr} | 水压墙距: {deathWall?.GapUnits:F2}m | 黑鲸娘距: {gapText} | 海域切换: {switchStr} | 躲弹: {_gameState.RunProjDodged} | 得分: {_gameState.Score}\n" +
                "V 狂暴演示 | C 立即追击 | B 立即弹幕 | H 切困难/普通 | G 满势能 | Space 冲刺近身弹反 | F 自动代跑 | 1/2 倍速 | R 重开";
        }
    }
}
