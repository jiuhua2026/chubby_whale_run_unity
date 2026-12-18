using System;
using System.Collections.Generic;
using ChubbyWhale.Config;
using ChubbyWhale.FX;
using ChubbyWhale.Player;
using ChubbyWhale.Services;
using ChubbyWhale.World;
using UnityEngine;

namespace ChubbyWhale.Chase
{
    public static class EnrageTimeline
    {
        public const float Swallow = 1.10f;
        public const float Split = 2.10f;
        public const float Clear = 4f;
        public const float Release = 4.50f;
        public const float Form = 5.20f;
        public const float Duration = 6.50f;

        public static string Warning(float t)
        {
            if (t < 0 || t >= Duration) return null;
            if (t < Split) return "黑鲸娘狂暴觉醒！";
            return t < Release ? null : "蚀渊狂潮正在逼近！";
        }
    }

    /// <summary>
    /// Orchestrates normal DeathWall pursuit vs high-tension P1 Chaser waves,
    /// Hard-mode 3-HP dash combat, P2 alternating barrage + enraged chases,
    /// and locks TerrainGenerator.AllowBiomeSwitch during active boss waves.
    /// </summary>
    public sealed class ChaseDirector : MonoBehaviour
    {
        private const float Ppu = GameConfigSO.PixelsPerUnit;

        private static readonly string[][] SetpieceThemes =
        {
            new[] { "flat8", "low1", "mesa_low", "slide1", "low_then_slide", "valley3", "flat8" },
            new[] { "flat8", "mesa_low", "flat8", "ridge_step", "low1", "mesa_slide", "flat8" },
            new[] { "flat8", "mound_wave", "valley4_low", "slide1_long", "mesa_and_dip", "dense_combo", "flat8" },
            new[] { "flat10", "low_slide_low", "mesa_plain", "trench4", "long_gauntlet", "ridge_step", "flat8" },
        };

        [SerializeField] private GameConfigSO gameConfig;
        [SerializeField] private FxCatalogSO fxCatalog;

        private DeathWallController _wall;
        private ChaserController _chaser;
        private BossProjectilePool _projPool;
        private TerrainGenerator _terrain;
        private PlayerController _player;
        private GameStateService _gameState;
        private AudioService _audio;

        private bool _inChase;
        private bool _inBarrage;
        private bool _postHitRush;
        private float _waveTimer = 15.0f;
        private float _chaseTimer;
        private int _startedCount;
        private int _lastTheme = -1;
        private float _projTimer;
        private int _barrageLeft;
        private bool _p2NextIsBarrage = true;
        private float _lastPx;
        private float _stallT;

        public bool WaveDeferred => !_inChase && !_inBarrage && _terrain != null && _player != null
            && _terrain.BlocksWave(_player.transform.position.x);
        public bool InChase => _inChase;
        public float EnrageTime => _wall != null && _wall.IsRetreating ? _wall.TransitionTime : -1f;
        public bool InBarrage => _inBarrage;
        public bool IsPostHitRush => _postHitRush;
        public float CountdownSeconds => Mathf.Max(0f, _waveTimer);
        public float ChaseRemainingSeconds => _inChase ? Mathf.Max(0f, _chaseTimer) : 0f;
        public int StartedCount => _startedCount;

        public bool AllowBossWaves => _gameState == null || (!_gameState.IsPractice && !_gameState.IsSandbox);

        public void Initialize(
            GameConfigSO config,
            FxCatalogSO fx,
            DeathWallController wall,
            ChaserController chaser,
            TerrainGenerator terrain,
            PlayerController player,
            BossProjectilePool projPool,
            GameStateService gameState,
            AudioService audio)
        {
            gameConfig = config;
            fxCatalog = fx;
            _wall = wall;
            _chaser = chaser;
            _terrain = terrain;
            _player = player;
            _projPool = projPool;
            _audio = audio;

            if (_gameState != null)
            {
                _gameState.OnDashStarted -= HandlePlayerDashStarted;
            }

            _gameState = gameState;
            if (_gameState != null)
            {
                _gameState.OnDashStarted += HandlePlayerDashStarted;
            }

            ResetDirector();
        }

        public void ResetDirector()
        {
            _inChase = false;
            _inBarrage = false;
            _postHitRush = false;
            _waveTimer = gameConfig != null ? gameConfig.chaseFirstDelaySec : 15.0f;
            _chaseTimer = 0f;
            _startedCount = 0;
            _projTimer = 0f;
            _barrageLeft = 0;
            _p2NextIsBarrage = true;
            _lastPx = _player != null ? _player.transform.position.x : 0f;
            _stallT = 0f;

            if (_terrain != null)
            {
                _terrain.ExitBarrageRunway();
                _terrain.Planner?.ClearScript();
            }

            _projPool?.ResetAll();
            SyncBiomeSwitchLock();
        }

