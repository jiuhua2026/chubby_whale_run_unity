using System;
using System.Collections.Generic;
using System.IO;
using ChubbyWhale.Config;
using UnityEngine;

namespace ChubbyWhale.Services
{
    [Serializable]
    public sealed class SettingsSaveData
    {
        public float bgmVolume = 0.8f;
        public float sfxVolume = 0.8f;
        public float shakeScale = 1.0f;
        public bool fullscreen = false;
        public bool introSeen = false;
        public int introReplayCount = 0;
        public int bestDistanceM = 0;
        public int bestScore = 0;
    }

    [Serializable]
    public sealed class ProgressSaveData
    {
        public string equippedSkin = "default";
        public List<string> unlockedAchievements = new List<string>();

        public int ingKelp;
        public int ingNori;
        public int ingSeaweed;
        public int ingStarAlgae;

        public int coolerUpgradeLv;
        public int coolerCapacity = 3;
        public int totalBossEnrages;
        public int thermalMisses;
        public int shellCoins;
        public int shopFryerLv;
        public int shopDecorLv;
        public string activeMealBuff = string.Empty;
        public bool shopStarterClaimed;
        public int shopTotalServed;
        public int shopBestRevenue;
        public int shopDisguiseServed;

        public int bestRunDistM;
        public int bestNoHitDistM;
        public int bestRunNearMisses;
        public int bestRunDashes;
        public int totalDistM;
        public int totalNearMisses;
        public int totalDashes;
        public int totalChasesSurvived;
        public int totalRuns;
        public int caughtCount;
        public int chasmCount;
        public int wallCount;
        public int totalStarAlgae;
        public int totalProjDodged;
        public int totalShopCrisp;
    }

    public readonly struct AchievementProgressInfo
    {
        public readonly int Current;
        public readonly int Target;
        public readonly int SubCurrent;
        public readonly int SubTarget;
        public readonly bool Done;
        public readonly float Ratio;
        public readonly string Text;

        public AchievementProgressInfo(int current, int target, int subCurrent, int subTarget, bool done, float ratio, string text)
        {
            Current = current;
            Target = target;
            SubCurrent = subCurrent;
            SubTarget = subTarget;
            Done = done;
            Ratio = ratio;
            Text = text;
        }
    }

    /// <summary>
    /// JSON persistence and progression/achievement tracker replacing Godot Settings.gd + Progress.gd.
    /// </summary>
    public sealed class SaveService : IDisposable
    {
        public event Action<AchievementDef, string> OnAchievementUnlocked;
        public event Action<string> OnSkinChanged;
        public event Action OnShopChanged;
        public event Action<string> OnMealBuffChanged;
        public event Action OnSettingsChanged;

        private readonly string _settingsPath;
        private readonly string _progressPath;
        private readonly HashSet<string> _unlockedSet = new HashSet<string>();

        private SettingsSaveData _settings = new SettingsSaveData();
        private ProgressSaveData _progress = new ProgressSaveData();
        private GameStateService _boundState;

        private int _runDistM;
        private int _runNearMisses;
        private int _runDashes;
        private int _runHits;
        private bool _trackingRun;
        private bool _fromReady;
        private bool _forceTrackForTest;

        public bool SaveEnabled { get; set; } = true;
        public bool RecordSaveEnabled { get; set; } = true;

        public SettingsSaveData Settings => _settings;
        public ProgressSaveData Progress => _progress;
        public int UnlockedAchievementCount => _unlockedSet.Count;

        public SaveService(string saveDirectory = null)
        {
            string dir = string.IsNullOrEmpty(saveDirectory) ? Application.persistentDataPath : saveDirectory;
            _settingsPath = Path.Combine(dir, "settings.json");
            _progressPath = Path.Combine(dir, "progress.json");
            LoadAll();
        }

        public void Bind(GameStateService state)
        {
            Unbind();
            _boundState = state;
            if (_boundState == null) return;

            _boundState.OnReadyStarted += HandleReadyStarted;
            _boundState.OnRunStarted += HandleRunStarted;
            _boundState.OnDistanceMeterChanged += HandleDistanceMeter;
            _boundState.OnNearMissAwarded += HandleNearMiss;
            _boundState.OnDashStarted += HandleDash;
            _boundState.OnPlayerHit += HandlePlayerHit;
            _boundState.OnChaseEnded += HandleChaseEnded;
            _boundState.OnBossEnragedStarted += HandleBossEnraged;
            _boundState.OnRunEnded += HandleRunEnded;
            _boundState.OnMenuOpened += HandleMenuOpened;
            _boundState.OnThermalVisit += RecordThermalVisit;
            _boundState.ThermalMisses = Mathf.Clamp(_progress.thermalMisses, 0, 2);
            _boundState.SetSaveProviders(() => _progress.coolerUpgradeLv, ConsumeActiveMealBuff);
        }

