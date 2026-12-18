using System;
using System.Collections.Generic;
using ChubbyWhale.Config;
using UnityEngine;

namespace ChubbyWhale.World
{
    public struct PlantSpawnPlan
    {
        public int col;
        public string plantId;
    }

    public struct BiomeTransitionEvent
    {
        public float worldX;
        public string biomeId;
        public int meters;
        public bool thermalMiss;
    }

    public sealed class PlannedTerrainChunk
    {
        public string Name;
        public int StartCol;
        public int[] Heights;
        public int[] Hazards;
        public bool Broken;
        public float BaseY;
        public SpecialKind Feature;
        public string BiomeId;
        public string PrevBiomeId;
        public List<PlantSpawnPlan> PlantSpawns;
    }

    /// <summary>
    /// Pure C# procedural terrain planner (state machine, biome deck scheduling, plant spawning,
    /// script queue, and barrage safe mode) mirrored from TerrainGenerator.gd.
    /// </summary>
    public sealed class TerrainSequencePlanner
    {
        public const int LevelUnloaded = -999;

        private const int SectionSolid = 0;
        private const int SectionBroken = 1;

        private const int SolidChunksMin = 1;
        private const int SolidChunksMax = 5;
        private const int BrokenChunksMin = 1;
        private const int BrokenChunksMax = 3;
        private const int SolidChunksCap = 5;
        private const int BrokenChunksCap = 4;
        private const float SolidFragChance = 0.68f;

        private const int OpeningChunksMax = 1;
        private const int MaxChasmChunks = 2;
        private const int OpeningBrokenColsMax = 30;
        private const int ChasmChainColsMax = 30;
        private const float BrokenIslandChance = 0.35f;

        private const int ProcTries = 8;
        private const float LibraryMix = 0.12f;

        private static readonly string[] BasicPlants = { "kelp", "nori", "seaweed" };
        private static readonly (float solidMult, float brokenMult, float toBrokenChance)[] PersonaMix =
        {
            (1.0f, 1.0f, 0.85f),   // Balanced
            (0.55f, 1.2f, 0.95f),  // Chasm
            (1.6f, 0.50f, 0.55f),  // Gauntlet
            (0.45f, 0.45f, 0.75f)  // Volatile
        };

        private readonly GameConfigSO _gameConfig;
        private readonly DifficultyConfigSO _diffConfig;
        private readonly List<TerrainPattern> _patterns;
        private readonly Queue<string> _scriptQueue = new Queue<string>();
        private readonly Queue<BiomeTransitionEvent> _biomeTransitions = new Queue<BiomeTransitionEvent>();

        private System.Random _rng;
        private int _currentSeed;
        private bool _seedPinned;
        private BiomeDeck _biomeDeck;

        private int _nextCol;
        private int[] _tailH = Array.Empty<int>();
        private int[] _tailB = Array.Empty<int>();
        private int _tailFlatRun;
        private float _tailGapUnits;
        private int _tailGapDelta;
        private string _lastName = string.Empty;

        private int _nextPlantCol = 350;
        private int _lastPlantCol = -600;
        private string _lastPlantId = string.Empty;
        private string _pendingPlantId = string.Empty;

        private string _biomeId = BiomeIds.Classic;
        private string _prevChunkBiome = BiomeIds.Classic;
        private int _nextBiomeCol = BiomeIds.ZoneSpanCols;
        private string _lastOpeningNextBiome = string.Empty;
        private bool _recordedOpeningNextBiome;

        private int _section = SectionSolid;
        private int _sectionLeft;
        private int _persona;
        private int _openingStage;
        private bool _openingStartBroken;
        private int _chasmRun;

        private System.Random _features;
        private int _featureCol, _remaining, _zoneStart;
        private float _baseY;
        public bool EnableSpecials { get; set; }
        public Func<int> Misses { get; set; }
        public SpecialKind Preview { get; set; }
        public bool HasQueuedTransition => _biomeTransitions.Count > 0;
        public int NextFeatureCol => _featureCol;

        private void ScheduleZone()
        {
            _zoneStart = _nextCol;
            _featureCol = int.MaxValue;
            _remaining = 0;
            if (!EnableSpecials || SandboxMode || FlatOnly || !_gameConfig.doubleJumpEnabled) return;
            if (Preview != SpecialKind.None)
            {
                _featureCol = SafeStartCols;
                _remaining = 1;
                return;
            }
            if (!string.IsNullOrEmpty(BiomeOverride)) return;
            _remaining = SpecialLayout.Count(_biomeId, _features.NextDouble(), Misses?.Invoke() ?? 0);
            if (_remaining > 0)
                _featureCol = _nextCol + _features.Next(_biomeId == BiomeIds.Thermal ? 100 : 80,
                    _remaining == 2 ? 181 : _biomeId == BiomeIds.Thermal ? 401 : 441);
        }

