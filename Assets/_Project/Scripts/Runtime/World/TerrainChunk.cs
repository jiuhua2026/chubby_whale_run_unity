using System;
using System.Collections.Generic;
using ChubbyWhale.Config;
using ChubbyWhale.FX;
using ChubbyWhale.Services;
using UnityEngine;

namespace ChubbyWhale.World
{
    /// <summary>
    /// Pooled terrain chunk building solid ground colliders, hazard triggers, near-miss gates,
    /// plant pickups, and 4-pass biome-aware visuals (world-aligned fill, tops, clipped cliffs/corners,
    /// 36px cross-biome seam feather, and chasm/earth abyss gradients).
    /// </summary>
    public sealed class TerrainChunk : MonoBehaviour
    {
        private const float SurfaceOffsetY = 14f / GameConfigSO.PixelsPerUnit;
        private const float FillInset = 6f / GameConfigSO.PixelsPerUnit;
        private const float WallRCliffX = 28f / GameConfigSO.PixelsPerUnit;
        private const float WallLCliffX = 8f / GameConfigSO.PixelsPerUnit;
        private const float CornerOutRCliffX = 32f / GameConfigSO.PixelsPerUnit;
        private const float CornerOutLCliffX = 8f / GameConfigSO.PixelsPerUnit;
        private static readonly Vector2 CornerInRAnchor = new Vector2(8f / 64f, 22f / 64f);
        private static readonly Vector2 CornerInLAnchor = new Vector2(28f / 64f, 22f / 64f);
        private const float ChasmLipRCliffX = 46f / GameConfigSO.PixelsPerUnit;
        private const float ChasmLipLCliffX = 30f / GameConfigSO.PixelsPerUnit;
        private const float VisualGroundBottom = -520f / GameConfigSO.PixelsPerUnit;
        private const float ChasmGradHeight = 195f / GameConfigSO.PixelsPerUnit;
        private const float EarthShadeStart = 70f / GameConfigSO.PixelsPerUnit;
        private const float EarthShadeHeight = 250f / GameConfigSO.PixelsPerUnit;
        private const float GroundThickUnits = 900f / GameConfigSO.PixelsPerUnit;
        private const float LowHazardHeightUnits = 64f / GameConfigSO.PixelsPerUnit;
        private const float LowVisualScale = 1.0f;
        private const float TallLowHazardHeightUnits = 122f / GameConfigSO.PixelsPerUnit;
        private const float TallLowVisualScale = 1.20f;
        private const float TallLowShipribScale = 1.12f;
        private const float TallLowLanternScale = 1.22f;
        private const float OverheadClearanceUnits = 66f / GameConfigSO.PixelsPerUnit;
        private const float OverheadThickUnits = 240f / GameConfigSO.PixelsPerUnit;
        private const float OverheadMinTopWorldY = 20f;
        private const float OverheadMinSpanUnits = 14f;

        private static readonly Dictionary<int, Material> SharedSpriteMats = new Dictionary<int, Material>();
        private static Material SharedVertexColorMat;

        private struct GroundRun
        {
            public int c0;
            public int c1;
            public float rx;
            public float rw;
            public float fillX;
            public float fillW;
            public float topY;
        }

        private readonly List<BoxCollider2D> _groundColliders = new List<BoxCollider2D>(8);
        private readonly List<TerrainHazardTrigger> _hazardTriggers = new List<TerrainHazardTrigger>(8);
        private readonly List<NearMissGate> _nearMissGates = new List<NearMissGate>(4);
        private readonly List<PlantPickup> _plantPickups = new List<PlantPickup>(4);
        private readonly List<SpriteRenderer> _spriteRenderers = new List<SpriteRenderer>(64);
        private readonly Dictionary<int, SpriteRenderer> _lowHazardRenderers = new Dictionary<int, SpriteRenderer>(8);
        private readonly HashSet<int> _brokenCols = new HashSet<int>();

        private readonly List<Vector3> _verts = new List<Vector3>(256);
        private readonly List<Vector2> _uvs = new List<Vector2>(256);
        private readonly List<Color> _cols = new List<Color>(256);
        private readonly List<int> _tris = new List<int>(384);

        private MeshFilter _fillMf;
        private MeshRenderer _fillMr;
        private Mesh _fillMesh;

        private MeshFilter _chasmMf;
        private MeshRenderer _chasmMr;
        private Mesh _chasmMesh;

        private MeshFilter _earthMf;
        private MeshRenderer _earthMr;
        private Mesh _earthMesh;

        private readonly List<MeshFilter> _trimMfs = new List<MeshFilter>(4);
        private readonly List<MeshRenderer> _trimMrs = new List<MeshRenderer>(4);
        private readonly List<Mesh> _trimMeshes = new List<Mesh>(4);

        private GameConfigSO _gameConfig;
        private BiomeCatalogSO _biomeCatalog;
        private FxCatalogSO _fxCatalog;
        private GameStateService _gameState;
        private AudioService _audio;

        private int _activeGroundCols;
        private int _activeHazards;
        private int _activeGates;
        private int _activePlants;
        private int _activeSprites;
        private int _activeTrims;

        public SpecialSegment Special { get; private set; }
        private SpecialSegment _cachedSpecial;
        public int StartCol { get; private set; }
        public int[] Heights { get; private set; } = System.Array.Empty<int>();
        public int[] Hazards { get; private set; } = System.Array.Empty<int>();
        public bool Broken { get; private set; }
        public string BiomeId { get; private set; } = BiomeIds.Classic;
        public float WorldRightUnits => transform.position.x + Heights.Length * (_gameConfig != null ? _gameConfig.tileSizeUnits : 1f);