        public void StepDirector(float dt)
        {
            if (_gameState == null || !_gameState.IsRunning || _player == null)
            {
                return;
            }

            if (!AllowBossWaves)
            {
                if (_inChase || _inBarrage)
                {
                    ResetDirector();
                }
                else
                {
                    SyncBiomeSwitchLock();
                }
                return;
            }

            float px = _player.transform.position.x;
            if (Mathf.Abs(px - _lastPx) < (12f / Ppu) * dt)
            {
                _stallT += dt;
            }
            else
            {
                _stallT = 0f;
            }
            _lastPx = px;

            if (_inBarrage)
            {
                if (_barrageLeft > 0 && _projPool != null)
                {
                    _projTimer -= dt;
                    if (_projTimer <= 0f)
                    {
                        _barrageLeft--;
                        _projTimer = gameConfig != null ? gameConfig.bossProjInterval : 2.05f;
                        _projPool.SpawnAttack();
                    }
                }
                else if (_projPool == null || !_projPool.IsBusy)
                {
                    FinishBarrage();
                }

                SyncBiomeSwitchLock();
                return;
            }

            if (!_inChase)
            {
                // Pause countdown while a volcano is active/upcoming; if already inside the 5s warning window,
                // restore the full 5s warning so recovery never jumps straight to an instant chase.
                if (WaveDeferred)
                {
                    if (_waveTimer < 5.0f) _waveTimer = 5.0f;
                }
                else
                {
                    _waveTimer -= dt * (_stallT >= 1.5f ? 3.5f : 1.0f);
                }
                if (_waveTimer <= 0f)
                {
                    if (_gameState.BossEnraged && _p2NextIsBarrage && _stallT < 1.5f)
                    {
                        BeginBarrage();
                    }
                    else
                    {
                        BeginChase();
                    }
                }
            }
            else
            {
                if (_stallT < 0.8f || _postHitRush)
                {
                    _chaseTimer -= dt;
                }
                if (_chaseTimer <= 0f)
                {
                    FinishChase();
                }
            }

            SyncBiomeSwitchLock();
        }

        public void ForceTriggerChase()
        {
            if (EnrageTime >= 0 || _gameState == null || !_gameState.IsRunning || _player == null || !AllowBossWaves
                || (_terrain != null && _terrain.BlocksWave(_player.transform.position.x)))
            {
                return;
            }

            if (_inBarrage)
            {
                _projPool?.ResetAll();
                _inBarrage = false;
                _terrain?.ExitBarrageRunway();
            }

            if (!_inChase)
            {
                BeginChase();
            }
        }

        public void ForceTriggerBarrage()
        {
            if (EnrageTime >= 0 || _gameState == null || !_gameState.IsRunning || _player == null || !AllowBossWaves
                || (_terrain != null && _terrain.BlocksWave(_player.transform.position.x)))
            {
                return;
            }

            if (_inChase)
            {
                _inChase = false;
                _postHitRush = false;
                _terrain?.Planner?.ClearScript();
            }

            BeginBarrage();
        }

        private void OnDestroy()
        {
            if (_gameState != null)
            {
                _gameState.OnDashStarted -= HandlePlayerDashStarted;
            }
        }

        private void HandlePlayerDashStarted()
        {
            if (_gameState == null || !_gameState.IsRunning || !_inChase || _chaser == null || !_chaser.IsActive || _chaser.IsBiting || _postHitRush)
            {
                return;
            }

            float hitRange = gameConfig != null ? gameConfig.bossDashHitRange : 240f / Ppu;
            if (_chaser.GapUnits > hitRange)
            {
                return;
            }

            if (_player != null)
            {
                SpawnDashShockwave(new Vector3(
                    (_player.transform.position.x + _chaser.X) * 0.5f,
                    _player.transform.position.y + 52f / Ppu,
                    0f));
            }

            bool enragedNow = _gameState.DamageBoss(_gameState.EffectiveDashDamage());
            if (!_gameState.IsHardMode)
            {
                _gameState.AddBonusScore(180);
            }

            float knockback = gameConfig != null ? gameConfig.bossDashKnockback : 160f / Ppu;
            _chaser.Knockback(knockback);
            _postHitRush = true;
            _chaseTimer = gameConfig != null ? gameConfig.bossPostHitRushSec : 1.80f;

            if (enragedNow)
            {
                _chaseTimer = EnrageTimeline.Duration + 0.90f;
                _terrain?.EnterBarrageRunway(_player.transform.position.x);
                _wall?.RetreatForBoss();
                _chaser.PlayEnrageBurst();
                _audio?.BeginEnrageMusic();
                _audio?.PlayAbyss();
            }
        }