        private void RecordThermalVisit(bool reached)
        {
            if (!CanTrack() || !_trackingRun) return;
            _progress.thermalMisses = reached ? 0 : Mathf.Clamp(_progress.thermalMisses + 1, 0, 2);
            _boundState.ThermalMisses = _progress.thermalMisses;
            SaveProgress();
        }

        public void Unbind()
        {
            if (_boundState == null) return;

            _boundState.OnThermalVisit -= RecordThermalVisit;
            _boundState.OnReadyStarted -= HandleReadyStarted;
            _boundState.OnRunStarted -= HandleRunStarted;
            _boundState.OnDistanceMeterChanged -= HandleDistanceMeter;
            _boundState.OnNearMissAwarded -= HandleNearMiss;
            _boundState.OnDashStarted -= HandleDash;
            _boundState.OnPlayerHit -= HandlePlayerHit;
            _boundState.OnChaseEnded -= HandleChaseEnded;
            _boundState.OnBossEnragedStarted -= HandleBossEnraged;
            _boundState.OnRunEnded -= HandleRunEnded;
            _boundState.OnMenuOpened -= HandleMenuOpened;
            _boundState = null;
        }

        public void Dispose() => Unbind();

        public void LoadAll()
        {
            LoadSettings();
            LoadProgress();
        }

        public void LoadSettings()
        {
            _settings = new SettingsSaveData();
            if (!File.Exists(_settingsPath)) return;

            try
            {
                string json = File.ReadAllText(_settingsPath);
                SettingsSaveData loaded = JsonUtility.FromJson<SettingsSaveData>(json);
                if (loaded != null)
                {
                    loaded.bgmVolume = Mathf.Clamp01(loaded.bgmVolume);
                    loaded.sfxVolume = Mathf.Clamp01(loaded.sfxVolume);
                    loaded.shakeScale = Mathf.Clamp01(loaded.shakeScale);
                    loaded.introReplayCount = Mathf.Max(0, loaded.introReplayCount);
                    loaded.bestDistanceM = Mathf.Max(0, loaded.bestDistanceM);
                    loaded.bestScore = Mathf.Max(0, loaded.bestScore);
                    _settings = loaded;
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SaveService] Failed to load settings.json: {ex.Message}");
            }
        }

        public void SaveSettings()
        {
            WriteJson(_settingsPath, _settings);
            OnSettingsChanged?.Invoke();
        }

        public (bool newDist, bool newScore) UpdateRecords(int distMeters, int score)
        {
            bool newDist = distMeters > _settings.bestDistanceM;
            bool newScore = score > _settings.bestScore;
            if (!RecordSaveEnabled) return (false, false);

            if (newDist) _settings.bestDistanceM = distMeters;
            if (newScore) _settings.bestScore = score;
            if (newDist || newScore) SaveSettings();
            return (newDist, newScore);
        }

