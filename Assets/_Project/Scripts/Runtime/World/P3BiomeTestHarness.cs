using ChubbyWhale.CameraSystem;
using ChubbyWhale.Config;
using ChubbyWhale.Player;
using ChubbyWhale.Services;
using TMPro;
using UnityEngine;

namespace ChubbyWhale.World
{
    /// <summary>
    /// P3 acceptance harness for testing procedural terrain + 4-biome rotation across 0..2200m+
    /// with optional fast-forward auto-cruise (F key) or manual play (WASD/Arrows + Space).
    /// </summary>
    public sealed class P3BiomeTestHarness : MonoBehaviour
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

        [SerializeField] private TMP_Text hudText;
        [SerializeField] private TMP_Text biomeRibbonText;

        private GameStateService _gameState;
        private float _startX;
        private float _ribbonTimer;
        private bool _autoCruise;
        private float _speedMult = 1f;

        private void Start()
        {
            _gameState = new GameStateService(gameConfig);
            if (audioService != null && audioCatalog != null)
            {
                audioService.Initialize(audioCatalog);
                audioService.PlayBgm("run", 0.4f);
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

            RestartRun();
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.R))
            {
                RestartRun();
            }

            if (Input.GetKeyDown(KeyCode.F))
            {
                _autoCruise = !_autoCruise;
                _speedMult = _autoCruise ? 8f : 1f;
                Time.timeScale = _speedMult;
            }

            if (Input.GetKeyDown(KeyCode.Alpha1)) { _speedMult = 1f; Time.timeScale = _speedMult; }
            if (Input.GetKeyDown(KeyCode.Alpha2)) { _speedMult = 4f; Time.timeScale = _speedMult; }
            if (Input.GetKeyDown(KeyCode.Alpha3)) { _speedMult = 10f; Time.timeScale = _speedMult; }

            if (player == null || _gameState == null) return;

            if (_autoCruise && _gameState.IsRunning)
            {
                // Simple autopilot jump/slide for testing 550->2200m transitions smoothly
                float px = player.transform.position.x;
                int hzAhead = terrainGenerator.HazardAtWorldX(px + 1.5f);
                int lvAhead = terrainGenerator.LevelAtWorldX(px + 1.4f);
                int lvHere = terrainGenerator.LevelAtWorldX(px);

                var sim = new PlayerInputFrame
                {
                    jumpPressed = player.IsOnFloor && (hzAhead == TerrainPatterns.Low || lvAhead > 0 || lvAhead < lvHere),
                    slidePressed = hzAhead == TerrainPatterns.Overhead,
                    slideHeld = hzAhead == TerrainPatterns.Overhead || terrainGenerator.HazardAtWorldX(px) == TerrainPatterns.Overhead
                };
                player.SetExternalInput(sim, true);
            }
            else
            {
                player.SetExternalInput(default, false);
            }

            if (_gameState.IsRunning)
            {
                float px = player.transform.position.x;
                float dx = Mathf.Max(0f, px - _startX);
                _gameState.AddDistanceUnits(dx);
                _startX = px;

                terrainGenerator?.StepFor(px, _gameState.DistanceUnits);

                if (terrainGenerator != null && terrainGenerator.TryPopReachedBiomeTransition(px, out BiomeTransitionEvent tr))
                {
                    BiomeConfigSO b = biomeCatalog.GetBiome(tr.biomeId);
                    string bName = b != null ? b.displayName : tr.biomeId;
                    string bSub = b != null ? b.subtitle : string.Empty;
                    _gameState.SetBiome(tr.biomeId, bName, bSub, tr.meters);

                    backdrop?.TransitionToBiome(tr.biomeId, 3.5f);
                    ambientFx?.TransitionToBiome(tr.biomeId, 3.0f);
                    audioService?.PlaySfx("biome_shift", -2.0f);

                    if (biomeRibbonText != null)
                    {
                        biomeRibbonText.text = $"▶ {bName} · {tr.meters}m";
                        biomeRibbonText.color = b != null ? b.bannerAccent : Color.white;
                        _ribbonTimer = 3.5f;
                    }
                }

                if (player.transform.position.y < -9f)
                {
                    if (_autoCruise)
                    {
                        // Recover gracefully in auto-cruise test mode
                        Vector3 pos = player.transform.position;
                        player.ResetPlayer(new Vector2(pos.x + 2f, 2f));
                    }
                    else
                    {
                        RestartRun();
                    }
                }
            }

            if (followCamera != null)
            {
                Vector2 camBase = followCamera.BasePosition;
                backdrop?.Follow(camBase.x, camBase.y);
                ambientFx?.Follow(camBase.x);
            }

            if (_ribbonTimer > 0f)
            {
                _ribbonTimer -= Time.unscaledDeltaTime;
                if (_ribbonTimer <= 0f && biomeRibbonText != null)
                {
                    biomeRibbonText.text = string.Empty;
                }
            }

            UpdateHud();
        }

        private void OnDestroy()
        {
            Time.timeScale = 1f;
        }

        private void RestartRun()
        {
            Time.timeScale = _speedMult;
            _gameState.StartRun(GameMode.Normal);
            terrainGenerator?.ResetGenerator();
            player?.ResetPlayer(Vector2.zero);
            _startX = player != null ? player.transform.position.x : 0f;

            backdrop?.SnapBiome(BiomeIds.Classic);
            ambientFx?.SnapBiome(BiomeIds.Classic);
            followCamera?.SnapToTarget();

            if (biomeRibbonText != null)
            {
                biomeRibbonText.text = "▶ 沉船蓝渊 · 0m";
                _ribbonTimer = 2.5f;
            }
        }

        private void UpdateHud()
        {
            if (hudText == null || _gameState == null || player == null) return;
            BiomeConfigSO b = biomeCatalog != null ? biomeCatalog.GetBiome(_gameState.CurrentBiomeId) : null;
            string bName = b != null ? b.displayName : _gameState.CurrentBiomeId;
            int chunkCnt = terrainGenerator != null ? terrainGenerator.ActiveChunkCount : 0;

            hudText.text =
                $"P3 地形与海域验收 | 距离: {Mathf.FloorToInt(_gameState.DistanceUnits)} m | 得分: {_gameState.Score} | 海域: {bName}\n" +
                $"块数: {chunkCnt} | 势能: {player.DashCharge}/{_gameState.EffectiveDashChargeMax()} | 倍速: {_speedMult:F0}x | 自动巡航(F): {(_autoCruise ? "开" : "关")}\n" +
                $"操作: W/↑ 跳 | S/↓ 滑 | Space 冲刺 | F 切8x自动巡航跨2200m | 1/2/3 调速(1x/4x/10x) | R 重开";
        }
    }
}