        private PlannedTerrainChunk AppendFeature()
        {
            SpecialKind kind = Preview != SpecialKind.None ? Preview : SpecialLayout.Kind(_biomeId);
            int cols = SpecialLayout.Columns(kind);
            if (!SolvabilityChecker.SpecialFits(kind, _gameConfig))
            {
                _remaining = 0;
                _featureCol = int.MaxValue;
                return Commit("safe_exit", new int[16], new int[16], false);
            }
            int start = _nextCol;
            var chunk = Commit("event_" + kind, new int[cols], new int[cols], false, kind);
            if (kind == SpecialKind.Volcano) _baseY += SpecialLayout.Rise / 64f;
            _featureCol = --_remaining > 0
                ? Math.Max(start + 160, _zoneStart + _features.Next(310, 441)) : int.MaxValue;
            _tailFlatRun = 0;
            _section = SectionSolid;
            _sectionLeft = 1;
            return chunk;
        }

        public bool Strict { get; set; } = true;
        public bool FlatOnly { get; set; }
        public bool SandboxMode { get; set; }
        public bool BarrageSafeMode { get; private set; }
        public int SafeStartCols { get; set; } = 24;
        public string BiomeOverride { get; set; } = string.Empty;

        public int NextCol => _nextCol;
        public string CurrentGenBiomeId => _biomeId;
        public int ScriptRemaining => _scriptQueue.Count;
        public int FallbackFlatCount { get; private set; }

        public TerrainSequencePlanner(GameConfigSO gameConfig, DifficultyConfigSO diffConfig, int? seed = null)
        {
            _gameConfig = gameConfig ?? throw new ArgumentNullException(nameof(gameConfig));
            _diffConfig = diffConfig ?? throw new ArgumentNullException(nameof(diffConfig));
            _patterns = TerrainPatterns.All();
            _seedPinned = seed.HasValue;
            _currentSeed = seed ?? Environment.TickCount;
            _rng = new System.Random(_currentSeed);
        }

        public void SetSeed(int seed)
        {
            _seedPinned = true;
            _currentSeed = seed;
            _rng = new System.Random(seed);
            _lastOpeningNextBiome = string.Empty;
            _recordedOpeningNextBiome = false;
        }

        public List<PlannedTerrainChunk> Reset()
        {
            _nextCol = 0;
            _baseY = 0;
            int eventSeed = EnableSpecials && !_seedPinned && Preview == SpecialKind.None
                ? _rng.Next() : _currentSeed ^ 0x75cc;
            _features = new System.Random(eventSeed);
            _tailH = Array.Empty<int>();
            _tailB = Array.Empty<int>();
            _tailFlatRun = 0;
            _tailGapUnits = 0f;
            _tailGapDelta = 0;
            _lastName = string.Empty;
            _scriptQueue.Clear();
            BarrageSafeMode = false;
            FallbackFlatCount = 0;

            _nextPlantCol = NextRange(300, 400);
            _lastPlantCol = -600;
            _lastPlantId = string.Empty;
            _pendingPlantId = string.Empty;
            _biomeTransitions.Clear();
            _recordedOpeningNextBiome = false;

            if (!string.IsNullOrEmpty(BiomeOverride))
            {
                _biomeId = BiomeIds.ResolveId(BiomeOverride);
                _biomeDeck = null;
                _nextBiomeCol = int.MaxValue;
            }
            else
            {
                int deckSeed = _seedPinned ? _currentSeed : _rng.Next();
                _biomeDeck = new BiomeDeck(deckSeed);
                if (!_seedPinned && !FlatOnly && !SandboxMode && Preview == SpecialKind.None && !string.IsNullOrEmpty(_lastOpeningNextBiome))
                {
                    _biomeDeck.AvoidNext(_lastOpeningNextBiome);
                }
                _biomeId = _biomeDeck.Current;
                _nextBiomeCol = BiomeIds.ZoneSpanCols;
            }

            _prevChunkBiome = _biomeId;
            _section = SectionSolid;
            _sectionLeft = 0;
            _persona = _rng.Next(0, PersonaMix.Length);
            _openingStage = 0;
            _openingStartBroken = _rng.NextDouble() < 0.5;
            _chasmRun = 0;

            ScheduleZone();
            var initial = new List<PlannedTerrainChunk>(2)
            {
                BuildSafeStart()
            };
            initial.Add(AppendNextChunk(0f));
            return initial;
        }