        public void Configure(
            PlannedTerrainChunk plan,
            GameConfigSO gameConfig,
            BiomeCatalogSO biomeCatalog,
            FxCatalogSO fxCatalog,
            GameStateService gameState,
            AudioService audio,
            Func<string, Sprite> plantSpriteLookup)
        {
            _gameConfig = gameConfig;
            _biomeCatalog = biomeCatalog;
            _fxCatalog = fxCatalog;
            _gameState = gameState;
            _audio = audio;

            EnsureCoreMeshes();
            ResetPoolables();

            StartCol = plan.StartCol;
            Heights = plan.Heights;
            Hazards = plan.Hazards;
            Broken = plan.Broken;
            BiomeId = BiomeIds.ResolveId(plan.BiomeId);
            string prevBiomeId = string.IsNullOrEmpty(plan.PrevBiomeId) ? string.Empty : BiomeIds.ResolveId(plan.PrevBiomeId);

            float tile = _gameConfig != null ? _gameConfig.tileSizeUnits : 1f;
            transform.position = new Vector3(StartCol * tile, plan.BaseY, 0f);
            gameObject.name = $"Chunk_{StartCol}_{plan.Name}";

            if (plan.Feature != SpecialKind.None)
            {
                Special = _cachedSpecial ??= new SpecialSegment(this);
                Special.Configure(plan.Feature, biomeCatalog.GetBiome(BiomeId), gameState, audio);
                if (plan.Feature == SpecialKind.Volcano)
                {
                    _fillMesh.Clear();
                    _earthMesh.Clear();
                    _chasmMesh.Clear();
                    return;
                }
                if (plan.Feature == SpecialKind.Ice)
                {
                    Broken = true;
                    for (int i = SpecialLayout.IceStart / 64; i < SpecialLayout.IceEnd / 64; i++) Heights[i] = 1;
                }
                if (plan.Feature == SpecialKind.Bubble)
                    for (int i = SpecialLayout.Ledge / 64; i < 24; i++) Heights[i] = -3;
            }
            BuildCollidersAndGates(tile);
            SpawnPlants(plan.PlantSpawns, tile, plantSpriteLookup);
            BuildVisuals(tile, prevBiomeId);
            gameObject.SetActive(true);
        }

        public void ReleaseToPool()
        {
            ResetPoolables();
            gameObject.SetActive(false);
        }

        public float SurfaceYOf(int localCol)
        {
            float tile = _gameConfig != null ? _gameConfig.tileSizeUnits : 1f;
            return -Heights[localCol] * tile;
        }

        private void OnDestroy()
        {
            void ReleaseMesh(Mesh mesh)
            {
                if (mesh == null) return;
                if (Application.isPlaying) Destroy(mesh);
                else DestroyImmediate(mesh);
            }
            _cachedSpecial?.Dispose();
            ReleaseMesh(_fillMesh);
            ReleaseMesh(_chasmMesh);
            ReleaseMesh(_earthMesh);
            for (int i = 0; i < _trimMeshes.Count; i++)
            {
                ReleaseMesh(_trimMeshes[i]);
            }
        }

        private void ResetPoolables()
        {
            Special = null;
            _brokenCols.Clear();
            _lowHazardRenderers.Clear();

            for (int i = 0; i < _activeGroundCols; i++) _groundColliders[i].enabled = false;
            for (int i = 0; i < _activeHazards; i++) _hazardTriggers[i].gameObject.SetActive(false);
            for (int i = 0; i < _activeGates; i++) _nearMissGates[i].gameObject.SetActive(false);
            for (int i = 0; i < _activePlants; i++) _plantPickups[i].gameObject.SetActive(false);
            for (int i = 0; i < _activeSprites; i++) _spriteRenderers[i].gameObject.SetActive(false);
            for (int i = 0; i < _activeTrims; i++) _trimMrs[i].gameObject.SetActive(false);

            _activeGroundCols = 0;
            _activeHazards = 0;
            _activeGates = 0;
            _activePlants = 0;
            _activeSprites = 0;
            _activeTrims = 0;
        }

        private void BuildCollidersAndGates(float tile)
        {
            int n = Heights.Length;
            int i = 0;
            while (i < n)
            {
                int j = i;
                while (j + 1 < n && Heights[j + 1] == Heights[i]) j++;
                if (Heights[i] <= 0 || !Broken)
                {
                    AddGroundCollider(i, j, Heights[i], tile);
                }
                i = j + 1;
            }

            int i2 = 0;
            while (i2 < Hazards.Length)
            {
                int kind = Hazards[i2];
                if (kind != TerrainPatterns.Low && kind != TerrainPatterns.TallLow && kind != TerrainPatterns.Overhead)
                {
                    i2++;
                    continue;
                }

                int c0 = i2;
                while (i2 + 1 < Hazards.Length && Hazards[i2 + 1] == kind) i2++;
                int c1 = i2;
                i2++;

                for (int c = c0; c <= c1; c++)
                {
                    float surfY = SurfaceYOf(c);
                    if (kind == TerrainPatterns.Low)
                    {
                        AddHazardTrigger(c, "low", new Vector2((c + 0.5f) * tile, surfY + LowHazardHeightUnits * 0.5f), new Vector2(tile, LowHazardHeightUnits));
                    }
                    else if (kind == TerrainPatterns.TallLow)
                    {
                        AddHazardTrigger(c, "low", new Vector2((c + 0.5f) * tile, surfY + TallLowHazardHeightUnits * 0.5f), new Vector2(tile * 0.98f, TallLowHazardHeightUnits));
                    }
                    else
                    {
                        float botY = surfY + OverheadClearanceUnits;
                        AddHazardTrigger(c, "over", new Vector2((c + 0.5f) * tile, botY + OverheadThickUnits * 0.5f), new Vector2(tile, OverheadThickUnits));
                    }
                }

                AddNearMissGate(c0, c1, kind, tile);
            }
        }

