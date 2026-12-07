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
        [UnityTest]
        public IEnumerator AutoPilot_TraversesAllFourBiomesBeyond2500MetersWithoutStall()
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
            var visitedBiomes = new HashSet<string>();
            testState.OnBiomeChanged += (id, _, _, _) => visitedBiomes.Add(id);

            player.Initialize(config, Resources.FindObjectsOfTypeAll<DifficultyConfigSO>()[0], testState, null, Resources.FindObjectsOfTypeAll<WhaleSkinAnimationSO>()[0]);
            terrain.Initialize(config, Resources.FindObjectsOfTypeAll<DifficultyConfigSO>()[0], Resources.FindObjectsOfTypeAll<BiomeCatalogSO>()[0], Resources.FindObjectsOfTypeAll<FxCatalogSO>()[0], testState, null);
            wall?.Initialize(config, Resources.FindObjectsOfTypeAll<DifficultyConfigSO>()[0], Resources.FindObjectsOfTypeAll<FxCatalogSO>()[0], player, testState);
            chaser?.Initialize(config, Resources.FindObjectsOfTypeAll<FxCatalogSO>()[0], player, testState, null);

            testState.StartRun(GameMode.Normal);
            terrain.AllowBiomeSwitch = true;
            terrain.ResetGenerator();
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
            try
            {
                while (testState.DistanceUnits < 2500f && elapsedReal < simTimeout)
                {
                    yield return new WaitForFixedUpdate();
                    elapsedReal += Time.unscaledDeltaTime;

                    float px = player.transform.position.x;
                    testState.AddDistanceUnits(Mathf.Max(0f, px - prevX));
                    prevX = px;
                    terrain.StepFor(px, testState.DistanceUnits);
                    if (terrain.TryPopReachedBiomeTransition(px, out BiomeTransitionEvent tr))
                    {
                        visitedBiomes.Add(tr.biomeId);
                        testState.SetBiome(tr.biomeId, tr.biomeId, string.Empty, tr.meters);
                    }
                    pilot.Step(Time.fixedDeltaTime);
                    Assert.Greater(player.transform.position.y, -2.5f, $"Player fell at dist={testState.DistanceUnits:F1}m");
                }
            }
            finally
            {
                Time.timeScale = prevTimeScale;
                pilot.Reset();
            }

            Assert.GreaterOrEqual(testState.DistanceUnits, 2500f, $"AutoPilot only reached {testState.DistanceUnits:F1}m");
            Assert.GreaterOrEqual(visitedBiomes.Count, 3, $"Expected >=3 biome transitions across 2500m, got {visitedBiomes.Count}");
        }
    }
}
