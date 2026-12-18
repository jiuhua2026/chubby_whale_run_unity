using System;
using System.Collections.Generic;
using ChubbyWhale.Config;
using ChubbyWhale.Services;
using UnityEngine;
using UnityEngine.Pool;

namespace ChubbyWhale.World
{
    /// <summary>
    /// Runtime terrain generator managing pooled TerrainChunks, biome transitions,
    /// and barrage safe mode.
    /// </summary>
    public sealed class TerrainGenerator : MonoBehaviour
    {
        [SerializeField] private GameConfigSO gameConfig;
        [SerializeField] private DifficultyConfigSO difficultyConfig;
        [SerializeField] private BiomeCatalogSO biomeCatalog;
        [SerializeField] private FxCatalogSO fxCatalog;

        [Header("Plant Pickup Sprites")]
        [SerializeField] private Sprite kelpSprite;
        [SerializeField] private Sprite noriSprite;
        [SerializeField] private Sprite seaweedSprite;
        [SerializeField] private Sprite starAlgaeSprite;

        private readonly List<TerrainChunk> _activeChunks = new List<TerrainChunk>(16);
        private ObjectPool<TerrainChunk> _chunkPool;
        private TerrainSequencePlanner _planner;
        private GameStateService _gameState;
        private AudioService _audio;

        public bool EnableSpecials { get; set; } = true;
        public SpecialKind Preview { get; set; }
        public float ActiveBaseY { get; private set; }
        public float BackdropY { get; private set; }
        private float _cooldown;
        private bool _inside;
        private float _missAt = float.PositiveInfinity;
        public bool ParkWall { get; private set; }
        private bool _lavaPursuit;

        // Keep the wave lock over the whole feature. Only yield the new wall to the timed lava.
        public bool ShouldPauseWall(bool surge) => ParkWall && (!surge || _lavaPursuit);

        public SpecialSegment SpecialAt(float x)
        {
            foreach (var chunk in _activeChunks)
                if (chunk.Special != null && x >= chunk.transform.position.x && x < chunk.WorldRightUnits)
                    return chunk.Special;
            return null;
        }

        public float BaseAt(float x)
        {
            foreach (var chunk in _activeChunks)
                if (x >= chunk.transform.position.x && x < chunk.WorldRightUnits)
                    return chunk.transform.position.y;
            return ActiveBaseY;
        }

        public bool BlocksWave(float x)
        {
            if (_cooldown > 0) return true;
            foreach (var chunk in _activeChunks)
                if (chunk.Special != null && chunk.Special.IsVolcano && x < chunk.WorldRightUnits) return true;
            return false;
        }

        public void StepEvents(Player.PlayerController player, float dt)
        {
            float x = player.transform.position.x;
            // Visual pre-blend starts 300px early. Only count an actual crossing for the save.
            if (x >= _missAt)
            {
                _missAt = float.PositiveInfinity;
                _gameState?.NotifyThermalVisit(false);
            }
            var area = SpecialAt(x);
            bool inVolcano = area != null && area.IsVolcano;
            if (_inside && !inVolcano) _cooldown = 2;
            else _cooldown = Mathf.Max(0, _cooldown - dt);
            _inside = inVolcano;
            ParkWall = inVolcano;
            _lavaPursuit = inVolcano && area.LocalX(x) >= SpecialLayout.LastStep && area.LocalX(x) < SpecialLayout.Summit;
            ActiveBaseY = BaseAt(x);
            if (ParkWall && area.LocalX(x) >= SpecialLayout.Summit)
                ActiveBaseY += SpecialLayout.Rise / 64f;
            BackdropY = ParkWall ? area.Reference(x) : ActiveBaseY;
            foreach (var ch in _activeChunks)
                if (ch.Special != null && ch.WorldRightUnits > x)
                    ch.Special.Step(player, dt);
        }

        public TerrainSequencePlanner Planner => _planner;
        public int ActiveChunkCount => _activeChunks.Count;
        public string CurrentGenBiomeId => _planner != null ? _planner.CurrentGenBiomeId : BiomeIds.Classic;
        public bool AllowBiomeSwitch { get; set; } = true;

        public void Initialize(
            GameConfigSO cfg,
            DifficultyConfigSO diffCfg,
            BiomeCatalogSO biomes,
            FxCatalogSO fx,
            GameStateService gameState,
            AudioService audio,
            int? seed = null)
        {
            gameConfig = cfg;
            difficultyConfig = diffCfg;
            biomeCatalog = biomes;
            fxCatalog = fx;
            _gameState = gameState;
            _audio = audio;

            EnsurePool();
            _planner = new TerrainSequencePlanner(gameConfig, difficultyConfig, seed);
        }

        public void SetPlantSprites(Sprite kelp, Sprite nori, Sprite seaweed, Sprite starAlgae)
        {
            kelpSprite = kelp;
            noriSprite = nori;
            seaweedSprite = seaweed;
            starAlgaeSprite = starAlgae;
        }

        public void ResetGenerator(bool flatOnly = false, bool sandboxMode = false, string biomeOverride = "", int? seed = null)
        {
            EnsurePool();
            if (_planner == null)
            {
                _planner = new TerrainSequencePlanner(gameConfig, difficultyConfig, seed);
            }
            else if (seed.HasValue)
            {
                _planner.SetSeed(seed.Value);
            }

            for (int i = _activeChunks.Count - 1; i >= 0; i--)
            {
                _chunkPool.Release(_activeChunks[i]);
            }
            _activeChunks.Clear();

            _cooldown = ActiveBaseY = BackdropY = 0;
            ParkWall = _inside = false;
            _missAt = float.PositiveInfinity;
            _planner.Preview = Preview;
            _planner.EnableSpecials = EnableSpecials && biomeCatalog != null && biomeCatalog.biomes.Count == 4;
            _planner.Misses = () => _gameState?.ThermalMisses ?? 0;
            _planner.FlatOnly = flatOnly;
            _planner.SandboxMode = sandboxMode;
            _planner.BiomeOverride = biomeOverride ?? string.Empty;
            AllowBiomeSwitch = true;

            List<PlannedTerrainChunk> initial = _planner.Reset();
            SpawnPlannedBatch(initial);
        }