        public void LoadProgress()
        {
            ResetProgressInMemory();
            if (!File.Exists(_progressPath)) return;

            try
            {
                string json = File.ReadAllText(_progressPath);
                ProgressSaveData loaded = JsonUtility.FromJson<ProgressSaveData>(json);
                if (loaded == null) return;

                _progress = loaded;
                _unlockedSet.Clear();
                if (_progress.unlockedAchievements != null)
                {
                    for (int i = _progress.unlockedAchievements.Count - 1; i >= 0; i--)
                    {
                        string aid = _progress.unlockedAchievements[i];
                        if (CoreCatalogs.GetAchievement(aid) != null && _unlockedSet.Add(aid))
                        {
                            continue;
                        }
                        _progress.unlockedAchievements.RemoveAt(i);
                    }
                }
                else
                {
                    _progress.unlockedAchievements = new List<string>();
                }

                _progress.coolerUpgradeLv = Mathf.Clamp(_progress.coolerUpgradeLv, 0, 3);
                Vector2Int caps = GameConfigSO.CoolerCapsForLevel(_progress.coolerUpgradeLv);
                _progress.coolerCapacity = caps.x + caps.y;

                _progress.shopFryerLv = Mathf.Clamp(_progress.shopFryerLv, 0, 2);
                _progress.shopDecorLv = Mathf.Clamp(_progress.shopDecorLv, 0, 2);
                _progress.ingKelp = Mathf.Max(0, _progress.ingKelp);
                _progress.ingNori = Mathf.Max(0, _progress.ingNori);
                _progress.ingSeaweed = Mathf.Max(0, _progress.ingSeaweed);
                _progress.ingStarAlgae = Mathf.Max(0, _progress.ingStarAlgae);
                _progress.totalBossEnrages = Mathf.Max(0, _progress.totalBossEnrages);
                _progress.shellCoins = Mathf.Max(0, _progress.shellCoins);
                _progress.shopTotalServed = Mathf.Max(0, _progress.shopTotalServed);
                _progress.shopBestRevenue = Mathf.Max(0, _progress.shopBestRevenue);
                _progress.shopDisguiseServed = Mathf.Max(0, _progress.shopDisguiseServed);

                _progress.bestRunDistM = Mathf.Max(0, _progress.bestRunDistM);
                _progress.bestNoHitDistM = Mathf.Max(0, _progress.bestNoHitDistM);
                _progress.bestRunNearMisses = Mathf.Max(0, _progress.bestRunNearMisses);
                _progress.bestRunDashes = Mathf.Max(0, _progress.bestRunDashes);
                _progress.totalDistM = Mathf.Max(0, _progress.totalDistM);
                _progress.totalNearMisses = Mathf.Max(0, _progress.totalNearMisses);
                _progress.totalDashes = Mathf.Max(0, _progress.totalDashes);
                _progress.totalChasesSurvived = Mathf.Max(0, _progress.totalChasesSurvived);
                _progress.totalRuns = Mathf.Max(0, _progress.totalRuns);
                _progress.caughtCount = Mathf.Max(0, _progress.caughtCount);
                _progress.chasmCount = Mathf.Max(0, _progress.chasmCount);
                _progress.wallCount = Mathf.Max(0, _progress.wallCount);
                _progress.totalStarAlgae = Mathf.Max(0, _progress.totalStarAlgae);
                _progress.totalProjDodged = Mathf.Max(0, _progress.totalProjDodged);
                _progress.totalShopCrisp = Mathf.Max(0, _progress.totalShopCrisp);

                if (string.IsNullOrEmpty(_progress.activeMealBuff) || CoreCatalogs.GetDish(_progress.activeMealBuff) == null)
                {
                    _progress.activeMealBuff = string.Empty;
                }

                if (!CanEquipSkin(_progress.equippedSkin))
                {
                    _progress.equippedSkin = "default";
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SaveService] Failed to load progress.json: {ex.Message}");
                ResetProgressInMemory();
            }
        }

        public void SaveProgress()
        {
            if (!SaveEnabled || !RecordSaveEnabled) return;
            _progress.unlockedAchievements.Clear();
            foreach (string id in _unlockedSet)
            {
                _progress.unlockedAchievements.Add(id);
            }
            WriteJson(_progressPath, _progress);
        }

        public void BeginTestSandbox()
        {
            SaveEnabled = false;
            _forceTrackForTest = true;
            ResetProgressInMemory();
        }

        public void EndTestSandbox()
        {
            _forceTrackForTest = false;
            LoadProgress();
        }

        public bool IsAchievementUnlocked(string achId) => _unlockedSet.Contains(achId);

        public bool IsSkinUnlocked(string skinId)
        {
            ArtworkDef art = CoreCatalogs.GetArtwork(skinId);
            return UnlockedAchievementCount >= art.UnlockAchievements;
        }

        public bool CanEquipSkin(string skinId)
        {
            ArtworkDef art = CoreCatalogs.GetArtwork(skinId);
            return IsSkinUnlocked(skinId) && art.Playable && art.Id == skinId;
        }

        public bool SetEquippedSkin(string skinId)
        {
            if (!CanEquipSkin(skinId)) return false;
            if (_progress.equippedSkin == skinId) return true;
            _progress.equippedSkin = skinId;
            SaveProgress();
            OnSkinChanged?.Invoke(skinId);
            return true;
        }