        private void AddGroundCollider(int c0, int c1, int level, float tile)
        {
            BoxCollider2D col;
            if (_activeGroundCols < _groundColliders.Count)
            {
                col = _groundColliders[_activeGroundCols];
            }
            else
            {
                var go = new GameObject($"GroundCol_{_groundColliders.Count}");
                go.layer = 0; // Default ground layer
                go.transform.SetParent(transform, false);
                col = go.AddComponent<BoxCollider2D>();
                _groundColliders.Add(col);
            }

            _activeGroundCols++;
            float w = (c1 - c0 + 1) * tile;
            float topY = -level * tile;
            col.enabled = true;
            col.isTrigger = false;
            col.size = new Vector2(w, GroundThickUnits);
            col.offset = Vector2.zero;
            col.transform.localPosition = new Vector3(c0 * tile + w * 0.5f, topY - GroundThickUnits * 0.5f, 0f);
        }

        private void AddHazardTrigger(int colIndex, string kind, Vector2 localCenter, Vector2 size)
        {
            TerrainHazardTrigger trg;
            if (_activeHazards < _hazardTriggers.Count)
            {
                trg = _hazardTriggers[_activeHazards];
            }
            else
            {
                var go = new GameObject($"HazardTrigger_{_hazardTriggers.Count}");
                go.transform.SetParent(transform, false);
                trg = go.AddComponent<TerrainHazardTrigger>();
                _hazardTriggers.Add(trg);
            }

            _activeHazards++;
            trg.gameObject.SetActive(true);
            trg.Configure(colIndex, kind, localCenter, size, OnHazardBroken);
        }

        private void AddNearMissGate(int c0, int c1, int kind, float tile)
        {
            NearMissGate gate;
            if (_activeGates < _nearMissGates.Count)
            {
                gate = _nearMissGates[_activeGates];
            }
            else
            {
                var go = new GameObject($"NearMissGate_{_nearMissGates.Count}");
                go.transform.SetParent(transform, false);
                gate = go.AddComponent<NearMissGate>();
                _nearMissGates.Add(gate);
            }

            _activeGates++;
            gate.gameObject.SetActive(true);

            Vector3 worldPos = transform.position;
            float leftW = worldPos.x + c0 * tile;
            float rightW = worldPos.x + (c1 + 1) * tile;
            float surfW = worldPos.y + SurfaceYOf(c0);
            float hTop = kind == TerrainPatterns.TallLow ? TallLowHazardHeightUnits : LowHazardHeightUnits;
            float judgeTopW = surfW + hTop;
            gate.Configure(_gameConfig, kind, judgeTopW, leftW, rightW, surfW, worldPos);
        }

        private void OnHazardBroken(int colIndex)
        {
            if (!_brokenCols.Add(colIndex)) return;

            if (_lowHazardRenderers.TryGetValue(colIndex, out SpriteRenderer sr) && sr != null)
            {
                sr.gameObject.SetActive(false);
            }

            if (_gameState != null)
            {
                _gameState.RunObstaclesBroken++;
                _gameState.AddBonusScore(35);
            }

            _audio?.PlaySfx("hit", -3.0f, 1.35f);

            if (_fxCatalog != null)
            {
                float tile = _gameConfig != null ? _gameConfig.tileSizeUnits : 1f;
                var fxGo = new GameObject("HazardBreakFx");
                fxGo.transform.position = transform.position + new Vector3((colIndex + 0.5f) * tile, SurfaceYOf(colIndex) + (16f / 64f), 0f);
                fxGo.transform.localScale = new Vector3(0.78f, 0.78f, 1f);
                var player = fxGo.AddComponent<PixelFxPlayer>();
                player.Renderer.color = new Color(0.95f, 0.98f, 1.0f, 0.96f);
                if (!player.Play(_fxCatalog, "action/obstacle_break", oneShot: true, speedScale: 1.65f, normalizedPhase: 0f, autoDestroy: true, sortingLayer: "VFXForeground", sortingOrder: 4))
                {
                    Destroy(fxGo);
                }
            }
        }

        private void SpawnPlants(List<PlantSpawnPlan> plans, float tile, Func<string, Sprite> plantSpriteLookup)
        {
            if (plans == null || plans.Count == 0 || plantSpriteLookup == null) return;
            if (_gameState != null && _gameState.IsSandbox) return;

            for (int i = 0; i < plans.Count; i++)
            {
                PlantSpawnPlan sp = plans[i];
                if (sp.col < 0 || sp.col >= Heights.Length || string.IsNullOrEmpty(sp.plantId)) continue;

                PlantPickup pickup;
                if (_activePlants < _plantPickups.Count)
                {
                    pickup = _plantPickups[_activePlants];
                }
                else
                {
                    var go = new GameObject($"PlantPickup_{_plantPickups.Count}");
                    go.transform.SetParent(transform, false);
                    pickup = go.AddComponent<PlantPickup>();
                    _plantPickups.Add(pickup);
                }

                _activePlants++;
                float wy = SurfaceYOf(sp.col) + (24f / GameConfigSO.PixelsPerUnit);
                float phase = ((StartCol + sp.col) % 11) * 0.5f;
                pickup.Configure(sp.plantId, plantSpriteLookup(sp.plantId), new Vector3((sp.col + 0.5f) * tile, wy, 0f), phase, _gameState, _audio, _fxCatalog);
            }
        }

        private void BuildVisuals(float tile, string prevBiomeId)
        {
            BiomeConfigSO biome = _biomeCatalog != null ? _biomeCatalog.GetBiome(BiomeId) : null;
            if (biome == null) return;

            bool skipPits = Broken;
            var runs = CollectRuns(tile, skipPits);

            BuildFillMesh(runs, tile, biome);
            BuildChasmMesh(tile, biome);
            BuildEarthShadeMesh(runs, biome);
            BuildTopSprites(skipPits, tile, biome);
            BuildCliffsAndCorners(runs, tile, biome);
            BuildBiomeSeamFeather(tile, biome, prevBiomeId, skipPits);
            BuildHazardSprites(tile, biome);
        }

