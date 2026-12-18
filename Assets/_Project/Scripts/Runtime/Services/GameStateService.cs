using System;
using System.Collections.Generic;
using ChubbyWhale.Config;
using ChubbyWhale.World;
using UnityEngine;

namespace ChubbyWhale.Services
{
    public enum GameMode
    {
        Normal = 0,
        Practice = 1,
        Test = 2,
        Hard = 3
    }

    public enum GamePhase
    {
        Menu = 0,
        Ready = 1,
        Running = 2,
        Dying = 3,
        Ended = 4
    }

    /// <summary>
    /// Global run state, scoring, plant cooler, Boss HP, and C# event bus replacing Godot GameState autoload.
    /// </summary>
    public sealed class GameStateService
    {
        public const float ScorePerUnit = 0.01f * GameConfigSO.PixelsPerUnit; // 0.64 pts per meter
        public const int ScoreChaseBonus = 500;

        public int ThermalMisses { get; internal set; }
        public event Action<bool> OnThermalVisit;
        public void NotifyThermalVisit(bool reached)
        {
            if (IsRunning && IsSavableMode) OnThermalVisit?.Invoke(reached);
        }

        public event Action OnReadyStarted;
        public event Action OnRunStarted;
        public event Action<string, float, int> OnRunEnded;
        public event Action<int> OnScoreChanged;
        public event Action<int> OnDistanceMeterChanged;
        public event Action OnNearMissAwarded;
        public event Action OnDashStarted;
        public event Action<string> OnPlayerHit;
        public event Action<int> OnChaseStarted;
        public event Action<int> OnChaseEnded;
        public event Action OnMenuOpened;
        public event Action<int, int, bool> OnBossHpChanged;
        public event Action OnBossEnragedStarted;
        public event Action<string, int, int> OnPlantCollected;
        public event Action<string, int, int> OnPlantDropped;
        public event Action<string, string> OnPlantPickupBlocked;
        public event Action<string, string, string, int> OnBiomeChanged;

        private readonly GameConfigSO _config;
        private readonly System.Random _rng;
        private readonly Dictionary<string, int> _runPlants = new Dictionary<string, int>(4)
        {
            { "kelp", 0 },
            { "nori", 0 },
            { "seaweed", 0 },
            { "star_algae", 0 }
        };

        private int _lastDistMeters = -1;
        private int _bonusScore;
        private Func<int> _coolerUpgradeLevelProvider;
        private Func<string> _consumeMealBuffProvider;

        public GameMode Mode { get; private set; } = GameMode.Normal;
        public GamePhase Phase { get; private set; } = GamePhase.Menu;
        public float DistanceUnits { get; private set; }
        public float SpeedOverrideUnits { get; set; } = -1f;
        public int Score { get; private set; }
        public int ChaseIndex { get; set; }
        public string DeathReason { get; private set; } = string.Empty;

        public int BossMaxHp { get; private set; }
        public int BossHp { get; private set; }
        public bool BossEnraged { get; private set; }

        public int BasicCap { get; private set; }
        public int StarCap { get; private set; }
        public int CoolerCap { get; private set; }
        public IReadOnlyDictionary<string, int> RunPlants => _runPlants;

        public int RunObstaclesBroken { get; set; }
        public int RunProjDodged { get; set; }
        public string ActiveRunBuff { get; private set; } = string.Empty;
        public string ActiveRunBuffDish { get; private set; } = string.Empty;
        public string CurrentBiomeId { get; private set; } = BiomeIds.Classic;

        public bool IsPractice => Mode == GameMode.Practice;
        public bool IsHardMode => Mode == GameMode.Hard;
        public bool IsSavableMode => Mode == GameMode.Normal || Mode == GameMode.Hard;
        public bool IsSandbox => Mode == GameMode.Test;
        public bool IsMenu => Phase == GamePhase.Menu;
        public bool IsReadyPhase => Phase == GamePhase.Ready;
        public bool IsRunning => Phase == GamePhase.Running;

        public GameStateService(
            GameConfigSO config,
            Func<int> coolerUpgradeLevelProvider = null,
            Func<string> consumeMealBuffProvider = null,
            int? rngSeed = null)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _coolerUpgradeLevelProvider = coolerUpgradeLevelProvider;
            _consumeMealBuffProvider = consumeMealBuffProvider;
            _rng = rngSeed.HasValue ? new System.Random(rngSeed.Value) : new System.Random();
            Reset();
        }