        public List<PlannedTerrainChunk> StepGenerateAhead(float playerXUnits, float distanceUnits, bool allowBiomeSwitch = true)
        {
            var spawned = new List<PlannedTerrainChunk>(4);
            float tile = _gameConfig.tileSizeUnits;
            int guard = 0;

            while ((_nextCol * tile) < playerXUnits + _gameConfig.generateAhead)
            {
                if (allowBiomeSwitch && ShouldSwitchBiome())
                {
                    SwitchToNextBiome();
                }

                float simDist = Mathf.Max(0f, distanceUnits);
                PlannedTerrainChunk chunk = AppendNextChunk(simDist, allowBiomeSwitch);
                if (chunk == null)
                {
                    break;
                }

                spawned.Add(chunk);
                guard++;
                if (guard > 32)
                {
                    break;
                }
            }

            return spawned;
        }

        public bool TryPopReachedBiomeTransition(float playerXUnits, out BiomeTransitionEvent transition)
        {
            if (_biomeTransitions.Count > 0)
            {
                BiomeTransitionEvent head = _biomeTransitions.Peek();
                float triggerLeadUnits = 300f / GameConfigSO.PixelsPerUnit; // 4.6875 u
                if (playerXUnits >= head.worldX - triggerLeadUnits)
                {
                    transition = _biomeTransitions.Dequeue();
                    return true;
                }
            }

            transition = default;
            return false;
        }

        public void PushScript(IEnumerable<string> patternNames)
        {
            if (patternNames == null) return;
            foreach (string name in patternNames)
            {
                _scriptQueue.Enqueue(name);
            }
        }

        public void ClearScript() => _scriptQueue.Clear();

        public void EnterBarrageRunway(int lastRemainingStartCol, int[] lastH, int[] lastB)
        {
            BarrageSafeMode = true;
            _scriptQueue.Clear();
            if (lastH != null && lastB != null && lastH.Length > 0)
            {
                _nextCol = lastRemainingStartCol + lastH.Length;
                int keep = Mathf.Min(8, lastH.Length);
                _tailH = SliceTail(lastH, keep);
                _tailB = SliceTail(lastB, keep);
                _chasmRun = 0;
            }
        }

        public void ExitBarrageRunway()
        {
            BarrageSafeMode = false;
        }

        private bool ShouldSwitchBiome()
        {
            if (!string.IsNullOrEmpty(BiomeOverride) || FlatOnly || BarrageSafeMode) return false;
            if (SandboxMode || _scriptQueue.Count > 0) return false;
            return _remaining == 0 && _nextCol >= _nextBiomeCol;
        }

        private void SwitchToNextBiome()
        {
            if (_biomeDeck == null) return;
            string nextId = _biomeDeck.DrawNext();
            if (nextId == _biomeId) return;

            if (!_recordedOpeningNextBiome)
            {
                _recordedOpeningNextBiome = true;
                if (!_seedPinned && !FlatOnly && !SandboxMode && Preview == SpecialKind.None)
                {
                    _lastOpeningNextBiome = nextId;
                }
            }

            _biomeId = nextId;
            _nextBiomeCol = _nextCol + BiomeIds.ZoneSpanCols;
            ScheduleZone();
            float wx = _nextCol * _gameConfig.tileSizeUnits;
            _biomeTransitions.Enqueue(new BiomeTransitionEvent
            {
                worldX = wx,
                biomeId = _biomeId,
                thermalMiss = EnableSpecials && _gameConfig.doubleJumpEnabled && _biomeId == BiomeIds.Thermal && _remaining == 0,
                meters = _nextCol
            });

            if (_section == SectionSolid && _openingStage >= 2)
            {
                _section = SectionBroken;
                _sectionLeft = RollPersonaChunks(BrokenChunksMin, BrokenChunksMax, 1);
            }
        }

        private PlannedTerrainChunk BuildSafeStart()
        {
            int[] h = new int[SafeStartCols];
            int[] b = new int[SafeStartCols];
            return Commit("safe_start", h, b, broken: false);
        }