        private List<GroundRun> CollectRuns(float tile, bool skipPits)
        {
            var runs = new List<GroundRun>(8);
            int c = 0;
            int n = Heights.Length;
            while (c < n)
            {
                if (skipPits && Heights[c] > 0)
                {
                    c++;
                    continue;
                }

                int c0 = c;
                while (c + 1 < n && Heights[c + 1] == Heights[c]) c++;
                int c1 = c;
                c++;

                float rx = c0 * tile;
                float rw = (c1 - c0 + 1) * tile;
                if (StartCol == 0 && c0 == 0)
                {
                    float pad = tile * 4f;
                    rx -= pad;
                    rw += pad;
                }

                float topY = SurfaceYOf(c0);
                float fillX = rx;
                float fillW = rw;
                if (c0 > 0 && Heights[c0 - 1] > Heights[c0])
                {
                    fillX += FillInset;
                    fillW -= FillInset;
                }
                if (c1 + 1 < n && Heights[c1 + 1] > Heights[c1])
                {
                    fillW -= FillInset;
                }

                runs.Add(new GroundRun
                {
                    c0 = c0,
                    c1 = c1,
                    rx = rx,
                    rw = rw,
                    fillX = fillX,
                    fillW = fillW,
                    topY = topY
                });
            }
            return runs;
        }

        private void BuildFillMesh(List<GroundRun> runs, float tile, BiomeConfigSO biome)
        {
            Sprite fillSprite = biome.fill;
            if (fillSprite == null || fillSprite.texture == null)
            {
                _fillMesh.Clear();
                return;
            }

            Texture2D fillTex = fillSprite.texture;
            _fillMr.sharedMaterial = GetSharedSpriteMaterial(fillTex);
            Color tint = biome.EffectiveFillTint;

            ClearMeshBuffers();
            float fw = fillTex.width / GameConfigSO.PixelsPerUnit;
            float fh = fillTex.height / GameConfigSO.PixelsPerUnit;
            float chunkX = transform.position.x;

            for (int rIdx = 0; rIdx < runs.Count; rIdx++)
            {
                GroundRun r = runs[rIdx];
                float ryTop = r.topY - FillInset;
                bool leftExp = r.c0 > 0 && Heights[r.c0 - 1] > Heights[r.c0];
                bool rightExp = r.c1 + 1 < Heights.Length && Heights[r.c1 + 1] > Heights[r.c1];
                bool leftChasm = Broken && r.c0 > 0 && Heights[r.c0 - 1] > 0;
                bool rightChasm = Broken && r.c1 + 1 < Heights.Length && Heights[r.c1 + 1] > 0;

                if (leftChasm || rightChasm || (!leftExp && !rightExp))
                {
                    AddWorldTiledFillQuads(r.fillX, VisualGroundBottom, r.fillW, ryTop - VisualGroundBottom, chunkX, fw, fh, tint);
                    continue;
                }

                float yL = leftChasm ? VisualGroundBottom : (leftExp ? SurfaceYOf(r.c0 - 1) - FillInset : ryTop);
                float yR = rightChasm ? VisualGroundBottom : (rightExp ? SurfaceYOf(r.c1 + 1) - FillInset : ryTop);
                yL = Mathf.Clamp(yL, VisualGroundBottom, ryTop);
                yR = Mathf.Clamp(yR, VisualGroundBottom, ryTop);

                var cuts = new List<float>(4) { VisualGroundBottom, ryTop };
                if (yL > VisualGroundBottom && yL < ryTop) cuts.Add(yL);
                if (yR > VisualGroundBottom && yR < ryTop && !Mathf.Approximately(yR, yL)) cuts.Add(yR);
                cuts.Sort();

                for (int ci = 0; ci < cuts.Count - 1; ci++)
                {
                    float syBot = cuts[ci];
                    float syTop = cuts[ci + 1];
                    if (syTop <= syBot + 0.001f) continue;

                    float sx = r.rx;
                    float sw = r.rw;
                    if (leftExp && syBot >= yL - 0.01f)
                    {
                        sx += FillInset;
                        sw -= FillInset;
                    }
                    if (rightExp && syBot >= yR - 0.01f)
                    {
                        sw -= FillInset;
                    }

                    AddWorldTiledFillQuads(sx, syBot, sw, syTop - syBot, chunkX, fw, fh, tint);
                }
            }

            CommitBuffersToMesh(_fillMesh);
        }

        private void AddWorldTiledFillQuads(float lx, float lyBot, float lw, float lh, float chunkWorldX, float fw, float fh, Color col)
        {
            if (lw <= 0.001f || lh <= 0.001f) return;

            float curY = 0f;
            while (curY < lh - 0.0005f)
            {
                float worldYBot = lyBot + curY;
                float ty = PositiveMod(worldYBot, fh);
                if (ty >= fh - 0.001f) ty = 0f;
                float stepH = Mathf.Min(lh - curY, fh - ty);
                if (stepH <= 0.0005f) break;

                float v0 = ty / fh;
                float v1 = (ty + stepH) / fh;

                float curX = 0f;
                while (curX < lw - 0.0005f)
                {
                    float worldX = chunkWorldX + lx + curX;
                    float tx = PositiveMod(worldX, fw);
                    if (tx >= fw - 0.001f) tx = 0f;
                    float stepW = Mathf.Min(lw - curX, fw - tx);
                    if (stepW <= 0.0005f) break;

                    float u0 = tx / fw;
                    float u1 = (tx + stepW) / fw;
                    AddQuad(lx + curX, lyBot + curY, lx + curX + stepW, lyBot + curY + stepH, u0, v0, u1, v1, col, col);
                    curX += stepW;
                }

                curY += stepH;
            }
        }

