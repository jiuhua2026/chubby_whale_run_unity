using ChubbyWhale.Chase;
using ChubbyWhale.Config;
using ChubbyWhale.Player;
using ChubbyWhale.Services;
using ChubbyWhale.World;
using NUnit.Framework;
using UnityEngine;

namespace ChubbyWhale.Tests
{
    public sealed class ChaseDirectorTests
    {
        private GameConfigSO _gameConfig;
        private DifficultyConfigSO _diffConfig;
        private BiomeCatalogSO _biomeCatalog;
        private GameStateService _gameState;

        private GameObject _groundGo;
        private GameObject _playerGo;
        private GameObject _terrainGo;
        private GameObject _wallGo;
        private GameObject _chaserGo;
        private GameObject _projGo;
        private GameObject _directorGo;

        private PlayerController _player;
        private TerrainGenerator _terrain;
        private DeathWallController _wall;
        private ChaserController _chaser;
        private BossProjectilePool _projPool;
        private ChaseDirector _director;

        [SetUp]
        public void SetUp()
        {
            _gameConfig = ScriptableObject.CreateInstance<GameConfigSO>();
            _diffConfig = ScriptableObject.CreateInstance<DifficultyConfigSO>();
            _biomeCatalog = ScriptableObject.CreateInstance<BiomeCatalogSO>();
            _gameState = new GameStateService(_gameConfig);
            _gameState.StartRun(GameMode.Hard);

            _groundGo = new GameObject("TestGround");
            _groundGo.layer = 0;
            _groundGo.transform.position = new Vector3(1000f, -0.5f, 0f);
            var col = _groundGo.AddComponent<BoxCollider2D>();
            col.size = new Vector2(4000f, 1f);

            _playerGo = new GameObject("TestPlayer");
            _playerGo.layer = 6;
            _player = _playerGo.AddComponent<PlayerController>();
            _player.Initialize(_gameConfig, _diffConfig, _gameState, null, null, null);
            _player.ResetPlayer(Vector2.zero);

            _terrainGo = new GameObject("TestTerrain");
            _terrain = _terrainGo.AddComponent<TerrainGenerator>();
            _terrain.Initialize(_gameConfig, _diffConfig, _biomeCatalog, null, _gameState, null);
            _terrain.ResetGenerator(flatOnly: true);

            _wallGo = new GameObject("TestWall");
            _wall = _wallGo.AddComponent<DeathWallController>();
            _wall.Initialize(_gameConfig, _diffConfig, null, _player, _gameState, null);
            _wall.ResetWall(0f);

            _chaserGo = new GameObject("TestChaser");
            _chaser = _chaserGo.AddComponent<ChaserController>();
            _chaser.Initialize(_gameConfig, null, _player, _gameState, null, null);
            _chaser.SnapHidden();

            _projGo = new GameObject("TestProjPool");
            _projPool = _projGo.AddComponent<BossProjectilePool>();
            _projPool.Initialize(_gameConfig, null, _player, _terrain, _gameState, null, _terrainGo.transform, null);

            _directorGo = new GameObject("TestDirector");
            _director = _directorGo.AddComponent<ChaseDirector>();
            _director.Initialize(_gameConfig, null, _wall, _chaser, _terrain, _player, _projPool, _gameState, null);

            Physics2D.SyncTransforms();
        }

        [TearDown]
        public void TearDown()
        {
            if (_directorGo != null) Object.DestroyImmediate(_directorGo);
            if (_projGo != null) Object.DestroyImmediate(_projGo);
            if (_chaserGo != null) Object.DestroyImmediate(_chaserGo);
            if (_wallGo != null) Object.DestroyImmediate(_wallGo);
            if (_terrainGo != null) Object.DestroyImmediate(_terrainGo);
            if (_playerGo != null) Object.DestroyImmediate(_playerGo);
            if (_groundGo != null) Object.DestroyImmediate(_groundGo);
            if (_biomeCatalog != null) Object.DestroyImmediate(_biomeCatalog);
            if (_diffConfig != null) Object.DestroyImmediate(_diffConfig);
            if (_gameConfig != null) Object.DestroyImmediate(_gameConfig);
        }

        [TestCase(0f, "黑鲸娘狂暴觉醒！")]
        [TestCase(2.1f, null)]
        [TestCase(4.49f, null)]
        [TestCase(4.5f, "蚀渊狂潮正在逼近！")]
        [TestCase(6.5f, null)]
        public void WarningWindows(float time, string expected)
        {
            Assert.AreEqual(expected, EnrageTimeline.Warning(time));
        }