        private PlannedTerrainChunk AppendNextChunk(float distanceUnits, bool allowSpecial = true)
        {
            if (FlatOnly)
            {
                int[] fh = new int[_gameConfig.chunkCols];
                int[] fb = new int[_gameConfig.chunkCols];
                return Commit("test_flat", fh, fb, broken: false);
            }

            if (BarrageSafeMode)
            {
                return CommitBarrageFlat();
            }

            if (Preview != SpecialKind.None && _remaining == 0)
                return Commit("practice_exit", new int[24], new int[24], false);

            SpecialKind pendingKind = Preview != SpecialKind.None ? Preview : SpecialLayout.Kind(_biomeId);
            bool canSpawnFeature = allowSpecial || pendingKind != SpecialKind.Volcano;
            if (canSpawnFeature && _scriptQueue.Count == 0 && _nextCol >= _featureCol && _tailH.Length > 0)
            {
                // Approach from a level seam even when the previous random section ended on a ridge.
                int h = _tailH[_tailH.Length - 1];
                if (h == 0) return AppendFeature();
                int[] down = new int[Math.Abs(h) * 4 + 8];
                for (int i = 0; i < down.Length; i++)
                    down[i] = Math.Sign(h) * Math.Max(0, Math.Abs(h) - i / 4);
                return Commit("approach", down, new int[down.Length], false);
            }
            int tier = _diffConfig.GetTier(distanceUnits);
            float speed = _diffConfig.GetPlayerTargetSpeed(_gameConfig, distanceUnits);

            // 0) Script queue (high-tension chase segments)
            if (_scriptQueue.Count > 0)
            {
                string want = _scriptQueue.Dequeue();
                TerrainPattern sp = FindPattern(want);
                if (sp != null)
                {
                    SolvabilityResult sres = ValidateMerged(sp.Heights, sp.Hazards, speed, broken: false);
                    if (sres.Ok && (!Strict || sres.Warnings.Count == 0))
                    {
                        _lastName = sp.Name;
                        _section = SectionSolid;
                        _sectionLeft = 2;
                        return Commit(sp.Name, sp.Heights, sp.Hazards, broken: false);
                    }
                }
            }

            // 1) Roll section if depleted
            if (_sectionLeft <= 0)
            {
                RollSection();
            }
            _sectionLeft--;

            if (_section == SectionBroken)
            {
                bool forceIsland = _chasmRun >= MaxChasmChunks;
                if (!forceIsland && _rng.NextDouble() >= BrokenIslandChance)
                {
                    int colsCap = -1;
                    if (_openingStage == 1) colsCap = OpeningBrokenColsMax;
                    else if (_chasmRun >= 1) colsCap = ChasmChainColsMax;

                    int tailLv = _tailH.Length > 0 ? _tailH[_tailH.Length - 1] : 0;
                    for (int i = 0; i < ProcTries; i++)
                    {
                        TerrainPattern cb = TerrainComposer.BuildBroken(
                            _rng, _gameConfig, _diffConfig, speed,
                            _tailB, _tailGapUnits, colsCap, tailLv, _tailGapDelta);
                        if (cb == null) break;

                        SolvabilityResult bres = ValidateMerged(cb.Heights, cb.Hazards, speed, broken: true);
                        if (bres.Ok && (!Strict || bres.Warnings.Count == 0))
                        {
                            _lastName = cb.Name;
                            return Commit(cb.Name, cb.Heights, cb.Hazards, broken: true);
                        }
                    }

                    _section = SectionSolid;
                    _sectionLeft = 1;
                }
            }

            // 2) Solid section (or island inside broken section)
            TerrainPattern lib = PickLibrary(tier, speed);
            if (lib != null && _rng.NextDouble() < LibraryMix)
            {
                _lastName = lib.Name;
                return Commit(lib.Name, lib.Heights, lib.Hazards, broken: false);
            }

            int solidTailLv = _tailH.Length > 0 ? _tailH[_tailH.Length - 1] : 0;
            for (int i = 0; i < ProcTries; i++)
            {
                TerrainPattern c = TerrainComposer.BuildSolid(
                    _rng, _gameConfig, _diffConfig, tier, speed,
                    _tailB, _tailFlatRun, _tailGapUnits, SolidFragChance, solidTailLv);
                if (c == null) continue;

                SolvabilityResult res = ValidateMerged(c.Heights, c.Hazards, speed, broken: false);
                if (res.Ok && (!Strict || res.Warnings.Count == 0))
                {
                    _lastName = c.Name;
                    return Commit(c.Name, c.Heights, c.Hazards, broken: false);
                }
            }

            if (lib != null)
            {
                _lastName = lib.Name;
                return Commit(lib.Name, lib.Heights, lib.Hazards, broken: false);
            }

            // Guaranteed deadlock-free fallback
            FallbackFlatCount++;
            int cols = _gameConfig.chunkCols;
            int[] flatH = new int[cols];
            int lv = _tailH.Length > 0 ? _tailH[_tailH.Length - 1] : 0;
            for (int i = 0; i < cols; i++) flatH[i] = lv;
            return Commit("fallback_flat", flatH, new int[cols], broken: false);
        }