        private void BuildChasmMesh(float tile, BiomeConfigSO biome)
        {
            if (!Broken)
            {
                _chasmMesh.Clear();
                return;
            }

            _chasmMr.sharedMaterial = GetSharedVertexColorMaterial();
            ClearMeshBuffers();
            Color ab = biome.abyssColor;

            int c = 0;
            int n = Heights.Length;
            while (c < n)
            {
                if (Heights[c] <= 0)
                {
                    c++;
                    continue;
                }
                int c0 = c;
                while (c + 1 < n && Heights[c + 1] > 0) c++;
                int c1 = c;
                c++;

                int lv = 0;
                bool hasL = c0 > 0 && Heights[c0 - 1] <= 0;
                bool hasR = c1 + 1 < n && Heights[c1 + 1] <= 0;
                // Start abyss fog from the lower of the two adjacent ledges so it never hangs as a vertical dark edge in open air
                if (hasL && hasR) lv = Mathf.Max(Heights[c0 - 1], Heights[c1 + 1]);
                else if (hasL) lv = Heights[c0 - 1];
                else if (hasR) lv = Heights[c1 + 1];

                float topY = -lv * tile;
                float x0 = c0 * tile;
                float x1 = (c1 + 1) * tile;

                // 5-stop vertical gradient down to -ChasmGradHeight, then solid 0.94 alpha to VisualGroundBottom
                float[] offsets = { 0f, 0.25f, 0.50f, 0.75f, 1.0f };
                float[] alphas = { 0.0f, 0.15f, 0.47f, 0.80f, 0.94f };
                for (int s = 0; s < offsets.Length - 1; s++)
                {
                    float yA = topY - offsets[s] * ChasmGradHeight;
                    float yB = topY - offsets[s + 1] * ChasmGradHeight;
                    Color cTop = new Color(ab.r, ab.g, ab.b, alphas[s]);
                    Color cBot = new Color(ab.r, ab.g, ab.b, alphas[s + 1]);
                    AddQuad(x0, yB, x1, yA, 0f, 0f, 1f, 1f, cBot, cTop);
                }

                float gradBot = topY - ChasmGradHeight;
                if (gradBot > VisualGroundBottom)
                {
                    Color solid = new Color(ab.r, ab.g, ab.b, 0.94f);
                    AddQuad(x0, VisualGroundBottom, x1, gradBot, 0f, 0f, 1f, 1f, solid, solid);
                }
            }

            CommitBuffersToMesh(_chasmMesh);
        }

        private void BuildEarthShadeMesh(List<GroundRun> runs, BiomeConfigSO biome)
        {
            _earthMr.sharedMaterial = GetSharedVertexColorMaterial();
            ClearMeshBuffers();
            Color ab = biome.abyssColor;

            for (int i = 0; i < runs.Count; i++)
            {
                GroundRun r = runs[i];
                float syTop = r.topY - EarthShadeStart;
                if (syTop <= VisualGroundBottom) continue;

                float sh = Mathf.Min(EarthShadeHeight, syTop - VisualGroundBottom);
                float midY = syTop - sh * 0.5f;
                float botY = syTop - sh;

                Color c0 = new Color(ab.r, ab.g, ab.b, 0.0f);
                Color c1 = new Color(ab.r, ab.g, ab.b, 0.10f);
                Color c2 = new Color(ab.r, ab.g, ab.b, 0.38f);

                AddQuad(r.rx, midY, r.rx + r.rw, syTop, 0f, 0f, 1f, 1f, c1, c0);
                AddQuad(r.rx, botY, r.rx + r.rw, midY, 0f, 0f, 1f, 1f, c2, c1);
                if (botY > VisualGroundBottom)
                {
                    AddQuad(r.rx, VisualGroundBottom, r.rx + r.rw, botY, 0f, 0f, 1f, 1f, c2, c2);
                }
            }

            CommitBuffersToMesh(_earthMesh);
        }

        private void BuildTopSprites(bool skipPits, float tile, BiomeConfigSO biome)
        {
            Sprite[] tops = biome.topVariants;
            if (tops == null || tops.Length == 0) return;

            Color tint = biome.EffectiveTopTint;

            if (StartCol == 0 && Heights.Length > 0 && (!skipPits || Heights[0] == 0))
            {
                float surf0 = SurfaceYOf(0);
                for (int pc = -4; pc < 0; pc++)
                {
                    Sprite sp = tops[VariantOf(StartCol + pc, tops.Length)];
                    PlaceTopLeftSprite(sp, pc * tile, surf0 + SurfaceOffsetY, "TerrainTop", 1, tint);
                }
            }

            for (int idx = 0; idx < Heights.Length; idx++)
            {
                if (skipPits && Heights[idx] > 0) continue;
                Sprite sp = tops[VariantOf(StartCol + idx, tops.Length)];
                PlaceTopLeftSprite(sp, idx * tile, SurfaceYOf(idx) + SurfaceOffsetY, "TerrainTop", 1, tint);
            }
        }

