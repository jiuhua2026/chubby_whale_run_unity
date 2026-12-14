using ChubbyWhale.CameraSystem;
using ChubbyWhale.Config;
using ChubbyWhale.Player;
using ChubbyWhale.Services;
using NUnit.Framework;
using UnityEngine;

namespace ChubbyWhale.Tests
{
    public sealed class PlayerPhysicsTests
    {
        private GameConfigSO _gameConfig;
        private DifficultyConfigSO _diffConfig;
        private GameStateService _gameState;
        private GameObject _groundGo;
        private GameObject _playerGo;
        private PlayerController _player;

        [SetUp]
        public void SetUp()
        {
            _gameConfig = ScriptableObject.CreateInstance<GameConfigSO>();
            _diffConfig = ScriptableObject.CreateInstance<DifficultyConfigSO>();
            _gameState = new GameStateService(_gameConfig);
            _gameState.StartRun(GameMode.Normal);

            _groundGo = new GameObject("TestGround");
            _groundGo.layer = 0;
            _groundGo.transform.position = new Vector3(0f, -0.5f, 0f);
            var groundCol = _groundGo.AddComponent<BoxCollider2D>();
            groundCol.size = new Vector2(200f, 1f);

            _playerGo = new GameObject("TestPlayer");
            _playerGo.layer = 6;
            _player = _playerGo.AddComponent<PlayerController>();
            _player.Initialize(_gameConfig, _diffConfig, _gameState, null, null, null);
            _player.ResetPlayer(Vector2.zero);
            Physics2D.SyncTransforms();
        }

        [TearDown]
        public void TearDown()
        {
            if (_playerGo != null) Object.DestroyImmediate(_playerGo);
            if (_groundGo != null) Object.DestroyImmediate(_groundGo);
            if (_gameConfig != null) Object.DestroyImmediate(_gameConfig);
            if (_diffConfig != null) Object.DestroyImmediate(_diffConfig);
        }

        [Test]
        public void Colliders_StandAndSlide_BracketingOverheadClearance()
        {
            var col = _playerGo.GetComponent<BoxCollider2D>();
            Assert.That(col.size.x, Is.EqualTo(44f / 64f).Within(0.001f));
            Assert.That(col.size.y, Is.EqualTo(104f / 64f).Within(0.001f));
            Assert.Greater(col.size.y, _gameConfig.overheadClearance);

            _player.StepPhysics(1f / 60f, new PlayerInputFrame { slidePressed = true, slideHeld = true });
            Assert.IsTrue(_player.IsSliding);
            Assert.Less(col.size.y, _gameConfig.overheadClearance);
        }

        [Test]
        public void JumpApexAndVariableCut_MatchGodotEnvelope()
        {
            float dt = 1f / 60f;
            float maxY = 0f;
            _player.StepPhysics(dt, new PlayerInputFrame { jumpPressed = true });

            for (int i = 0; i < 60; i++)
            {
                _player.StepPhysics(dt, default);
                if (_player.transform.position.y > maxY)
                {
                    maxY = _player.transform.position.y;
                }
            }

            // Expected continuous apex ~ 2.1488 u; discrete 60Hz Euler sits ~ 2.05 u
            Assert.That(maxY, Is.EqualTo(_gameConfig.JumpApexHeightUnits()).Within(0.12f));

            // Test early jump release cuts apex noticeably lower
            _player.ResetPlayer(Vector2.zero);
            _player.StepPhysics(dt, new PlayerInputFrame { jumpPressed = true });
            _player.StepPhysics(dt, new PlayerInputFrame { jumpReleased = true });
            float shortMaxY = 0f;
            for (int i = 0; i < 40; i++)
            {
                _player.StepPhysics(dt, default);
                if (_player.transform.position.y > shortMaxY) shortMaxY = _player.transform.position.y;
            }
            Assert.Less(shortMaxY, maxY * 0.65f);
        }

        [Test]
        public void SlideBufferInAir_FastfallsAndSlidesImmediatelyOnTouchdown()
        {
            float dt = 1f / 60f;
            _player.StepPhysics(dt, new PlayerInputFrame { jumpPressed = true });
            for (int i = 0; i < 15; i++)
            {
                _player.StepPhysics(dt, default);
            }

            float vyBefore = _player.Velocity.y;
            _player.StepPhysics(dt, new PlayerInputFrame { slidePressed = true, slideHeld = true });
            Assert.Less(_player.Velocity.y, vyBefore - 10f);

            // Step until landing; should transition into Slide automatically via slide buffer / held
            for (int i = 0; i < 30; i++)
            {
                _player.StepPhysics(dt, new PlayerInputFrame { slideHeld = true });
                if (_player.IsOnFloor) break;
            }

            Assert.IsTrue(_player.IsOnFloor);
            Assert.IsTrue(_player.IsSliding);
        }

