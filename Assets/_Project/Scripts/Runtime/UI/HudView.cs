using System;
using ChubbyWhale.Chase;
using ChubbyWhale.Config;
using ChubbyWhale.Player;
using ChubbyWhale.Services;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ChubbyWhale.UI
{
    /// <summary>
    /// In-run HUD + Biome Transition Ribbon (dodging Boss warning banner) + Death Settlement card.
    /// Mirrors Godot HUD.gd with Unity 1u = 1m units.
    /// </summary>
    public sealed class HudView : MonoBehaviour
    {
        private const float BiomeBannerTotalSec = 2.75f;

        public event Action OnRetryRequested;
        public event Action OnShopRequested;
        public event Action OnMenuRequested;

        private GameStateService _gameState;
        private SaveService _save;
        private BiomeCatalogSO _biomeCatalog;
        private AudioService _audio;
        private UiSpriteCatalogSO _uiCatalog;

        private Canvas _canvas;

        // Top-left live HUD
        private GameObject _hudRoot;
        private TMP_Text _distLabel;
        private TMP_Text _scoreLabel;
        private TMP_Text _modeLabel;
        private TMP_Text _coolerLabel;
        private TMP_Text _dropToastLabel;
        private float _dropToastTimer;

        // Dash charge tube (supports 3..6 charge capacity matching Godot ChargeBar)
        private const int MaxChargeCells = 6;
        private readonly Image[] _chargeCells = new Image[MaxChargeCells];
        private readonly Image[] _chargeSpecs = new Image[MaxChargeCells];
        private RectTransform _chargeEdgeTick;
        private RectTransform _chargeSweepRt;
        private GameObject _chargeFullGlow;
        private readonly Image[] _chargeFullGlowEdges = new Image[4];
        private bool _chargeReady;
        private GameObject _dashSpaceBadge;
        private TMP_Text _dashSpaceText;
        private GameObject _dashingBadge;
        private float _animTime;

        // Top-center Boss Warning + HP segments
        private Image _warnBox;
        private Image _warnIcon;
        private TMP_Text _warnLabel;
        private GameObject _bossBarRoot;
        private Image _bossBarFrame;
        private Image _bossBarPit;
        private GameObject _bossEnrageStripesGo;
        private readonly Image[] _bossHpSegs = new Image[3];
        private readonly Image[] _bossHpSpecs = new Image[3];
        private bool _warnChase;
        private bool _bossBarEnraged;
        private float _warnAnimTime;
        private float _enrageBannerTimer;

        // Top-center Biome Ribbon
        private Image _biomeBox;
        private CanvasGroup _biomeGroup;
        private TMP_Text _biomeLabel;
        private float _biomeBannerTimer;

        // Death / Settlement Panel
        private GameObject _endRoot;
        private RectTransform _endCardRt;
        private TMP_Text _endTitle;
        private Image _endBadge;
        private TMP_Text _endDistVal;
        private TMP_Text _endDistBest;
        private GameObject _endDistNew;
        private TMP_Text _endScoreVal;
        private TMP_Text _endScoreBest;
        private GameObject _endScoreNew;
        private TMP_Text _endNote;
        private float _endPanelDelay;
        private string _pendingEndReason = string.Empty;

        public bool IsEndPanelVisible => _endRoot != null && _endRoot.activeSelf;

        public void Initialize(
            GameStateService gameState,
            SaveService save,
            BiomeCatalogSO biomeCatalog,
            AudioService audio,
            UiSpriteCatalogSO uiCatalog)
        {
            UnbindEvents();

            _gameState = gameState;
            _save = save;
            _biomeCatalog = biomeCatalog;
            _audio = audio;
            _uiCatalog = uiCatalog;

            BuildUi();
            BindEvents();
            HideAll();
        }

        public void HideAll()
        {
            _endPanelDelay = 0f;
            _enrageBannerTimer = 0f;
            _dropToastTimer = 0f;
            _biomeBannerTimer = 0f;
            if (_hudRoot != null) _hudRoot.SetActive(false);
            if (_modeLabel != null) _modeLabel.gameObject.SetActive(false);
            if (_warnBox != null) _warnBox.gameObject.SetActive(false);
            if (_biomeBox != null) _biomeBox.gameObject.SetActive(false);
            if (_endRoot != null) _endRoot.SetActive(false);
            if (_dropToastLabel != null) _dropToastLabel.gameObject.SetActive(false);
        }

        public void UpdateLive(PlayerController player, ChaseDirector director)
        {
            if (_gameState == null || player == null) return;

            if (_hudRoot != null && !_hudRoot.activeSelf)
            {
                _hudRoot.SetActive(true);
            }
            if (_modeLabel != null && !_modeLabel.gameObject.activeSelf)
            {
                _modeLabel.gameObject.SetActive(true);
            }

            if (_gameState.IsSandbox)
            {
                _modeLabel.text = "沙盒模式";
                _modeLabel.color = DeepSeaThemeFactory.ColTitleJade;
            }
            else if (_gameState.IsPractice)
            {
                _modeLabel.text = "练习模式";
                _modeLabel.color = DeepSeaThemeFactory.ColAccentGold;
            }
            else if (_gameState.IsHardMode)
            {
                _modeLabel.text = "困难模式";
                _modeLabel.color = DeepSeaThemeFactory.ColTextDanger;
            }
            else
            {
                _modeLabel.text = "常规模式";
                _modeLabel.color = DeepSeaThemeFactory.ColTextBone;
            }

            _distLabel.text = $"{Mathf.RoundToInt(_gameState.DistanceUnits)} m";
            _scoreLabel.text = _gameState.Score.ToString();

            int maxCharge = Mathf.Clamp(_gameState.EffectiveDashChargeMax(), 1, MaxChargeCells);
            int curCharge = Mathf.Clamp(player.DashCharge, 0, maxCharge);
            bool dashing = player.IsDashing;
            bool full = curCharge >= maxCharge || dashing;

            float cellW = maxCharge == 3 ? 36f : Mathf.Floor((116f - (maxCharge - 1) * 4f) / maxCharge);
            float cellStride = maxCharge == 3 ? 40f : cellW + 4f;
            float tickX = -1f;

            for (int i = 0; i < _chargeCells.Length; i++)
            {
                if (_chargeCells[i] == null) continue;
                bool activeSlot = i < maxCharge;
                _chargeCells[i].gameObject.SetActive(activeSlot);
                if (!activeSlot) continue;

                RectTransform cRt = _chargeCells[i].rectTransform;
                float x0 = 10f + i * cellStride;
                cRt.anchoredPosition = new Vector2(x0, 0f);

                float ratio = dashing
                    ? Mathf.Clamp01(player.DashRatio * maxCharge - i)
                    : (i < curCharge ? 1f : 0f);

                if (ratio > 0.001f)
                {
                    float w = Mathf.Max(2f, Mathf.Floor((cellW * ratio) * 0.5f) * 2f);
                    cRt.sizeDelta = new Vector2(w, 14f);
                    _chargeCells[i].color = full
                        ? new Color(0.22f, 0.86f, 1.00f, 1f)
                        : new Color(0.14f, 0.58f, 0.86f, 0.98f);
                    if (_chargeSpecs[i] != null)
                    {
                        _chargeSpecs[i].gameObject.SetActive(true);
                        _chargeSpecs[i].color = full
                            ? new Color(0.94f, 1.00f, 1.00f, 0.96f)
                            : new Color(0.55f, 0.94f, 1.00f, 0.90f);
                    }
                    if (dashing && ratio < 1f)
                    {
                        tickX = x0 + w - 2f;
                    }
                }
                else
                {
                    cRt.sizeDelta = new Vector2(cellW, 14f);
                    _chargeCells[i].color = new Color(0.06f, 0.12f, 0.20f, 0.72f);
                    if (_chargeSpecs[i] != null) _chargeSpecs[i].gameObject.SetActive(false);
                }
            }

            if (_chargeEdgeTick != null)
            {
                _chargeEdgeTick.gameObject.SetActive(dashing && tickX >= 0f);
                if (tickX >= 0f)
                {
                    _chargeEdgeTick.anchoredPosition = new Vector2(tickX, 0f);
                }
            }

            bool ready = curCharge >= maxCharge && !dashing;
            _chargeReady = ready;
            if (_chargeFullGlow != null)
            {
                _chargeFullGlow.SetActive(ready);
            }
            if (_chargeSweepRt != null && !ready)
            {
                _chargeSweepRt.gameObject.SetActive(false);
            }
            if (_dashSpaceBadge != null) _dashSpaceBadge.SetActive(ready);
            if (_dashingBadge != null) _dashingBadge.SetActive(dashing);

            UpdateCoolerText(player);
            UpdateBossWarning(director);
        }

        private void Update()
        {
            float unscaledDt = Time.unscaledDeltaTime;
            float gameDt = Time.deltaTime;
            _animTime += unscaledDt;

            if (_enrageBannerTimer > 0f && gameDt > 0f)
            {
                _enrageBannerTimer = Mathf.Max(0f, _enrageBannerTimer - gameDt);
            }

            if (_dropToastTimer > 0f && gameDt > 0f)
            {
                _dropToastTimer = Mathf.Max(0f, _dropToastTimer - gameDt);
                if (_dropToastLabel != null)
                {
                    Color c = _dropToastLabel.color;
                    c.a = Mathf.Clamp01(_dropToastTimer / 0.6f);
                    _dropToastLabel.color = c;
                    if (_dropToastTimer <= 0f) _dropToastLabel.gameObject.SetActive(false);
                }
            }

            if (_dashSpaceBadge != null && _dashSpaceBadge.activeSelf && _dashSpaceText != null)
            {
                float sp = 0.5f + 0.5f * Mathf.Sin(_animTime * 5f);
                _dashSpaceText.color = Color.Lerp(new Color(0.65f, 0.96f, 1f, 1f), Color.white, sp);
            }
            if (_chargeFullGlow != null && _chargeFullGlow.activeSelf)
            {
                float glowA = 0.30f + 0.20f * Mathf.Sin(_animTime * 5f);
                Color glowCol = new Color(0.55f, 0.96f, 1f, glowA);
                for (int i = 0; i < _chargeFullGlowEdges.Length; i++)
                {
                    if (_chargeFullGlowEdges[i] != null) _chargeFullGlowEdges[i].color = glowCol;
                }
            }
            if (_chargeSweepRt != null)
            {
                float sweepPhase = Mathf.Repeat(_animTime, 1.65f) / 0.52f;
                bool sweepOn = _chargeReady && sweepPhase < 1f;
                _chargeSweepRt.gameObject.SetActive(sweepOn);
                if (sweepOn)
                {
                    _chargeSweepRt.anchoredPosition = new Vector2(Mathf.Lerp(-6f, 126f, sweepPhase), 0f);
                }
            }

            if (_biomeBox != null && _biomeBox.gameObject.activeSelf)
            {
                if (gameDt > 0f)
                {
                    _biomeBannerTimer -= gameDt;
                }
                if (_biomeBannerTimer <= 0f)
                {
                    _biomeBox.gameObject.SetActive(false);
                }
                else
                {
                    bool warnShown = _warnBox != null && _warnBox.gameObject.activeSelf;
                    _biomeBox.rectTransform.anchoredPosition = new Vector2(0f, warnShown ? -74f : -16f);
                    float elapsed = BiomeBannerTotalSec - _biomeBannerTimer;
                    float a = 1f;
                    if (elapsed < 0.32f) a = Mathf.Clamp01(elapsed / 0.32f);
                    else if (_biomeBannerTimer < 0.55f) a = Mathf.Clamp01(_biomeBannerTimer / 0.55f);
                    if (_biomeGroup != null) _biomeGroup.alpha = a;
                }
            }

            if (_warnBox != null && _warnBox.gameObject.activeSelf && _warnChase)
            {
                _warnAnimTime += unscaledDt;
                float p = 0.5f + 0.5f * Mathf.Sin(_warnAnimTime * 9f);
                _warnLabel.color = Color.Lerp(new Color(1f, 0.42f, 0.44f, 1f), new Color(1f, 0.88f, 0.88f, 1f), p);
            }

            if (_bossBarRoot != null && _bossBarRoot.activeSelf && _bossBarEnraged && _bossBarFrame != null)
            {
                float bp = 0.5f + 0.5f * Mathf.Sin(_animTime * 6f);
                _bossBarFrame.color = new Color(0.95f, 0.16f, 0.38f, 0.65f + 0.30f * bp);
            }

            if (_endPanelDelay > 0f)
            {
                if (_gameState == null || _gameState.Phase != GamePhase.Ended)
                {
                    _endPanelDelay = 0f;
                    if (_endRoot != null) _endRoot.SetActive(false);
                    return;
                }

                _endPanelDelay -= unscaledDt;
                if (_endPanelDelay <= 0f && _endRoot != null)
                {
                    _endRoot.SetActive(true);
                }
            }

            if (IsEndPanelVisible && _gameState != null && _gameState.Phase == GamePhase.Ended)
            {
                if (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetKeyDown(KeyCode.R))
                {
                    _audio?.PlaySfx("ui_confirm", -2.0f);
                    OnRetryRequested?.Invoke();
                }
                else if (Input.GetKeyDown(KeyCode.B))
                {
                    _audio?.PlaySfx("ui_confirm", -2.0f);
                    OnShopRequested?.Invoke();
                }
                else if (Input.GetKeyDown(KeyCode.Escape))
                {
                    _audio?.PlaySfx("ui_move", -2.0f);
                    OnMenuRequested?.Invoke();
                }
            }
        }

        private void OnDestroy()
        {
            UnbindEvents();
        }

        private void BindEvents()
        {
            if (_gameState == null) return;
            _gameState.OnReadyStarted += HandleReadyStarted;
            _gameState.OnRunStarted += HandleRunStarted;
            _gameState.OnMenuOpened += HandleMenuOpened;
            _gameState.OnRunEnded += HandleRunEnded;
            _gameState.OnBossEnragedStarted += HandleBossEnraged;
            _gameState.OnPlantDropped += HandlePlantDropped;
            _gameState.OnPlantPickupBlocked += HandlePlantPickupBlocked;
            _gameState.OnBiomeChanged += HandleBiomeChanged;
        }

        private void UnbindEvents()
        {
            if (_gameState == null) return;
            _gameState.OnReadyStarted -= HandleReadyStarted;
            _gameState.OnRunStarted -= HandleRunStarted;
            _gameState.OnMenuOpened -= HandleMenuOpened;
            _gameState.OnRunEnded -= HandleRunEnded;
            _gameState.OnBossEnragedStarted -= HandleBossEnraged;
            _gameState.OnPlantDropped -= HandlePlantDropped;
            _gameState.OnPlantPickupBlocked -= HandlePlantPickupBlocked;
            _gameState.OnBiomeChanged -= HandleBiomeChanged;
        }

        private void HandleReadyStarted()
        {
            DeepSeaThemeFactory.ClearUiSelection();
            HideAll();
        }

        private void HandleRunStarted()
        {
            DeepSeaThemeFactory.ClearUiSelection();
            _endPanelDelay = 0f;
            _enrageBannerTimer = 0f;
            _dropToastTimer = 0f;
            _biomeBannerTimer = 0f;
            if (_endRoot != null) _endRoot.SetActive(false);
            if (_warnBox != null) _warnBox.gameObject.SetActive(false);
            if (_biomeBox != null) _biomeBox.gameObject.SetActive(false);
            if (_dropToastLabel != null) _dropToastLabel.gameObject.SetActive(false);
            if (_hudRoot != null) _hudRoot.SetActive(true);
            if (_modeLabel != null) _modeLabel.gameObject.SetActive(true);
        }

        private void HandleMenuOpened()
        {
            HideAll();
        }

        private void HandleBossEnraged()
        {
            _enrageBannerTimer = 3.2f;
        }

        private void HandleBiomeChanged(string biomeId, string biomeName, string subtitle, int distM)
        {
            if (_biomeBox == null || _biomeLabel == null || string.IsNullOrEmpty(biomeName)) return;
            BiomeConfigSO cfg = _biomeCatalog != null ? _biomeCatalog.GetBiome(biomeId) : null;
            Color accent = cfg != null ? cfg.bannerAccent : DeepSeaThemeFactory.ColTitleJade;
            _biomeBox.color = new Color(accent.r, accent.g, accent.b, 0.90f);
            _biomeLabel.text = string.IsNullOrEmpty(subtitle)
                ? $"▶ {biomeName}（{distM} m）"
                : $"▶ {biomeName} · {subtitle}（{distM} m）";
            _biomeLabel.color = Color.Lerp(accent, Color.white, 0.35f);
            DeepSeaThemeFactory.FitPillToText(_biomeBox.rectTransform, _biomeLabel, 36f, 34f, 180f, 540f);
            _biomeBannerTimer = BiomeBannerTotalSec;
            if (_biomeGroup != null) _biomeGroup.alpha = 0f;
            _biomeBox.gameObject.SetActive(true);
        }

        private void HandlePlantDropped(string plantId, int _tot, int _cap)
        {
            if (_dropToastLabel == null) return;
            string pName = CoreCatalogs.GetPlantName(plantId);
            _dropToastLabel.text = $"有物品不小心滑落（{pName} -1）";
            _dropToastLabel.color = Color.white;
            _dropToastLabel.gameObject.SetActive(true);
            _dropToastTimer = 2.2f;
        }

        private void HandlePlantPickupBlocked(string _plantId, string reason)
        {
            if (_dropToastLabel == null || _gameState == null) return;
            _dropToastLabel.text = reason switch
            {
                "star_locked" => "星光藻格未解锁！回小店扩容鲸尾兜 Lv.1 后可采",
                "star_full" => $"星光藻专属格已满（{_gameState.GetPlantCount("star_algae")}/{_gameState.StarCap}）",
                _ => $"鲸尾兜常规格已满（{_gameState.BasicPlantsCount()}/{_gameState.BasicCap}）"
            };
            _dropToastLabel.color = new Color(1.0f, 0.90f, 0.52f, 1f);
            _dropToastLabel.gameObject.SetActive(true);
            _dropToastTimer = 2.4f;
        }

        private void HandleRunEnded(string reason, float distanceUnits, int score)
        {
            _pendingEndReason = reason;
            if (_warnBox != null) _warnBox.gameObject.SetActive(false);
            _enrageBannerTimer = 0f;
            _dropToastTimer = 0f;
            if (_dropToastLabel != null) _dropToastLabel.gameObject.SetActive(false);

            Color titleCol = DeepSeaThemeFactory.ColTextDanger;
            Sprite badge = _uiCatalog != null ? _uiCatalog.badgeWall : null;
            string titleStr = "被追上了";

            switch (reason)
            {
                case "caught_by_chaser":
                    titleStr = "黑鲸娘咬住了你";
                    titleCol = DeepSeaThemeFactory.ColTextDanger;
                    badge = _uiCatalog != null ? _uiCatalog.badgeBite : badge;
                    break;
                case "caught_by_boss_proj":
                    titleStr = "被狂暴黑鲸娘技能击中";
                    titleCol = DeepSeaThemeFactory.ColTextDanger;
                    badge = _uiCatalog != null ? _uiCatalog.badgeBite : badge;
                    break;
                case "caught_by_wall":
                    titleStr = "深渊水压吞没了你";
                    titleCol = DeepSeaThemeFactory.ColTitleJade;
                    badge = _uiCatalog != null ? _uiCatalog.badgeWall : badge;
                    break;
                case "fell_into_chasm":
                    titleStr = "坠入了无底深渊";
                    titleCol = DeepSeaThemeFactory.ColAccentGold;
                    badge = _uiCatalog != null ? _uiCatalog.badgeChasm : badge;
                    break;
            }

            _endTitle.text = titleStr;
            _endTitle.color = titleCol;
            if (_endBadge != null && badge != null) _endBadge.sprite = badge;

            int distM = Mathf.RoundToInt(distanceUnits);
            _endDistVal.text = $"{distM} m";
            _endScoreVal.text = score.ToString();

            if (_gameState != null && _gameState.IsSavableMode && _save != null)
            {
                (bool newDist, bool newScore) = _save.UpdateRecords(distM, score);
                _endDistBest.text = $"最佳 {_save.Settings.bestDistanceM} m";
                _endScoreBest.text = $"最佳 {_save.Settings.bestScore}";
                _endDistBest.gameObject.SetActive(true);
                _endScoreBest.gameObject.SetActive(true);
                _endDistNew.SetActive(newDist);
                _endScoreNew.SetActive(newScore);

                int pTot = _gameState.TotalPlants();
                if (pTot > 0 || _gameState.BossEnraged)
                {
                    string s = $"鲸尾兜收获 {_gameState.BasicPlantsCount()}/{_gameState.BasicCap}" +
                               $"（海带 {_gameState.GetPlantCount("kelp")} · 紫菜 {_gameState.GetPlantCount("nori")} · 海藻 {_gameState.GetPlantCount("seaweed")}）";
                    if (_gameState.StarCap > 0 || _gameState.GetPlantCount("star_algae") > 0)
                    {
                        s += $" · 星光藻 {_gameState.GetPlantCount("star_algae")}/{_gameState.StarCap}";
                    }
                    else if (_gameState.IsHardMode)
                    {
                        s += " · 星光藻(未解锁)";
                    }

                    if (_gameState.BossEnraged)
                    {
                        s += " · 已触发黑血狂暴";
                    }
                    _endNote.text = s;
                    _endNote.color = DeepSeaThemeFactory.ColTitleJade;
                    _endNote.gameObject.SetActive(true);
                }
                else
                {
                    _endNote.gameObject.SetActive(false);
                }
            }
            else
            {
                _endDistBest.gameObject.SetActive(false);
                _endScoreBest.gameObject.SetActive(false);
                _endDistNew.SetActive(false);
                _endScoreNew.SetActive(false);
                _endNote.text = "练习模式不计入最佳纪录";
                _endNote.color = DeepSeaThemeFactory.ColTextMuted;
                _endNote.gameObject.SetActive(true);
            }

            if (_endCardRt != null)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(_endCardRt);
            }

            _endPanelDelay = reason == "caught_by_chaser" ? 0.45f : 0f;
            if (_endPanelDelay <= 0f && _endRoot != null)
            {
                _endRoot.SetActive(true);
            }
        }

        private void UpdateCoolerText(PlayerController player)
        {
            if (_coolerLabel == null || _gameState == null) return;
            _coolerLabel.gameObject.SetActive(!_gameState.IsSandbox);
            if (_gameState.IsSandbox) return;

            int pt = _gameState.TotalPlants();
            int bt = _gameState.BasicPlantsCount();
            int starN = _gameState.GetPlantCount("star_algae");
            string shieldTag = player.BubbleShield > 0 ? $"   护盾×{player.BubbleShield}" : string.Empty;

            string buffTag = string.Empty;
            if (!string.IsNullOrEmpty(_gameState.ActiveRunBuff))
            {
                for (int i = 0; i < CoreCatalogs.Dishes.Count; i++)
                {
                    if (CoreCatalogs.Dishes[i].BuffId == _gameState.ActiveRunBuff)
                    {
                        buffTag = $"   套餐:{CoreCatalogs.Dishes[i].BuffName}";
                        break;
                    }
                }
            }

            string starPart = string.Empty;
            if (_gameState.StarCap > 0 || starN > 0)
            {
                starPart = $" · 星光藻 {starN}/{_gameState.StarCap}";
            }
            else if (_gameState.IsHardMode)
            {
                starPart = " · 星光藻(未解锁)";
            }

            if (pt > 0)
            {
                _coolerLabel.text = $"鲸尾兜 {bt}/{_gameState.BasicCap}（海带{_gameState.GetPlantCount("kelp")} 紫菜{_gameState.GetPlantCount("nori")} 海藻{_gameState.GetPlantCount("seaweed")}）{starPart}{shieldTag}{buffTag}";
            }
            else
            {
                _coolerLabel.text = $"鲸尾兜 0/{_gameState.BasicCap}{starPart}{shieldTag}{buffTag}";
            }

            _coolerLabel.color = bt >= _gameState.BasicCap
                ? new Color(1.0f, 0.86f, 0.45f, 1f)
                : new Color(0.64f, 0.92f, 0.80f, 1f);
        }

        private void UpdateBossWarning(ChaseDirector director)
        {
            if (_warnBox == null || _gameState == null) return;

            if (_gameState.IsSandbox || _gameState.IsPractice || !_gameState.IsRunning || director == null)
            {
                _warnBox.gameObject.SetActive(false);
                _warnChase = false;
                if (_bossBarRoot != null) _bossBarRoot.SetActive(false);
                return;
            }

            if (_enrageBannerTimer > 0f)
            {
                SetWarnPanel(true, true, "黑鲸娘锁血狂暴！深渊水压已散去！", 0, true, true);
                return;
            }

            if (director.InBarrage)
            {
                SetWarnPanel(true, true, "注意小心右侧敌对飞行物", 0, true, true);
                return;
            }

            if (director.InChase)
            {
                string lbl = _gameState.BossEnraged ? "黑鲸娘 · 狂暴" : "黑鲸娘";
                SetWarnPanel(true, true, lbl, _gameState.BossHp, _gameState.BossEnraged, _gameState.IsHardMode);
                return;
            }

            if (_gameState.BossEnraged)
            {
                int cd2 = Mathf.Max(1, Mathf.CeilToInt(director.CountdownSeconds));
                SetWarnPanel(false, true, $"锁血狂暴 · {cd2} 秒后下波突袭", 0, true, true);
                _warnLabel.color = DeepSeaThemeFactory.ColTextDanger;
                return;
            }

            float cd = director.CountdownSeconds;
            if (cd <= 5.0f)
            {
                int secs = Mathf.Max(1, Mathf.CeilToInt(cd));
                SetWarnPanel(false, false, $"黑鲸娘将在 {secs} 秒后袭来", _gameState.BossHp, false, false);
                _warnLabel.color = DeepSeaThemeFactory.ColAccentGold;
                return;
            }

            _warnChase = false;
            _warnBox.gameObject.SetActive(false);
        }

        private void SetWarnPanel(bool chasePulse, bool crimson, string text, int hp, bool enraged, bool showBar)
        {
            _warnChase = chasePulse;
            _warnLabel.text = text;
            if (_warnIcon != null && _uiCatalog != null)
            {
                _warnIcon.sprite = crimson ? _uiCatalog.iconWarnChase : _uiCatalog.iconWarnAmber;
            }

            if (_uiCatalog != null)
            {
                Sprite rib = crimson ? _uiCatalog.warnRibbonCrimson : _uiCatalog.warnRibbonAmber;
                if (rib != null) _warnBox.sprite = rib;
            }

            if (_bossBarRoot != null)
            {
                _bossBarRoot.SetActive(showBar);
                _bossBarEnraged = enraged;
                if (showBar)
                {
                    if (_bossBarFrame != null && !enraged)
                    {
                        _bossBarFrame.color = new Color(0.92f, 0.44f, 0.48f, 0.75f);
                    }
                    if (_bossBarPit != null)
                    {
                        _bossBarPit.color = enraged
                            ? new Color(0.06f, 0.02f, 0.08f, 0.96f)
                            : new Color(0.03f, 0.04f, 0.08f, 0.88f);
                    }

                    if (_bossEnrageStripesGo != null)
                    {
                        _bossEnrageStripesGo.SetActive(enraged);
                    }

                    int maxHp = Mathf.Max(1, _gameState.BossMaxHp);
                    for (int i = 0; i < _bossHpSegs.Length; i++)
                    {
                        if (_bossHpSegs[i] == null) continue;
                        _bossHpSegs[i].gameObject.SetActive(!enraged && i < maxHp);
                        if (enraged) continue;
                        if (i < hp)
                        {
                            _bossHpSegs[i].color = new Color(0.94f, 0.22f, 0.28f, 0.96f);
                            if (_bossHpSpecs[i] != null) _bossHpSpecs[i].gameObject.SetActive(true);
                        }
                        else
                        {
                            _bossHpSegs[i].color = new Color(0.18f, 0.08f, 0.10f, 0.65f);
                            if (_bossHpSpecs[i] != null) _bossHpSpecs[i].gameObject.SetActive(false);
                        }
                    }
                }
            }

            _warnBox.gameObject.SetActive(true);
        }

        private void BuildUi()
        {
            for (int i = transform.childCount - 1; i >= 0; i--) Destroy(transform.GetChild(i).gameObject);

            _canvas = DeepSeaThemeFactory.ConfigureScreenCanvas(gameObject, 10, addRaycaster: true);

            BuildTopLeftHud();
            BuildTopCenterBanners();
            BuildDeathPanel();
        }

        private void BuildTopLeftHud()
        {
            _hudRoot = DeepSeaThemeFactory.CreateUiObject("HudTopLeft", transform);
            var rt = _hudRoot.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(20f, -14f);
            rt.sizeDelta = new Vector2(560f, 150f);

            var vlg = _hudRoot.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 6f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = false;
            vlg.childForceExpandHeight = false;

            // Row 1: "距离 0 m" + "得分 0" (exact Godot HUD.gd pairing)
            GameObject r1 = DeepSeaThemeFactory.CreateUiObject("RowMetrics", _hudRoot.transform);
            var r1Le = r1.AddComponent<LayoutElement>();
            r1Le.minHeight = 32f;
            r1Le.preferredHeight = 32f;
            r1Le.flexibleHeight = 0f;
            var h1 = r1.AddComponent<HorizontalLayoutGroup>();
            h1.spacing = 22f;
            h1.childAlignment = TextAnchor.MiddleLeft;
            h1.childControlWidth = true;
            h1.childControlHeight = true;
            h1.childForceExpandWidth = false;
            h1.childForceExpandHeight = false;

            GameObject distPair = DeepSeaThemeFactory.CreateUiObject("DistPair", r1.transform);
            var dh = distPair.AddComponent<HorizontalLayoutGroup>();
            dh.spacing = 7f;
            dh.childAlignment = TextAnchor.MiddleLeft;
            dh.childControlWidth = true;
            dh.childControlHeight = true;
            dh.childForceExpandWidth = false;
            dh.childForceExpandHeight = false;

            TMP_Text distCap = DeepSeaThemeFactory.CreateLabel("DistCap", distPair.transform, _uiCatalog, "距离", 14, DeepSeaThemeFactory.ColTextMuted, TextAlignmentOptions.Left, false, false);
            distCap.overflowMode = TextOverflowModes.Overflow;
            DeepSeaThemeFactory.ApplyCrispOutline(distCap);

            _distLabel = DeepSeaThemeFactory.CreateLabel("Dist", distPair.transform, _uiCatalog, "0 m", 24, DeepSeaThemeFactory.ColTextBone, TextAlignmentOptions.Left, true, false);
            _distLabel.overflowMode = TextOverflowModes.Overflow;
            DeepSeaThemeFactory.ApplyCrispOutline(_distLabel);

            GameObject scorePair = DeepSeaThemeFactory.CreateUiObject("ScorePair", r1.transform);
            var sh = scorePair.AddComponent<HorizontalLayoutGroup>();
            sh.spacing = 7f;
            sh.childAlignment = TextAnchor.MiddleLeft;
            sh.childControlWidth = true;
            sh.childControlHeight = true;
            sh.childForceExpandWidth = false;
            sh.childForceExpandHeight = false;

            TMP_Text scoreCap = DeepSeaThemeFactory.CreateLabel("ScoreCap", scorePair.transform, _uiCatalog, "得分", 14, DeepSeaThemeFactory.ColAccentGold, TextAlignmentOptions.Left, false, false);
            scoreCap.overflowMode = TextOverflowModes.Overflow;
            DeepSeaThemeFactory.ApplyCrispOutline(scoreCap);

            _scoreLabel = DeepSeaThemeFactory.CreateLabel("Score", scorePair.transform, _uiCatalog, "0", 24, DeepSeaThemeFactory.ColAccentGold, TextAlignmentOptions.Left, true, false);
            _scoreLabel.overflowMode = TextOverflowModes.Overflow;
            DeepSeaThemeFactory.ApplyCrispOutline(_scoreLabel);

            // Top-right mode badge matching Godot HUD layout
            _modeLabel = DeepSeaThemeFactory.CreateLabel("HudModeTopRight", transform, _uiCatalog, "常规模式", 14, DeepSeaThemeFactory.ColTextBone, TextAlignmentOptions.Right, false, false);
            _modeLabel.overflowMode = TextOverflowModes.Overflow;
            DeepSeaThemeFactory.ApplyCrispOutline(_modeLabel);
            var modeRt = _modeLabel.GetComponent<RectTransform>();
            modeRt.anchorMin = new Vector2(1f, 1f);
            modeRt.anchorMax = new Vector2(1f, 1f);
            modeRt.pivot = new Vector2(1f, 1f);
            modeRt.anchoredPosition = new Vector2(-22f, -16f);
            modeRt.sizeDelta = new Vector2(180f, 26f);

            // Row 2: Dash charge tube
            GameObject r2 = DeepSeaThemeFactory.CreateUiObject("RowDash", _hudRoot.transform);
            var r2Le = r2.AddComponent<LayoutElement>();
            r2Le.minHeight = 28f;
            r2Le.preferredHeight = 28f;
            r2Le.flexibleHeight = 0f;
            var h2 = r2.AddComponent<HorizontalLayoutGroup>();
            h2.spacing = 8f;
            h2.childAlignment = TextAnchor.MiddleLeft;
            h2.childControlWidth = true;
            h2.childControlHeight = true;
            h2.childForceExpandWidth = false;
            h2.childForceExpandHeight = false;

            GameObject tubeGo = DeepSeaThemeFactory.CreateUiObject("ChargeTube", r2.transform);
            tubeGo.AddComponent<LayoutElement>().preferredWidth = 136f;
            tubeGo.GetComponent<LayoutElement>().preferredHeight = 26f;
            var tubeBg = tubeGo.AddComponent<Image>();
            tubeBg.sprite = _uiCatalog != null ? _uiCatalog.dashTubeBase : DeepSeaThemeFactory.WhitePixelSprite;
            tubeBg.color = _uiCatalog != null && _uiCatalog.dashTubeBase != null ? Color.white : new Color(0.05f, 0.10f, 0.16f, 0.9f);
            tubeBg.raycastTarget = false;

            for (int i = 0; i < MaxChargeCells; i++)
            {
                GameObject cGo = DeepSeaThemeFactory.CreateUiObject($"Cell_{i}", tubeGo.transform);
                var cRt = cGo.GetComponent<RectTransform>();
                cRt.anchorMin = new Vector2(0f, 0.5f);
                cRt.anchorMax = new Vector2(0f, 0.5f);
                cRt.pivot = new Vector2(0f, 0.5f);
                cRt.anchoredPosition = new Vector2(10f + i * 40f, 0f);
                cRt.sizeDelta = new Vector2(36f, 14f);
                var cImg = cGo.AddComponent<Image>();
                cImg.sprite = DeepSeaThemeFactory.WhitePixelSprite;
                cImg.raycastTarget = false;
                _chargeCells[i] = cImg;

                // Top specular pixel band mirroring Godot ChargeBar LCD highlight
                GameObject specGo = DeepSeaThemeFactory.CreateUiObject("Spec", cGo.transform);
                var specRt = specGo.GetComponent<RectTransform>();
                specRt.anchorMin = new Vector2(0f, 1f);
                specRt.anchorMax = new Vector2(1f, 1f);
                specRt.pivot = new Vector2(0.5f, 1f);
                specRt.anchoredPosition = Vector2.zero;
                specRt.sizeDelta = new Vector2(0f, 3f);
                var specImg = specGo.AddComponent<Image>();
                specImg.sprite = DeepSeaThemeFactory.WhitePixelSprite;
                specImg.color = new Color(0.94f, 1f, 1f, 0.9f);
                specImg.raycastTarget = false;
                _chargeSpecs[i] = specImg;
            }

            GameObject tickGo = DeepSeaThemeFactory.CreateUiObject("DrainEdgeTick", tubeGo.transform);
            _chargeEdgeTick = tickGo.GetComponent<RectTransform>();
            _chargeEdgeTick.anchorMin = new Vector2(0f, 0.5f);
            _chargeEdgeTick.anchorMax = new Vector2(0f, 0.5f);
            _chargeEdgeTick.pivot = new Vector2(0f, 0.5f);
            _chargeEdgeTick.sizeDelta = new Vector2(2f, 14f);
            var tickImg = tickGo.AddComponent<Image>();
            tickImg.sprite = DeepSeaThemeFactory.WhitePixelSprite;
            tickImg.color = new Color(1f, 1f, 1f, 0.96f);
            tickImg.raycastTarget = false;
            tickGo.SetActive(false);

            // Slanted cyan-white specular sweep across cells when charge is full (mirrors Godot ChargeBar sweep)
            RectTransform sweepMaskRt = DeepSeaThemeFactory.CreateFullRect("SweepMask", tubeGo.transform);
            sweepMaskRt.offsetMin = new Vector2(10f, 6f);
            sweepMaskRt.offsetMax = new Vector2(-10f, -6f);
            sweepMaskRt.gameObject.AddComponent<RectMask2D>();
            GameObject sweepGo = DeepSeaThemeFactory.CreateUiObject("SweepBar", sweepMaskRt);
            _chargeSweepRt = sweepGo.GetComponent<RectTransform>();
            _chargeSweepRt.anchorMin = new Vector2(0f, 0.5f);
            _chargeSweepRt.anchorMax = new Vector2(0f, 0.5f);
            _chargeSweepRt.pivot = new Vector2(0.5f, 0.5f);
            _chargeSweepRt.sizeDelta = new Vector2(8f, 22f);
            _chargeSweepRt.localEulerAngles = new Vector3(0f, 0f, -22f);
            var sweepImg = sweepGo.AddComponent<Image>();
            sweepImg.sprite = DeepSeaThemeFactory.WhitePixelSprite;
            sweepImg.color = new Color(1f, 1f, 1f, 0.58f);
            sweepImg.raycastTarget = false;
            sweepGo.SetActive(false);

            if (_uiCatalog != null && _uiCatalog.dashTubeOverlay != null)
            {
                var ovGo = DeepSeaThemeFactory.CreateFullRect("Overlay", tubeGo.transform);
                var ovImg = ovGo.gameObject.AddComponent<Image>();
                ovImg.sprite = _uiCatalog.dashTubeOverlay;
                ovImg.raycastTarget = false;
            }

            GameObject glowGo = DeepSeaThemeFactory.CreateUiObject("FullGlow", tubeGo.transform);
            var glowRt = glowGo.GetComponent<RectTransform>();
            glowRt.anchorMin = Vector2.zero;
            glowRt.anchorMax = Vector2.one;
            glowRt.offsetMin = new Vector2(8f, 4f);
            glowRt.offsetMax = new Vector2(-8f, -4f);
            _chargeFullGlow = glowGo;
            _chargeFullGlowEdges[0] = CreateBorderEdge("Top", glowRt, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -2f), Vector2.zero);
            _chargeFullGlowEdges[1] = CreateBorderEdge("Bottom", glowRt, Vector2.zero, new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, 2f));
            _chargeFullGlowEdges[2] = CreateBorderEdge("Left", glowRt, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, new Vector2(2f, 0f));
            _chargeFullGlowEdges[3] = CreateBorderEdge("Right", glowRt, new Vector2(1f, 0f), Vector2.one, new Vector2(-2f, 0f), Vector2.zero);
            glowGo.SetActive(false);

            RectTransform spCap = DeepSeaThemeFactory.CreateKeycap("SpaceReady", r2.transform, _uiCatalog, "SPACE", true, 12);
            _dashSpaceBadge = spCap.gameObject;
            _dashSpaceText = spCap.GetComponentInChildren<TMP_Text>();
            _dashSpaceBadge.SetActive(false);

            TMP_Text dashingLbl = DeepSeaThemeFactory.CreateLabel("DashingTag", r2.transform, _uiCatalog, "冲刺中!", 14, DeepSeaThemeFactory.ColTitleJade, TextAlignmentOptions.Left, false, false);
            dashingLbl.overflowMode = TextOverflowModes.Overflow;
            DeepSeaThemeFactory.ApplyCrispOutline(dashingLbl);
            dashingLbl.gameObject.AddComponent<LayoutElement>().preferredWidth = 76f;
            dashingLbl.GetComponent<LayoutElement>().preferredHeight = 24f;
            _dashingBadge = dashingLbl.gameObject;
            _dashingBadge.SetActive(false);

            // Row 3: Whale tail bag cooler
            _coolerLabel = DeepSeaThemeFactory.CreateLabel("Cooler", _hudRoot.transform, _uiCatalog, "鲸尾兜 0/3", 14, new Color(0.64f, 0.92f, 0.80f, 1f), TextAlignmentOptions.Left, false, false);
            _coolerLabel.overflowMode = TextOverflowModes.Overflow;
            DeepSeaThemeFactory.ApplyCrispOutline(_coolerLabel);
            _coolerLabel.gameObject.AddComponent<LayoutElement>().preferredHeight = 22f;

            // Row 4: Drop / blocked toast
            _dropToastLabel = DeepSeaThemeFactory.CreateLabel("DropToast", _hudRoot.transform, _uiCatalog, string.Empty, 14, Color.white, TextAlignmentOptions.Left, false, false);
            _dropToastLabel.overflowMode = TextOverflowModes.Overflow;
            DeepSeaThemeFactory.ApplyCrispOutline(_dropToastLabel);
            _dropToastLabel.gameObject.AddComponent<LayoutElement>().preferredHeight = 22f;
            _dropToastLabel.gameObject.SetActive(false);
        }

        private static Image CreateBorderEdge(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
        {
            var go = DeepSeaThemeFactory.CreateUiObject(name, parent);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;
            var img = go.AddComponent<Image>();
            img.sprite = DeepSeaThemeFactory.WhitePixelSprite;
            img.color = new Color(0.55f, 0.96f, 1f, 0.4f);
            img.raycastTarget = false;
            return img;
        }

        private void BuildTopCenterBanners()
        {
            // Boss Warning Box
            _warnBox = DeepSeaThemeFactory.CreateSlicedPanel("BossWarnBox", transform, _uiCatalog != null ? _uiCatalog.warnRibbonAmber : null, Color.white, false);
            RectTransform wrt = _warnBox.rectTransform;
            wrt.anchorMin = new Vector2(0.5f, 1f);
            wrt.anchorMax = new Vector2(0.5f, 1f);
            wrt.pivot = new Vector2(0.5f, 1f);
            wrt.anchoredPosition = new Vector2(0f, -12f);
            wrt.sizeDelta = new Vector2(440f, 0f);

            var warnCsf = _warnBox.gameObject.AddComponent<ContentSizeFitter>();
            warnCsf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            warnCsf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var wvlg = _warnBox.gameObject.AddComponent<VerticalLayoutGroup>();
            wvlg.padding = new RectOffset(16, 16, 8, 8);
            wvlg.spacing = 4f;
            wvlg.childAlignment = TextAnchor.MiddleCenter;
            wvlg.childControlWidth = true;
            wvlg.childControlHeight = true;
            wvlg.childForceExpandHeight = false;

            GameObject rowGo = DeepSeaThemeFactory.CreateUiObject("WarnRow", _warnBox.transform);
            rowGo.AddComponent<LayoutElement>().preferredHeight = 26f;
            var rh = rowGo.AddComponent<HorizontalLayoutGroup>();
            rh.spacing = 8f;
            rh.childAlignment = TextAnchor.MiddleCenter;
            rh.childControlWidth = true;
            rh.childControlHeight = true;
            rh.childForceExpandWidth = false;
            rh.childForceExpandHeight = false;

            GameObject iconGo = DeepSeaThemeFactory.CreateUiObject("Icon", rowGo.transform);
            var iconLe = iconGo.AddComponent<LayoutElement>();
            iconLe.minWidth = 26f;
            iconLe.preferredWidth = 26f;
            iconLe.minHeight = 26f;
            iconLe.preferredHeight = 26f;
            _warnIcon = iconGo.AddComponent<Image>();
            _warnIcon.sprite = _uiCatalog != null ? _uiCatalog.iconWarnAmber : DeepSeaThemeFactory.WhitePixelSprite;
            _warnIcon.preserveAspect = true;
            _warnIcon.raycastTarget = false;

            _warnLabel = DeepSeaThemeFactory.CreateLabel("WarnText", rowGo.transform, _uiCatalog, string.Empty, 19, DeepSeaThemeFactory.ColAccentGold, TextAlignmentOptions.Center, true, false);
            _warnLabel.overflowMode = TextOverflowModes.Overflow;
            DeepSeaThemeFactory.ApplyCrispOutline(_warnLabel);

            // BossHpBar matching Godot HUD.gd (260x12 dark pit, pink-tinted frame, crimson segmented fill + top highlight)
            _bossBarRoot = DeepSeaThemeFactory.CreateUiObject("BossHpBar", _warnBox.transform);
            var barLe = _bossBarRoot.AddComponent<LayoutElement>();
            barLe.layoutPriority = 10;
            barLe.minWidth = 260f;
            barLe.preferredWidth = 260f;
            barLe.flexibleWidth = 0f;
            barLe.minHeight = 12f;
            barLe.preferredHeight = 12f;
            barLe.flexibleHeight = 0f;

            _bossBarFrame = _bossBarRoot.AddComponent<Image>();
            _bossBarFrame.sprite = DeepSeaThemeFactory.WhitePixelSprite;
            _bossBarFrame.color = new Color(0.92f, 0.44f, 0.48f, 0.75f);
            _bossBarFrame.raycastTarget = false;

            RectTransform pitRt = DeepSeaThemeFactory.CreateFullRect("Pit", _bossBarRoot.transform);
            pitRt.offsetMin = new Vector2(1.5f, 1.5f);
            pitRt.offsetMax = new Vector2(-1.5f, -1.5f);
            _bossBarPit = pitRt.gameObject.AddComponent<Image>();
            _bossBarPit.sprite = DeepSeaThemeFactory.WhitePixelSprite;
            _bossBarPit.color = new Color(0.03f, 0.04f, 0.08f, 0.88f);
            _bossBarPit.raycastTarget = false;

            var bh = pitRt.gameObject.AddComponent<HorizontalLayoutGroup>();
            bh.padding = new RectOffset(2, 2, 2, 2);
            bh.spacing = 4f;
            bh.childControlWidth = true;
            bh.childControlHeight = true;
            bh.childForceExpandWidth = true;
            bh.childForceExpandHeight = true;

            for (int i = 0; i < 3; i++)
            {
                GameObject sGo = DeepSeaThemeFactory.CreateUiObject($"HpSeg_{i}", pitRt);
                var sImg = sGo.AddComponent<Image>();
                sImg.sprite = DeepSeaThemeFactory.WhitePixelSprite;
                sImg.raycastTarget = false;
                _bossHpSegs[i] = sImg;

                RectTransform specRt = DeepSeaThemeFactory.CreateFullRect("Spec", sGo.transform);
                specRt.anchorMin = new Vector2(0f, 1f);
                specRt.anchorMax = new Vector2(1f, 1f);
                specRt.pivot = new Vector2(0.5f, 1f);
                specRt.offsetMin = new Vector2(0f, -2.5f);
                specRt.offsetMax = Vector2.zero;
                var specImg = specRt.gameObject.AddComponent<Image>();
                specImg.sprite = DeepSeaThemeFactory.WhitePixelSprite;
                specImg.color = new Color(1.0f, 0.62f, 0.64f, 0.75f);
                specImg.raycastTarget = false;
                _bossHpSpecs[i] = specImg;
            }

            // Enraged lock stripes overlay inside Pit matching Godot BossHpBar lock pattern
            _bossEnrageStripesGo = DeepSeaThemeFactory.CreateUiObject("EnrageStripes", pitRt);
            var esRt = _bossEnrageStripesGo.GetComponent<RectTransform>();
            esRt.anchorMin = Vector2.zero;
            esRt.anchorMax = Vector2.one;
            esRt.offsetMin = new Vector2(2f, 1.5f);
            esRt.offsetMax = new Vector2(-2f, -1.5f);
            for (float sx = 2f; sx < 248f; sx += 14f)
            {
                var stGo = DeepSeaThemeFactory.CreateUiObject("Stripe", esRt);
                var stRt = stGo.GetComponent<RectTransform>();
                stRt.anchorMin = new Vector2(0f, 0f);
                stRt.anchorMax = new Vector2(0f, 1f);
                stRt.pivot = new Vector2(0f, 0.5f);
                stRt.anchoredPosition = new Vector2(sx, 0f);
                stRt.sizeDelta = new Vector2(6f, 0f);
                var stImg = stGo.AddComponent<Image>();
                stImg.sprite = DeepSeaThemeFactory.WhitePixelSprite;
                stImg.color = new Color(0.16f, 0.04f, 0.14f, 0.72f);
                stImg.raycastTarget = false;
            }
            _bossEnrageStripesGo.SetActive(false);

            _warnBox.gameObject.SetActive(false);

            // Biome Switch Ribbon (accent-bordered flat panel matching Godot HUD.gd)
            _biomeBox = DeepSeaThemeFactory.CreateSlicedPanel("BiomeRibbon", transform, null, new Color(0.35f, 0.88f, 0.98f, 0.90f), false);
            RectTransform brt = _biomeBox.rectTransform;
            brt.anchorMin = new Vector2(0.5f, 1f);
            brt.anchorMax = new Vector2(0.5f, 1f);
            brt.pivot = new Vector2(0.5f, 1f);
            brt.anchoredPosition = new Vector2(0f, -16f);
            brt.sizeDelta = new Vector2(360f, 34f);
            _biomeGroup = _biomeBox.gameObject.AddComponent<CanvasGroup>();

            RectTransform bioInnerRt = DeepSeaThemeFactory.CreateFullRect("Inner", _biomeBox.transform);
            bioInnerRt.offsetMin = new Vector2(2f, 2f);
            bioInnerRt.offsetMax = new Vector2(-2f, -2f);
            var bioInnerImg = bioInnerRt.gameObject.AddComponent<Image>();
            bioInnerImg.sprite = DeepSeaThemeFactory.WhitePixelSprite;
            bioInnerImg.color = new Color(0.035f, 0.075f, 0.135f, 0.92f);
            bioInnerImg.raycastTarget = false;

            _biomeLabel = DeepSeaThemeFactory.CreateLabel("Label", _biomeBox.transform, _uiCatalog, string.Empty, 16, DeepSeaThemeFactory.ColTextBone, TextAlignmentOptions.Center, true, false);
            _biomeLabel.overflowMode = TextOverflowModes.Overflow;
            DeepSeaThemeFactory.ApplyCrispOutline(_biomeLabel);
            RectTransform blRt = _biomeLabel.rectTransform;
            blRt.anchorMin = Vector2.zero;
            blRt.anchorMax = Vector2.one;
            blRt.offsetMin = new Vector2(14f, 4f);
            blRt.offsetMax = new Vector2(-14f, -4f);
            _biomeBox.gameObject.SetActive(false);
        }

        private void BuildDeathPanel()
        {
            _endRoot = DeepSeaThemeFactory.CreateFullRect("DeathSettlement", transform).gameObject;
            DeepSeaThemeFactory.CreateDimOverlay("Dim", _endRoot.transform, new Color(0.01f, 0.03f, 0.08f, 0.60f), true);

            Image card = DeepSeaThemeFactory.CreateSlicedPanel("Card", _endRoot.transform, _uiCatalog != null ? _uiCatalog.panelFrame : null, Color.white, true);
            _endCardRt = card.rectTransform;
            _endCardRt.anchorMin = new Vector2(0.5f, 0.5f);
            _endCardRt.anchorMax = new Vector2(0.5f, 0.5f);
            _endCardRt.pivot = new Vector2(0.5f, 0.5f);
            _endCardRt.anchoredPosition = new Vector2(0f, -10f);
            _endCardRt.sizeDelta = new Vector2(548f, 0f);

            var endCsf = card.gameObject.AddComponent<ContentSizeFitter>();
            endCsf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            endCsf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var vlg = card.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(32, 32, 34, 24);
            vlg.spacing = 14f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            _endTitle = DeepSeaThemeFactory.CreateLabel("Title", card.transform, _uiCatalog, "被追上了", 26, DeepSeaThemeFactory.ColTextDanger, TextAlignmentOptions.Center, true);
            _endTitle.gameObject.AddComponent<LayoutElement>().preferredHeight = 32f;

            // Two stat slots
            GameObject colsGo = DeepSeaThemeFactory.CreateUiObject("StatCols", card.transform);
            colsGo.AddComponent<LayoutElement>().preferredHeight = 108f;
            var chlg = colsGo.AddComponent<HorizontalLayoutGroup>();
            chlg.spacing = 16f;
            chlg.childControlWidth = true;
            chlg.childControlHeight = true;
            chlg.childForceExpandWidth = true;

            BuildStatSlot(colsGo.transform, "本次距离", false, out _endDistVal, out _endDistBest, out _endDistNew);
            BuildStatSlot(colsGo.transform, "本次得分", true, out _endScoreVal, out _endScoreBest, out _endScoreNew);

            _endNote = DeepSeaThemeFactory.CreateLabel("Note", card.transform, _uiCatalog, string.Empty, 13, DeepSeaThemeFactory.ColTitleJade, TextAlignmentOptions.Center);
            _endNote.gameObject.AddComponent<LayoutElement>().preferredHeight = 22f;

            // Bottom keycap action strip matching Godot HUD.gd ([R] 重新开始  [B] 鲸堡小店  [ESC] 回主界面)
            GameObject btnRow = DeepSeaThemeFactory.CreateUiObject("Actions", card.transform);
            btnRow.AddComponent<LayoutElement>().preferredHeight = 30f;
            var bh = btnRow.AddComponent<HorizontalLayoutGroup>();
            bh.spacing = 22f;
            bh.childAlignment = TextAnchor.MiddleCenter;
            bh.childControlWidth = true;
            bh.childControlHeight = true;
            bh.childForceExpandWidth = false;
            bh.childForceExpandHeight = false;

            CreateDeathKeyAction(btnRow.transform, "BtnRetry", "R", "重新开始", false, DeepSeaThemeFactory.ColTextBone, () =>
            {
                _audio?.PlaySfx("ui_confirm", -2.0f);
                OnRetryRequested?.Invoke();
            });
            CreateDeathKeyAction(btnRow.transform, "BtnShop", "B", "鲸堡小店", true, DeepSeaThemeFactory.ColTitleJade, () =>
            {
                _audio?.PlaySfx("ui_confirm", -2.0f);
                OnShopRequested?.Invoke();
            });
            CreateDeathKeyAction(btnRow.transform, "BtnMenu", "ESC", "回主界面", false, DeepSeaThemeFactory.ColTextBone, () =>
            {
                _audio?.PlaySfx("ui_move", -2.0f);
                OnMenuRequested?.Invoke();
            });

            // Top overlapping cause badge rendered LAST so it sits cleanly astride the top stone rim
            GameObject badgeGo = DeepSeaThemeFactory.CreateUiObject("CauseBadge", card.transform);
            badgeGo.AddComponent<LayoutElement>().ignoreLayout = true;
            var brt = badgeGo.GetComponent<RectTransform>();
            brt.anchorMin = new Vector2(0.5f, 1f);
            brt.anchorMax = new Vector2(0.5f, 1f);
            brt.pivot = new Vector2(0.5f, 0.5f);
            brt.anchoredPosition = new Vector2(0f, 0f);
            brt.sizeDelta = new Vector2(52f, 44f);
            _endBadge = badgeGo.AddComponent<Image>();
            _endBadge.preserveAspect = true;
            _endBadge.raycastTarget = false;
            badgeGo.transform.SetAsLastSibling();

            _endRoot.SetActive(false);
        }

        private void CreateDeathKeyAction(
            Transform parent,
            string name,
            string keyLabel,
            string actionText,
            bool cyanKey,
            Color textColor,
            Action onClick)
        {
            GameObject pairGo = DeepSeaThemeFactory.CreateUiObject(name, parent);
            var h = pairGo.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 8f;
            h.childAlignment = TextAnchor.MiddleCenter;
            h.childControlWidth = true;
            h.childControlHeight = true;
            h.childForceExpandWidth = false;
            h.childForceExpandHeight = false;

            var hitImg = pairGo.AddComponent<Image>();
            hitImg.sprite = DeepSeaThemeFactory.WhitePixelSprite;
            hitImg.color = new Color(0f, 0f, 0f, 0f);
            hitImg.raycastTarget = true;
            var btn = pairGo.AddComponent<Button>();
            btn.targetGraphic = hitImg;
            btn.transition = Selectable.Transition.None;
            var nav = btn.navigation;
            nav.mode = Navigation.Mode.None;
            btn.navigation = nav;
            btn.onClick.AddListener(() =>
            {
                DeepSeaThemeFactory.ClearUiSelection();
                onClick?.Invoke();
            });
            if (_audio != null)
            {
                var hook = pairGo.AddComponent<UiButtonAudioHook>();
                hook.Initialize(btn, _audio);
            }

            DeepSeaThemeFactory.CreateKeycap("Cap", pairGo.transform, _uiCatalog, keyLabel, cyanKey, 13);
            TMP_Text lbl = DeepSeaThemeFactory.CreateLabel("Txt", pairGo.transform, _uiCatalog, actionText, 15, textColor, TextAlignmentOptions.Left, false, false);
            lbl.overflowMode = TextOverflowModes.Overflow;
        }

        private void BuildStatSlot(
            Transform parent,
            string caption,
            bool goldStyle,
            out TMP_Text valueLbl,
            out TMP_Text bestLbl,
            out GameObject newBadge)
        {
            Image slot = DeepSeaThemeFactory.CreateSlicedPanel($"Slot_{caption}", parent, _uiCatalog != null ? _uiCatalog.statSlot : null, Color.white, false);
            var vlg = slot.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(14, 14, 10, 10);
            vlg.spacing = 3f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            Color capCol = goldStyle ? DeepSeaThemeFactory.ColAccentGold : DeepSeaThemeFactory.ColTextMuted;
            Color valCol = goldStyle ? DeepSeaThemeFactory.ColAccentGold : DeepSeaThemeFactory.ColTextBone;

            TMP_Text cap = DeepSeaThemeFactory.CreateLabel("Caption", slot.transform, _uiCatalog, caption, 13, capCol, TextAlignmentOptions.Center, false, false);
            cap.gameObject.AddComponent<LayoutElement>().preferredHeight = 18f;

            valueLbl = DeepSeaThemeFactory.CreateLabel("Val", slot.transform, _uiCatalog, "0", 32, valCol, TextAlignmentOptions.Center, true, false);
            valueLbl.overflowMode = TextOverflowModes.Overflow;
            valueLbl.gameObject.AddComponent<LayoutElement>().preferredHeight = 38f;

            GameObject botRow = DeepSeaThemeFactory.CreateUiObject("BestRow", slot.transform);
            botRow.AddComponent<LayoutElement>().preferredHeight = 22f;
            var bh = botRow.AddComponent<HorizontalLayoutGroup>();
            bh.spacing = 6f;
            bh.childAlignment = TextAnchor.MiddleCenter;
            bh.childControlWidth = true;
            bh.childControlHeight = true;
            bh.childForceExpandWidth = false;
            bh.childForceExpandHeight = false;

            bestLbl = DeepSeaThemeFactory.CreateLabel("Best", botRow.transform, _uiCatalog, string.Empty, 13, DeepSeaThemeFactory.ColTextMuted, TextAlignmentOptions.Center);
            bestLbl.gameObject.AddComponent<LayoutElement>().preferredHeight = 20f;

            Image nbImg = DeepSeaThemeFactory.CreateSlicedPanel("NewBadge", botRow.transform, null, DeepSeaThemeFactory.ColAccentGold, false);
            nbImg.gameObject.AddComponent<LayoutElement>().preferredWidth = 42f;
            nbImg.GetComponent<LayoutElement>().preferredHeight = 18f;
            TMP_Text nbTxt = DeepSeaThemeFactory.CreateLabel("Txt", nbImg.transform, _uiCatalog, "NEW!", 12, new Color(0.06f, 0.10f, 0.10f, 1f), TextAlignmentOptions.Center, true);
            RectTransform nrt = nbTxt.rectTransform;
            nrt.anchorMin = Vector2.zero;
            nrt.anchorMax = Vector2.one;
            nrt.offsetMin = Vector2.zero;
            nrt.offsetMax = Vector2.zero;

            newBadge = nbImg.gameObject;
            newBadge.SetActive(false);
        }
    }
}