        public int GetIngredientCount(string plantId)
        {
            return plantId switch
            {
                "kelp" => _progress.ingKelp,
                "nori" => _progress.ingNori,
                "seaweed" => _progress.ingSeaweed,
                "star_algae" => _progress.ingStarAlgae,
                _ => 0
            };
        }

        public bool GrantShopStarterIfNeeded()
        {
            if (_progress.shopStarterClaimed) return false;
            _progress.shopStarterClaimed = true;
            _progress.ingKelp += 2;
            _progress.ingNori += 2;
            _progress.ingSeaweed += 1;
            SaveProgress();
            OnShopChanged?.Invoke();
            return true;
        }

        public bool HasIngredients(PlantCost cost)
        {
            return _progress.ingKelp >= cost.Kelp
                && _progress.ingNori >= cost.Nori
                && _progress.ingSeaweed >= cost.Seaweed
                && _progress.ingStarAlgae >= cost.StarAlgae;
        }

        public bool SpendIngredients(PlantCost cost)
        {
            if (!HasIngredients(cost)) return false;
            _progress.ingKelp = Mathf.Max(0, _progress.ingKelp - cost.Kelp);
            _progress.ingNori = Mathf.Max(0, _progress.ingNori - cost.Nori);
            _progress.ingSeaweed = Mathf.Max(0, _progress.ingSeaweed - cost.Seaweed);
            _progress.ingStarAlgae = Mathf.Max(0, _progress.ingStarAlgae - cost.StarAlgae);
            SaveProgress();
            OnShopChanged?.Invoke();
            return true;
        }

        public void RefundIngredients(PlantCost cost)
        {
            _progress.ingKelp += cost.Kelp;
            _progress.ingNori += cost.Nori;
            _progress.ingSeaweed += cost.Seaweed;
            _progress.ingStarAlgae += cost.StarAlgae;
            SaveProgress();
            OnShopChanged?.Invoke();
        }

        public void AddShellCoins(int delta)
        {
            _progress.shellCoins = Mathf.Max(0, _progress.shellCoins + delta);
            SaveProgress();
            OnShopChanged?.Invoke();
        }

        public void SetActiveMealBuff(string dishId)
        {
            _progress.activeMealBuff = (!string.IsNullOrEmpty(dishId) && CoreCatalogs.GetDish(dishId) != null)
                ? dishId
                : string.Empty;
            SaveProgress();
            OnMealBuffChanged?.Invoke(_progress.activeMealBuff);
            OnShopChanged?.Invoke();
        }

        public string ConsumeActiveMealBuff()
        {
            string dishId = _progress.activeMealBuff;
            if (string.IsNullOrEmpty(dishId)) return string.Empty;
            _progress.activeMealBuff = string.Empty;
            SaveProgress();
            OnMealBuffChanged?.Invoke(string.Empty);
            OnShopChanged?.Invoke();
            return dishId;
        }

        public bool UpgradeShopTrack(string trackId)
        {
            ShopUpgradeDef spec = CoreCatalogs.GetUpgrade(trackId);
            if (spec == null) return false;

            int cur = trackId switch
            {
                "fryer" => _progress.shopFryerLv,
                "decor" => _progress.shopDecorLv,
                "cooler" => _progress.coolerUpgradeLv,
                _ => -1
            };

            if (cur < 0 || cur >= spec.MaxLevel || cur >= spec.Costs.Length) return false;
            int price = spec.Costs[cur];
            if (_progress.shellCoins < price) return false;

            _progress.shellCoins -= price;
            switch (trackId)
            {
                case "fryer":
                    _progress.shopFryerLv++;
                    break;
                case "decor":
                    _progress.shopDecorLv++;
                    break;
                case "cooler":
                    _progress.coolerUpgradeLv++;
                    Vector2Int caps = GameConfigSO.CoolerCapsForLevel(_progress.coolerUpgradeLv);
                    _progress.coolerCapacity = caps.x + caps.y;
                    break;
            }

            SaveProgress();
            OnShopChanged?.Invoke();
            return true;
        }

        public void RecordShiftResult(int served, int revenue, int disguiseHits, int crispHits = 0)
        {
            _progress.shopTotalServed += Mathf.Max(0, served);
            if (revenue > _progress.shopBestRevenue) _progress.shopBestRevenue = revenue;
            _progress.shopDisguiseServed += Mathf.Max(0, disguiseHits);
            _progress.totalShopCrisp += Mathf.Max(0, crispHits);
            CheckUnlocks();
            SaveProgress();
            OnShopChanged?.Invoke();
        }

