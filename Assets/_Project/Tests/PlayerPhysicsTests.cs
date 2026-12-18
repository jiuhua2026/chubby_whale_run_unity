using ChubbyWhale.CameraSystem;
using ChubbyWhale.Config;
using ChubbyWhale.Player;
using ChubbyWhale.World;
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
        public void ParkedPressureTracksDisplacementEvenWhenPlayerRunsIntoWall()
        {
            var go = new GameObject("BlockedRun");
            var pressure = new GameObject("ParkedPressure");
            try
            {
                go.transform.position = new Vector3(2, 2, 0);
                go.AddComponent<BoxCollider2D>().size = new Vector2(1, 4);
                Physics2D.SyncTransforms();
                var wall = pressure.AddComponent<ChubbyWhale.Chase.DeathWallController>();
                wall.Initialize(_gameConfig, _diffConfig, null, _player, _gameState);
                wall.ResetWall(0);
                wall.SetParked(true);
                float gap = wall.GapUnits;
                for (int i = 0; i < 100; i++)
                {
                    _player.StepPhysics(.02f);
                    wall.StepWall(.02f);
                }
                Assert.Less(_player.transform.position.x, 2);
                Assert.IsTrue(_player.Alive);
                Assert.AreEqual(gap, wall.GapUnits, .001f);
            }
            finally { Object.DestroyImmediate(pressure); Object.DestroyImmediate(go); }
        }

        [Test]
        public void Colliders_StandAndSlide_BracketingOverheadClearance()
        {
            var col = _playerGo.GetComponent<BoxCollider2D>();
            Assert.AreEqual(22f, _player.FootHalfWidthPx);
            Assert.That(col.size.x, Is.EqualTo(44f / 64f).Within(0.001f));
            Assert.That(col.size.y, Is.EqualTo(104f / 64f).Within(0.001f));
            Assert.Greater(col.size.y, _gameConfig.overheadClearance);

            _player.StepPhysics(1f / 60f, new PlayerInputFrame { slidePressed = true, slideHeld = true });
            Assert.IsTrue(_player.IsSliding);
            Assert.AreEqual(27.5f, _player.FootHalfWidthPx);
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

        [TestCase(false, -1)]
        [TestCase(false, 1)]
        [TestCase(true, -1)]
        [TestCase(true, 1)]
        public void BoardEdges_RequireFourPixelsOfFootContact(bool bridge, int side)
        {
            float half = bridge ? 98 : 80;
            bool Hit(float overhang, float foot)
            {
                float x = side * (half + overhang);
                return SpecialLayout.SweepBoard(bridge, foot, new Vector2(x, 6), new Vector2(x, -6),
                    0, 0, 0, 0, false, out _);
            }
            Assert.IsTrue(Hit(16, 22)); // Previously missed with 6 px still touching.
            Assert.IsTrue(Hit(18, 22));
            Assert.IsFalse(Hit(19, 22));
            Assert.IsFalse(Hit(22, 22));
            Assert.IsTrue(Hit(23.5f, 27.5f));
            Assert.IsFalse(Hit(24, 27.5f));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void BoardEdges_SweepChecksOverlapAtCrossingAndDoesNotGlueDepartingFeet(bool bridge)
        {
            float limit = bridge ? 116 : 98;
            bool Hit(float x0, float y0, float x1, float y1, bool riding = false)
                => SpecialLayout.SweepBoard(bridge, 22, new Vector2(x0, y0), new Vector2(x1, y1),
                    0, 0, 0, 0, riding, out _);
            Assert.IsTrue(Hit(limit - 9, 3, limit + 9, -9));
            Assert.IsFalse(Hit(limit - 9, 9, limit + 9, -3));
            Assert.IsTrue(Hit(-limit - 9, 9, -limit + 9, -3));
            Assert.IsFalse(Hit(-limit - 9, 3, -limit + 9, -9));
            Assert.IsFalse(Hit(limit - 2, 0, limit + 4, -1, true));
            Assert.IsFalse(Hit(0, -3, 5, 3));
            Assert.IsFalse(Hit(0, -1, 5, -8));
        }

        [TestCase(1)]
        [TestCase(-1)]
        public void BridgeEdges_TiltAndSinkUseFiniteDeck(int side)
        {
            float x = side * 114;
            Assert.IsTrue(SpecialLayout.SweepBoard(true, 22,
                new Vector2(x, 115), new Vector2(x, 98), 100, 96, 0, side * .1f, false, out float top));
            Assert.AreEqual(105.8f, top, .001f);
            Assert.IsTrue(SpecialLayout.SweepBoard(true, 22,
                new Vector2(x, top), new Vector2(x, top - 1), 96, 93, side * .1f, side * .08f, true, out top));
            Assert.AreEqual(100.84f, top, .001f);
        }

        [TestCase(696, true)]
        [TestCase(695, false)]
        [TestCase(1536, true)]
        [TestCase(1537, false)]
        public void Ship_EndPlanksRequireFourPixels(int x, bool hit)
        {
            Assert.AreEqual(hit, SpecialLayout.SweepDeck(new Vector2(x, 250), new Vector2(x, 200),
                22, false, out _));
        }

        [Test]
        public void Ship_SweepsEdgesAndFollowsPlankJoins()
        {
            Assert.IsTrue(SpecialLayout.SweepDeck(new Vector2(1528, 239), new Vector2(1546, 227), 22, false, out _));
            Assert.IsFalse(SpecialLayout.SweepDeck(new Vector2(1528, 249), new Vector2(1546, 235), 22, false, out _));
            float y = SpecialLayout.DeckTop(714);
            for (int x = 714; x < 1518; x += 12)
                Assert.IsTrue(SpecialLayout.SweepDeck(new Vector2(x, y), new Vector2(x + 12, y - 1),
                    22, true, out y), $"Lost support at {x}");
            Assert.IsTrue(SpecialLayout.SweepMast(new Vector2(1040, 0), new Vector2(1160, 0), 22, 104));
            Assert.IsFalse(SpecialLayout.SweepMast(new Vector2(1040, 0), new Vector2(1160, 0), 27.5f, 54));
        }

        [Test]
        public void Bubble_EllipseSweepsBothWaysAndRejectsEmptyCorners()
        {
            bool Touch(float x, float y, float endX, float endY, float scale = 1)
                => SpecialLayout.SweepBubble(new Vector2(x, y), new Vector2(endX, endY), 22, 104, scale, scale);
            Assert.IsTrue(Touch(698, 15, 698, 25));
            Assert.IsTrue(Touch(838, 25, 838, 15));
            Assert.IsFalse(Touch(704, 95, 705, 94));
            Assert.IsTrue(Touch(682, 45, 854, 47));
            Assert.IsFalse(Touch(768, 110, 768, 102));
            Assert.IsFalse(Touch(768, 97, 768, 97, .965f));
            Assert.IsTrue(Touch(768, 97, 768, 97, 1.035f));
        }

        [Test]
        public void SpecialPlatforms_RequireDescendingCrossing_AndAllowRisingThroughDeck()
        {
            bool Cross(float a, float b) => SpecialLayout.SweepDeck(
                new Vector2(1060, a), new Vector2(1070, b), 22, false, out _);
            Assert.IsFalse(Cross(181, 189));
            Assert.IsFalse(Cross(173, 160));
            Assert.IsTrue(Cross(191, 175));
            Assert.AreEqual(1.15f, SpecialLayout.SlideMultiplier(BiomeIds.Glacial, 1.06f));
            Assert.AreEqual(1.06f, SpecialLayout.SlideMultiplier(BiomeIds.Classic, 1.06f));
        }

        [Test]
        public void BubbleResetsAirJump_AfterItWasSpent()
        {
            const float dt = .02f;
            _player.StepPhysics(dt, new PlayerInputFrame { jumpPressed = true });
            _player.StepPhysics(dt, new PlayerInputFrame { jumpPressed = true });
            Assert.AreEqual(0, _player.AirJumpsRemaining);
            _player.Bounce();
            Assert.IsFalse(_player.IsOnFloor);
            Assert.AreEqual(1, _player.AirJumpsRemaining);
            Assert.AreEqual(_gameConfig.jumpVelocity * 1.18f, _player.Velocity.y, .001f);
            Assert.IsFalse(_player.IsDoubleJumpFlipping);
        }

        [Test]
        public void ShipMastHitDuringSlide_RestoresStandingBoxAfterStun()
        {
            _player.StepPhysics(.02f, new PlayerInputFrame { slidePressed = true, slideHeld = true });
            _player.TakeHit("low");
            for (int i=0; i<15; i++) _player.StepPhysics(.02f, default);
            Assert.AreEqual(PlayerState.Run, _player.State);
            Assert.AreEqual(_gameConfig.standHeight, _player.GetComponent<BoxCollider2D>().size.y, .001f);
        }
    }
}