        private PlannedTerrainChunk CommitBarrageFlat()
        {
            int cols = _gameConfig.chunkCols;
            int[] h = new int[cols];
            int[] b = new int[cols];
            int cur = _tailH.Length > 0 ? _tailH[_tailH.Length - 1] : 0;
            for (int i = 0; i < cols; i++)
            {
                if (cur > 0) cur--;
                else if (cur < 0) cur++;
                h[i] = cur;
            }
            _section = SectionSolid;
            _sectionLeft = 2;
            return Commit("barrage_flat", h, b, broken: false);
        }

        private SolvabilityResult ValidateMerged(int[] h, int[] b, float speedUnits, bool broken)
        {
            int[] mergedH = new int[_tailH.Length + h.Length];
            int[] mergedB = new int[_tailB.Length + b.Length];
            Array.Copy(_tailH, 0, mergedH, 0, _tailH.Length);
            Array.Copy(h, 0, mergedH, _tailH.Length, h.Length);
            Array.Copy(_tailB, 0, mergedB, 0, _tailB.Length);
            Array.Copy(b, 0, mergedB, _tailB.Length, b.Length);

            return SolvabilityChecker.Validate(
                mergedH, mergedB, _gameConfig, _diffConfig, speedUnits, _tailH.Length, broken);
        }

        private TerrainPattern PickLibrary(int tier, float speedUnits)
        {
            var candidates = new List<TerrainPattern>();
            for (int i = 0; i < _patterns.Count; i++)
            {
                TerrainPattern p = _patterns[i];
                if (p.Tier > tier) continue;
                if (p.Name == _lastName && _patterns.Count > 1) continue;
                if (_tailFlatRun + TerrainComposer.LeadingFlat(p.Heights) > TerrainComposer.MaxSolidRunWithLibrary) continue;

                SolvabilityResult res = ValidateMerged(p.Heights, p.Hazards, speedUnits, broken: false);
                if (!res.Ok) continue;
                if (Strict && res.Warnings.Count > 0) continue;
                candidates.Add(p);
            }

            if (candidates.Count == 0) return null;
            return candidates[_rng.Next(0, candidates.Count)];
        }

        private TerrainPattern FindPattern(string patternName)
        {
            for (int i = 0; i < _patterns.Count; i++)
            {
                if (_patterns[i].Name == patternName) return _patterns[i];
            }
            return null;
        }

        private void RollSection()
        {
            if (_openingStage < 2)
            {
                bool wantBroken = _openingStage == 0 ? _openingStartBroken : !_openingStartBroken;
                _openingStage++;
                _section = wantBroken ? SectionBroken : SectionSolid;
                _sectionLeft = NextRange(1, OpeningChunksMax);
                return;
            }

            if (_section != SectionSolid)
            {
                _section = SectionSolid;
                _sectionLeft = RollPersonaChunks(SolidChunksMin, SolidChunksMax, 0);
                return;
            }

            if (_rng.NextDouble() < PersonaMix[_persona].toBrokenChance)
            {
                _section = SectionBroken;
                _sectionLeft = RollPersonaChunks(BrokenChunksMin, BrokenChunksMax, 1);
            }
            else
            {
                _sectionLeft = RollPersonaChunks(SolidChunksMin, SolidChunksMax, 0);
            }
        }

        private int RollPersonaChunks(int lo, int hi, int which)
        {
            float mult = which == 0 ? PersonaMix[_persona].solidMult : PersonaMix[_persona].brokenMult;
            int cap = which == 0 ? SolidChunksCap : BrokenChunksCap;
            return Mathf.Clamp(Mathf.RoundToInt(NextRange(lo, hi) * mult), 1, cap);
        }