        public void RecordShopInstant(int servedDelta = 0, int disguiseDelta = 0, int crispDelta = 0)
        {
            bool dirty = false;
            if (servedDelta > 0) { _progress.shopTotalServed += servedDelta; dirty = true; }
            if (disguiseDelta > 0) { _progress.shopDisguiseServed += disguiseDelta; dirty = true; }
            if (crispDelta > 0) { _progress.totalShopCrisp += crispDelta; dirty = true; }
            if (!dirty) return;
            CheckUnlocks();
            SaveProgress();
            OnShopChanged?.Invoke();
        }

        public AchievementProgressInfo GetAchievementProgress(string achId)
        {
            AchievementDef ach = CoreCatalogs.GetAchievement(achId);
            if (ach == null)
            {
                return new AchievementProgressInfo(0, 1, 0, 0, false, 0f, "0 / 1");
            }

            bool done = IsAchievementUnlocked(achId);
            if (ach.StatKey == "combo_1000m_5dash")
            {
                int curM = _progress.bestRunDistM;
                int curD = _progress.bestRunDashes;
                float r = done ? 1f : 0.5f * (
                    Mathf.Clamp01(curM / (float)Mathf.Max(1, ach.Target))
                    + Mathf.Clamp01(curD / (float)Mathf.Max(1, ach.SubTarget)));
                string txt = done ? "已达成" : $"最佳 {curM}/{ach.Target} m · 冲刺 {curD}/{ach.SubTarget} 次";
                return new AchievementProgressInfo(curM, ach.Target, curD, ach.SubTarget, done, r, txt);
            }

            int cur = done ? ach.Target : Mathf.Min(ach.Target, GetStatValue(ach.StatKey));
            float ratio = Mathf.Clamp01(cur / (float)Mathf.Max(1, ach.Target));
            string label = done ? "已达成" : $"{cur} / {ach.Target} {ach.Unit}";
            return new AchievementProgressInfo(cur, ach.Target, 0, 0, done, ratio, label);
        }

        private bool CanTrack()
        {
            if (_boundState == null || !_boundState.IsSavableMode) return false;
            return _forceTrackForTest || RecordSaveEnabled;
        }

        private void HandleReadyStarted()
        {
            _runDistM = 0;
            _runNearMisses = 0;
            _runDashes = 0;
            _runHits = 0;
            _fromReady = true;
            _trackingRun = CanTrack();
        }

        private void HandleRunStarted()
        {
            if (_fromReady)
            {
                _fromReady = false;
                return;
            }
            _runDistM = 0;
            _runNearMisses = 0;
            _runDashes = 0;
            _runHits = 0;
            _trackingRun = CanTrack();
        }

        private void HandleMenuOpened()
        {
            if (_trackingRun)
            {
                _trackingRun = false;
                SaveProgress();
            }
        }

        private void HandleDistanceMeter(int meters)
        {
            if (!CanTrack() || !_trackingRun || meters <= _runDistM) return;
            int dm = meters - _runDistM;
            _runDistM = meters;
            _progress.totalDistM += dm;
            if (_runDistM > _progress.bestRunDistM) _progress.bestRunDistM = _runDistM;
            if (_runHits == 0 && _runDistM > _progress.bestNoHitDistM) _progress.bestNoHitDistM = _runDistM;
            CheckUnlocks();
        }

        private void HandleNearMiss()
        {
            if (!CanTrack() || !_trackingRun) return;
            _runNearMisses++;
            _progress.totalNearMisses++;
            if (_runNearMisses > _progress.bestRunNearMisses) _progress.bestRunNearMisses = _runNearMisses;
            CheckUnlocks();
        }

        private void HandleDash()
        {
            if (!CanTrack() || !_trackingRun) return;
            _runDashes++;
            _progress.totalDashes++;
            if (_runDashes > _progress.bestRunDashes) _progress.bestRunDashes = _runDashes;
            CheckUnlocks();
        }

        private void HandlePlayerHit(string _)
        {
            if (!CanTrack() || !_trackingRun) return;
            _runHits++;
        }