        [Test]
        public void Surge_CoversStalledPlayerOnlyAfterSafeHandoff()
        {
            _gameState.DamageBoss(3);
            _wall.RetreatForBoss();
            for (int i = 0; i < 325; i++)
            {
                _wall.StepWall(.02f);
                Assert.IsTrue(_player.Alive);
                if (i == 180) Assert.IsFalse(_wall.IsSurge);
            }
            Assert.IsFalse(_wall.IsRetreating);
            Assert.IsTrue(_wall.IsSurge && _wall.IsParked);
            float gap = _wall.GapUnits;
            for (int i = 0; i < 100; i++) _wall.StepWall(.02f);
            Assert.AreEqual(gap, _wall.GapUnits, .001f);
            _wall.SetParked(false);
            for (int i = 0; i < 150 && _player.Alive; i++) _wall.StepWall(.02f);
            Assert.IsFalse(_player.Alive);
            _wall.ResetWall(0);
            Assert.IsFalse(_wall.IsSurge || _wall.IsRetreating || _wall.IsParked);
        }

        [Test]
        public void ChaseWave_LocksAndRestoresBiomeSwitch_AndSkipsInPracticeMode()
        {
            Assert.IsFalse(_director.InChase);
            Assert.IsTrue(_terrain.AllowBiomeSwitch);

            // Step 15.1s -> triggers first Chase wave
            const float dt = 1f / 60f;
            for (int i = 0; i < Mathf.CeilToInt(15.1f / dt); i++)
            {
                _player.StepPhysics(dt);
                _gameState.AddDistanceUnits(Mathf.Max(0f, _player.SpeedUnits * dt));
                _director.StepDirector(dt);
                _wall.StepWall(dt);
                _chaser.StepChaser(dt);
            }

            Assert.IsTrue(_director.InChase, "Chase should trigger after 15s delay");
            Assert.IsTrue(_wall.IsParked, "DeathWall should park during P1 chase");
            Assert.IsFalse(_terrain.AllowBiomeSwitch, "AllowBiomeSwitch must be locked during chase");

            // Step another 5.2s -> chase ends cleanly
            for (int i = 0; i < Mathf.CeilToInt(5.2f / dt); i++)
            {
                _player.StepPhysics(dt);
                _director.StepDirector(dt);
                _wall.StepWall(dt);
                _chaser.StepChaser(dt);
            }

            Assert.IsFalse(_director.InChase);
            Assert.IsFalse(_wall.IsParked);
            Assert.IsTrue(_terrain.AllowBiomeSwitch, "AllowBiomeSwitch must restore after chase finishes");

            // Practice mode must never start boss waves
            _gameState.StartRun(GameMode.Practice);
            _director.ResetDirector();
            for (int i = 0; i < Mathf.CeilToInt(20f / dt); i++)
            {
                _director.StepDirector(dt);
            }
            Assert.IsFalse(_director.InChase);
            Assert.IsFalse(_director.InBarrage);
        }