        [Test]
        public void DoubleJump_TriggersOnceInAir_RefreshesOnLanding_AndCancelsOnFastfallOrDash()
        {
            float dt = 1f / 60f;
            Assert.AreEqual(1, _player.AirJumpsRemaining);

            // Primary jump
            _player.StepPhysics(dt, new PlayerInputFrame { jumpPressed = true });
            for (int i = 0; i < 18; i++)
            {
                _player.StepPhysics(dt, default);
            }
            Assert.IsFalse(_player.IsOnFloor);
            Assert.AreEqual(1, _player.AirJumpsRemaining);

            // Trigger midair double jump
            _player.StepPhysics(dt, new PlayerInputFrame { jumpPressed = true });
            Assert.AreEqual(0, _player.AirJumpsRemaining);
            Assert.IsTrue(_player.IsDoubleJumpFlipping);
            Assert.Greater(_player.Velocity.y, _gameConfig.jumpVelocity * 0.65f);

            // Pressing jump a third time in midair must not re-trigger
            _player.StepPhysics(dt, default);
            float vyBeforeThird = _player.Velocity.y;
            _player.StepPhysics(dt, new PlayerInputFrame { jumpPressed = true });
            Assert.AreEqual(0, _player.AirJumpsRemaining);
            Assert.LessOrEqual(_player.Velocity.y, vyBeforeThird);

            // Air fastfall cancels flip immediately with zero lock
            _player.StepPhysics(dt, new PlayerInputFrame { slidePressed = true });
            Assert.IsFalse(_player.IsDoubleJumpFlipping);

            // Land on floor -> double jump refreshes back to 1
            for (int i = 0; i < 90; i++)
            {
                _player.StepPhysics(dt, default);
                if (_player.IsOnFloor) break;
            }
            Assert.IsTrue(_player.IsOnFloor);
            Assert.AreEqual(1, _player.AirJumpsRemaining);

            // Dash also cancels double-jump flip immediately
            _player.GrantFullDashCharge();
            _player.StepPhysics(dt, new PlayerInputFrame { jumpPressed = true });
            for (int i = 0; i < 10; i++) _player.StepPhysics(dt, default);
            _player.StepPhysics(dt, new PlayerInputFrame { jumpPressed = true });
            Assert.IsTrue(_player.IsDoubleJumpFlipping);
            _player.StepPhysics(dt, new PlayerInputFrame { dashPressed = true });
            Assert.IsTrue(_player.IsDashing);
            Assert.IsFalse(_player.IsDoubleJumpFlipping);
        }

        [Test]
        public void NearMissDashAndHitRecovery_BehaveAsDesigned()
        {
            float dt = 1f / 60f;
            // Award 3 charges spaced >= 1u apart
            for (int c = 0; c < 3; c++)
            {
                _player.transform.position = new Vector3(c * 2f, 0f, 0f);
                Assert.IsTrue(_player.AwardNearMiss());
            }
            Assert.AreEqual(3, _player.DashCharge);

            // Activate dash and check it ignores hazard hit
            _player.StepPhysics(dt, new PlayerInputFrame { dashPressed = true });
            Assert.IsTrue(_player.IsDashing);
            Assert.AreEqual(0, _player.DashCharge);

            float speedBefore = _player.SpeedUnits;
            _player.TakeHit("test");
            Assert.That(_player.SpeedUnits, Is.GreaterThanOrEqualTo(speedBefore));

            // Outside dash, hit slows speed to 40% and clears dash charge
            _player.ResetPlayer(Vector2.zero);
            _player.AwardNearMiss();
            float preHit = _player.SpeedUnits;
            _player.TakeHit("test");
            Assert.That(_player.SpeedUnits, Is.EqualTo(preHit * 0.40f).Within(0.01f));
            Assert.AreEqual(0, _player.DashCharge);
            Assert.AreEqual(1, _player.HitSerial);
        }

        [Test]
        public void FollowCamera_EnforcesOrthoSizeAndNonDriftingShake()
        {
            var camGo = new GameObject("TestCam");
            var cam = camGo.AddComponent<Camera>();
            var follow = camGo.AddComponent<FollowCamera2D>();
            follow.Initialize(_gameConfig, _player.transform);

            Assert.IsTrue(cam.orthographic);
            Assert.That(cam.orthographicSize, Is.EqualTo(5.625f).Within(0.001f));
            Assert.That(follow.BasePosition.y, Is.EqualTo(210f / 64f).Within(0.001f));

            follow.TriggerHitShake(1f);
            follow.StepFollow(1f / 60f);
            follow.ResetShake();
            Assert.That(camGo.transform.position.y, Is.EqualTo(follow.BasePosition.y).Within(0.0001f));

            Object.DestroyImmediate(camGo);
        }
    }
}