        private void BuildCliffsAndCorners(List<GroundRun> runs, float tile, BiomeConfigSO biome)
        {
            Color fillTint = biome.EffectiveFillTint;
            Color topTint = biome.EffectiveTopTint;

            var wallRTris = new List<(float wx, float yTop, float yBot)>();
            var wallLTris = new List<(float wx, float yTop, float yBot)>();

            for (int i = 0; i < runs.Count; i++)
            {
                GroundRun r = runs[i];
                if (r.c1 + 1 < Heights.Length && Heights[r.c1 + 1] > Heights[r.c1])
                {
                    float edgeX = (r.c1 + 1) * tile;
                    bool isChasmR = Broken && Heights[r.c1 + 1] > 0;
                    float botLvY = isChasmR ? VisualGroundBottom : SurfaceYOf(r.c1 + 1);
                    if (isChasmR)
                    {
                        wallRTris.Add((edgeX - WallRCliffX, r.topY - (72f / 64f), VisualGroundBottom));
                        PlaceTopLeftSprite(biome.chasmLipR, edgeX - ChasmLipRCliffX, r.topY + SurfaceOffsetY, "TerrainTop", 3, topTint);
                    }
                    else
                    {
                        wallRTris.Add((edgeX - WallRCliffX, r.topY - (14f / 64f), botLvY - (4f / 64f)));
                        PlaceTopLeftSprite(biome.cornerOutR, edgeX - CornerOutRCliffX, r.topY + SurfaceOffsetY, "TerrainTop", 3, topTint);
                        PlaceTopLeftSprite(biome.cornerInR, edgeX - CornerInRAnchor.x, botLvY + CornerInRAnchor.y, "TerrainTop", 2, fillTint);
                    }
                }

                if (r.c0 > 0 && Heights[r.c0 - 1] > Heights[r.c0])
                {
                    float edgeX2 = r.c0 * tile;
                    bool isChasmL = Broken && Heights[r.c0 - 1] > 0;
                    float botLvY2 = isChasmL ? VisualGroundBottom : SurfaceYOf(r.c0 - 1);
                    if (isChasmL)
                    {
                        wallLTris.Add((edgeX2 - WallLCliffX, r.topY - (72f / 64f), VisualGroundBottom));
                        PlaceTopLeftSprite(biome.chasmLipL, edgeX2 - ChasmLipLCliffX, r.topY + SurfaceOffsetY, "TerrainTop", 3, topTint);
                    }
                    else
                    {
                        wallLTris.Add((edgeX2 - WallLCliffX, r.topY - (14f / 64f), botLvY2 - (4f / 64f)));
                        PlaceTopLeftSprite(biome.cornerOutL, edgeX2 - CornerOutLCliffX, r.topY + SurfaceOffsetY, "TerrainTop", 3, topTint);
                        PlaceTopLeftSprite(biome.cornerInL, edgeX2 - CornerInLAnchor.x, botLvY2 + CornerInLAnchor.y, "TerrainTop", 2, fillTint);
                    }
                }
            }

            if (wallRTris.Count > 0 && biome.wallR != null)
            {
                BuildWallTrimMesh(biome.wallR.texture, wallRTris, fillTint, "TerrainTop", 0);
            }
            if (wallLTris.Count > 0 && biome.wallL != null)
            {
                BuildWallTrimMesh(biome.wallL.texture, wallLTris, fillTint, "TerrainTop", 0);
            }
        }

        private void BuildWallTrimMesh(Texture2D tex, List<(float wx, float yTop, float yBot)> strips, Color tint, string sortingLayer, int sortingOrder)
        {
            if (tex == null) return;
            float tw = tex.width / GameConfigSO.PixelsPerUnit;
            float th = tex.height / GameConfigSO.PixelsPerUnit;
            float stepY = th - (4f / GameConfigSO.PixelsPerUnit);

            ClearMeshBuffers();
            for (int i = 0; i < strips.Count; i++)
            {
                (float wx, float yTop, float yBot) = strips[i];
                float wy = yTop;
                while (wy > yBot)
                {
                    float rem = wy - yBot;
                    if (rem <= 0.001f) break;
                    if (rem < th)
                    {
                        float vBot = 1f - (rem / th);
                        AddQuad(wx, yBot, wx + tw, wy, 0f, vBot, 1f, 1f, tint, tint);
                        break;
                    }
                    AddQuad(wx, wy - th, wx + tw, wy, 0f, 0f, 1f, 1f, tint, tint);
                    wy -= stepY;
                }
            }

            EmitTrimMesh(tex, sortingLayer, sortingOrder);
        }

        private void BuildBiomeSeamFeather(float tile, BiomeConfigSO currBiome, string prevBiomeId, bool skipPits)
        {
            if (string.IsNullOrEmpty(prevBiomeId) || prevBiomeId == BiomeId || Heights.Length == 0) return;
            if (skipPits && Heights[0] > 0) return;
            if (_biomeCatalog == null) return;

            BiomeConfigSO prevBiome = _biomeCatalog.GetBiome(prevBiomeId);
            if (prevBiome == null) return;

            float topY = SurfaceYOf(0);
            float ryTop = topY - FillInset;
            const int steps = 6;
            float sliceW = 6f / GameConfigSO.PixelsPerUnit;

            if (prevBiome.fill != null && prevBiome.fill.texture != null)
            {
                Texture2D pfTex = prevBiome.fill.texture;
                float fw = pfTex.width / GameConfigSO.PixelsPerUnit;
                float fh = pfTex.height / GameConfigSO.PixelsPerUnit;
                Color pFillTint = prevBiome.EffectiveFillTint;
                float chunkX = transform.position.x;

                ClearMeshBuffers();
                for (int s = 0; s < steps; s++)
                {
                    float a = 0.85f * (1f - s / (float)steps);
                    float sx = s * sliceW;
                    if (sx + sliceW > tile) break;
                    Color c = new Color(pFillTint.r, pFillTint.g, pFillTint.b, a);
                    AddWorldTiledFillQuads(sx, VisualGroundBottom, sliceW, ryTop - VisualGroundBottom, chunkX, fw, fh, c);
                }
                EmitTrimMesh(pfTex, "TerrainFill", 2);
            }

            if (prevBiome.topVariants != null && prevBiome.topVariants.Length > 0)
            {
                Sprite prevTop = prevBiome.topVariants[VariantOf(StartCol, prevBiome.topVariants.Length)];
                if (prevTop != null && prevTop.texture != null)
                {
                    Texture2D ptTex = prevTop.texture;
                    float tw = ptTex.width / GameConfigSO.PixelsPerUnit;
                    float th = ptTex.height / GameConfigSO.PixelsPerUnit;
                    Color pTopTint = prevBiome.EffectiveTopTint;

                    ClearMeshBuffers();
                    for (int s = 0; s < steps; s++)
                    {
                        float a = 0.85f * (1f - s / (float)steps);
                        float sx = s * sliceW;
                        if (sx + sliceW > tile) break;
                        Color c = new Color(pTopTint.r, pTopTint.g, pTopTint.b, a);
                        float u0 = sx / tw;
                        float u1 = (sx + sliceW) / tw;
                        float yTopEdge = topY + SurfaceOffsetY;
                        AddQuad(sx, yTopEdge - th, sx + sliceW, yTopEdge, u0, 0f, u1, 1f, c, c);
                    }
                    EmitTrimMesh(ptTex, "TerrainTop", 4);
                }
            }
        }