        [Test]
        public void HardModeDashCombat_ReplacesWallAndEntersBarrage()
        {
            const float dt = 1f / 60f;

            // Hit Boss 3 times across consecutive forced chases once Chaser closes into dash hit range (<= 3.75u)
            for (int hit = 0; hit < 3; hit++)
            {
                _director.ForceTriggerChase();
                Assert.IsTrue(_director.InChase);
                Assert.IsFalse(_terrain.AllowBiomeSwitch);

                // Let Chaser approach into bossDashHitRange (<= 240px = 3.75u)
                int guard = 0;
                while (_chaser.GapUnits > _gameConfig.bossDashHitRange && guard++ < 600)
                {
                    _player.StepPhysics(dt);
                    _director.StepDirector(dt);
                    _chaser.StepChaser(dt);
                }

                Assert.LessOrEqual(_chaser.GapUnits, _gameConfig.bossDashHitRange, $"Chaser failed to enter hit range on hit #{hit + 1}");
                _player.GrantFullDashCharge();
                float preKnockGap = _chaser.GapUnits;

                _player.StepPhysics(dt, new PlayerInputFrame { dashPressed = true });
                _chaser.StepChaser(dt);

                Assert.IsTrue(_director.IsPostHitRush, "Post-hit rush should trigger on dash hit");
                Assert.AreEqual(2 - hit, _gameState.BossHp);

                // Step a few frames to verify knockback pushed Chaser back
                for (int k = 0; k < 10; k++)
                {
                    _player.StepPhysics(dt);
                    _chaser.StepChaser(dt);
                }
                Assert.Greater(_chaser.GapUnits, preKnockGap, "Dash hit should knock Chaser backward");

                float waitSec = hit == 2 ? EnrageTimeline.Duration + 1.1f : 2.0f;
                for (int f = 0; f < Mathf.CeilToInt(waitSec / dt); f++)
                {
                    _player.StepPhysics(dt);
                    _director.StepDirector(dt);
                    _wall.StepWall(dt);
                    _chaser.StepChaser(dt);
                }
                Assert.IsFalse(_director.InChase);
            }

            Assert.IsTrue(_gameState.BossEnraged, "3 dash hits in Hard mode must trigger P2 BossEnraged");
            Assert.IsTrue(_wall.IsActive && _wall.IsSurge);
            Assert.IsFalse(_wall.IsParked);
            Assert.IsFalse(_terrain.Planner.BarrageSafeMode);

            // Step slightly past 2.0s post-enrage transition delay -> should enter P2 Barrage and spawn attack
            for (int f = 0; f < Mathf.CeilToInt(3.8f / dt); f++)
            {
                _player.StepPhysics(dt);
                _director.StepDirector(dt);
                _projPool.StepProjectiles(dt);
            }

            Assert.IsTrue(_wall.IsParked);
            Assert.IsTrue(_director.InBarrage, "P2 should transition into Barrage wave");
            Assert.IsFalse(_terrain.AllowBiomeSwitch, "AllowBiomeSwitch must remain locked during P2 Barrage");
            Assert.IsTrue(_projPool.IsBusy, "BossProjectilePool should have active warning or projectile");
        }

        [Test]
        public void BiomeCrossingDuringActiveChase_DefersSwitchUntilChaseEnds()
        {
            // Biome switching is intentionally disabled in FlatOnly mode; use full procedural generation here.
            _terrain.ResetGenerator(flatOnly: false, seed: 20261205);

            // Advance terrain smoothly to 500m (generates ahead to ~540m, strictly before 550m biome border)
            for (float x = 0f; x <= 500f; x += 24f)
            {
                _terrain.StepFor(x, x);
            }
            Assert.AreEqual(BiomeIds.Classic, _terrain.CurrentGenBiomeId);

            _player.ResetPlayer(new Vector2(500f, 0f));
            Physics2D.SyncTransforms();
            _director.ResetDirector();
            _director.ForceTriggerChase();
            Assert.IsFalse(_terrain.AllowBiomeSwitch);

            // Player advances smoothly at 8 u/s across 550m+ while chase locks AllowBiomeSwitch
            const float dt = 1f / 60f;
            for (int i = 0; i < Mathf.CeilToInt(4.5f / dt); i++)
            {
                _player.transform.position += new Vector3(8f * dt, 0f, 0f);
                _director.StepDirector(dt);
                _terrain.StepFor(_player.transform.position.x, _player.transform.position.x);
            }

            Assert.IsTrue(_director.InChase);
            Assert.IsFalse(_terrain.AllowBiomeSwitch);
            Assert.AreEqual(BiomeIds.Classic, _terrain.CurrentGenBiomeId, "Biome must stay locked during active chase past 550m");

            // Step remaining chase duration until InChase finishes and unlocks AllowBiomeSwitch
            for (int i = 0; i < Mathf.CeilToInt(1.0f / dt); i++)
            {
                _player.transform.position += new Vector3(8f * dt, 0f, 0f);
                _director.StepDirector(dt);
            }

            Assert.IsFalse(_director.InChase);
            Assert.IsTrue(_terrain.AllowBiomeSwitch);

            // Next chunks generated beyond 600m switch away from Classic
            for (float x = _player.transform.position.x; x <= 700f; x += 24f)
            {
                _terrain.StepFor(x, x);
            }
            Assert.AreNotEqual(BiomeIds.Classic, _terrain.CurrentGenBiomeId, "Biome should switch immediately once chase ends and AllowBiomeSwitch unlocks");
        }

