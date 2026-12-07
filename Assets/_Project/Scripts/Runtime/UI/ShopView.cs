using System;
using System.Collections.Generic;
using ChubbyWhale.Config;
using ChubbyWhale.FX;
using ChubbyWhale.Services;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ChubbyWhale.UI
{
    /// <summary>
    /// Cozy deep-sea Burger Shop ("鲸堡小店") UGUI panel & minigame loop faithfully aligned
    /// with Godot ShopPanel.gd's 1280x720 layered diner stage + 3-zone kitchen deck.
    /// </summary>
    public sealed class ShopView : MonoBehaviour
    {
        private const float ShiftDurationSec = 60f;
        private const float StageW = 1280f;
        private const float StageH = 720f;

        private sealed class CookSlotState
        {
            public string Station;
            public bool Active;
            public string DishId = string.Empty;
            public float Progress;
            public float Duration = 2.8f;
            public bool Crisp;
            public bool ReadyHold;
            public bool ZoneCued;
        }

        private sealed class TraySlotState
        {
            public string DishId = string.Empty;
            public bool Crisp;
        }

        private sealed class CustomerSlotState
        {
            public bool Occupied;
            public string CustId = string.Empty;
            public readonly List<string> Orders = new List<string>(2);
            public float Patience;
            public float MaxPatience = 26f;
            public bool Eating;
            public float EatTimer;
            public bool Happy;
            public float LeaveCooldown;
            public string BubbleText = string.Empty;
        }

        private sealed class FloatingTextAnim
        {
            public TMP_Text Label;
            public RectTransform Rt;
            public float Elapsed;
            public Vector2 StartPos;
            public Color BaseColor;
        }

        private sealed class ShopFxAnim
        {
            public Image Image;
            public Sprite[] Frames;
            public float Fps;
            public float Elapsed;
            public float SpeedScale;
        }

        public event Action OnStartRunRequested;
        public event Action OnClosed;

        private SaveService _save;
        private AudioService _audio;
        private UiSpriteCatalogSO _uiCatalog;
        private FxCatalogSO _fxCatalog;

        private bool _isOpen;
        private int _openedFrame = -1;
        private float _animTime;
        private float _toastTimer;

        private string _crewPose = "welcome";
        private float _crewPoseTimer;
        private bool _useCrewUniform = true;

        private bool _shiftActive;
        private float _shiftTimeLeft;
        private float _spawnCooldown;
        private int _shiftRevenue;
        private int _shiftServed;
        private int _shiftCrispHits;
        private int _shiftCombo;
        private int _shiftMaxCombo;
        private int _shiftDisguiseHits;
        private bool _shiftBlackWhaleVisited;
        private readonly HashSet<string> _shiftVisitedCustomers = new HashSet<string>();
        private readonly List<string> _shiftRecentCustomers = new List<string>(4);

        private readonly CookSlotState[] _cookSlots =
        {
            new CookSlotState { Station = "fryer" },
            new CookSlotState { Station = "fryer" },
            new CookSlotState { Station = "board" },
            new CookSlotState { Station = "soda" }
        };

        private readonly TraySlotState[] _tray =
        {
            new TraySlotState(),
            new TraySlotState(),
            new TraySlotState()
        };

        private readonly CustomerSlotState[] _custSlots =
        {
            new CustomerSlotState(),
            new CustomerSlotState(),
            new CustomerSlotState()
        };

        private readonly List<FloatingTextAnim> _floatingTexts = new List<FloatingTextAnim>(12);
        private readonly List<ShopFxAnim> _shopFxAnims = new List<ShopFxAnim>(8);

        // Header UI
        private TMP_Text _decorBadgeText;
        private TMP_Text _coinsText;
        private TMP_Text _shiftStatusText;
        private TMP_Text _buffPillText;
        private Button _crewSkinBtn;
        private Button _shiftToggleBtn;
        private Button _upgradeModalBtn;
        private readonly Dictionary<string, TMP_Text> _plantCountTexts = new Dictionary<string, TMP_Text>(4);

        // Diner Hall UI
        private Image _crewImage;
        private RectTransform _crewRt;
        private TMP_Text _crewSpeechText;
        private RectTransform _stageFloatRoot;
        private RectTransform _stageFxRoot;
        private GameObject _toastBanner;
        private TMP_Text _toastText;

        private readonly RectTransform[] _custCards = new RectTransform[3];
        private readonly Image[] _custSprites = new Image[3];
        private readonly Vector2[] _custSpriteOrigin = new Vector2[3];
        private readonly TMP_Text[] _custNameTexts = new TMP_Text[3];
        private readonly TMP_Text[] _custServeHints = new TMP_Text[3];
        private readonly RectTransform[] _custOrderBoxes = new RectTransform[3];
        private readonly Image[,] _custOrderIcons = new Image[3, 3];
        private readonly GameObject[] _custPatBarRoots = new GameObject[3];
        private readonly RectTransform[] _custPatFills = new RectTransform[3];
        private readonly Image[] _custPatImgs = new Image[3];
        private readonly TMP_Text[] _custOrderTexts = new TMP_Text[3];

        // Station UI (4 bars inside 3 cards)
        private Image _fryerIcon;
        private TMP_Text _fryerTitle;
        private readonly GameObject[] _stationBarRoots = new GameObject[4];
        private readonly RectTransform[] _stationZoneOverlays = new RectTransform[4];
        private readonly RectTransform[] _stationFillRts = new RectTransform[4];
        private readonly RectTransform[] _stationNeedleRts = new RectTransform[4];
        private readonly Image[] _stationFillImgs = new Image[4];
        private readonly TMP_Text[] _stationCardHints = new TMP_Text[3];

        // Tray UI (3 slots)
        private readonly Image[] _trayFrames = new Image[3];
        private readonly Image[] _trayDishIcons = new Image[3];
        private readonly GameObject[] _trayCrispBadges = new GameObject[3];
        private readonly TMP_Text[] _trayDishNames = new TMP_Text[3];
        private readonly Button[] _trayServeBtns = new Button[3];
        private readonly Button[] _trayEatBtns = new Button[3];

        // Menu Dish Buttons (6)
        private readonly Button[] _dishBtns = new Button[6];
        private readonly CanvasGroup[] _dishContentGroups = new CanvasGroup[6];
        private readonly TMP_Text[] _dishCostTexts = new TMP_Text[6];

        // Modals
        private GameObject _upgradeModal;
        private readonly TMP_Text[] _upgLevelTexts = new TMP_Text[3];
        private readonly TMP_Text[] _upgDescTexts = new TMP_Text[3];
        private readonly Button[] _upgBuyBtns = new Button[3];

        private GameObject _summaryModal;
        private TMP_Text _summaryBodyText;

        public bool IsOpen => _isOpen;
        public bool ShouldRestoreMenuBgm { get; private set; } = true;

        public void Initialize(SaveService save, AudioService audio, UiSpriteCatalogSO uiCatalog, FxCatalogSO fxCatalog = null)
        {
            _save = save;
            _audio = audio;
            _uiCatalog = uiCatalog;
            _fxCatalog = fxCatalog;
            BuildUi();
            HideImmediate();
        }

        public void Open()
        {
            ClearUiSelection();
            gameObject.SetActive(true);
            _isOpen = true;
            ShouldRestoreMenuBgm = true;
            _openedFrame = Time.frameCount;

            _save?.GrantShopStarterIfNeeded();
            StopShiftCleanly(refundCook: false);
            ClearTransientFx();
            _crewPose = "welcome";
            _crewPoseTimer = 0f;
            if (_crewSpeechText != null) _crewSpeechText.text = "欢迎光临深海鲸堡小店！先点菜下锅或开始 1:00 营业~";
            if (_upgradeModal != null) _upgradeModal.SetActive(false);
            if (_summaryModal != null) _summaryModal.SetActive(false);
            if (_toastBanner != null) _toastBanner.SetActive(false);

            RefreshUi();
            var stageBox = transform.Find("ShopStageBox") as RectTransform;
            if (stageBox != null) LayoutRebuilder.ForceRebuildLayoutImmediate(stageBox);
            _audio?.PlaySfx("ui_confirm", -2.0f, 1.04f);
        }

        public void Close(bool silent = false, bool restoreMenuBgm = true)
        {
            if (!_isOpen && !gameObject.activeSelf) return;
            ClearUiSelection();
            ShouldRestoreMenuBgm = restoreMenuBgm;
            StopShiftCleanly(refundCook: true);
            ClearTransientFx();
            _isOpen = false;
            gameObject.SetActive(false);
            if (!silent)
            {
                _audio?.PlaySfx("ui_move", -3.0f, 0.94f);
            }
            OnClosed?.Invoke();
        }

        public void HideImmediate()
        {
            ClearTransientFx();
            _isOpen = false;
            gameObject.SetActive(false);
        }

        private static void ClearUiSelection()
        {
            if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject != null)
            {
                EventSystem.current.SetSelectedGameObject(null);
            }
        }

        private void ClearTransientFx()
        {
            for (int i = _floatingTexts.Count - 1; i >= 0; i--)
            {
                if (_floatingTexts[i].Label != null) Destroy(_floatingTexts[i].Label.gameObject);
            }
            _floatingTexts.Clear();
            for (int i = _shopFxAnims.Count - 1; i >= 0; i--)
            {
                if (_shopFxAnims[i].Image != null) Destroy(_shopFxAnims[i].Image.gameObject);
            }
            _shopFxAnims.Clear();
        }

        private void Update()
        {
            if (!_isOpen) return;

            float dt = Time.unscaledDeltaTime;
            _animTime += dt;
            UpdateFloatingTexts(dt);
            UpdateShopFx(dt);

            if (_toastTimer > 0f)
            {
                _toastTimer -= dt;
                if (_toastTimer <= 0f && _toastBanner != null)
                {
                    _toastBanner.SetActive(false);
                }
            }

            if (_crewPoseTimer > 0f)
            {
                _crewPoseTimer -= dt;
                if (_crewPoseTimer <= 0f)
                {
                    _crewPose = "welcome";
                    RefreshCrewVisual();
                }
            }

            if (_crewRt != null)
            {
                _crewRt.anchoredPosition = new Vector2(456f, -(232f + Mathf.Sin(_animTime * 3.1f) * 2.2f));
            }

            UpdateCooking(dt);
            if (_shiftActive)
            {
                UpdateShiftLoop(dt);
            }

            if (Time.frameCount == _openedFrame) return;
            HandleHotkeys();
        }

        private void HandleHotkeys()
        {
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (_upgradeModal != null && _upgradeModal.activeSelf)
                {
                    _upgradeModal.SetActive(false);
                    return;
                }
                if (_summaryModal != null && _summaryModal.activeSelf)
                {
                    _summaryModal.SetActive(false);
                    return;
                }
                Close();
                return;
            }

            if ((_upgradeModal != null && _upgradeModal.activeSelf) ||
                (_summaryModal != null && _summaryModal.activeSelf))
            {
                return;
            }

            if (Input.GetKeyDown(KeyCode.Space))
            {
                TriggerCrispHit();
            }
            else if (Input.GetKeyDown(KeyCode.Q))
            {
                ServeCustomerSlot(0);
            }
            else if (Input.GetKeyDown(KeyCode.W))
            {
                ServeCustomerSlot(1);
            }
            else if (Input.GetKeyDown(KeyCode.E))
            {
                ServeCustomerSlot(2);
            }
            else
            {
                for (int i = 0; i < 6 && i < CoreCatalogs.Dishes.Count; i++)
                {
                    if (Input.GetKeyDown(KeyCode.Alpha1 + i) || Input.GetKeyDown(KeyCode.Keypad1 + i))
                    {
                        OnCraftDish(CoreCatalogs.Dishes[i].Id);
                        break;
                    }
                }
            }
        }

        private void UpdateCooking(float dt)
        {
            bool dirty = false;
            Vector2 zone = GetGoldZone();

            for (int i = 0; i < _cookSlots.Length; i++)
            {
                CookSlotState cs = _cookSlots[i];
                if (!cs.Active) continue;

                if (cs.ReadyHold)
                {
                    if (TryPlaceOnTray(cs.DishId, cs.Crisp))
                    {
                        cs.Active = false;
                        cs.ReadyHold = false;
                        cs.DishId = string.Empty;
                        cs.Progress = 0f;
                        cs.ZoneCued = false;
                        dirty = true;
                    }
                    continue;
                }

                cs.Progress += dt / Mathf.Max(cs.Duration, 0.1f);
                if (!cs.ZoneCued && cs.Progress >= zone.x && cs.Progress <= zone.y)
                {
                    cs.ZoneCued = true;
                    _audio?.PlaySfx("shop_zone_cue", -3.0f);
                }

                if (cs.Progress >= 1f)
                {
                    cs.Progress = 1f;
                    cs.Crisp = false;
                    cs.ZoneCued = false;
                    if (TryPlaceOnTray(cs.DishId, false))
                    {
                        cs.Active = false;
                        cs.DishId = string.Empty;
                        cs.Progress = 0f;
                        _audio?.PlaySfx("ui_move", -1.0f, 1.1f);
                    }
                    else
                    {
                        cs.ReadyHold = true;
                        ShowToast("托盘已满（3/3），先上菜或试吃一份吧！");
                    }
                    dirty = true;
                }
            }

            UpdateStationBarsVisual();
            if (dirty) RefreshUi();
        }

        private void UpdateShiftLoop(float dt)
        {
            _shiftTimeLeft -= dt;
            int remSec = Mathf.Max(0, Mathf.CeilToInt(_shiftTimeLeft));
            _shiftStatusText.text = $"营业中 {remSec / 60:00}:{remSec % 60:00} · +{_shiftRevenue} 币 · 连击×{_shiftCombo}";

            _spawnCooldown -= dt;
            if (_spawnCooldown <= 0f)
            {
                TrySpawnCustomer();
                int decorLv = _save != null ? _save.Progress.shopDecorLv : 0;
                _spawnCooldown = decorLv == 0 ? UnityEngine.Random.Range(2.0f, 2.8f) : UnityEngine.Random.Range(1.6f, 2.4f);
            }

            int dlv = _save != null ? _save.Progress.shopDecorLv : 0;
            float patMult = dlv >= 2 ? 0.80f : (dlv == 1 ? 0.90f : 1.0f);
            bool custDirty = false;

            for (int i = 0; i < _custSlots.Length; i++)
            {
                CustomerSlotState cu = _custSlots[i];
                if (!cu.Occupied)
                {
                    cu.LeaveCooldown = Mathf.Max(0f, cu.LeaveCooldown - dt);
                    continue;
                }

                if (cu.Eating)
                {
                    cu.EatTimer -= dt;
                    if (_custSprites[i] != null)
                    {
                        float bounce = Mathf.Abs(Mathf.Sin(_animTime * 10f)) * 7f;
                        _custSprites[i].rectTransform.anchoredPosition = new Vector2(_custSpriteOrigin[i].x, -(_custSpriteOrigin[i].y - bounce));
                    }
                    if (cu.EatTimer <= 0f)
                    {
                        cu.Occupied = false;
                        cu.Eating = false;
                        cu.Orders.Clear();
                        cu.LeaveCooldown = UnityEngine.Random.Range(2.2f, 3.3f);
                        custDirty = true;
                    }
                    continue;
                }

                if (_custSprites[i] != null)
                {
                    float sway = Mathf.Sin(_animTime * 2.5f + i * 1.4f) * 2f;
                    _custSprites[i].rectTransform.anchoredPosition = new Vector2(_custSpriteOrigin[i].x, -(_custSpriteOrigin[i].y + sway));
                }

                cu.Patience -= dt * patMult;
                float ratio = Mathf.Clamp01(cu.Patience / Mathf.Max(cu.MaxPatience, 1f));
                if (_custPatFills[i] != null)
                {
                    _custPatFills[i].anchorMax = new Vector2(ratio, 1f);
                    _custPatImgs[i].color = ratio > 0.5f
                        ? new Color(0.32f, 0.86f, 0.58f, 1f)
                        : (ratio > 0.25f ? DeepSeaThemeFactory.ColAccentGold : DeepSeaThemeFactory.ColTextDanger);
                }

                if (cu.Patience <= 0f)
                {
                    string cname = CoreCatalogs.GetCustomer(cu.CustId).Name;
                    cu.Occupied = false;
                    cu.Orders.Clear();
                    cu.LeaveCooldown = UnityEngine.Random.Range(2.2f, 3.4f);
                    _shiftCombo = 0;
                    ShowToast($"{cname} 等太久游走啦…");
                    custDirty = true;
                }
            }

            if (custDirty) RefreshCustomersUi();
            if (_shiftTimeLeft <= 0f) FinishShift();
        }

        private Vector2 GetGoldZone()
        {
            int fryerLv = _save != null ? _save.Progress.shopFryerLv : 0;
            if (fryerLv >= 2) return new Vector2(0.42f, 0.92f);
            if (fryerLv == 1) return new Vector2(0.48f, 0.88f);
            return new Vector2(0.56f, 0.84f);
        }

        private void OnToggleShift()
        {
            if (_shiftActive)
            {
                FinishShift();
            }
            else
            {
                StartShift();
            }
        }

        private void StartShift()
        {
            StopShiftCleanly(refundCook: true);
            _shiftActive = true;
            _shiftTimeLeft = ShiftDurationSec;
            _shiftRevenue = 0;
            _shiftServed = 0;
            _shiftCrispHits = 0;
            _shiftCombo = 0;
            _shiftMaxCombo = 0;
            _shiftDisguiseHits = 0;
            _shiftVisitedCustomers.Clear();
            _shiftRecentCustomers.Clear();
            _shiftBlackWhaleVisited = false;
            for (int i = 0; i < _custSlots.Length; i++)
            {
                _custSlots[i].LeaveCooldown = 0f;
            }
            _spawnCooldown = 2.0f;

            TrySpawnCustomer(0);
            TrySpawnCustomer(1);

            _crewPose = "cheer";
            _crewPoseTimer = 1.2f;
            if (_crewSpeechText != null) _crewSpeechText.text = "1分钟营业开始！看准金区拍 Space 出★金脆！";
            _audio?.PlaySfx("shop_serve", 0f);
            RefreshUi();
        }

        private void StopShiftCleanly(bool refundCook)
        {
            _shiftActive = false;
            if (refundCook && _save != null)
            {
                for (int i = 0; i < _cookSlots.Length; i++)
                {
                    if (_cookSlots[i].Active && !_cookSlots[i].ReadyHold && !string.IsNullOrEmpty(_cookSlots[i].DishId))
                    {
                        DishDef d = CoreCatalogs.GetDish(_cookSlots[i].DishId);
                        if (d != null) _save.RefundIngredients(d.Cost);
                    }
                }
            }

            for (int i = 0; i < _cookSlots.Length; i++)
            {
                _cookSlots[i].Active = false;
                _cookSlots[i].DishId = string.Empty;
                _cookSlots[i].Progress = 0f;
                _cookSlots[i].Crisp = false;
                _cookSlots[i].ReadyHold = false;
                _cookSlots[i].ZoneCued = false;
            }

            for (int i = 0; i < _custSlots.Length; i++)
            {
                _custSlots[i].Occupied = false;
                _custSlots[i].Eating = false;
                _custSlots[i].Orders.Clear();
                _custSlots[i].BubbleText = string.Empty;
            }
        }

        private void FinishShift()
        {
            _shiftActive = false;
            for (int i = 0; i < _custSlots.Length; i++)
            {
                _custSlots[i].Occupied = false;
                _custSlots[i].Eating = false;
                _custSlots[i].Orders.Clear();
            }

            _save?.RecordShiftResult(0, _shiftRevenue, 0, 0);
            _crewPose = _shiftServed > 0 ? "cheer" : "welcome";
            _crewPoseTimer = 1.8f;

            string eggLine = _shiftDisguiseHits > 0
                ? $"\n神秘彩蛋：乔装黑鲸娘来偷吃啦 ×{_shiftDisguiseHits}！"
                : string.Empty;
            int coins = _save != null ? _save.Progress.shellCoins : 0;
            _summaryBodyText.text =
                $"服务海洋顾客：{_shiftServed} 位   ·   ★ 金脆特级：{_shiftCrispHits} 份（最高连击 ×{_shiftMaxCombo}）\n" +
                $"本轮总收入：+{_shiftRevenue} 贝壳币{eggLine}\n" +
                $"当前钱包总计：{coins} 贝壳币";

            _summaryModal.SetActive(true);
            if (_shiftServed > 0)
            {
                SpawnShopFx("shop/confetti", new Vector2(640f, -320f), 1.5f, 1.1f);
            }
            _audio?.PlaySfx("shop_crisp", 0f);
            RefreshUi();
        }

        private List<string> GetEligibleCustomers(int slotIdx, bool hasStar, bool matchSlot, bool includeBlackWhale)
        {
            var seated = new HashSet<string>();
            for (int i = 0; i < _custSlots.Length; i++)
            {
                if (_custSlots[i].Occupied) seated.Add(_custSlots[i].CustId);
            }

            int decorLv = _save != null ? _save.Progress.shopDecorLv : 0;
            int bossEnrages = _save != null ? _save.Progress.totalBossEnrages : 0;
            string slotTag = slotIdx == 0 ? "window" : "booth";
            var outList = new List<string>(8);

            for (int i = 0; i < CoreCatalogs.ShopCustomers.Count; i++)
            {
                ShopCustomerDef spec = CoreCatalogs.ShopCustomers[i];
                if (seated.Contains(spec.Id)) continue;
                if (spec.MinDecorLv > 0 && decorLv < spec.MinDecorLv && !hasStar) continue;

                if (spec.Id == "blackwhale")
                {
                    if (!includeBlackWhale || _shiftBlackWhaleVisited || slotIdx == 0) continue;
                    float bwChance = (bossEnrages > 0 || decorLv >= 2) ? 0.36f : (decorLv >= 1 ? 0.24f : 0.14f);
                    if (UnityEngine.Random.value > bwChance) continue;
                }

                if (matchSlot && spec.SlotTag != slotTag && spec.SlotTag != "any") continue;
                outList.Add(spec.Id);
            }

            return outList;
        }

        private string PickCustomerForSlot(int slotIdx, bool hasStar)
        {
            var pickFrom = new List<string>();
            List<string> t1 = GetEligibleCustomers(slotIdx, hasStar, true, true);
            for (int i = 0; i < t1.Count; i++)
            {
                if (!_shiftVisitedCustomers.Contains(t1[i])) pickFrom.Add(t1[i]);
            }

            if (pickFrom.Count == 0)
            {
                List<string> t2 = GetEligibleCustomers(slotIdx, hasStar, false, false);
                for (int i = 0; i < t2.Count; i++)
                {
                    if (!_shiftVisitedCustomers.Contains(t2[i])) pickFrom.Add(t2[i]);
                }
            }

            if (pickFrom.Count == 0)
            {
                _shiftVisitedCustomers.Clear();
                List<string> all = GetEligibleCustomers(slotIdx, hasStar, true, false);
                if (all.Count == 0) all = GetEligibleCustomers(slotIdx, hasStar, false, false);

                for (int i = 0; i < all.Count; i++)
                {
                    if (!_shiftRecentCustomers.Contains(all[i])) pickFrom.Add(all[i]);
                }
                if (pickFrom.Count == 0) pickFrom.AddRange(all);
            }

            if (pickFrom.Count == 0)
            {
                pickFrom.Add(slotIdx == 0 ? "seahorse" : "turtle");
            }

            string chosen = pickFrom[UnityEngine.Random.Range(0, pickFrom.Count)];
            _shiftVisitedCustomers.Add(chosen);
            _shiftRecentCustomers.Add(chosen);
            if (_shiftRecentCustomers.Count > 3) _shiftRecentCustomers.RemoveAt(0);
            if (chosen == "blackwhale") _shiftBlackWhaleVisited = true;
            return chosen;
        }

        private void TrySpawnCustomer(int preferredSlot = -1)
        {
            int occ = 0;
            var freeIndices = new List<int>(3);
            for (int i = 0; i < _custSlots.Length; i++)
            {
                if (_custSlots[i].Occupied) occ++;
                else if (_custSlots[i].LeaveCooldown <= 0f) freeIndices.Add(i);
            }
            if (occ >= 3 || freeIndices.Count == 0) return;

            int slotIdx = (preferredSlot >= 0 && freeIndices.Contains(preferredSlot))
                ? preferredSlot
                : freeIndices[UnityEngine.Random.Range(0, freeIndices.Count)];

            CustomerSlotState cu = _custSlots[slotIdx];
            bool hasStar = _save != null && _save.GetIngredientCount("star_algae") > 0;
            string cid = PickCustomerForSlot(slotIdx, hasStar);
            ShopCustomerDef spec = CoreCatalogs.GetCustomer(cid);

            cu.Occupied = true;
            cu.CustId = cid;
            cu.Eating = false;
            cu.Happy = false;
            cu.MaxPatience = spec.Patience;
            cu.Patience = spec.Patience;
            cu.Orders.Clear();

            var pool = new List<string>(4);
            for (int i = 0; i < spec.Preferred.Length; i++)
            {
                string pid = spec.Preferred[i];
                DishDef d = CoreCatalogs.GetDish(pid);
                if (d == null) continue;
                if (d.Cost.StarAlgae > 0 && !hasStar && !TrayHasDish(pid)) continue;
                pool.Add(pid);
            }
            if (pool.Count == 0)
            {
                pool.Add("fries");
                pool.Add("nuggets");
                pool.Add("burger");
            }

            cu.Orders.Add(pool[UnityEngine.Random.Range(0, pool.Count)]);
            if (spec.DoubleOrderProb > 0f && UnityEngine.Random.value < spec.DoubleOrderProb)
            {
                cu.Orders.Add(pool[UnityEngine.Random.Range(0, pool.Count)]);
            }

            bool isCrewSkin = _useCrewUniform;
            string[] lines = (cid == "blackwhale" && isCrewSkin && spec.LinesWaitCrew.Length > 0)
                ? spec.LinesWaitCrew
                : spec.LinesWait;
            cu.BubbleText = lines.Length > 0 ? lines[UnityEngine.Random.Range(0, lines.Length)] : "点餐！";

            if (_custCards[slotIdx] != null)
            {
                Vector2 topLeft = _custCards[slotIdx].anchoredPosition;
                SpawnFloatingText(new Vector2(topLeft.x + 88f, topLeft.y + 18f), cu.BubbleText, new Color(0.84f, 0.95f, 1f));
            }
            RefreshCustomersUi();
        }

        private bool TrayHasDish(string dishId)
        {
            for (int i = 0; i < _tray.Length; i++)
            {
                if (_tray[i].DishId == dishId) return true;
            }
            return false;
        }

        private void OnCraftDish(string dishId)
        {
            DishDef d = CoreCatalogs.GetDish(dishId);
            if (d == null) return;

            int fryerLv = _save != null ? _save.Progress.shopFryerLv : 0;
            int maxFryer = fryerLv >= 1 ? 2 : 1;

            CookSlotState targetSlot = null;
            for (int i = 0; i < _cookSlots.Length; i++)
            {
                CookSlotState cs = _cookSlots[i];
                if (cs.Station != d.Station) continue;
                if (d.Station == "fryer" && i >= maxFryer) continue;
                if (!cs.Active)
                {
                    targetSlot = cs;
                    break;
                }
            }

            if (targetSlot == null)
            {
                ShowToast("厨台正在忙碌中，稍等或看准金区按 Space / 点击工位拍出！");
                _audio?.PlaySfx("ui_move", -3.0f, 0.85f);
                return;
            }

            if (_save == null || !_save.SpendIngredients(d.Cost))
            {
                ShowToast($"原料不足（需 {CoreCatalogs.FormatCost(d.Cost)}），先出海采些植物吧！");
                _audio?.PlaySfx("ui_move", -3.0f, 0.78f);
                return;
            }

            targetSlot.DishId = dishId;
            targetSlot.Duration = d.CookSec;
            targetSlot.Progress = 0f;
            targetSlot.Crisp = false;
            targetSlot.ReadyHold = false;
            targetSlot.ZoneCued = false;
            targetSlot.Active = true;

            _crewPose = "cook";
            _crewPoseTimer = 0.9f;
            _audio?.PlaySfx("shop_cook", -1.0f, UnityEngine.Random.Range(0.95f, 1.06f));
            RefreshUi();
        }

        private bool TriggerCrispHit(string stationFilter = "")
        {
            Vector2 zone = GetGoldZone();
            CookSlotState best = null;
            for (int i = 0; i < _cookSlots.Length; i++)
            {
                CookSlotState cs = _cookSlots[i];
                if (!cs.Active || cs.ReadyHold) continue;
                if (!string.IsNullOrEmpty(stationFilter) && cs.Station != stationFilter) continue;
                if (cs.Progress >= zone.x && cs.Progress <= zone.y)
                {
                    best = cs;
                    break;
                }
            }

            if (best == null) return false;

            best.Crisp = true;
            best.Progress = 1f;
            if (TryPlaceOnTray(best.DishId, true))
            {
                best.Active = false;
                best.DishId = string.Empty;
                best.Progress = 0f;
            }
            else
            {
                best.ReadyHold = true;
            }

            _audio?.PlaySfx("shop_crisp", 0f);
            _save?.RecordShopInstant(0, 0, 1);
            float stX = best.Station == "fryer" ? 492f : (best.Station == "board" ? 656f : 818f);
            SpawnShopFx("shop/confetti", new Vector2(stX, -520f), 1.1f, 1.35f);
            _crewPose = "cheer";
            _crewPoseTimer = 0.9f;
            ShowToast("★ 金脆特级出锅！交付顾客售价 +20%！");
            RefreshUi();
            return true;
        }

        private bool TryPlaceOnTray(string dishId, bool crisp)
        {
            for (int i = 0; i < _tray.Length; i++)
            {
                if (string.IsNullOrEmpty(_tray[i].DishId))
                {
                    _tray[i].DishId = dishId;
                    _tray[i].Crisp = crisp;
                    return true;
                }
            }
            return false;
        }

        private void OnTrayServeAuto(int trayIdx)
        {
            if (trayIdx < 0 || trayIdx >= _tray.Length) return;
            TraySlotState ts = _tray[trayIdx];
            if (string.IsNullOrEmpty(ts.DishId)) return;

            for (int i = 0; i < _custSlots.Length; i++)
            {
                CustomerSlotState cu = _custSlots[i];
                if (cu.Occupied && !cu.Eating && cu.Orders.Contains(ts.DishId))
                {
                    ServeCustomerSlot(i);
                    return;
                }
            }

            DishDef d = CoreCatalogs.GetDish(ts.DishId);
            ShowToast($"当前没有客人点 {(d != null ? d.Name : ts.DishId)}，可留给下一位或[试吃Buff]");
        }

        private bool ServeCustomerSlot(int slotIdx)
        {
            if (slotIdx < 0 || slotIdx >= _custSlots.Length) return false;
            CustomerSlotState cu = _custSlots[slotIdx];
            if (!cu.Occupied || cu.Eating || cu.Orders.Count == 0) return false;

            int pickedTray = -1;
            int matchedOrder = -1;

            for (int pass = 0; pass < 2; pass++)
            {
                bool wantCrisp = pass == 0;
                for (int ti = 0; ti < _tray.Length; ti++)
                {
                    TraySlotState ts = _tray[ti];
                    if (string.IsNullOrEmpty(ts.DishId) || ts.Crisp != wantCrisp) continue;
                    int oi = cu.Orders.IndexOf(ts.DishId);
                    if (oi >= 0)
                    {
                        pickedTray = ti;
                        matchedOrder = oi;
                        break;
                    }
                }
                if (pickedTray >= 0) break;
            }

            if (pickedTray < 0)
            {
                ShowToast($"托盘里还没有 {CoreCatalogs.GetCustomer(cu.CustId).Name} 点的菜哦~");
                _audio?.PlaySfx("ui_move", -3.0f, 0.85f);
                return false;
            }

            TraySlotState picked = _tray[pickedTray];
            DishDef dish = CoreCatalogs.GetDish(picked.DishId);
            bool isCrisp = picked.Crisp;
            picked.DishId = string.Empty;
            picked.Crisp = false;
            cu.Orders.RemoveAt(matchedOrder);

            float mult = 1.0f;
            if (isCrisp)
            {
                mult *= 1.20f;
                _shiftCrispHits++;
                _shiftCombo++;
                _shiftMaxCombo = Mathf.Max(_shiftMaxCombo, _shiftCombo);
            }
            else
            {
                _shiftCombo = 0;
            }

            int fryerLv = _save != null ? _save.Progress.shopFryerLv : 0;
            int decorLv = _save != null ? _save.Progress.shopDecorLv : 0;
            if (fryerLv >= 2 && isCrisp) mult *= 1.10f;
            if (decorLv == 1) mult *= 1.10f;
            else if (decorLv >= 2) mult *= 1.20f;

            ShopCustomerDef cSpec = CoreCatalogs.GetCustomer(cu.CustId);
            string extraTag = string.Empty;
            if (cu.CustId == "crab")
            {
                if (isCrisp)
                {
                    mult *= cSpec.CrispMult;
                    extraTag = " 评委赏金!";
                }
            }
            else
            {
                mult *= cSpec.TipMult;
            }

            if (cu.CustId == "puffer" && cu.Patience > cu.MaxPatience * 0.5f)
            {
                mult *= 1.0f + cSpec.RushBonus;
                extraTag = " ⚡加急!";
            }

            int earned = Mathf.Max(1, Mathf.RoundToInt((dish != null ? dish.Price : 10) * mult));
            _save?.AddShellCoins(earned);
            _shiftRevenue += earned;
            _crewPose = "serve";
            _crewPoseTimer = 0.85f;
            _audio?.PlaySfx("shop_serve", -1.0f);
            _audio?.PlaySfx("shop_coin", -2.0f, UnityEngine.Random.Range(0.96f, 1.08f));

            if (_custCards[slotIdx] != null)
            {
                Vector2 topLeft = _custCards[slotIdx].anchoredPosition;
                float cx = topLeft.x + _custCards[slotIdx].sizeDelta.x * 0.5f;
                SpawnShopFx("shop/coin_burst", new Vector2(cx, topLeft.y - 132f), 1.35f, 1.35f);
                string tagStr = isCrisp ? " ★金脆!" : string.Empty;
                SpawnFloatingText(
                    new Vector2(topLeft.x + 88f, topLeft.y - 68f),
                    $"+{earned} 贝壳币{tagStr}{extraTag}",
                    isCrisp ? DeepSeaThemeFactory.ColAccentGold : new Color(0.65f, 0.98f, 0.82f));
            }

            if (cu.Orders.Count == 0)
            {
                cu.Eating = true;
                cu.EatTimer = 1.35f;
                cu.Happy = isCrisp;
                _shiftServed++;

                bool isBw = cu.CustId == "blackwhale";
                if (isBw)
                {
                    _shiftDisguiseHits++;
                    if (_crewSpeechText != null) _crewSpeechText.text = "咦？那条黑鲸尾好眼熟…一点五倍封口费真香！";
                }

                if ((isCrisp || isBw || cu.CustId == "jelly" || cu.CustId == "octopus") && _custCards[slotIdx] != null)
                {
                    Vector2 topLeft = _custCards[slotIdx].anchoredPosition;
                    float cx = topLeft.x + _custCards[slotIdx].sizeDelta.x * 0.5f;
                    SpawnShopFx("shop/customer_happy", new Vector2(cx, topLeft.y - 108f), 1.45f, 1.1f);
                }

                _save?.RecordShopInstant(1, isBw ? 1 : 0, 0);

                string[] eatLines = (cu.CustId == "crab" && !isCrisp && cSpec.LinesEatPlain.Length > 0)
                    ? cSpec.LinesEatPlain
                    : cSpec.LinesEat;
                if (eatLines.Length > 0 && _custCards[slotIdx] != null)
                {
                    Vector2 topLeft = _custCards[slotIdx].anchoredPosition;
                    string eline = eatLines[UnityEngine.Random.Range(0, eatLines.Length)];
                    SpawnFloatingText(new Vector2(topLeft.x + 88f, topLeft.y + 18f), eline, new Color(1f, 0.95f, 0.82f));
                }
            }

            RefreshUi();
            return true;
        }

        private void OnEatTrayBuff(int trayIdx)
        {
            if (trayIdx < 0 || trayIdx >= _tray.Length) return;
            TraySlotState ts = _tray[trayIdx];
            if (string.IsNullOrEmpty(ts.DishId)) return;

            DishDef d = CoreCatalogs.GetDish(ts.DishId);
            string dishId = ts.DishId;
            ts.DishId = string.Empty;
            ts.Crisp = false;

            _save?.SetActiveMealBuff(dishId);
            _crewPose = "cheer";
            _crewPoseTimer = 1.2f;
            if (d != null)
            {
                if (_crewSpeechText != null) _crewSpeechText.text = $"已享用【{d.Name}】：{d.BuffDesc}！";
                ShowToast($"赛前 Buff 已就绪：{d.BuffName}（下局正常出海自动生效）");
            }
            _audio?.PlaySfx("shop_crisp", -1.0f, 1.08f);
            RefreshUi();
        }

        private void OnBuyUpgrade(string trackId)
        {
            if (_save == null) return;
            if (_save.UpgradeShopTrack(trackId))
            {
                _audio?.PlaySfx("shop_crisp", -1.0f, 1.12f);
                SpawnShopFx("shop/confetti", new Vector2(640f, -380f), 1.35f, 1.25f);
                ShowToast("升级成功！小店实力大增~");
                RefreshUpgradesModal();
                RefreshUi();
            }
            else
            {
                _audio?.PlaySfx("ui_move", -3.0f, 0.8f);
            }
        }

        private void SpawnShopFx(string key, Vector2 topLeftPos, float scale, float speedScale)
        {
            if (_stageFxRoot == null || _fxCatalog == null) return;
            if (!_fxCatalog.TryGet(key, out FxSpecEntry entry)) return;
            Sprite[] frames = PixelFxPlayer.GetOrBuildFrames(entry);
            if (frames == null || frames.Length == 0) return;

            var go = DeepSeaThemeFactory.CreateUiObject($"ShopFx_{key.Replace('/', '_')}", _stageFxRoot);
            var img = go.AddComponent<Image>();
            img.sprite = frames[0];
            img.preserveAspect = true;
            img.raycastTarget = false;

            var rt = img.rectTransform;
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(
                entry.originPx.x / Mathf.Max(1f, entry.frameWidth),
                1f - entry.originPx.y / Mathf.Max(1f, entry.frameHeight));
            rt.anchoredPosition = topLeftPos;
            rt.sizeDelta = new Vector2(entry.frameWidth * scale, entry.frameHeight * scale);

            _shopFxAnims.Add(new ShopFxAnim
            {
                Image = img,
                Frames = frames,
                Fps = Mathf.Max(entry.fps, 1f),
                Elapsed = 0f,
                SpeedScale = Mathf.Max(speedScale, 0.1f)
            });
        }

        private void UpdateShopFx(float dt)
        {
            for (int i = _shopFxAnims.Count - 1; i >= 0; i--)
            {
                ShopFxAnim fx = _shopFxAnims[i];
                if (fx.Image == null || fx.Frames == null || fx.Frames.Length == 0)
                {
                    _shopFxAnims.RemoveAt(i);
                    continue;
                }

                fx.Elapsed += dt * fx.SpeedScale;
                int idx = Mathf.FloorToInt(fx.Elapsed * fx.Fps);
                if (idx >= fx.Frames.Length)
                {
                    Destroy(fx.Image.gameObject);
                    _shopFxAnims.RemoveAt(i);
                    continue;
                }
                fx.Image.sprite = fx.Frames[idx];
            }
        }

        private void SpawnFloatingText(Vector2 topLeftPos, string text, Color col)
        {
            if (_stageFloatRoot == null) return;
            TMP_Text lbl = DeepSeaThemeFactory.CreateLabel("FloatTxt", _stageFloatRoot, _uiCatalog, text, 15, col, TextAlignmentOptions.Center, true);
            DeepSeaThemeFactory.ApplyCrispOutline(lbl);
            var rt = lbl.rectTransform;
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = topLeftPos;
            rt.sizeDelta = new Vector2(280f, 34f);
            _floatingTexts.Add(new FloatingTextAnim
            {
                Label = lbl,
                Rt = rt,
                Elapsed = 0f,
                StartPos = topLeftPos,
                BaseColor = col
            });
        }

        private void UpdateFloatingTexts(float dt)
        {
            for (int i = _floatingTexts.Count - 1; i >= 0; i--)
            {
                FloatingTextAnim item = _floatingTexts[i];
                item.Elapsed += dt;
                float t = item.Elapsed / 1.05f;
                if (t >= 1f || item.Label == null)
                {
                    if (item.Label != null) Destroy(item.Label.gameObject);
                    _floatingTexts.RemoveAt(i);
                    continue;
                }
                item.Rt.anchoredPosition = item.StartPos + new Vector2(0f, Mathf.Sin(t * Mathf.PI * 0.5f) * 42f);
                Color c = item.BaseColor;
                c.a = t < 0.25f ? 1f : Mathf.Clamp01(1f - (t - 0.25f) / 0.75f);
                item.Label.color = c;
            }
        }

        private void ShowToast(string msg)
        {
            if (_toastText == null || _toastBanner == null) return;
            _toastText.text = msg;
            _toastBanner.SetActive(true);
            _toastTimer = 2.6f;
        }

        private static RectTransform SetTopLeft(GameObject go, float x, float y, float w, float h)
        {
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
            return rt;
        }

        private void BuildUi()
        {
            for (int i = transform.childCount - 1; i >= 0; i--) Destroy(transform.GetChild(i).gameObject);

            RectTransform rootRt = GetComponent<RectTransform>();
            if (rootRt == null) rootRt = gameObject.AddComponent<RectTransform>();
            rootRt.anchorMin = Vector2.zero;
            rootRt.anchorMax = Vector2.one;
            rootRt.offsetMin = Vector2.zero;
            rootRt.offsetMax = Vector2.zero;

            DeepSeaThemeFactory.CreateDimOverlay("Scrim", transform, new Color(0.01f, 0.03f, 0.06f, 0.92f), true);

            // Centered 1280x720 AspectRatio-fitted container so the diorama matches Godot pixel-for-pixel
            GameObject stageBoxGo = DeepSeaThemeFactory.CreateUiObject("ShopStageBox", transform);
            var stageBoxRt = stageBoxGo.GetComponent<RectTransform>();
            stageBoxRt.anchorMin = Vector2.zero;
            stageBoxRt.anchorMax = Vector2.one;
            stageBoxRt.offsetMin = Vector2.zero;
            stageBoxRt.offsetMax = Vector2.zero;
            var arf = stageBoxGo.AddComponent<AspectRatioFitter>();
            arf.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            arf.aspectRatio = StageW / StageH;

            BuildLayeredHall(stageBoxRt);
            BuildTopWoodHeader(stageBoxRt);
            BuildKitchenDeck(stageBoxRt);
            BuildUpgradesModal(stageBoxRt);
            BuildSummaryModal(stageBoxRt);

            GameObject fxGo = DeepSeaThemeFactory.CreateUiObject("FxLayer", stageBoxRt);
            _stageFxRoot = SetTopLeft(fxGo, 0f, 0f, StageW, StageH);
        }

        private void BuildLayeredHall(Transform stageParent)
        {
            // Full 1280x720 background image
            GameObject bgGo = DeepSeaThemeFactory.CreateUiObject("ShopBg", stageParent);
            SetTopLeft(bgGo, 0f, 0f, StageW, StageH);
            var bgImg = bgGo.AddComponent<Image>();
            bgImg.sprite = _uiCatalog != null ? _uiCatalog.shopBg : null;
            bgImg.color = bgImg.sprite != null ? Color.white : new Color(0.06f, 0.14f, 0.22f, 1f);
            bgImg.raycastTarget = false;

            // Layered customer & crew geometry aligned to Godot's 1280x720 foreground masks:
            // [0] left takeout window (98, 258, 130x130) -> shopFgWindow
            //     Crew (456, 232, 156x180) -> shopFgCounter
            // [1] booth 1 (742, 290, 144x144) -> shopFgBooth1
            // [2] booth 2 (1012, 290, 156x156) -> shopFgBooth2
            Vector4[] spriteRects =
            {
                new Vector4(98f, 258f, 130f, 130f),
                new Vector4(742f, 290f, 144f, 144f),
                new Vector4(1012f, 290f, 156f, 156f),
            };
            Sprite[] fgMasks =
            {
                _uiCatalog != null ? _uiCatalog.shopFgWindow : null,
                _uiCatalog != null ? _uiCatalog.shopFgBooth1 : null,
                _uiCatalog != null ? _uiCatalog.shopFgBooth2 : null
            };

            for (int i = 0; i < 3; i++)
            {
                Vector4 r = spriteRects[i];
                GameObject cGo = DeepSeaThemeFactory.CreateUiObject($"CustSprite_{i}", stageParent);
                SetTopLeft(cGo, r.x, r.y, r.z, r.w);
                var cImg = cGo.AddComponent<Image>();
                cImg.preserveAspect = true;
                cImg.raycastTarget = false;
                cGo.SetActive(false);
                _custSprites[i] = cImg;
                _custSpriteOrigin[i] = new Vector2(r.x, r.y);

                if (fgMasks[i] != null)
                {
                    GameObject fgGo = DeepSeaThemeFactory.CreateUiObject($"FgMask_{i}", stageParent);
                    SetTopLeft(fgGo, 0f, 0f, StageW, StageH);
                    var fgImg = fgGo.AddComponent<Image>();
                    fgImg.sprite = fgMasks[i];
                    fgImg.raycastTarget = false;
                }

                if (i == 0)
                {
                    GameObject crewGo = DeepSeaThemeFactory.CreateUiObject("Crew", stageParent);
                    _crewRt = SetTopLeft(crewGo, 456f, 232f, 156f, 180f);
                    _crewImage = crewGo.AddComponent<Image>();
                    _crewImage.sprite = _uiCatalog != null ? _uiCatalog.crewWelcome : null;
                    _crewImage.preserveAspect = true;
                    _crewImage.raycastTarget = false;

                    if (_uiCatalog != null && _uiCatalog.shopFgCounter != null)
                    {
                        GameObject cntGo = DeepSeaThemeFactory.CreateUiObject("FgCounter", stageParent);
                        SetTopLeft(cntGo, 0f, 0f, StageW, StageH);
                        var cntImg = cntGo.AddComponent<Image>();
                        cntImg.sprite = _uiCatalog.shopFgCounter;
                        cntImg.raycastTarget = false;
                    }
                }
            }

            // Counter wood plaque subtitle (356, 404, 362x36)
            Image speechBox = DeepSeaThemeFactory.CreateSlicedPanel(
                "CrewSpeechPlaque", stageParent, _uiCatalog != null ? _uiCatalog.shopTraySlot : null, Color.white, false);
            SetTopLeft(speechBox.gameObject, 356f, 404f, 362f, 36f);
            _crewSpeechText = DeepSeaThemeFactory.CreateLabel("Txt", speechBox.transform, _uiCatalog, "欢迎光临深海鲸堡小店！", 13, DeepSeaThemeFactory.ColTextBone, TextAlignmentOptions.Center);
            _crewSpeechText.rectTransform.anchorMin = Vector2.zero;
            _crewSpeechText.rectTransform.anchorMax = Vector2.one;
            _crewSpeechText.rectTransform.offsetMin = new Vector2(10f, 4f);
            _crewSpeechText.rectTransform.offsetMax = new Vector2(-10f, -4f);

            // Clickable customer zones + overhead order/patience bubbles
            Vector4[] hitRects =
            {
                new Vector4(86f, 108f, 186f, 286f),
                new Vector4(724f, 200f, 188f, 240f),
                new Vector4(998f, 214f, 192f, 230f)
            };
            string[] keyTags = { "Q", "W", "E" };

            for (int i = 0; i < 3; i++)
            {
                int slotIdx = i;
                Vector4 hr = hitRects[i];
                GameObject cardGo = DeepSeaThemeFactory.CreateUiObject($"CustCard_{i}", stageParent);
                RectTransform cRt = SetTopLeft(cardGo, hr.x, hr.y, hr.z, hr.w);

                var hitImg = cardGo.AddComponent<Image>();
                hitImg.sprite = DeepSeaThemeFactory.WhitePixelSprite;
                hitImg.color = new Color(0f, 0f, 0f, 0.01f);
                var hitBtn = cardGo.AddComponent<Button>();
                hitBtn.targetGraphic = hitImg;
                hitBtn.transition = Selectable.Transition.None;
                var nav = hitBtn.navigation;
                nav.mode = Navigation.Mode.None;
                hitBtn.navigation = nav;
                hitBtn.onClick.AddListener(() => ServeCustomerSlot(slotIdx));

                Image bub = DeepSeaThemeFactory.CreateSlicedPanel("Bubble", cRt, _uiCatalog != null ? _uiCatalog.slotSlate : null, Color.white, false);
                SetTopLeft(bub.gameObject, 0f, 0f, hr.z, 58f);
                var vlg = bub.gameObject.AddComponent<VerticalLayoutGroup>();
                vlg.padding = new RectOffset(8, 8, 5, 5);
                vlg.spacing = 3f;
                vlg.childControlWidth = true;
                vlg.childControlHeight = true;
                vlg.childForceExpandWidth = true;
                vlg.childForceExpandHeight = false;

                GameObject topR = DeepSeaThemeFactory.CreateUiObject("TopRow", bub.transform);
                topR.AddComponent<LayoutElement>().preferredHeight = 18f;
                var th = topR.AddComponent<HorizontalLayoutGroup>();
                th.spacing = 4f;
                th.childControlWidth = true;
                th.childControlHeight = true;
                th.childForceExpandWidth = false;

                TMP_Text cName = DeepSeaThemeFactory.CreateLabel("Name", topR.transform, _uiCatalog, "", 13, DeepSeaThemeFactory.ColAccentGold, TextAlignmentOptions.Left, true);
                cName.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

                TMP_Text keyHint = DeepSeaThemeFactory.CreateLabel("Key", topR.transform, _uiCatalog, $"[{keyTags[i]}]上菜", 12, DeepSeaThemeFactory.ColTitleJade, TextAlignmentOptions.Right);
                keyHint.gameObject.AddComponent<LayoutElement>().preferredWidth = 54f;
                keyHint.gameObject.SetActive(false);

                GameObject midR = DeepSeaThemeFactory.CreateUiObject("MidRow", bub.transform);
                midR.AddComponent<LayoutElement>().preferredHeight = 30f;
                var mh = midR.AddComponent<HorizontalLayoutGroup>();
                mh.spacing = 6f;
                mh.childAlignment = TextAnchor.MiddleLeft;
                mh.childControlWidth = true;
                mh.childControlHeight = true;
                mh.childForceExpandWidth = false;
                mh.childForceExpandHeight = false;

                GameObject ordBoxGo = DeepSeaThemeFactory.CreateUiObject("OrderIcons", midR.transform);
                ordBoxGo.AddComponent<LayoutElement>().preferredHeight = 30f;
                var obh = ordBoxGo.AddComponent<HorizontalLayoutGroup>();
                obh.spacing = 3f;
                obh.childAlignment = TextAnchor.MiddleLeft;
                obh.childControlWidth = true;
                obh.childControlHeight = true;
                obh.childForceExpandWidth = false;
                obh.childForceExpandHeight = false;

                for (int k = 0; k < 3; k++)
                {
                    Image oIc = DeepSeaThemeFactory.CreateUiObject($"Icon_{k}", ordBoxGo.transform).AddComponent<Image>();
                    oIc.preserveAspect = true;
                    oIc.raycastTarget = false;
                    var oLe = oIc.gameObject.AddComponent<LayoutElement>();
                    oLe.minWidth = 30f;
                    oLe.preferredWidth = 30f;
                    oLe.minHeight = 30f;
                    oLe.preferredHeight = 30f;
                    oIc.gameObject.SetActive(false);
                    _custOrderIcons[i, k] = oIc;
                }

                GameObject patGo = DeepSeaThemeFactory.CreateSlicedPanel("PatBg", midR.transform, null, new Color(0.03f, 0.06f, 0.10f, 0.95f), false).gameObject;
                var patLe = patGo.AddComponent<LayoutElement>();
                patLe.minWidth = 64f;
                patLe.flexibleWidth = 1f;
                patLe.minHeight = 7f;
                patLe.preferredHeight = 7f;
                Image patFill = DeepSeaThemeFactory.CreateSlicedPanel("Fill", patGo.transform, null, new Color(0.32f, 0.86f, 0.58f, 1f), false);
                patFill.rectTransform.anchorMin = Vector2.zero;
                patFill.rectTransform.anchorMax = Vector2.one;
                patFill.rectTransform.offsetMin = Vector2.zero;
                patFill.rectTransform.offsetMax = Vector2.zero;

                TMP_Text ordTxt = DeepSeaThemeFactory.CreateLabel("EatStatus", midR.transform, _uiCatalog, "", 12, DeepSeaThemeFactory.ColAccentGold, TextAlignmentOptions.Center);
                var eatLe = ordTxt.gameObject.AddComponent<LayoutElement>();
                eatLe.flexibleWidth = 1f;
                eatLe.preferredHeight = 26f;
                ordTxt.gameObject.SetActive(false);

                cardGo.SetActive(false);
                _custCards[i] = cRt;
                _custNameTexts[i] = cName;
                _custServeHints[i] = keyHint;
                _custOrderBoxes[i] = ordBoxGo.GetComponent<RectTransform>();
                _custOrderTexts[i] = ordTxt;
                _custPatBarRoots[i] = patGo;
                _custPatFills[i] = patFill.rectTransform;
                _custPatImgs[i] = patFill;
            }

            // Floating Pop Texts layer
            GameObject floatGo = DeepSeaThemeFactory.CreateUiObject("FloatingLayer", stageParent);
            _stageFloatRoot = SetTopLeft(floatGo, 0f, 0f, StageW, StageH);

            // Feedback Toast banner (380, 62, 520, 30)
            Image toastImg = DeepSeaThemeFactory.CreateSlicedPanel("ToastBanner", stageParent, _uiCatalog != null ? _uiCatalog.slotSlateSelected : null, Color.white, false);
            SetTopLeft(toastImg.gameObject, 380f, 62f, 520f, 30f);
            _toastText = DeepSeaThemeFactory.CreateLabel("Txt", toastImg.transform, _uiCatalog, "", 14, DeepSeaThemeFactory.ColAccentGold, TextAlignmentOptions.Center, true);
            _toastText.rectTransform.anchorMin = Vector2.zero;
            _toastText.rectTransform.anchorMax = Vector2.one;
            _toastText.rectTransform.offsetMin = new Vector2(8f, 2f);
            _toastText.rectTransform.offsetMax = new Vector2(-8f, -2f);
            _toastBanner = toastImg.gameObject;
            _toastBanner.SetActive(false);
        }

        private void BuildTopWoodHeader(Transform parent)
        {
            Image topBar = DeepSeaThemeFactory.CreateSlicedPanel("TopBar", parent, _uiCatalog != null ? _uiCatalog.shopBeamWood : null, Color.white, true);
            SetTopLeft(topBar.gameObject, 6f, 4f, 1268f, 54f);

            var hlg = topBar.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(12, 10, 6, 6);
            hlg.spacing = 6f;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            TMP_Text brand = DeepSeaThemeFactory.CreateLabel("Brand", topBar.transform, _uiCatalog, "深海鲸堡小店", 18, DeepSeaThemeFactory.ColTitleJade, TextAlignmentOptions.Left, true, false);
            var brLe = brand.gameObject.AddComponent<LayoutElement>();
            brLe.preferredWidth = 114f;
            brLe.preferredHeight = 30f;

            Image decorChip = DeepSeaThemeFactory.CreateSlicedPanel("DecorChip", topBar.transform, _uiCatalog != null ? _uiCatalog.shopTraySlot : null, Color.white, false);
            var dcLe = decorChip.gameObject.AddComponent<LayoutElement>();
            dcLe.preferredWidth = 84f;
            dcLe.preferredHeight = 28f;
            _decorBadgeText = DeepSeaThemeFactory.CreateLabel("Txt", decorChip.transform, _uiCatalog, "初创木摊", 12, DeepSeaThemeFactory.ColAccentGold, TextAlignmentOptions.Center, false, false);
            _decorBadgeText.enableAutoSizing = true;
            _decorBadgeText.fontSizeMin = 9.5f;
            _decorBadgeText.fontSizeMax = 12f;
            StretchPadding(_decorBadgeText.rectTransform, 6f, 2f);

            Image coinChip = DeepSeaThemeFactory.CreateSlicedPanel("CoinChip", topBar.transform, _uiCatalog != null ? _uiCatalog.shopTraySlotLit : null, Color.white, false);
            var ccLe = coinChip.gameObject.AddComponent<LayoutElement>();
            ccLe.preferredWidth = 72f;
            ccLe.preferredHeight = 28f;
            var ch = coinChip.gameObject.AddComponent<HorizontalLayoutGroup>();
            ch.padding = new RectOffset(6, 6, 2, 2);
            ch.spacing = 4f;
            ch.childAlignment = TextAnchor.MiddleCenter;
            ch.childControlWidth = true;
            ch.childControlHeight = true;
            ch.childForceExpandWidth = false;

            if (_uiCatalog != null && _uiCatalog.coinShell != null)
            {
                var cIcon = DeepSeaThemeFactory.CreateUiObject("Icon", coinChip.transform).AddComponent<Image>();
                cIcon.sprite = _uiCatalog.coinShell;
                cIcon.preserveAspect = true;
                cIcon.raycastTarget = false;
                var ciLe = cIcon.gameObject.AddComponent<LayoutElement>();
                ciLe.preferredWidth = 18f;
                ciLe.preferredHeight = 18f;
            }
            _coinsText = DeepSeaThemeFactory.CreateLabel("Val", coinChip.transform, _uiCatalog, "0", 16, DeepSeaThemeFactory.ColAccentGold, TextAlignmentOptions.Center, true, false);
            _coinsText.gameObject.AddComponent<LayoutElement>().preferredWidth = 34f;

            Image statusSlot = DeepSeaThemeFactory.CreateSlicedPanel("StatusSlot", topBar.transform, _uiCatalog != null ? _uiCatalog.slotSlate : null, Color.white, false);
            var ssLe = statusSlot.gameObject.AddComponent<LayoutElement>();
            ssLe.flexibleWidth = 1f;
            ssLe.preferredHeight = 30f;
            _shiftStatusText = DeepSeaThemeFactory.CreateLabel("Txt", statusSlot.transform, _uiCatalog, "备餐中 · 点菜下锅或试吃Buff出海！", 13, DeepSeaThemeFactory.ColTextBone, TextAlignmentOptions.Center, false, false);
            _shiftStatusText.enableAutoSizing = true;
            _shiftStatusText.fontSizeMin = 11f;
            _shiftStatusText.fontSizeMax = 13f;
            StretchPadding(_shiftStatusText.rectTransform, 8f, 2f);

            Image buffSlot = DeepSeaThemeFactory.CreateSlicedPanel("BuffSlot", topBar.transform, _uiCatalog != null ? _uiCatalog.slotSlate : null, Color.white, false);
            var bsLe = buffSlot.gameObject.AddComponent<LayoutElement>();
            bsLe.preferredWidth = 138f;
            bsLe.preferredHeight = 28f;
            _buffPillText = DeepSeaThemeFactory.CreateLabel("Txt", buffSlot.transform, _uiCatalog, "出航Buff：无", 12, DeepSeaThemeFactory.ColTitleJade, TextAlignmentOptions.Center, false, false);
            _buffPillText.enableAutoSizing = true;
            _buffPillText.fontSizeMin = 9.5f;
            _buffPillText.fontSizeMax = 12f;
            StretchPadding(_buffPillText.rectTransform, 6f, 2f);

            _crewSkinBtn = DeepSeaThemeFactory.CreatePixelButton("CrewSkinBtn", topBar.transform, _uiCatalog, "店长：制服", "slate", 13, () =>
            {
                _useCrewUniform = !_useCrewUniform;
                RefreshCrewVisual();
            }, _audio);
            var csLe = _crewSkinBtn.gameObject.AddComponent<LayoutElement>();
            csLe.preferredWidth = 88f;
            csLe.preferredHeight = 34f;

            _shiftToggleBtn = DeepSeaThemeFactory.CreatePixelButton("ShiftBtn", topBar.transform, _uiCatalog, "开始 1:00 营业", "jade", 13, OnToggleShift, _audio);
            var stLe = _shiftToggleBtn.gameObject.AddComponent<LayoutElement>();
            stLe.preferredWidth = 116f;
            stLe.preferredHeight = 34f;

            Button upgBtn = DeepSeaThemeFactory.CreatePixelButton("UpgBtn", topBar.transform, _uiCatalog, "店铺升级", "amber", 13, () =>
            {
                RefreshUpgradesModal();
                _upgradeModal.SetActive(true);
            }, _audio);
            _upgradeModalBtn = upgBtn;
            var ugLe = upgBtn.gameObject.AddComponent<LayoutElement>();
            ugLe.preferredWidth = 88f;
            ugLe.preferredHeight = 34f;

            Button runBtn = DeepSeaThemeFactory.CreatePixelButton("RunBtn", topBar.transform, _uiCatalog, "出海 ▶", "aqua", 13, () =>
            {
                Close(true, restoreMenuBgm: false);
                OnStartRunRequested?.Invoke();
            }, _audio);
            var rnLe = runBtn.gameObject.AddComponent<LayoutElement>();
            rnLe.preferredWidth = 74f;
            rnLe.preferredHeight = 34f;

            Button backBtn = DeepSeaThemeFactory.CreatePixelButton("BackBtn", topBar.transform, _uiCatalog, "返回 ESC", "crimson", 13, () => Close(), _audio);
            var bkLe = backBtn.gameObject.AddComponent<LayoutElement>();
            bkLe.preferredWidth = 78f;
            bkLe.preferredHeight = 34f;
        }

        private void BuildKitchenDeck(Transform parent)
        {
            Image deck = DeepSeaThemeFactory.CreateSlicedPanel("KitchenDeck", parent, _uiCatalog != null ? _uiCatalog.shopBeamWood : null, Color.white, true);
            SetTopLeft(deck.gameObject, 6f, 494f, 1268f, 220f);

            var deckHlg = deck.gameObject.AddComponent<HorizontalLayoutGroup>();
            deckHlg.padding = new RectOffset(12, 12, 10, 10);
            deckHlg.spacing = 10f;
            deckHlg.childControlWidth = true;
            deckHlg.childControlHeight = true;
            deckHlg.childForceExpandWidth = false;
            deckHlg.childForceExpandHeight = true;

            // 4A Left: Ingredient Stock (28px) + 6 Dish Buttons (400px exact matching Godot ShopPanel.gd)
            Image leftBox = DeepSeaThemeFactory.CreateSlicedPanel("LeftMenuBox", deck.transform, _uiCatalog != null ? _uiCatalog.shopTraySlot : null, Color.white, true);
            var leftLe = leftBox.gameObject.AddComponent<LayoutElement>();
            leftLe.minWidth = 400f;
            leftLe.preferredWidth = 400f;
            leftLe.flexibleWidth = 0f;
            var leftVlg = leftBox.gameObject.AddComponent<VerticalLayoutGroup>();
            leftVlg.padding = new RectOffset(8, 8, 6, 6);
            leftVlg.spacing = 6f;
            leftVlg.childControlWidth = true;
            leftVlg.childControlHeight = true;
            leftVlg.childForceExpandWidth = true;
            leftVlg.childForceExpandHeight = false;

            GameObject ingRow = DeepSeaThemeFactory.CreateUiObject("IngredientsRow", leftBox.transform);
            var ingLe = ingRow.AddComponent<LayoutElement>();
            ingLe.minHeight = 28f;
            ingLe.preferredHeight = 28f;
            var ih = ingRow.AddComponent<HorizontalLayoutGroup>();
            ih.spacing = 6f;
            ih.childControlWidth = true;
            ih.childControlHeight = true;
            ih.childForceExpandWidth = true;
            ih.childForceExpandHeight = true;

            for (int i = 0; i < CoreCatalogs.AllPlantIds.Length; i++)
            {
                string pk = CoreCatalogs.AllPlantIds[i];
                Image chip = DeepSeaThemeFactory.CreateSlicedPanel($"Stock_{pk}", ingRow.transform, _uiCatalog != null ? _uiCatalog.slotSlate : null, Color.white, false);
                var ch = chip.gameObject.AddComponent<HorizontalLayoutGroup>();
                ch.padding = new RectOffset(6, 6, 2, 2);
                ch.spacing = 4f;
                ch.childAlignment = TextAnchor.MiddleCenter;
                ch.childControlWidth = true;
                ch.childControlHeight = true;
                ch.childForceExpandWidth = false;

                if (_uiCatalog != null)
                {
                    Sprite pIcon = _uiCatalog.GetPlantIcon(pk);
                    if (pIcon != null)
                    {
                        var ic = DeepSeaThemeFactory.CreateUiObject("Icon", chip.transform).AddComponent<Image>();
                        ic.sprite = pIcon;
                        ic.preserveAspect = true;
                        ic.raycastTarget = false;
                        var le = ic.gameObject.AddComponent<LayoutElement>();
                        le.preferredWidth = 20f;
                        le.preferredHeight = 20f;
                    }
                }
                TMP_Text cnt = DeepSeaThemeFactory.CreateLabel("Cnt", chip.transform, _uiCatalog, "×0", 13, DeepSeaThemeFactory.ColTitleJade, TextAlignmentOptions.Center, true, false);
                _plantCountTexts[pk] = cnt;
            }

            GameObject gridGo = DeepSeaThemeFactory.CreateUiObject("DishGrid", leftBox.transform);
            var gridLe = gridGo.AddComponent<LayoutElement>();
            gridLe.preferredHeight = 148f;
            gridLe.flexibleHeight = 1f;
            var glg = gridGo.AddComponent<GridLayoutGroup>();
            glg.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            glg.constraintCount = 3;
            glg.cellSize = new Vector2(124f, 68f);
            glg.spacing = new Vector2(6f, 6f);
            glg.childAlignment = TextAnchor.UpperCenter;

            for (int i = 0; i < 6 && i < CoreCatalogs.Dishes.Count; i++)
            {
                DishDef d = CoreCatalogs.Dishes[i];
                string did = d.Id;
                Button btn = DeepSeaThemeFactory.CreatePixelButton($"Dish_{did}", gridGo.transform, _uiCatalog, string.Empty, "slate", 13, () => OnCraftDish(did), _audio);
                Transform defaultLbl = btn.transform.Find("Label");
                if (defaultLbl != null) defaultLbl.gameObject.SetActive(false);

                RectTransform contentRt = DeepSeaThemeFactory.CreateFullRect("Content", btn.transform);
                contentRt.offsetMin = new Vector2(5f, 4f);
                contentRt.offsetMax = new Vector2(-5f, -4f);
                CanvasGroup contentCg = contentRt.gameObject.AddComponent<CanvasGroup>();
                contentCg.blocksRaycasts = false;
                contentCg.interactable = false;

                var dv = contentRt.gameObject.AddComponent<VerticalLayoutGroup>();
                dv.spacing = 2f;
                dv.childAlignment = TextAnchor.MiddleCenter;
                dv.childControlWidth = true;
                dv.childControlHeight = true;
                dv.childForceExpandWidth = true;
                dv.childForceExpandHeight = false;

                GameObject topD = DeepSeaThemeFactory.CreateUiObject("Top", contentRt);
                topD.AddComponent<LayoutElement>().preferredHeight = 22f;
                var th = topD.AddComponent<HorizontalLayoutGroup>();
                th.spacing = 4f;
                th.childAlignment = TextAnchor.MiddleCenter;
                th.childControlWidth = true;
                th.childControlHeight = true;
                th.childForceExpandWidth = false;

                TMP_Text keyLbl = DeepSeaThemeFactory.CreateLabel("Key", topD.transform, _uiCatalog, $"[{i + 1}]", 12, DeepSeaThemeFactory.ColTextMuted, TextAlignmentOptions.Center, false, false);
                keyLbl.gameObject.AddComponent<LayoutElement>().preferredWidth = 22f;

                var dIc = DeepSeaThemeFactory.CreateUiObject("Icon", topD.transform).AddComponent<Image>();
                dIc.sprite = _uiCatalog != null ? _uiCatalog.GetDishSprite(did) : null;
                dIc.preserveAspect = true;
                dIc.raycastTarget = false;
                var icLe = dIc.gameObject.AddComponent<LayoutElement>();
                icLe.preferredWidth = 22f;
                icLe.preferredHeight = 22f;

                TMP_Text pLbl = DeepSeaThemeFactory.CreateLabel("Price", topD.transform, _uiCatalog, $"{d.Price}币", 13, DeepSeaThemeFactory.ColAccentGold, TextAlignmentOptions.Left, true, false);
                pLbl.gameObject.AddComponent<LayoutElement>().preferredWidth = 36f;

                TMP_Text dTitle = DeepSeaThemeFactory.CreateLabel("Name", contentRt, _uiCatalog, d.Name, 13, DeepSeaThemeFactory.ColTextBone, TextAlignmentOptions.Center, true, false);
                dTitle.enableAutoSizing = true;
                dTitle.fontSizeMin = 10f;
                dTitle.fontSizeMax = 13f;
                dTitle.gameObject.AddComponent<LayoutElement>().preferredHeight = 18f;

                TMP_Text costLbl = DeepSeaThemeFactory.CreateLabel("Cost", contentRt, _uiCatalog, FormatShortCost(d.Cost), 11, DeepSeaThemeFactory.ColTitleJade, TextAlignmentOptions.Center, false, false);
                costLbl.enableAutoSizing = false;
                costLbl.gameObject.AddComponent<LayoutElement>().preferredHeight = 16f;

                _dishBtns[i] = btn;
                _dishContentGroups[i] = contentCg;
                _dishCostTexts[i] = costLbl;
            }

            // 4B Middle: 3 Cook Station Cards (~472px flexible middle matching Godot ShopPanel.gd)
            GameObject midGo = DeepSeaThemeFactory.CreateUiObject("StationsMid", deck.transform);
            var midLe = midGo.AddComponent<LayoutElement>();
            midLe.minWidth = 0f;
            midLe.preferredWidth = 472f;
            midLe.flexibleWidth = 1f;
            var mh = midGo.AddComponent<HorizontalLayoutGroup>();
            mh.spacing = 8f;
            mh.childControlWidth = true;
            mh.childControlHeight = true;
            mh.childForceExpandWidth = true;
            mh.childForceExpandHeight = true;

            BuildStationCard(midGo.transform, 0, "fryer", "① 酥炸锅", "汉堡 / 长条 / 脆脆块",
                _uiCatalog != null ? _uiCatalog.stationFryer1 : null, new[] { 0, 1 });
            BuildStationCard(midGo.transform, 1, "board", "② 组装板", "海草卷 / 至尊堡",
                _uiCatalog != null ? _uiCatalog.stationBoard : null, new[] { 2 });
            BuildStationCard(midGo.transform, 2, "soda", "③ 气泡饮机", "星光藻皇特饮",
                _uiCatalog != null ? _uiCatalog.stationSoda : null, new[] { 3 });

            // 4C Right: 3 Serving Tray Slots + Eat-Buff button (352px locked matching Godot ShopPanel.gd)
            Image rightBox = DeepSeaThemeFactory.CreateSlicedPanel("RightTrayBox", deck.transform, _uiCatalog != null ? _uiCatalog.shopTraySlot : null, Color.white, true);
            var rightLe = rightBox.gameObject.AddComponent<LayoutElement>();
            rightLe.minWidth = 352f;
            rightLe.preferredWidth = 352f;
            rightLe.flexibleWidth = 0f;
            var rightVlg = rightBox.gameObject.AddComponent<VerticalLayoutGroup>();
            rightVlg.padding = new RectOffset(8, 8, 6, 6);
            rightVlg.spacing = 5f;
            rightVlg.childControlWidth = true;
            rightVlg.childControlHeight = true;
            rightVlg.childForceExpandWidth = true;
            rightVlg.childForceExpandHeight = false;

            TMP_Text rtHdr = DeepSeaThemeFactory.CreateLabel("Header", rightBox.transform, _uiCatalog, "出餐托盘（QWE 递餐 · 试吃带 Buff）", 12, DeepSeaThemeFactory.ColAccentGold, TextAlignmentOptions.Center, true, false);
            rtHdr.gameObject.AddComponent<LayoutElement>().preferredHeight = 20f;

            GameObject trayRow = DeepSeaThemeFactory.CreateUiObject("TrayRow", rightBox.transform);
            trayRow.AddComponent<LayoutElement>().flexibleHeight = 1f;
            var trH = trayRow.AddComponent<HorizontalLayoutGroup>();
            trH.spacing = 6f;
            trH.childControlWidth = true;
            trH.childControlHeight = true;
            trH.childForceExpandWidth = true;
            trH.childForceExpandHeight = true;

            string[] keys = { "Q", "W", "E" };
            for (int ti = 0; ti < 3; ti++)
            {
                int slotIdx = ti;
                GameObject col = DeepSeaThemeFactory.CreateUiObject($"TrayCol_{ti}", trayRow.transform);
                var colV = col.AddComponent<VerticalLayoutGroup>();
                colV.spacing = 4f;
                colV.childControlWidth = true;
                colV.childControlHeight = true;
                colV.childForceExpandWidth = true;
                colV.childForceExpandHeight = false;

                Image tbFrame = DeepSeaThemeFactory.CreateSlicedPanel("Card", col.transform, _uiCatalog != null ? _uiCatalog.shopTraySlot : null, Color.white, true);
                tbFrame.gameObject.AddComponent<LayoutElement>().flexibleHeight = 1f;
                Button tbBtn = tbFrame.gameObject.AddComponent<Button>();
                tbBtn.targetGraphic = tbFrame;
                tbBtn.transition = Selectable.Transition.None;
                tbBtn.navigation = new Navigation { mode = Navigation.Mode.None };
                tbBtn.onClick.AddListener(() => OnTrayServeAuto(slotIdx));

                if (_uiCatalog != null && _uiCatalog.trayWood != null)
                {
                    var wood = DeepSeaThemeFactory.CreateUiObject("Wood", tbFrame.transform).AddComponent<Image>();
                    wood.sprite = _uiCatalog.trayWood;
                    wood.preserveAspect = true;
                    wood.color = new Color(1f, 1f, 1f, 0.78f);
                    wood.raycastTarget = false;
                    wood.rectTransform.anchorMin = new Vector2(0.06f, 0.22f);
                    wood.rectTransform.anchorMax = new Vector2(0.94f, 0.88f);
                    wood.rectTransform.offsetMin = Vector2.zero;
                    wood.rectTransform.offsetMax = Vector2.zero;
                }

                Image dishIc = DeepSeaThemeFactory.CreateUiObject("DishIcon", tbFrame.transform).AddComponent<Image>();
                dishIc.preserveAspect = true;
                dishIc.raycastTarget = false;
                dishIc.rectTransform.anchorMin = new Vector2(0.5f, 0.58f);
                dishIc.rectTransform.anchorMax = new Vector2(0.5f, 0.58f);
                dishIc.rectTransform.sizeDelta = new Vector2(52f, 52f);
                dishIc.gameObject.SetActive(false);

                GameObject crispGo = DeepSeaThemeFactory.CreateUiObject("CrispBadge", tbFrame.transform);
                Image crispImg = crispGo.AddComponent<Image>();
                crispImg.sprite = _uiCatalog != null ? _uiCatalog.badgeCrisp : null;
                crispImg.preserveAspect = true;
                crispImg.raycastTarget = false;
                crispImg.rectTransform.anchorMin = new Vector2(1f, 1f);
                crispImg.rectTransform.anchorMax = new Vector2(1f, 1f);
                crispImg.rectTransform.anchoredPosition = new Vector2(-14f, -14f);
                crispImg.rectTransform.sizeDelta = new Vector2(22f, 22f);
                crispGo.SetActive(false);

                TMP_Text dName = DeepSeaThemeFactory.CreateLabel("Name", tbFrame.transform, _uiCatalog, "空托盘", 12, DeepSeaThemeFactory.ColTextDisabled, TextAlignmentOptions.Center, false, false);
                dName.enableAutoSizing = true;
                dName.fontSizeMin = 10f;
                dName.fontSizeMax = 12f;
                dName.rectTransform.anchorMin = new Vector2(0f, 0f);
                dName.rectTransform.anchorMax = new Vector2(1f, 0f);
                dName.rectTransform.pivot = new Vector2(0.5f, 0f);
                dName.rectTransform.anchoredPosition = new Vector2(0f, 5f);
                dName.rectTransform.sizeDelta = new Vector2(-8f, 20f);

                Button eatBtn = DeepSeaThemeFactory.CreatePixelButton("EatBuffBtn", col.transform, _uiCatalog, "试吃Buff", "aqua", 12, () => OnEatTrayBuff(slotIdx), _audio);
                var eLe = eatBtn.gameObject.AddComponent<LayoutElement>();
                eLe.preferredHeight = 28f;

                _trayFrames[ti] = tbFrame;
                _trayDishIcons[ti] = dishIc;
                _trayCrispBadges[ti] = crispGo;
                _trayDishNames[ti] = dName;
                _trayServeBtns[ti] = tbBtn;
                _trayEatBtns[ti] = eatBtn;
            }
        }

        private void BuildStationCard(Transform parent, int cardIdx, string stationId, string titleTxt, string subTxt, Sprite iconSpr, int[] slotIndices)
        {
            Image card = DeepSeaThemeFactory.CreateSlicedPanel($"StationCard_{stationId}", parent, _uiCatalog != null ? _uiCatalog.slotSlate : null, Color.white, true);
            var btn = card.gameObject.AddComponent<Button>();
            btn.transition = Selectable.Transition.None;
            btn.navigation = new Navigation { mode = Navigation.Mode.None };
            btn.onClick.AddListener(() => TriggerCrispHit(stationId));

            var vb = card.gameObject.AddComponent<VerticalLayoutGroup>();
            vb.padding = new RectOffset(8, 8, 6, 8);
            vb.spacing = 4f;
            vb.childControlWidth = true;
            vb.childControlHeight = true;
            vb.childForceExpandWidth = true;
            vb.childForceExpandHeight = false;

            TMP_Text ttl = DeepSeaThemeFactory.CreateLabel("Title", card.transform, _uiCatalog, titleTxt, 15, DeepSeaThemeFactory.ColTitleJade, TextAlignmentOptions.Center, true, false);
            ttl.gameObject.AddComponent<LayoutElement>().preferredHeight = 20f;
            if (cardIdx == 0) _fryerTitle = ttl;

            Image tex = DeepSeaThemeFactory.CreateUiObject("Art", card.transform).AddComponent<Image>();
            tex.sprite = iconSpr;
            tex.preserveAspect = true;
            tex.raycastTarget = false;
            var tLe = tex.gameObject.AddComponent<LayoutElement>();
            tLe.minWidth = 0f;
            tLe.preferredWidth = 0f;
            tLe.preferredHeight = 76f;
            tLe.flexibleHeight = 1f;
            if (cardIdx == 0) _fryerIcon = tex;

            for (int bi = 0; bi < slotIndices.Length; bi++)
            {
                int slotIdx = slotIndices[bi];
                // Mirror Godot StationProgressBar: dark border -> inner pit -> gold crisp zone with crisp top/bottom rim lines + fill + white needle
                Image barOuter = DeepSeaThemeFactory.CreateSlicedPanel($"Bar_{slotIdx}", card.transform, null, new Color(0.18f, 0.36f, 0.54f, 0.96f), false);
                barOuter.gameObject.AddComponent<LayoutElement>().preferredHeight = 18f;

                Image barInner = DeepSeaThemeFactory.CreateSlicedPanel("Inner", barOuter.transform, null, new Color(0.03f, 0.06f, 0.12f, 0.98f), false);
                barInner.rectTransform.anchorMin = Vector2.zero;
                barInner.rectTransform.anchorMax = Vector2.one;
                barInner.rectTransform.offsetMin = new Vector2(2f, 2f);
                barInner.rectTransform.offsetMax = new Vector2(-2f, -2f);

                Image zoneImg = DeepSeaThemeFactory.CreateSlicedPanel("GoldZone", barInner.transform, null, new Color(0.96f, 0.74f, 0.20f, 0.42f), false);
                zoneImg.rectTransform.anchorMin = new Vector2(0.56f, 0f);
                zoneImg.rectTransform.anchorMax = new Vector2(0.84f, 1f);
                zoneImg.rectTransform.offsetMin = Vector2.zero;
                zoneImg.rectTransform.offsetMax = Vector2.zero;

                Image zTop = DeepSeaThemeFactory.CreateSlicedPanel("GoldTopRim", zoneImg.transform, null, new Color(1f, 0.92f, 0.48f, 0.96f), false);
                zTop.rectTransform.anchorMin = new Vector2(0f, 1f);
                zTop.rectTransform.anchorMax = new Vector2(1f, 1f);
                zTop.rectTransform.offsetMin = new Vector2(0f, -2f);
                zTop.rectTransform.offsetMax = Vector2.zero;

                Image zBot = DeepSeaThemeFactory.CreateSlicedPanel("GoldBotRim", zoneImg.transform, null, new Color(1f, 0.85f, 0.34f, 0.90f), false);
                zBot.rectTransform.anchorMin = new Vector2(0f, 0f);
                zBot.rectTransform.anchorMax = new Vector2(1f, 0f);
                zBot.rectTransform.offsetMin = Vector2.zero;
                zBot.rectTransform.offsetMax = new Vector2(0f, 2f);

                Image fillImg = DeepSeaThemeFactory.CreateSlicedPanel("Fill", barInner.transform, null, new Color(0.24f, 0.76f, 0.94f, 0.96f), false);
                fillImg.rectTransform.anchorMin = new Vector2(0f, 0f);
                fillImg.rectTransform.anchorMax = new Vector2(0f, 1f);
                fillImg.rectTransform.offsetMin = Vector2.zero;
                fillImg.rectTransform.offsetMax = Vector2.zero;

                Image needle = DeepSeaThemeFactory.CreateSlicedPanel("Needle", barInner.transform, null, Color.white, false);
                needle.rectTransform.anchorMin = new Vector2(0f, 0f);
                needle.rectTransform.anchorMax = new Vector2(0f, 1f);
                needle.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                needle.rectTransform.sizeDelta = new Vector2(3f, 2f);
                needle.gameObject.SetActive(false);

                _stationBarRoots[slotIdx] = barOuter.gameObject;
                _stationZoneOverlays[slotIdx] = zoneImg.rectTransform;
                _stationFillRts[slotIdx] = fillImg.rectTransform;
                _stationNeedleRts[slotIdx] = needle.rectTransform;
                _stationFillImgs[slotIdx] = fillImg;
            }

            TMP_Text hint = DeepSeaThemeFactory.CreateLabel("Hint", card.transform, _uiCatalog, subTxt, 12, DeepSeaThemeFactory.ColTextMuted, TextAlignmentOptions.Center, false, false);
            hint.gameObject.AddComponent<LayoutElement>().preferredHeight = 18f;
            _stationCardHints[cardIdx] = hint;
        }

        private static string FormatShortCost(PlantCost c)
        {
            var p = new List<string>(4);
            if (c.Kelp > 0) p.Add($"带{c.Kelp}");
            if (c.Nori > 0) p.Add($"菜{c.Nori}");
            if (c.Seaweed > 0) p.Add($"藻{c.Seaweed}");
            if (c.StarAlgae > 0) p.Add($"星{c.StarAlgae}");
            return p.Count > 0 ? string.Join(" ", p) : "免费";
        }

        private void BuildUpgradesModal(Transform parent)
        {
            _upgradeModal = DeepSeaThemeFactory.CreateFullRect("UpgradesModal", parent).gameObject;
            Image scrim = DeepSeaThemeFactory.CreateDimOverlay("Dim", _upgradeModal.transform, new Color(0.01f, 0.03f, 0.06f, 0.82f), true);
            var scrimBtn = scrim.gameObject.AddComponent<Button>();
            scrimBtn.transition = Selectable.Transition.None;
            scrimBtn.navigation = new Navigation { mode = Navigation.Mode.None };
            scrimBtn.onClick.AddListener(() => _upgradeModal.SetActive(false));

            Image panel = DeepSeaThemeFactory.CreateSlicedPanel("Panel", _upgradeModal.transform, _uiCatalog != null ? _uiCatalog.panelFrame : null, Color.white, true);
            panel.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            panel.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            panel.rectTransform.sizeDelta = new Vector2(680f, 0f);

            var pCsf = panel.gameObject.AddComponent<ContentSizeFitter>();
            pCsf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            pCsf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var vlg = panel.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(28, 28, 22, 22);
            vlg.spacing = 12f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            TMP_Text head = DeepSeaThemeFactory.CreateLabel("Head", panel.transform, _uiCatalog, "深海鲸堡 · 设施与保鲜兜升级", 24, DeepSeaThemeFactory.ColTitleJade, TextAlignmentOptions.Center, true);
            head.gameObject.AddComponent<LayoutElement>().preferredHeight = 32f;
            DeepSeaThemeFactory.CreateDivider("Div", panel.transform, 8f);

            for (int i = 0; i < 3 && i < CoreCatalogs.ShopUpgrades.Count; i++)
            {
                ShopUpgradeDef u = CoreCatalogs.ShopUpgrades[i];
                string trackId = u.Id;
                Image slot = DeepSeaThemeFactory.CreateSlicedPanel($"Upg_{u.Id}", panel.transform, _uiCatalog != null ? _uiCatalog.slotSlate : null, Color.white, true);
                slot.gameObject.AddComponent<LayoutElement>().preferredHeight = 82f;
                var sh = slot.gameObject.AddComponent<HorizontalLayoutGroup>();
                sh.padding = new RectOffset(14, 14, 10, 10);
                sh.spacing = 12f;
                sh.childAlignment = TextAnchor.MiddleLeft;
                sh.childControlWidth = true;
                sh.childControlHeight = true;
                sh.childForceExpandWidth = false;

                GameObject leftInfo = DeepSeaThemeFactory.CreateUiObject("Info", slot.transform);
                leftInfo.AddComponent<LayoutElement>().flexibleWidth = 1f;
                var iv = leftInfo.AddComponent<VerticalLayoutGroup>();
                iv.spacing = 4f;
                iv.childControlWidth = true;
                iv.childControlHeight = true;
                iv.childForceExpandWidth = true;
                iv.childForceExpandHeight = false;

                GameObject topLine = DeepSeaThemeFactory.CreateUiObject("TopLine", leftInfo.transform);
                topLine.AddComponent<LayoutElement>().preferredHeight = 22f;
                var tlh = topLine.AddComponent<HorizontalLayoutGroup>();
                tlh.spacing = 10f;
                tlh.childControlWidth = true;
                tlh.childControlHeight = true;
                tlh.childForceExpandWidth = false;

                TMP_Text nameLbl = DeepSeaThemeFactory.CreateLabel("Name", topLine.transform, _uiCatalog, u.Name, 16, DeepSeaThemeFactory.ColAccentGold, TextAlignmentOptions.Left, true);
                nameLbl.gameObject.AddComponent<LayoutElement>().preferredWidth = 170f;
                TMP_Text lvLbl = DeepSeaThemeFactory.CreateLabel("Lv", topLine.transform, _uiCatalog, "", 14, DeepSeaThemeFactory.ColTitleJade, TextAlignmentOptions.Left);
                lvLbl.gameObject.AddComponent<LayoutElement>().preferredWidth = 110f;

                TMP_Text descLbl = DeepSeaThemeFactory.CreateLabel("Desc", leftInfo.transform, _uiCatalog, "", 13, DeepSeaThemeFactory.ColTextBone, TextAlignmentOptions.Left);
                descLbl.gameObject.AddComponent<LayoutElement>().preferredHeight = 32f;

                Button buyBtn = DeepSeaThemeFactory.CreatePixelButton("Buy", slot.transform, _uiCatalog, "升级", "jade", 14, () => OnBuyUpgrade(trackId), _audio);
                var bLe = buyBtn.gameObject.AddComponent<LayoutElement>();
                bLe.preferredWidth = 146f;
                bLe.preferredHeight = 40f;

                _upgLevelTexts[i] = lvLbl;
                _upgDescTexts[i] = descLbl;
                _upgBuyBtns[i] = buyBtn;
            }

            GameObject closeRow = DeepSeaThemeFactory.CreateUiObject("CloseRow", panel.transform);
            closeRow.AddComponent<LayoutElement>().preferredHeight = 38f;
            var closeH = closeRow.AddComponent<HorizontalLayoutGroup>();
            closeH.childAlignment = TextAnchor.MiddleCenter;
            closeH.childControlWidth = true;
            closeH.childControlHeight = true;
            closeH.childForceExpandWidth = false;

            Button closeBtn = DeepSeaThemeFactory.CreatePixelButton("CloseBtn", closeRow.transform, _uiCatalog, "返回柜台", "slate", 15, () => _upgradeModal.SetActive(false), _audio);
            var cLe = closeBtn.gameObject.AddComponent<LayoutElement>();
            cLe.minWidth = 132f;
            cLe.preferredWidth = 132f;
            cLe.minHeight = 36f;
            cLe.preferredHeight = 36f;

            _upgradeModal.SetActive(false);
        }

        private void BuildSummaryModal(Transform parent)
        {
            Image scrim = DeepSeaThemeFactory.CreateDimOverlay("SummaryModal", parent, new Color(0.01f, 0.03f, 0.06f, 0.82f), true);
            _summaryModal = scrim.gameObject;

            Image panel = DeepSeaThemeFactory.CreateSlicedPanel("Panel", scrim.transform, _uiCatalog != null ? _uiCatalog.panelFrame : null, Color.white, true);
            panel.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            panel.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            panel.rectTransform.sizeDelta = new Vector2(548f, 0f);

            var pCsf = panel.gameObject.AddComponent<ContentSizeFitter>();
            pCsf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            pCsf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var vlg = panel.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(26, 26, 22, 20);
            vlg.spacing = 12f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            TMP_Text head = DeepSeaThemeFactory.CreateLabel("Head", panel.transform, _uiCatalog, "本轮打烊结算", 24, DeepSeaThemeFactory.ColTitleJade, TextAlignmentOptions.Center, true);
            head.gameObject.AddComponent<LayoutElement>().preferredHeight = 32f;
            DeepSeaThemeFactory.CreateDivider("Div", panel.transform, 8f);

            Image sumSlot = DeepSeaThemeFactory.CreateSlicedPanel(
                "SummarySlot", panel.transform, _uiCatalog != null ? _uiCatalog.statSlot : null, Color.white, false);
            sumSlot.gameObject.AddComponent<LayoutElement>().preferredHeight = 112f;
            _summaryBodyText = DeepSeaThemeFactory.CreateLabel("Body", sumSlot.transform, _uiCatalog, "", 15, DeepSeaThemeFactory.ColTextBone, TextAlignmentOptions.Center);
            StretchPadding(_summaryBodyText.rectTransform, 14f, 12f);

            GameObject row = DeepSeaThemeFactory.CreateUiObject("Actions", panel.transform);
            row.AddComponent<LayoutElement>().preferredHeight = 42f;
            var hlg = row.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 10f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            DeepSeaThemeFactory.CreatePixelButton("AgainBtn", row.transform, _uiCatalog, "再来一轮", "jade", 14, () =>
            {
                _summaryModal.SetActive(false);
                StartShift();
            }, _audio);

            DeepSeaThemeFactory.CreatePixelButton("UpgBtn", row.transform, _uiCatalog, "升级设施", "amber", 14, () =>
            {
                _summaryModal.SetActive(false);
                RefreshUpgradesModal();
                _upgradeModal.SetActive(true);
            }, _audio);

            DeepSeaThemeFactory.CreatePixelButton("RunBtn", row.transform, _uiCatalog, "出海 ▶", "aqua", 14, () =>
            {
                _summaryModal.SetActive(false);
                Close(true, restoreMenuBgm: false);
                OnStartRunRequested?.Invoke();
            }, _audio);

            DeepSeaThemeFactory.CreatePixelButton("StayBtn", row.transform, _uiCatalog, "留店里", "slate", 14, () => _summaryModal.SetActive(false), _audio);

            _summaryModal.SetActive(false);
        }

        private void RefreshUi()
        {
            int decorLv = _save != null ? _save.Progress.shopDecorLv : 0;
            int fryerLv = _save != null ? _save.Progress.shopFryerLv : 0;
            string[] dNames = { "初创木摊", "珊瑚雅座 ★", "金牌名店 ★★" };
            _decorBadgeText.text = dNames[Mathf.Clamp(decorLv, 0, 2)];
            _coinsText.text = (_save != null ? _save.Progress.shellCoins : 0).ToString();

            if (_fryerIcon != null && _uiCatalog != null)
            {
                _fryerIcon.sprite = fryerLv >= 1 && _uiCatalog.stationFryer2 != null ? _uiCatalog.stationFryer2 : _uiCatalog.stationFryer1;
            }
            if (_fryerTitle != null)
            {
                _fryerTitle.text = fryerLv >= 1 ? "① 双联酥炸锅" : "① 酥炸锅";
            }

            if (!_shiftActive)
            {
                _shiftStatusText.text = "备餐中 · 点菜下锅或试吃Buff出海！";
                DeepSeaThemeFactory.SetButtonText(_shiftToggleBtn, "开始 1:00 营业");
                DeepSeaThemeFactory.SetButtonFamily(_shiftToggleBtn, _uiCatalog, "jade");
            }
            else
            {
                DeepSeaThemeFactory.SetButtonText(_shiftToggleBtn, "提前打烊");
                DeepSeaThemeFactory.SetButtonFamily(_shiftToggleBtn, _uiCatalog, "amber");
            }

            string buffId = _save != null ? _save.Progress.activeMealBuff : string.Empty;
            if (!string.IsNullOrEmpty(buffId))
            {
                DishDef bd = CoreCatalogs.GetDish(buffId);
                _buffPillText.text = bd != null ? $"Buff：{bd.BuffName}" : "Buff：已激活";
                _buffPillText.color = DeepSeaThemeFactory.ColAccentGold;
            }
            else
            {
                _buffPillText.text = "出航Buff：无";
                _buffPillText.color = DeepSeaThemeFactory.ColTextMuted;
            }

            for (int i = 0; i < CoreCatalogs.AllPlantIds.Length; i++)
            {
                string pk = CoreCatalogs.AllPlantIds[i];
                if (_plantCountTexts.TryGetValue(pk, out TMP_Text lbl))
                {
                    lbl.text = $"×{(_save != null ? _save.GetIngredientCount(pk) : 0)}";
                }
            }

            for (int i = 0; i < _dishBtns.Length && i < CoreCatalogs.Dishes.Count; i++)
            {
                DishDef d = CoreCatalogs.Dishes[i];
                bool canAfford = _save != null && _save.HasIngredients(d.Cost);
                _dishBtns[i].interactable = canAfford;
                if (_dishContentGroups[i] != null)
                {
                    _dishContentGroups[i].alpha = canAfford ? 1f : 0.55f;
                }
                _dishCostTexts[i].color = canAfford ? DeepSeaThemeFactory.ColTitleJade : DeepSeaThemeFactory.ColTextDisabled;
            }

            RefreshCrewVisual();
            RefreshCustomersUi();
            RefreshTrayUi();
            UpdateStationBarsVisual();

            if (_upgradeModalBtn != null && _save != null)
            {
                bool anyUpgrade = false;
                for (int i = 0; i < CoreCatalogs.ShopUpgrades.Count; i++)
                {
                    ShopUpgradeDef u = CoreCatalogs.ShopUpgrades[i];
                    int cur = u.Id switch
                    {
                        "fryer" => _save.Progress.shopFryerLv,
                        "decor" => _save.Progress.shopDecorLv,
                        _ => _save.Progress.coolerUpgradeLv
                    };
                    if (cur < u.MaxLevel && cur < u.Costs.Length && _save.Progress.shellCoins >= u.Costs[cur])
                    {
                        anyUpgrade = true;
                        break;
                    }
                }
                DeepSeaThemeFactory.SetButtonText(_upgradeModalBtn, anyUpgrade ? "★ 店铺升级" : "店铺升级");
                DeepSeaThemeFactory.SetButtonFamily(_upgradeModalBtn, _uiCatalog, anyUpgrade ? "amber" : "slate");
            }
        }

        private void RefreshCrewVisual()
        {
            if (_crewSkinBtn != null)
            {
                if (_useCrewUniform)
                {
                    DeepSeaThemeFactory.SetButtonText(_crewSkinBtn, "店长：制服");
                }
                else
                {
                    string eqSkin = _save != null ? _save.Progress.equippedSkin : "default";
                    ArtworkDef art = CoreCatalogs.GetArtwork(eqSkin);
                    DeepSeaThemeFactory.SetButtonText(_crewSkinBtn, $"店长：{(art != null ? art.Name : "女仆")}");
                }
            }
            if (_crewImage == null || _uiCatalog == null) return;
            if (!_useCrewUniform)
            {
                string eqSkin = _save != null ? _save.Progress.equippedSkin : "default";
                SkinPortraitSprites sp = _uiCatalog.GetSkinPortrait(eqSkin);
                if (sp.preview != null)
                {
                    _crewImage.sprite = sp.preview;
                    return;
                }
            }
            _crewImage.sprite = _crewPose switch
            {
                "cook" => _uiCatalog.crewCook != null ? _uiCatalog.crewCook : _uiCatalog.crewWelcome,
                "serve" => _uiCatalog.crewServe != null ? _uiCatalog.crewServe : _uiCatalog.crewWelcome,
                "cheer" => _uiCatalog.crewCheer != null ? _uiCatalog.crewCheer : _uiCatalog.crewWelcome,
                _ => _uiCatalog.crewWelcome
            };
        }

        private void RefreshCustomersUi()
        {
            for (int i = 0; i < _custSlots.Length; i++)
            {
                CustomerSlotState cu = _custSlots[i];
                bool show = cu.Occupied;
                _custCards[i].gameObject.SetActive(show);
                _custSprites[i].gameObject.SetActive(show);
                if (!show) continue;

                ShopCustomerDef spec = CoreCatalogs.GetCustomer(cu.CustId);
                if (_uiCatalog != null)
                {
                    CustomerSpritePair pair = _uiCatalog.GetCustomerSprites(cu.CustId);
                    _custSprites[i].sprite = cu.Eating ? pair.eatSprite : pair.waitSprite;
                }
                float baseY = i == 0 ? 258f : 290f;
                _custSpriteOrigin[i].y = baseY + spec.YOffset;
                _custNameTexts[i].text = spec.Name;

                if (cu.Eating)
                {
                    if (_custServeHints[i] != null) _custServeHints[i].gameObject.SetActive(false);
                    if (_custOrderBoxes[i] != null) _custOrderBoxes[i].gameObject.SetActive(false);
                    _custPatBarRoots[i].SetActive(false);
                    _custOrderTexts[i].gameObject.SetActive(true);
                    _custOrderTexts[i].text = cu.Happy ? "★ 超满足享用中！" : "开心享用中~";
                    _custOrderTexts[i].color = DeepSeaThemeFactory.ColAccentGold;
                }
                else
                {
                    _custOrderTexts[i].gameObject.SetActive(false);
                    if (_custOrderBoxes[i] != null) _custOrderBoxes[i].gameObject.SetActive(true);
                    _custPatBarRoots[i].SetActive(true);

                    float ratio = Mathf.Clamp01(cu.Patience / Mathf.Max(cu.MaxPatience, 1f));
                    if (_custPatFills[i] != null)
                    {
                        _custPatFills[i].anchorMax = new Vector2(ratio, 1f);
                        _custPatImgs[i].color = ratio > 0.5f
                            ? new Color(0.32f, 0.86f, 0.58f, 1f)
                            : (ratio > 0.25f ? DeepSeaThemeFactory.ColAccentGold : DeepSeaThemeFactory.ColTextDanger);
                    }

                    bool canServeNow = false;
                    for (int k = 0; k < 3; k++)
                    {
                        Image oIc = _custOrderIcons[i, k];
                        if (oIc == null) continue;
                        if (k < cu.Orders.Count)
                        {
                            string oid = cu.Orders[k];
                            oIc.sprite = _uiCatalog != null ? _uiCatalog.GetDishSprite(oid) : null;
                            oIc.gameObject.SetActive(true);
                            if (TrayHasDish(oid)) canServeNow = true;
                        }
                        else
                        {
                            oIc.gameObject.SetActive(false);
                        }
                    }
                    if (_custServeHints[i] != null) _custServeHints[i].gameObject.SetActive(canServeNow);
                }
            }
        }

        private void RefreshTrayUi()
        {
            string[] keys = { "Q", "W", "E" };
            for (int i = 0; i < _tray.Length; i++)
            {
                TraySlotState ts = _tray[i];
                bool hasDish = !string.IsNullOrEmpty(ts.DishId);
                _trayDishIcons[i].gameObject.SetActive(hasDish);
                _trayCrispBadges[i].SetActive(hasDish && ts.Crisp);
                _trayServeBtns[i].interactable = hasDish;
                _trayEatBtns[i].interactable = hasDish;
                DeepSeaThemeFactory.SetButtonFamily(_trayEatBtns[i], _uiCatalog, hasDish ? "aqua" : "slate");

                if (_uiCatalog != null)
                {
                    _trayFrames[i].sprite = !hasDish
                        ? _uiCatalog.shopTraySlot
                        : (ts.Crisp && _uiCatalog.shopTraySlotCrisp != null ? _uiCatalog.shopTraySlotCrisp : _uiCatalog.shopTraySlotLit);
                }

                if (hasDish)
                {
                    DishDef d = CoreCatalogs.GetDish(ts.DishId);
                    if (_uiCatalog != null) _trayDishIcons[i].sprite = _uiCatalog.GetDishSprite(ts.DishId);
                    string star = ts.Crisp ? "★" : string.Empty;
                    _trayDishNames[i].text = $"{star}{(d != null ? d.Name : ts.DishId)}";
                    _trayDishNames[i].color = ts.Crisp ? DeepSeaThemeFactory.ColAccentGold : DeepSeaThemeFactory.ColTextBone;
                }
                else
                {
                    _trayDishNames[i].text = "空托盘";
                    _trayDishNames[i].color = DeepSeaThemeFactory.ColTextMuted;
                }
            }
        }

        private void UpdateStationBarsVisual()
        {
            int fryerLv = _save != null ? _save.Progress.shopFryerLv : 0;
            int maxFryer = fryerLv >= 1 ? 2 : 1;
            Vector2 zone = GetGoldZone();

            if (_stationBarRoots[1] != null)
            {
                _stationBarRoots[1].SetActive(maxFryer >= 2);
            }

            for (int i = 0; i < _cookSlots.Length; i++)
            {
                CookSlotState cs = _cookSlots[i];
                if (_stationZoneOverlays[i] != null)
                {
                    _stationZoneOverlays[i].anchorMin = new Vector2(zone.x, 0f);
                    _stationZoneOverlays[i].anchorMax = new Vector2(zone.y, 1f);
                }
                if (_stationFillRts[i] != null)
                {
                    float p = Mathf.Clamp01(cs.Progress);
                    _stationFillRts[i].anchorMax = new Vector2(p, 1f);
                    bool inZone = cs.Active && p >= zone.x && p <= zone.y;
                    _stationFillImgs[i].color = inZone
                        ? new Color(0.98f, 0.78f, 0.24f, 0.96f)
                        : new Color(0.24f, 0.76f, 0.94f, 0.96f);
                    if (_stationNeedleRts[i] != null)
                    {
                        _stationNeedleRts[i].gameObject.SetActive(cs.Active && p > 0.01f);
                        _stationNeedleRts[i].anchorMin = new Vector2(p, 0f);
                        _stationNeedleRts[i].anchorMax = new Vector2(p, 1f);
                        _stationNeedleRts[i].anchoredPosition = Vector2.zero;
                    }
                }
            }

            UpdateCardHint(0, "fryer", "汉堡 / 长条 / 脆脆块", zone);
            UpdateCardHint(1, "board", "海草卷 / 至尊堡", zone);
            UpdateCardHint(2, "soda", "星光藻皇特饮", zone);
        }

        private void UpdateCardHint(int cardIdx, string stationId, string idleTxt, Vector2 zone)
        {
            if (_stationCardHints[cardIdx] == null) return;
            for (int i = 0; i < _cookSlots.Length; i++)
            {
                CookSlotState cs = _cookSlots[i];
                if (cs.Station != stationId || !cs.Active) continue;
                if (cs.ReadyHold)
                {
                    _stationCardHints[cardIdx].text = "满盘待取出!";
                    _stationCardHints[cardIdx].color = DeepSeaThemeFactory.ColTextDanger;
                    return;
                }
                if (cs.Progress >= zone.x && cs.Progress <= zone.y)
                {
                    _stationCardHints[cardIdx].text = "★ 点我 / Space 金脆!";
                    _stationCardHints[cardIdx].color = DeepSeaThemeFactory.ColAccentGold;
                    return;
                }
                DishDef d = CoreCatalogs.GetDish(cs.DishId);
                _stationCardHints[cardIdx].text = d != null ? $"制作 {d.Name}…" : "制作中…";
                _stationCardHints[cardIdx].color = DeepSeaThemeFactory.ColTextBone;
                return;
            }
            _stationCardHints[cardIdx].text = idleTxt;
            _stationCardHints[cardIdx].color = DeepSeaThemeFactory.ColTextMuted;
        }

        private void RefreshUpgradesModal()
        {
            if (_save == null) return;
            int coins = _save.Progress.shellCoins;

            for (int i = 0; i < 3 && i < CoreCatalogs.ShopUpgrades.Count; i++)
            {
                ShopUpgradeDef u = CoreCatalogs.ShopUpgrades[i];
                int lv = u.Id == "fryer" ? _save.Progress.shopFryerLv
                    : (u.Id == "decor" ? _save.Progress.shopDecorLv : _save.Progress.coolerUpgradeLv);
                bool maxed = lv >= u.MaxLevel;

                _upgLevelTexts[i].text = $"Lv.{lv} / {u.MaxLevel}";
                _upgDescTexts[i].text = maxed
                    ? "已升至最高级 · 全效果已激活！"
                    : u.Descriptions[Mathf.Clamp(lv, 0, u.Descriptions.Length - 1)];

                if (maxed)
                {
                    _upgBuyBtns[i].interactable = false;
                    DeepSeaThemeFactory.SetButtonText(_upgBuyBtns[i], "已满级 ✓");
                    DeepSeaThemeFactory.SetButtonFamily(_upgBuyBtns[i], _uiCatalog, "jade");
                }
                else
                {
                    int cost = u.Costs[Mathf.Clamp(lv, 0, u.Costs.Length - 1)];
                    bool affordable = coins >= cost;
                    _upgBuyBtns[i].interactable = affordable;
                    DeepSeaThemeFactory.SetButtonText(_upgBuyBtns[i], $"{cost} 贝壳币升级");
                    DeepSeaThemeFactory.SetButtonFamily(_upgBuyBtns[i], _uiCatalog, affordable ? "jade" : "slate");
                }
            }
        }

        private static void StretchPadding(RectTransform rt, float hPad, float vPad)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(hPad, vPad);
            rt.offsetMax = new Vector2(-hPad, -vPad);
        }
    }
}