        private void SpawnDashShockwave(Vector3 worldPos)
        {
            if (fxCatalog == null)
            {
                return;
            }

            var go = new GameObject("BossDashShockwaveFx");
            go.transform.position = worldPos;
            go.transform.localScale = new Vector3(1.65f, 1.65f, 1f);
            var fx = go.AddComponent<PixelFxPlayer>();
            if (fx.Play(fxCatalog, "action/dash_shockwave", oneShot: true, speedScale: 1.4f, normalizedPhase: 0f, autoDestroy: true, sortingLayer: "ChaseBoss", sortingOrder: 14))
            {
                fx.Renderer.color = new Color(0.88f, 0.98f, 1.0f, 0.98f);
            }
            else
            {
                Destroy(go);
            }
        }

        private void BeginChase()
        {
            _inChase = true;
            _inBarrage = false;
            _postHitRush = false;

            bool enraged = _gameState != null && _gameState.BossEnraged;
            _chaseTimer = enraged
                ? (gameConfig != null ? gameConfig.bossP2ChaseSec : 5.2f)
                : (gameConfig != null ? gameConfig.chaseSegmentSec : 5.0f);

            if (_player != null)
            {
                _chaser?.Begin(_player.transform.position.x);
            }

            _wall?.SetParked(true);

            if (_terrain != null)
            {
                _terrain.ExitBarrageRunway();
                _terrain.Planner?.PushScript(PickSetpiece());
            }

            int idx = _startedCount;
            _startedCount++;
            _gameState?.NotifyChaseStarted(idx);
            SyncBiomeSwitchLock();
        }

        private void BeginBarrage()
        {
            _inChase = false;
            _inBarrage = true;
            _wall?.SetParked(true);
            _postHitRush = false;
            _barrageLeft = gameConfig != null ? gameConfig.bossP2BarrageCount : 3;
            _projTimer = 1.65f;
            _p2NextIsBarrage = false;

            if (_terrain != null && _player != null)
            {
                _terrain.EnterBarrageRunway(_player.transform.position.x);
            }

            if (_chaser != null && _chaser.IsActive)
            {
                _chaser.RetreatForBarrage();
            }

            SyncBiomeSwitchLock();
        }

        private void FinishBarrage()
        {
            _wall?.SetParked(false);
            _inBarrage = false;
            _terrain?.ExitBarrageRunway();
            _gameState?.AwardChase();
            _waveTimer = gameConfig != null ? gameConfig.bossP2WaveIntervalSec : 6.5f;
            SyncBiomeSwitchLock();
        }

        private void FinishChase()
        {
            bool wasPostHit = _postHitRush;
            bool enraged = _gameState != null && _gameState.BossEnraged;

            _inChase = false;
            _postHitRush = false;
            _chaser?.End();

            _wall?.SetParked(false);
            if (enraged && wasPostHit) _terrain?.ExitBarrageRunway();
            if (enraged)
            {
                _p2NextIsBarrage = true;
            }

            _terrain?.Planner?.ClearScript();
            _gameState?.AwardChase();
            _gameState?.NotifyChaseEnded(_startedCount - 1);

            if (enraged && wasPostHit)
            {
                _waveTimer = 2.0f;
            }
            else
            {
                _waveTimer = enraged
                    ? (gameConfig != null ? gameConfig.bossP2WaveIntervalSec : 6.5f)
                    : (gameConfig != null ? gameConfig.chaseIntervalSec : 18.0f);
            }

            SyncBiomeSwitchLock();
        }

        private IEnumerable<string> PickSetpiece()
        {
            int count = SetpieceThemes.Length;
            int pick = UnityEngine.Random.Range(0, count);
            if (count > 1 && pick == _lastTheme)
            {
                pick = (pick + 1 + UnityEngine.Random.Range(0, count - 1)) % count;
            }
            _lastTheme = pick;
            return SetpieceThemes[pick];
        }

        private void SyncBiomeSwitchLock()
        {
            if (_terrain != null)
            {
                _terrain.AllowBiomeSwitch = !(_inChase || _inBarrage) && !_terrain.ParkWall;
            }
        }
    }
}