        [Test]
        public void Volcano_ReservesBothWaveTypes_AndLeavesTwoSecondsOfRecovery()
        {
            var catalog = UnityEditor.AssetDatabase.LoadAssetAtPath<BiomeCatalogSO>("Assets/_Project/Configs/BiomeCatalog.asset");
            _terrain.Initialize(_gameConfig, _diffConfig, catalog, null, _gameState, null);
            _terrain.Preview = SpecialKind.Volcano;
            _terrain.ResetGenerator(biomeOverride: BiomeIds.Thermal);
            _director.ResetDirector();
            var feature = _terrain.SpecialAt(24);
            Assert.NotNull(feature);
            _director.ForceTriggerChase();
            _director.ForceTriggerBarrage();
            Assert.IsFalse(_director.InChase || _director.InBarrage);
            _player.transform.position = new Vector3(25, 0, 0);
            _terrain.StepEvents(_player, .02f);
            _wall.VolcanoPaused = _terrain.ParkWall;
            Assert.IsTrue(_wall.VolcanoPaused);
            float parked = _wall.WallX;
            _wall.StepWall(.1f);
            Assert.AreEqual(parked, _wall.WallX);

            _player.transform.position = new Vector3(feature.StartX + 8, 0, 0);
            _terrain.StepEvents(_player, .02f);
            Assert.IsFalse(_terrain.ShouldPauseWall(true), "The approach must still have rear pressure");
            _player.transform.position = new Vector3(feature.StartX + (SpecialLayout.LastStep + 2)/64f, 270f/64, 0);
            _terrain.StepEvents(_player, .02f);
            Assert.IsTrue(_terrain.ShouldPauseWall(true), "The lava timer now owns the hazard");
            float end = feature.EndX + 1;
            _player.transform.position = new Vector3(end, SpecialLayout.Rise/64f, 0);
            _terrain.StepFor(end, end);
            _terrain.StepEvents(_player, .02f);
            Assert.IsFalse(_terrain.ParkWall);
            Assert.AreEqual(SpecialLayout.Rise/64f, _terrain.ActiveBaseY);
            _terrain.StepEvents(_player, 1.98f);
            Assert.IsTrue(_terrain.BlocksWave(end));
            _terrain.StepEvents(_player, .04f);
            Assert.IsFalse(_terrain.BlocksWave(end));
            _director.ForceTriggerChase();
            Assert.IsTrue(_director.InChase);
        }

        [Test]
        public void FxCatalogAndChaserVisualAssets_MatchFullDimensionsAndShaders()
        {
            var fxCatalog = UnityEditor.AssetDatabase.LoadAssetAtPath<FxCatalogSO>("Assets/_Project/Configs/FxCatalog.asset");
            Assert.IsNotNull(fxCatalog, "FxCatalog.asset missing");
            foreach (var e in fxCatalog.entries)
            {
                Assert.IsNotNull(e.texture, $"Missing texture for FX key '{e.key}'");
                int rows = Mathf.CeilToInt((float)e.frameCount / Mathf.Max(1, e.columns));
                Assert.GreaterOrEqual(e.texture.width, e.columns * e.frameWidth,
                    $"FX '{e.key}' width {e.texture.width} < {e.columns * e.frameWidth} (maxTextureSize downscale!)");
                Assert.GreaterOrEqual(e.texture.height, rows * e.frameHeight,
                    $"FX '{e.key}' height {e.texture.height} < {rows * e.frameHeight} (maxTextureSize downscale!)");
            }

            var dust = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Project/Art/fx/dust.png");
            var bubble = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Project/Art/fx/bubble.png");
            Assert.IsNotNull(dust);
            Assert.IsNotNull(bubble);
            Assert.AreEqual(FilterMode.Bilinear, dust.filterMode, "fx/dust.png should use Bilinear filtering");
            Assert.AreEqual(FilterMode.Bilinear, bubble.filterMode, "fx/bubble.png should use Bilinear filtering");

            var outlineShader = Shader.Find("ChubbyWhale/ChaserOutline");
            Assert.IsNotNull(outlineShader, "ChubbyWhale/ChaserOutline shader failed to compile or load");
            Assert.IsTrue(outlineShader.isSupported, "ChubbyWhale/ChaserOutline shader not supported");

            // Also smoke-test DeathWall & Chaser visual initialization + reveal state
            _wall.ResetWall(0f);
            _wall.StepWall(1f / 60f);
            Assert.IsTrue(_wall.IsActive);

            _chaser.Begin(0f);
            for (int i = 0; i < 180; i++)
            {
                _player.StepPhysics(1f / 60f);
                _chaser.StepChaser(1f / 60f);
            }
            Assert.Greater(_chaser.Opacity, 0f, "Chaser should reveal and fade in cleanly once entering view");
        }
    }
}
