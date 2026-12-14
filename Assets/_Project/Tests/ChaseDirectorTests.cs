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
        public void HardModeDashCombat_EnragesBossRetreatsWallAndEntersBarrage()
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

                // Finish post-hit rush window (3rd hit triggers 2.50s P2 enrage wall-split cinematic with 3.40s chase hold)
                float waitSec = hit == 2 ? 3.6f : 2.0f;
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
            Assert.IsFalse(_wall.IsActive, "DeathWall should finish retreating and deactivate on Boss enrage");

            // Step slightly past 2.0s post-enrage transition delay -> should enter P2 Barrage and spawn attack
            for (int f = 0; f < Mathf.CeilToInt(3.8f / dt); f++)
            {
                _player.StepPhysics(dt);
                _director.StepDirector(dt);
                _projPool.StepProjectiles(dt);
            }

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