        public void SetSaveProviders(Func<int> coolerUpgradeLevelProvider, Func<string> consumeMealBuffProvider)
        {
            _coolerUpgradeLevelProvider = coolerUpgradeLevelProvider;
            _consumeMealBuffProvider = consumeMealBuffProvider;
        }

        public void Reset()
        {
            DistanceUnits = 0f;
            Score = 0;
            ChaseIndex = 0;
            DeathReason = string.Empty;
            _lastDistMeters = -1;
            _bonusScore = 0;
            CurrentBiomeId = BiomeIds.Classic;

            BossMaxHp = _config.bossMaxHp;
            BossHp = BossMaxHp;
            BossEnraged = false;

            int lv = _coolerUpgradeLevelProvider != null ? _coolerUpgradeLevelProvider() : 0;
            Vector2Int caps = GameConfigSO.CoolerCapsForLevel(lv);
            BasicCap = caps.x;
            StarCap = caps.y;
            CoolerCap = BasicCap + StarCap;

            _runPlants["kelp"] = 0;
            _runPlants["nori"] = 0;
            _runPlants["seaweed"] = 0;
            _runPlants["star_algae"] = 0;

            RunObstaclesBroken = 0;
            RunProjDodged = 0;
            ActiveRunBuff = string.Empty;
            ActiveRunBuffDish = string.Empty;

            OnScoreChanged?.Invoke(Score);
            OnBossHpChanged?.Invoke(BossHp, BossMaxHp, BossEnraged);
            OnPlantCollected?.Invoke(string.Empty, 0, CoolerCap);
        }

        public int TotalPlants()
        {
            int sum = 0;
            foreach (KeyValuePair<string, int> kv in _runPlants)
            {
                sum += kv.Value;
            }
            return sum;
        }

        public int GetPlantCount(string plantId)
        {
            if (string.IsNullOrEmpty(plantId)) return 0;
            return _runPlants.TryGetValue(plantId, out int count) ? count : 0;
        }

        public int BasicPlantsCount()
        {
            int sum = 0;
            for (int i = 0; i < CoreCatalogs.BasicPlantIds.Length; i++)
            {
                sum += _runPlants[CoreCatalogs.BasicPlantIds[i]];
            }
            return sum;
        }

        public bool AddPlant(string plantId)
        {
            if (string.IsNullOrEmpty(plantId) || !_runPlants.ContainsKey(plantId))
            {
                return false;
            }

            if (plantId == "star_algae")
            {
                if (StarCap <= 0)
                {
                    OnPlantPickupBlocked?.Invoke(plantId, "star_locked");
                    return false;
                }

                int starCount = _runPlants["star_algae"];
                if (starCount >= StarCap)
                {
                    OnPlantPickupBlocked?.Invoke(plantId, "star_full");
                    return false;
                }

                _runPlants["star_algae"] = starCount + 1;
                OnPlantCollected?.Invoke(plantId, TotalPlants(), CoolerCap);
                return true;
            }

            if (BasicPlantsCount() >= BasicCap)
            {
                OnPlantPickupBlocked?.Invoke(plantId, "basic_full");
                return false;
            }

            _runPlants[plantId] = _runPlants[plantId] + 1;
            OnPlantCollected?.Invoke(plantId, TotalPlants(), CoolerCap);
            return true;
        }

        public string DropRandomPlant(bool force = false)
        {
            int total = TotalPlants();
            if (total <= 0)
            {
                return string.Empty;
            }

            if (!force && _rng.NextDouble() >= _config.hitPlantDropChance)
            {
                return string.Empty;
            }

            int pick = _rng.Next(0, total);
            int acc = 0;
            string dropped = string.Empty;

            for (int i = 0; i < CoreCatalogs.AllPlantIds.Length; i++)
            {
                string pid = CoreCatalogs.AllPlantIds[i];
                int cnt = _runPlants[pid];
                if (cnt <= 0)
                {
                    continue;
                }

                acc += cnt;
                if (pick < acc)
                {
                    dropped = pid;
                    _runPlants[pid] = cnt - 1;
                    break;
                }
            }

            if (string.IsNullOrEmpty(dropped))
            {
                return string.Empty;
            }

            OnPlantDropped?.Invoke(dropped, TotalPlants(), CoolerCap);
            return dropped;
        }

        public bool DamageBoss(int dmg = 1)
        {
            if (!IsHardMode || BossEnraged || dmg <= 0)
            {
                return false;
            }

            BossHp = Mathf.Max(0, BossHp - dmg);
            if (BossHp == 0)
            {
                BossEnraged = true;
                OnBossHpChanged?.Invoke(0, BossMaxHp, true);
                OnBossEnragedStarted?.Invoke();
                return true;
            }

            OnBossHpChanged?.Invoke(BossHp, BossMaxHp, false);
            return false;
        }

