using System.Collections;
using System.Collections.Generic;
using ChubbyWhale.Chase;
using ChubbyWhale.Config;
using ChubbyWhale.Core;
using ChubbyWhale.Player;
using ChubbyWhale.Services;
using ChubbyWhale.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ChubbyWhale.PlayModeTests
{
    public sealed class AutoPilotEnduranceTests
    {
        private static readonly int[] EnduranceSeeds = { 17, 997, 2026 };

        [UnityTest]
        public IEnumerator PooledSpecials_CanBeTraversedAtMinimumAndMaximumSpeed()
        {
            yield return SceneManager.LoadSceneAsync("Main", LoadSceneMode.Single);
            var flow = Object.FindObjectOfType<GameFlowController>();
            if (flow != null) Object.DestroyImmediate(flow.gameObject);
            foreach (Canvas canvas in Object.FindObjectsOfType<Canvas>()) canvas.gameObject.SetActive(false);
            var player = Object.FindObjectOfType<PlayerController>();
            var terrain = Object.FindObjectOfType<TerrainGenerator>();
            var cfg = Resources.FindObjectsOfTypeAll<GameConfigSO>()[0];
            var diff = Resources.FindObjectsOfTypeAll<DifficultyConfigSO>()[0];
            var catalog = Resources.FindObjectsOfTypeAll<BiomeCatalogSO>()[0];
            var state = new GameStateService(cfg);
            player.Initialize(cfg, diff, state, null, Resources.FindObjectsOfTypeAll<WhaleSkinAnimationSO>()[0]);
            terrain.Initialize(cfg, diff, catalog, null, state, null);
            var pilot = new AutoPilotAgent();
            pilot.Initialize(player, terrain, cfg, state);
            pilot.Enabled = true;
            float oldSpeed = Time.timeScale;
            try
            {
                Time.timeScale = 5;
                foreach (int speed in new[] { 470, 655 })
                foreach (string id in BiomeIds.All)
                {
                    pilot.Reset();
                    state.StartRun(GameMode.Practice);
                    state.SpeedOverrideUnits = speed / 64f;
                    state.SetBiome(id, "", "", 0, true);
                    player.ResetPlayer(new Vector2(5, 0));
                    terrain.Preview = SpecialLayout.Kind(id);
                    terrain.ResetGenerator(biomeOverride: id);
                    Physics2D.SyncTransforms();
                    int exit = 24 + SpecialLayout.Columns(terrain.Preview);
                    Assert.AreEqual(terrain.Preview, terrain.SpecialAt(24).Kind);
                    Assert.AreEqual(id == BiomeIds.Thermal, terrain.BlocksWave(5), id);
                    bool popped = false;
                    var feature = terrain.SpecialAt(24);
                    int steps = 0;
                    float peak = 0;
                    while (player.transform.position.x < exit + 1 && steps++ < 950)
                    {
                        terrain.StepFor(player.transform.position.x, player.transform.position.x);
                        terrain.StepEvents(player, Time.fixedDeltaTime);
                        pilot.Step(Time.fixedDeltaTime);
                        yield return new WaitForFixedUpdate();
                        if (id == BiomeIds.Bioluminescent && !feature.BubbleReady) popped = true;
                        peak = Mathf.Max(peak, player.transform.position.y * 64);
                        Assert.IsTrue(player.Alive, $"{id} {speed} {state.DeathReason}");
                        Assert.Greater(player.transform.position.y, terrain.ActiveBaseY - 150f/64, id);
                    }
                    Assert.Less(steps, 950, id);
                    Assert.AreEqual(0, player.HitSerial, id);
                    Assert.AreEqual(id == BiomeIds.Thermal, terrain.BlocksWave(player.transform.position.x), id);
                    if (id == BiomeIds.Bioluminescent)
                    {
                        Assert.IsTrue(popped, "The route must actually touch the bubble");
                        Assert.Greater(peak, 230);
                    }
                    if (id == BiomeIds.Thermal)
                    {
                        Assert.AreEqual(SpecialLayout.Rise/64f, terrain.ActiveBaseY);
                        Assert.IsFalse(terrain.ParkWall);
                    }
                }
            }
            finally
            {
                pilot.Reset();
                Time.timeScale = oldSpeed;
            }
        }

        [UnityTest]
        public IEnumerator AutoPilot_TraversesAllFourBiomesBeyond2500MetersWithoutStall(
            [ValueSource(nameof(EnduranceSeeds))] int seed)
        {
            AsyncOperation loadOp = SceneManager.LoadSceneAsync("Main", LoadSceneMode.Single);
            while (!loadOp.isDone) yield return null;

            GameFlowController flow = Object.FindObjectOfType<GameFlowController>();
            if (flow != null) Object.DestroyImmediate(flow.gameObject);
            foreach (Canvas c in Object.FindObjectsOfType<Canvas>()) c.gameObject.SetActive(false);

            GameConfigSO config = Resources.FindObjectsOfTypeAll<GameConfigSO>().Length > 0
                ? Resources.FindObjectsOfTypeAll<GameConfigSO>()[0]
                : null;
            Assert.IsNotNull(config, "GameConfigSO should be loaded with Main scene.");

            PlayerController player = Object.FindObjectOfType<PlayerController>();
            TerrainGenerator terrain = Object.FindObjectOfType<TerrainGenerator>();
            ChaseDirector director = Object.FindObjectOfType<ChaseDirector>();
            ChaserController chaser = Object.FindObjectOfType<ChaserController>();
            DeathWallController wall = Object.FindObjectOfType<DeathWallController>();
            Assert.IsNotNull(player);
            Assert.IsNotNull(terrain);

            var testState = new GameStateService(config);

            player.Initialize(config, Resources.FindObjectsOfTypeAll<DifficultyConfigSO>()[0], testState, null, Resources.FindObjectsOfTypeAll<WhaleSkinAnimationSO>()[0]);
            terrain.Initialize(config, Resources.FindObjectsOfTypeAll<DifficultyConfigSO>()[0], Resources.FindObjectsOfTypeAll<BiomeCatalogSO>()[0], Resources.FindObjectsOfTypeAll<FxCatalogSO>()[0], testState, null);
            wall?.Initialize(config, Resources.FindObjectsOfTypeAll<DifficultyConfigSO>()[0], Resources.FindObjectsOfTypeAll<FxCatalogSO>()[0], player, testState);
            chaser?.Initialize(config, Resources.FindObjectsOfTypeAll<FxCatalogSO>()[0], player, testState, null);

            testState.StartRun(GameMode.Normal);
            var visitedBiomes = new HashSet<string> { testState.CurrentBiomeId };
            terrain.AllowBiomeSwitch = true;
            terrain.ResetGenerator(seed: seed);
            player.ResetPlayer(new Vector2(5f, 0f));
            wall?.DisableWall();
            chaser?.SnapHidden();

            var pilot = new AutoPilotAgent();
            pilot.Initialize(player, terrain, config, testState, director, chaser);
            pilot.Enabled = true;

            float prevX = player.transform.position.x;
            float prevTimeScale = Time.timeScale;
            Time.timeScale = 10f;

            float simTimeout = 30f;
            float elapsedReal = 0f;
            Vector2? lastJumpRequest = null;
            float previousBaseY = terrain.ActiveBaseY;
            try
            {
                while (testState.DistanceUnits < 2500f && elapsedReal < simTimeout)
                {
                    yield return new WaitForFixedUpdate();
                    elapsedReal += Time.unscaledDeltaTime;

                    float px = player.transform.position.x;
                    testState.AddDistanceUnits(Mathf.Max(0f, px - prevX));
                    prevX = px;
                    terrain.StepEvents(player, Time.fixedDeltaTime);
                    float fallLimit = terrain.ActiveBaseY - 150f / 64f;
                    if (!player.Alive || !(player.transform.position.y > fallLimit))
                    {
                        string reason = player.Alive ? "Player fell below the threshold" : $"Player died ({testState.DeathReason})";
                        Assert.Fail($"{reason}. Fall limit y={fallLimit:F3}. " +
                            DescribeRun(seed, testState, terrain, player, pilot, previousBaseY, lastJumpRequest));
                    }
                    previousBaseY = terrain.ActiveBaseY;

                    terrain.StepFor(px, testState.DistanceUnits);
                    if (terrain.TryPopReachedBiomeTransition(px, out BiomeTransitionEvent tr))
                    {
                        visitedBiomes.Add(tr.biomeId);
                        testState.SetBiome(tr.biomeId, tr.biomeId, string.Empty, tr.meters);
                    }
                    int jumpRequests = pilot.Jumps;
                    pilot.Step(Time.fixedDeltaTime);
                    if (pilot.Jumps > jumpRequests)
                        lastJumpRequest = player.transform.position;
                }

                if (testState.DistanceUnits < 2500f)
                    Assert.Fail("AutoPilot timed out. " +
                        DescribeRun(seed, testState, terrain, player, pilot, previousBaseY, lastJumpRequest));
                CollectionAssert.AreEquivalent(BiomeIds.All, visitedBiomes,
                    $"Seed {seed} reached {testState.DistanceUnits:F1}m with biomes [{string.Join(", ", visitedBiomes)}].");
            }
            finally
            {
                Time.timeScale = prevTimeScale;
                pilot.Reset();
            }
        }

        private static string DescribeRun(int seed, GameStateService state, TerrainGenerator terrain,
            PlayerController player, AutoPilotAgent pilot, float previousBaseY, Vector2? lastJumpRequest)
        {
            Vector2 position = player.transform.position;
            string chunkName = "none";
            foreach (var chunk in terrain.GetComponentsInChildren<TerrainChunk>())
            {
                if (position.x < chunk.transform.position.x || position.x >= chunk.WorldRightUnits) continue;
                chunkName = $"{chunk.name} ({chunk.BiomeId})";
                break;
            }

            var special = terrain.SpecialAt(position.x);
            string feature = special == null ? "none" : $"{special.Kind} at local x={special.LocalX(position.x):F1}px";
            string jump = lastJumpRequest?.ToString("F3") ?? "none";
            return $"seed={seed}, dist={state.DistanceUnits:F1}m, biome={state.CurrentBiomeId}, chunk={chunkName}, special={feature}\n" +
                $"position={position.ToString("F3")}, velocity={player.Velocity.ToString("F3")}, speed={player.SpeedUnits:F3}, " +
                $"baseY={terrain.ActiveBaseY:F3} (previous valid tick={previousBaseY:F3}), grounded={player.IsOnFloor}, " +
                $"airJumps={player.AirJumpsRemaining}, hits={player.HitSerial}, jumpRequests={pilot.Jumps}, lastJumpRequest={jump}";
        }
    }
}