        private void HandleChaseEnded(int _)
        {
            if (!CanTrack() || !_trackingRun) return;
            _progress.totalChasesSurvived++;
            CheckUnlocks();
        }

        private void HandleBossEnraged()
        {
            if (!CanTrack() || !_trackingRun) return;
            _progress.totalBossEnrages++;
            CheckUnlocks();
        }

        private void HandleRunEnded(string reason, float _, int __)
        {
            if (!CanTrack() || !_trackingRun) return;
            _trackingRun = false;

            if (_boundState != null)
            {
                IReadOnlyDictionary<string, int> plants = _boundState.RunPlants;
                _progress.ingKelp += plants.TryGetValue("kelp", out int k) ? k : 0;
                _progress.ingNori += plants.TryGetValue("nori", out int n) ? n : 0;
                _progress.ingSeaweed += plants.TryGetValue("seaweed", out int sw) ? sw : 0;
                int sa = plants.TryGetValue("star_algae", out int s) ? s : 0;
                _progress.ingStarAlgae += sa;
                _progress.totalStarAlgae += sa;
                _progress.totalProjDodged += _boundState.RunProjDodged;
            }

            _progress.totalRuns++;
            switch (reason)
            {
                case "caught_by_chaser":
                    _progress.caughtCount++;
                    break;
                case "fell_into_chasm":
                    _progress.chasmCount++;
                    break;
                case "caught_by_wall":
                    _progress.wallCount++;
                    break;
            }

            CheckUnlocks();
            SaveProgress();
        }

        private void CheckUnlocks()
        {
            bool changed = false;
            for (int i = 0; i < CoreCatalogs.Achievements.Count; i++)
            {
                AchievementDef ach = CoreCatalogs.Achievements[i];
                if (_unlockedSet.Contains(ach.Id)) continue;

                bool ok = ach.StatKey == "combo_1000m_5dash"
                    ? (_runDistM >= ach.Target && _runDashes >= ach.SubTarget)
                    : (GetStatValue(ach.StatKey) >= ach.Target);

                if (ok)
                {
                    GrantAchievement(ach);
                    changed = true;
                }
            }

            if (changed) SaveProgress();
        }

        private void GrantAchievement(AchievementDef ach)
        {
            _unlockedSet.Add(ach.Id);
            string artId = string.Empty;
            int cnt = UnlockedAchievementCount;
            for (int i = 0; i < CoreCatalogs.Artworks.Count; i++)
            {
                ArtworkDef art = CoreCatalogs.Artworks[i];
                if (art.UnlockAchievements > 0 && art.UnlockAchievements == cnt)
                {
                    artId = art.Id;
                    break;
                }
            }
            OnAchievementUnlocked?.Invoke(ach, artId);
        }

        private int GetStatValue(string statKey)
        {
            return statKey switch
            {
                "best_run_dist_m" => _progress.bestRunDistM,
                "best_no_hit_dist_m" => _progress.bestNoHitDistM,
                "best_run_near_misses" => _progress.bestRunNearMisses,
                "best_run_dashes" => _progress.bestRunDashes,
                "total_dist_m" => _progress.totalDistM,
                "total_near_misses" => _progress.totalNearMisses,
                "total_dashes" => _progress.totalDashes,
                "total_chases_survived" => _progress.totalChasesSurvived,
                "total_runs" => _progress.totalRuns,
                "caught_count" => _progress.caughtCount,
                "chasm_count" => _progress.chasmCount,
                "wall_count" => _progress.wallCount,
                "total_star_algae" => _progress.totalStarAlgae,
                "total_proj_dodged" => _progress.totalProjDodged,
                "total_shop_crisp" => _progress.totalShopCrisp,
                "total_boss_enrages" => _progress.totalBossEnrages,
                "shop_total_served" => _progress.shopTotalServed,
                "shop_disguise_served" => _progress.shopDisguiseServed,
                _ => 0
            };
        }

        private void ResetProgressInMemory()
        {
            _unlockedSet.Clear();
            _progress = new ProgressSaveData();
            _runDistM = 0;
            _runNearMisses = 0;
            _runDashes = 0;
            _runHits = 0;
            _trackingRun = false;
            _fromReady = false;
        }

        private static void WriteJson<T>(string path, T payload)
        {
            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                File.WriteAllText(path, JsonUtility.ToJson(payload, true));
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SaveService] Failed to write {path}: {ex.Message}");
            }
        }
    }
}