        public int EffectiveDashChargeMax() => ActiveRunBuff == "fast_charge" ? 2 : _config.dashChargeMax;
        public int EffectiveDashDamage() => ActiveRunBuff == "power_dash" ? 2 : 1;
        public float EffectiveStarDropChance() => ActiveRunBuff == "star_luck" ? 0.22f : _config.bossProjStarDropChance;

        public void StartRun(GameMode? mode = null)
        {
            if (mode.HasValue)
            {
                Mode = mode.Value;
            }

            Reset();
            ApplyPreRunMealBuff();
            SpeedOverrideUnits = -1f;
            Phase = GamePhase.Running;
            OnRunStarted?.Invoke();
        }

        public void BeginReady(GameMode mode = GameMode.Normal)
        {
            Mode = mode;
            Reset();
            ApplyPreRunMealBuff();
            SpeedOverrideUnits = -1f;
            Phase = GamePhase.Ready;
            OnReadyStarted?.Invoke();
        }

        public void CommitReady()
        {
            if (Phase != GamePhase.Ready)
            {
                return;
            }

            Phase = GamePhase.Running;
            OnRunStarted?.Invoke();
        }

        public void ToMenu()
        {
            Phase = GamePhase.Menu;
            Mode = GameMode.Normal;
            SpeedOverrideUnits = -1f;
            Reset();
            OnMenuOpened?.Invoke();
        }

        public void SetDyingPhase()
        {
            Phase = GamePhase.Dying;
        }

        public void AddDistanceUnits(float deltaUnits)
        {
            if (Phase != GamePhase.Running && Phase != GamePhase.Ready)
            {
                return;
            }

            DistanceUnits += deltaUnits;
            int meters = Mathf.FloorToInt(DistanceUnits);
            if (meters != _lastDistMeters)
            {
                _lastDistMeters = meters;
                OnDistanceMeterChanged?.Invoke(meters);
            }

            int nextScore = Mathf.FloorToInt(DistanceUnits * ScorePerUnit * GetScoreMultiplier()) + _bonusScore;
            if (nextScore != Score)
            {
                Score = nextScore;
                OnScoreChanged?.Invoke(Score);
            }
        }

        public void AddBonusScore(int points)
        {
            if (points == 0)
            {
                return;
            }

            int scaled = Mathf.RoundToInt(points * GetScoreMultiplier());
            _bonusScore += scaled;
            Score = Mathf.FloorToInt(DistanceUnits * ScorePerUnit * GetScoreMultiplier()) + _bonusScore;
            OnScoreChanged?.Invoke(Score);
        }

        public void AwardChase() => AddBonusScore(ScoreChaseBonus);
        public void NotifyNearMiss() => OnNearMissAwarded?.Invoke();
        public void NotifyDashStarted() => OnDashStarted?.Invoke();
        public void NotifyPlayerHit(string kind) => OnPlayerHit?.Invoke(kind);
        public void NotifyChaseStarted(int index) => OnChaseStarted?.Invoke(index);
        public void NotifyChaseEnded(int index) => OnChaseEnded?.Invoke(index);

        public void SetBiome(string biomeId, string biomeName, string subtitle, int distMeters, bool silent = false)
        {
            CurrentBiomeId = biomeId;
            if (!silent && !string.IsNullOrEmpty(biomeName))
            {
                OnBiomeChanged?.Invoke(biomeId, biomeName, subtitle, distMeters);
            }
        }

        public void EndRun(string reason)
        {
            if (Phase == GamePhase.Ended)
            {
                return;
            }

            DeathReason = reason ?? string.Empty;
            Phase = GamePhase.Ended;
            OnRunEnded?.Invoke(DeathReason, DistanceUnits, Score);
        }

        private float GetScoreMultiplier()
        {
            float m = ActiveRunBuff == "star_luck" ? 1.2f : 1.0f;
            if (Mode == GameMode.Hard)
            {
                m *= 1.2f;
            }
            return m;
        }

        private void ApplyPreRunMealBuff()
        {
            if (!IsSavableMode || _consumeMealBuffProvider == null)
            {
                return;
            }

            string dishId = _consumeMealBuffProvider();
            if (string.IsNullOrEmpty(dishId))
            {
                return;
            }

            DishDef dish = CoreCatalogs.GetDish(dishId);
            if (dish == null)
            {
                return;
            }

            ActiveRunBuffDish = dishId;
            ActiveRunBuff = dish.BuffId;
        }
    }
}