        private List<PlantSpawnPlan> PlanChunkPlants(int chunkStart, int[] h, int[] b, bool broken)
        {
            var list = new List<PlantSpawnPlan>();
            if (FlatOnly || BarrageSafeMode || SandboxMode) return list;

            int chunkEnd = chunkStart + h.Length - 1;
            while (_nextPlantCol < chunkEnd)
            {
                if (chunkStart + h.Length < 55)
                {
                    _nextPlantCol = Mathf.Max(_nextPlantCol, 75);
                    break;
                }

                int startLocal = Mathf.Max(1, _nextPlantCol - chunkStart);
                if (startLocal >= h.Length - 1) break;

                string pid = !string.IsNullOrEmpty(_pendingPlantId) ? _pendingPlantId : PickEqualPlant();
                _pendingPlantId = string.Empty;
                int chosen = -1;

                for (int c = startLocal; c < h.Length - 1; c++)
                {
                    if (h[c] > 0) continue;
                    if (pid == "kelp" && b[c] == TerrainPatterns.Overhead) { chosen = c; break; }
                    if (pid == "nori" && h[c] <= -1 && b[c] == 0) { chosen = c; break; }
                    if (pid == "seaweed" && broken && b[c] == 0) { chosen = c; break; }
                }

                if (chosen < 0)
                {
                    int gapSinceLast = (chunkStart + startLocal) - _lastPlantCol;
                    if (gapSinceLast >= 400 || _lastPlantCol < 0)
                    {
                        for (int c = startLocal; c < h.Length - 1; c++)
                        {
                            if (h[c] <= 0 && b[c] != TerrainPatterns.Low)
                            {
                                chosen = c;
                                break;
                            }
                        }
                    }
                }

                if (chosen < 0)
                {
                    _pendingPlantId = pid;
                    _nextPlantCol = chunkEnd;
                    break;
                }

                list.Add(new PlantSpawnPlan { col = chosen, plantId = pid });
                _lastPlantCol = chunkStart + chosen;
                _lastPlantId = pid;
                _nextPlantCol = _lastPlantCol + NextRange(360, 440);
            }

            return list;
        }

        private string PickEqualPlant()
        {
            var cands = new List<string>(BasicPlants.Length);
            for (int i = 0; i < BasicPlants.Length; i++)
            {
                if (BasicPlants[i] != _lastPlantId) cands.Add(BasicPlants[i]);
            }
            return cands.Count > 0 ? cands[_rng.Next(0, cands.Count)] : "kelp";
        }

        private PlannedTerrainChunk Commit(string chunkName, int[] h, int[] b, bool broken, SpecialKind feature = SpecialKind.None)
        {
            var plants = feature == SpecialKind.None ? PlanChunkPlants(_nextCol, h, b, broken) : new List<PlantSpawnPlan>();
            var chunk = new PlannedTerrainChunk
            {
                Feature = feature,
                BaseY = _baseY,
                Name = chunkName,
                StartCol = _nextCol,
                Heights = (int[])h.Clone(),
                Hazards = (int[])b.Clone(),
                Broken = broken,
                BiomeId = _biomeId,
                PrevBiomeId = _prevChunkBiome,
                PlantSpawns = plants
            };

            _prevChunkBiome = _biomeId;

            int keep = Mathf.Min(8, h.Length);
            _tailH = SliceTail(h, keep);
            _tailB = SliceTail(b, keep);
            _chasmRun = broken ? _chasmRun + 1 : 0;

            int tf = 0;
            for (int i = h.Length - 1; i >= 0; i--)
            {
                if (h[i] > 0) break;
                tf++;
            }
            _tailFlatRun = (tf == h.Length) ? (_tailFlatRun + h.Length) : tf;

            float tg = 0f;
            int td = 0;
            int i2 = h.Length - 1;
            while (i2 >= 0 && h[i2] <= 0) i2--;
            if (i2 >= 0)
            {
                int e2 = i2;
                while (i2 >= 0 && h[i2] > 0) i2--;
                tg = (e2 - i2) * _gameConfig.tileSizeUnits;
                int hFrom = i2 >= 0 ? h[i2] : 0;
                int hTo = (e2 + 1 < h.Length) ? h[e2 + 1] : 0;
                td = hTo - hFrom;
            }
            _tailGapUnits = tg;
            _tailGapDelta = td;

            _nextCol += h.Length;
            return chunk;
        }

        private static int[] SliceTail(int[] src, int keep)
        {
            int[] dst = new int[keep];
            Array.Copy(src, src.Length - keep, dst, 0, keep);
            return dst;
        }

        private int NextRange(int min, int maxInclusive)
            => min >= maxInclusive ? min : _rng.Next(min, maxInclusive + 1);
    }
}