        private void BuildHazardSprites(float tile, BiomeConfigSO biome)
        {
            Sprite[] lows = biome.lowHazards;
            Sprite[] overs = biome.overHazards;
            Sprite[] overExts = biome.overHazardExts;

            for (int c = 0; c < Heights.Length; c++)
            {
                int kind = Hazards[c];
                if ((kind == TerrainPatterns.Low || kind == TerrainPatterns.TallLow) && lows != null && lows.Length > 0)
                {
                    Sprite sp;
                    float visScale;
                    if (kind == TerrainPatterns.TallLow)
                    {
                        // Indices [0, 1] are the 2 tall vertical hazards per biome (1.12x~1.22x, strictly below Black Whale Boss height)
                        int tallCount = Mathf.Min(2, lows.Length);
                        int tallIdx = VariantOf(StartCol + c, tallCount);
                        sp = lows[tallIdx];
                        visScale = TallLowVisualScale;
                        if (sp != null && sp.name.IndexOf("shiprib", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            visScale = TallLowShipribScale;
                        }
                        else if (BiomeId == BiomeIds.Bioluminescent && tallIdx == 1)
                        {
                            visScale = TallLowLanternScale;
                        }
                    }
                    else
                    {
                        // Indices [2, 3] are the 2 compact wide low hazards per biome (0.85x crisp low profile)
                        if (lows.Length >= 4)
                        {
                            sp = lows[2 + VariantOf(StartCol + c, lows.Length - 2)];
                        }
                        else
                        {
                            sp = lows[VariantOf(StartCol + c, lows.Length)];
                        }
                        visScale = LowVisualScale;
                    }

                    if (sp != null)
                    {
                        float xCenter = (c + 0.5f) * tile;
                        float yCenter = SurfaceYOf(c) + sp.bounds.size.y * visScale * 0.5f;
                        SpriteRenderer sr = PlaceCenterSprite(sp, xCenter, yCenter, "Hazards", 1, Color.white, visScale);
                        _lowHazardRenderers[c] = sr;
                    }
                }
            }

            int i = 0;
            while (i < Hazards.Length)
            {
                if (Hazards[i] != TerrainPatterns.Overhead)
                {
                    i++;
                    continue;
                }
                int c0 = i;
                while (i + 1 < Hazards.Length && Hazards[i + 1] == TerrainPatterns.Overhead) i++;
                int c1 = i;
                i++;

                if (overs != null && overs.Length > 0)
                {
                    int varIdx = VariantOf(StartCol + c0, overs.Length);
                    Sprite sp = overs[varIdx];
                    if (sp != null)
                    {
                        Sprite extSp = (overExts != null && varIdx < overExts.Length) ? overExts[varIdx] : null;
                        float xCenter = ((c0 + c1 + 1) * 0.5f) * tile;
                        float botY = SurfaceYOf(c0) + OverheadClearanceUnits;
                        PlaceStackedOverheadSprite(sp, extSp, xCenter, botY, "Hazards", 2, Color.white);
                    }
                }
            }
        }

        private void PlaceStackedOverheadSprite(Sprite sp, Sprite extSp, float cx, float botY, string sortingLayer, int sortingOrder, Color tint)
        {
            if (sp == null) return;

            float yCenter = botY + sp.bounds.size.y * 0.5f;
            PlaceCenterSprite(sp, cx, yCenter, sortingLayer, sortingOrder, tint);

            if (extSp == null) return;

            float curTopY = SpriteTopWorldY(sp, yCenter);
            float targetTopY = Mathf.Max(OverheadMinTopWorldY, botY + OverheadMinSpanUnits);
            float extPpu = extSp.pixelsPerUnit > 0f ? extSp.pixelsPerUnit : GameConfigSO.PixelsPerUnit;
            float extH = extSp.rect.height / extPpu;
            if (extH <= 0.05f) return;

            float extPivotYUnits = extSp.pivot.y / extPpu;
            int guard = 0;
            while (curTopY < targetTopY && guard < 12)
            {
                float extCy = curTopY + extPivotYUnits;
                PlaceCenterSprite(extSp, cx, extCy, sortingLayer, sortingOrder, tint);
                curTopY += extH;
                guard++;
            }
        }

        private static float SpriteTopWorldY(Sprite sp, float yCenter)
        {
            if (sp == null) return yCenter;
            float ppu = sp.pixelsPerUnit > 0f ? sp.pixelsPerUnit : GameConfigSO.PixelsPerUnit;
            return yCenter + (sp.rect.height - sp.pivot.y) / ppu;
        }

        private SpriteRenderer PlaceTopLeftSprite(Sprite sp, float leftX, float topY, string sortingLayer, int sortingOrder, Color tint)
        {
            if (sp == null) return null;
            Vector2 sz = sp.bounds.size;
            return PlaceCenterSprite(sp, leftX + sz.x * 0.5f, topY - sz.y * 0.5f, sortingLayer, sortingOrder, tint);
        }

        internal SpriteRenderer FeatureSprite(Sprite sprite, int order)
            => PlaceCenterSprite(sprite, 0, 0, "TerrainTop", order, Color.white);

        internal void FeatureGround(int from, int to, int height)
        {
            AddGroundCollider(0, 0, 0, 1);
            var box = _groundColliders[_activeGroundCols - 1];
            box.size = new Vector2((to - from) / 64f, GroundThickUnits);
            box.transform.localPosition = new Vector3((from + to) / 128f, height / 64f - GroundThickUnits * .5f);
        }

        private SpriteRenderer PlaceCenterSprite(Sprite sp, float cx, float cy, string sortingLayer, int sortingOrder, Color tint, float scale = 1f)
        {
            if (sp == null) return null;
            SpriteRenderer sr;
            if (_activeSprites < _spriteRenderers.Count)
            {
                sr = _spriteRenderers[_activeSprites];
            }
            else
            {
                var go = new GameObject($"TileSprite_{_spriteRenderers.Count}");
                go.transform.SetParent(transform, false);
                sr = go.AddComponent<SpriteRenderer>();
                _spriteRenderers.Add(sr);
            }

            _activeSprites++;
            sr.gameObject.SetActive(true);
            sr.transform.localRotation = Quaternion.identity;
            sr.sprite = sp;
            sr.sortingLayerName = sortingLayer;
            sr.sortingOrder = sortingOrder;
            sr.color = tint;
            sr.transform.localPosition = new Vector3(cx, cy, 0f);
            sr.transform.localScale = new Vector3(scale, scale, 1f);
            return sr;
        }

        // Reuse the trim mesh pool for a UV-clipped moving liquid or waterfall.
        internal Mesh OpenLiquid(Sprite art, int order)
        {
            ClearMeshBuffers();
            EmitTrimMesh(art.texture, "TerrainTop", order);
            return _trimMeshes[_activeTrims - 1];
        }

        internal void ClipLiquid(Mesh mesh, float left, float right, float top, float bottom,
            float u0, float u1, float v0, float v1)
        {
            ClearMeshBuffers();
            if (right > left && top > bottom)
                AddQuad(left / 64, bottom / 64, right / 64, top / 64, u0, v0, u1, v1, Color.white, Color.white);
            CommitBuffersToMesh(mesh);
        }

        private void EmitTrimMesh(Texture2D tex, string sortingLayer, int sortingOrder)
        {
            MeshFilter mf;
            MeshRenderer mr;
            Mesh mesh;

            if (_activeTrims < _trimMfs.Count)
            {
                mf = _trimMfs[_activeTrims];
                mr = _trimMrs[_activeTrims];
                mesh = _trimMeshes[_activeTrims];
            }
            else
            {
                var go = new GameObject($"TrimMesh_{_trimMfs.Count}");
                go.transform.SetParent(transform, false);
                mf = go.AddComponent<MeshFilter>();
                mr = go.AddComponent<MeshRenderer>();
                mesh = new Mesh();
                mesh.MarkDynamic();
                mf.sharedMesh = mesh;
                _trimMfs.Add(mf);
                _trimMrs.Add(mr);
                _trimMeshes.Add(mesh);
            }

            _activeTrims++;
            mr.gameObject.SetActive(true);
            mr.sortingLayerName = sortingLayer;
            mr.sortingOrder = sortingOrder;
            mr.sharedMaterial = GetSharedSpriteMaterial(tex);
            CommitBuffersToMesh(mesh);
        }

        private void EnsureCoreMeshes()
        {
            if (_fillMf != null) return;
            (_fillMf, _fillMr, _fillMesh) = CreateMeshLayer("FillMesh", "TerrainFill", 0);
            (_chasmMf, _chasmMr, _chasmMesh) = CreateMeshLayer("ChasmMesh", "TerrainFill", -1);
            (_earthMf, _earthMr, _earthMesh) = CreateMeshLayer("EarthShadeMesh", "TerrainFill", 1);
        }

        private (MeshFilter, MeshRenderer, Mesh) CreateMeshLayer(string goName, string sortingLayer, int sortingOrder)
        {
            var go = new GameObject(goName);
            go.transform.SetParent(transform, false);
            var mf = go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            mr.sortingLayerName = sortingLayer;
            mr.sortingOrder = sortingOrder;
            var mesh = new Mesh();
            mesh.MarkDynamic();
            mf.sharedMesh = mesh;
            return (mf, mr, mesh);
        }

        private void ClearMeshBuffers()
        {
            _verts.Clear();
            _uvs.Clear();
            _cols.Clear();
            _tris.Clear();
        }

        private void AddQuad(float x0, float y0, float x1, float y1, float u0, float v0, float u1, float v1, Color cBot, Color cTop)
        {
            int idx = _verts.Count;
            _verts.Add(new Vector3(x0, y0, 0f));
            _verts.Add(new Vector3(x1, y0, 0f));
            _verts.Add(new Vector3(x1, y1, 0f));
            _verts.Add(new Vector3(x0, y1, 0f));

            _uvs.Add(new Vector2(u0, v0));
            _uvs.Add(new Vector2(u1, v0));
            _uvs.Add(new Vector2(u1, v1));
            _uvs.Add(new Vector2(u0, v1));

            _cols.Add(cBot);
            _cols.Add(cBot);
            _cols.Add(cTop);
            _cols.Add(cTop);

            _tris.Add(idx);
            _tris.Add(idx + 2);
            _tris.Add(idx + 1);
            _tris.Add(idx);
            _tris.Add(idx + 3);
            _tris.Add(idx + 2);
        }

        private void CommitBuffersToMesh(Mesh mesh)
        {
            mesh.Clear();
            mesh.SetVertices(_verts);
            mesh.SetUVs(0, _uvs);
            mesh.SetColors(_cols);
            mesh.SetTriangles(_tris, 0);
            mesh.RecalculateBounds();
        }

        private static Material GetSharedSpriteMaterial(Texture2D tex)
        {
            int id = tex.GetInstanceID();
            if (SharedSpriteMats.TryGetValue(id, out Material mat) && mat != null)
            {
                return mat;
            }

            Shader sh = Shader.Find("Sprites/Default");
            mat = new Material(sh) { mainTexture = tex };
            SharedSpriteMats[id] = mat;
            return mat;
        }

        private static Material GetSharedVertexColorMaterial()
        {
            if (SharedVertexColorMat != null) return SharedVertexColorMat;
            Shader sh = Shader.Find("Sprites/Default");
            SharedVertexColorMat = new Material(sh);
            return SharedVertexColorMat;
        }

        private static int VariantOf(int globalCol, int n)
        {
            unchecked
            {
                uint h = (uint)(globalCol * 2654435761L);
                return (int)(h % (uint)n);
            }
        }

        private static float PositiveMod(float value, float mod)
        {
            float r = value % mod;
            return r < 0f ? r + mod : r;
        }
    }
}