        public void StepFor(float playerXUnits, float distanceUnits)
        {
            if (_planner == null) return;

            List<PlannedTerrainChunk> batch = _planner.StepGenerateAhead(playerXUnits, distanceUnits, AllowBiomeSwitch);
            SpawnPlannedBatch(batch);

            float limitX = playerXUnits - (gameConfig != null ? gameConfig.recycleBehind : (900f / 64f));
            while (_activeChunks.Count > 0 && _activeChunks[0].WorldRightUnits < limitX)
            {
                TerrainChunk recycled = _activeChunks[0];
                _activeChunks.RemoveAt(0);
                _chunkPool.Release(recycled);
            }
        }

        public bool TryPopReachedBiomeTransition(float playerXUnits, out BiomeTransitionEvent transition)
        {
            if (_planner != null && AllowBiomeSwitch)
            {
                if (!_planner.TryPopReachedBiomeTransition(playerXUnits, out transition)) return false;
                if (transition.thermalMiss) _missAt = transition.worldX;
                return true;
            }

            transition = default;
            return false;
        }

        public void EnterBarrageRunway(float playerXUnits)
        {
            if (_planner == null) return;

            float visRight = playerXUnits + (960f / GameConfigSO.PixelsPerUnit);
            float tile = gameConfig != null ? gameConfig.tileSizeUnits : 1f;
            while (_activeChunks.Count > 1 && (_activeChunks[_activeChunks.Count - 1].StartCol * tile) > visRight)
            {
                int lastIdx = _activeChunks.Count - 1;
                TerrainChunk removed = _activeChunks[lastIdx];
                // A placed feature has already consumed its biome quota. Never roll it back.
                if (removed.Special != null) break;
                _activeChunks.RemoveAt(lastIdx);
                _chunkPool.Release(removed);
            }

            if (_activeChunks.Count > 0)
            {
                TerrainChunk tail = _activeChunks[_activeChunks.Count - 1];
                _planner.EnterBarrageRunway(tail.StartCol, tail.Heights, tail.Hazards);
            }
        }

        public void ExitBarrageRunway()
        {
            _planner?.ExitBarrageRunway();
        }

        public int LevelAtWorldX(float worldXUnits) => LevelAtWorldX(worldXUnits, out _);

        public int LevelAtWorldX(float worldXUnits, out bool openGap)
        {
            openGap = false;
            float tile = gameConfig != null ? gameConfig.tileSizeUnits : 1f;
            int c = Mathf.FloorToInt(worldXUnits / tile);
            for (int i = 0; i < _activeChunks.Count; i++)
            {
                TerrainChunk ch = _activeChunks[i];
                int off = c - ch.StartCol;
                if (off >= 0 && off < ch.Heights.Length)
                {
                    int level = ch.Heights[off];
                    openGap = ch.Broken && ch.Special == null && level > 0;
                    return level;
                }
            }
            return TerrainSequencePlanner.LevelUnloaded;
        }

        public int HazardAtWorldX(float worldXUnits)
        {
            float tile = gameConfig != null ? gameConfig.tileSizeUnits : 1f;
            int c = Mathf.FloorToInt(worldXUnits / tile);
            for (int i = 0; i < _activeChunks.Count; i++)
            {
                TerrainChunk ch = _activeChunks[i];
                int off = c - ch.StartCol;
                if (off >= 0 && off < ch.Hazards.Length)
                {
                    return ch.Hazards[off];
                }
            }
            return TerrainPatterns.None;
        }

        private void Awake()
        {
            EnsurePool();
        }

        private void OnDestroy()
        {
            _chunkPool?.Dispose();
        }

        private void SpawnPlannedBatch(List<PlannedTerrainChunk> batch)
        {
            for (int i = 0; i < batch.Count; i++)
            {
                TerrainChunk chunk = _chunkPool.Get();
                chunk.Configure(batch[i], gameConfig, biomeCatalog, fxCatalog, _gameState, _audio, GetPlantSprite);
                _activeChunks.Add(chunk);
            }
        }

        private Sprite GetPlantSprite(string plantId)
        {
            return plantId switch
            {
                "nori" => noriSprite,
                "seaweed" => seaweedSprite,
                "star_algae" => starAlgaeSprite,
                _ => kelpSprite
            };
        }

        private void EnsurePool()
        {
            if (_chunkPool != null) return;

            _chunkPool = new ObjectPool<TerrainChunk>(
                createFunc: () =>
                {
                    var go = new GameObject("PooledTerrainChunk");
                    go.transform.SetParent(transform, false);
                    go.SetActive(false);
                    return go.AddComponent<TerrainChunk>();
                },
                actionOnGet: ch => ch.gameObject.SetActive(true),
                actionOnRelease: ch => ch.ReleaseToPool(),
                actionOnDestroy: ch =>
                {
                    if (ch == null) return;
                    if (Application.isPlaying) Destroy(ch.gameObject);
                    else DestroyImmediate(ch.gameObject);
                },
                collectionCheck: false,
                defaultCapacity: 8,
                maxSize: 24);
        }
    }
}
