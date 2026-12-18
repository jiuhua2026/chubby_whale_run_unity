using System;
using System.Collections.Generic;
using ChubbyWhale.Config;
using ChubbyWhale.FX;
using ChubbyWhale.Services;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ChubbyWhale.UI
{
    /// <summary>
    /// Papa's Burgeria-inspired close-up multi-station Deep-Sea Whale Burger Shop ("老爹鲸堡店"):
    /// 1) Strict Ingredient Gate: requires enough raw plants to craft at least 1 dish before opening a shift.
    /// 2) Pre-Shift 10s Quick-Prep: single centered raw plant on cutting board with 4 custom animations
    ///    (slash/press/roast/shake) that transforms in-place into same-size semi-finished prep (+10% fresh tip + skip).
    /// 3) Dual-Camera Order Station: left 1/3 brass-framed Manager View (with kitchen swinging door + sole neon whale sign)
    ///    and right 2/3 first-person behind-counter dining hall (customers outside counter behind opaque y=549 oak tabletop,
    ///    brass bell relocated to bottom-right, cream paper order ticket on right).
    /// 4) Fry Station: dual brass griddle bays aligned to (392,502) & (888,502) with golden-crisp timing.
    /// 5) Build Station: maple cutting board at (639,508), free shop base containers + rhythm drop-stacking for all 6 dishes.
    /// </summary>
    public sealed class ShopView : MonoBehaviour
    {
        private const float StageW = 1280f;
        private const float StageH = 720f;
        private const int CustomersPerShift = 4;
        private const int MaxOrderQueueSize = 3;

        // Calibrated UGUI coordinates (1280x720 centered: ux = px - 640, uy = 360 - py)
        private const float OrderCounterEdgeUguiY = 360f - 549f;                    // -189f (y=549 on v9 seamless bg)
        private const float OrderCustomerCenterX = 665f - 640f;                     // +25f
        private static readonly float[] QueueSlotX = { 45f, -194f, -394f };         // C-pos (+45 when queued), #2 mid-left, #3 doorway
        private static readonly float[] QueueSlotScale = { 1.00f, 0.82f, 0.70f };
        private static readonly float[] QueueSlotDarken = { 0.00f, 0.09f, 0.18f };
        private static readonly Vector2 FryLeftCenter = new Vector2(-248f, -142f);  // (392, 502)
        private static readonly Vector2 FryRightCenter = new Vector2(248f, -142f);  // (888, 502)
        private static readonly Vector2 BuildBoardAnchor = new Vector2(-1f, -148f); // (639, 508)

        private enum ShopStation
        {
            Order,
            Prep,
            Fry,
            Build
        }

        private enum TicketPhase
        {
            NeedsFry,
            Frying,
            NeedsBuild,
            ReadyToServe,
            Served
        }

        private sealed class OrderTicket
        {
            public int TicketNo;
            public string CustomerId;
            public string DishId;
            public float Patience;
            public float MaxPatience;
            public TicketPhase Phase;
            public int FryBayIndex = -1;
            public float FryScore = 100f;
            public bool IsCrisp;
            public float StackScore = 100f;
            public float StackScoreSum;
            public int StackCount;
            public int NextBuildLayerIdx;
            public readonly List<float> PlacedLayerOffsetX = new List<float>(8);
        }

        private sealed class WaitingCustomer
        {
            public string CustomerId;
            public string DishId;
            public string WaitLine;
            public float QueuePatience;
            public float MaxQueuePatience;
            public float DisplayX;
            public float DisplayScale;
        }

        private sealed class FryBayState
        {
            public bool Active;
            public int TicketNo = -1;
            public string DishId = string.Empty;
            public float Progress;
            public float Duration = 3.2f;
            public bool ZoneCued;
        }

        private sealed class FloatingTextAnim
        {
            public TMP_Text Label;
            public RectTransform Rt;
            public float Elapsed;
            public Vector2 StartPos;
            public Color BaseColor;
        }

        private sealed class LiquidFillAnim
        {
            public Image Target;
            public float Elapsed;
            public float Duration;
        }

        private sealed class PrepParticleAnim
        {
            public Image Img;
            public RectTransform Rt;
            public Vector2 Vel;
            public float Gravity;
            public float Elapsed;
            public float Lifetime;
            public float SpinSpeed;
            public Color BaseColor;
            public float StartScale;
            public float EndScale;
        }

        public event Action OnStartRunRequested;
        public event Action OnClosed;

        private SaveService _save;
        private AudioService _audio;
        private UiSpriteCatalogSO _uiCatalog;
        private FxCatalogSO _fxCatalog;

        private bool _isOpen;
        private bool _choosingMode;
        private CanvasGroup _windowInput;
        private Mask _windowMask;
        private PortholeGraphic _window, _rim;
        private bool _entering;
        private float _windowTime;
        private Action _onRevealed;
        public bool IsTransitioning { get; private set; }
        private int _openedFrame = -1;
        private float _animTime;
        private float _toastTimer;

        private ShopStation _station = ShopStation.Order;
        private bool _shiftActive;
        private bool _useCrewUniform = true;
        private string _crewPose = "welcome";
        private float _crewPoseTimer;

        // Shift state (up to 4 customers based on real ingredient stock)
        private readonly PapaShopRecipes.ShopPrepState _prepState = new PapaShopRecipes.ShopPrepState();
        private readonly List<PapaShopRecipes.PrepStepDef> _activePrepQueue = new List<PapaShopRecipes.PrepStepDef>(4);
        private int _prepIndex;
        private int _prepTaps;
        private float _prepAdvanceDelay;
        private float _prepShakeTimer;
        private float _prepFlashTimer;

        private readonly List<string> _shiftCustomerQueue = new List<string>(CustomersPerShift);
        private readonly List<WaitingCustomer> _waitingQueue = new List<WaitingCustomer>(MaxOrderQueueSize);
        private int _shiftCustomerCursor;
        private int _shiftTargetCustomers = CustomersPerShift;
        private float _nextArrivalTimer;
        private bool _hasUnseenArrival;

        private readonly List<OrderTicket> _tickets = new List<OrderTicket>(CustomersPerShift);
        private int _nextTicketNo = 1;
        private int _selectedTicketNo = -1;

        private readonly FryBayState[] _fryBays = { new FryBayState(), new FryBayState() };

        // Serving showcase state on Order station
        private bool _showingServeResult;
        private float _serveResultTimer;
        private float _serveTraySlide;
        private string _serveResultCustId = string.Empty;
        private string _serveResultDishId = string.Empty;

        // Shift stats
        private int _shiftRevenue;
        private int _shiftServed;
        private int _shiftCrispHits;
        private int _shiftDisguiseHits;
        private float _shiftTotalScoreSum;

        // Build station rhythm sway state
        private float _swayPhase;
        private float _swayX;
        private readonly List<LiquidFillAnim> _liquidAnims = new List<LiquidFillAnim>(2);
        private readonly List<FloatingTextAnim> _floatingTexts = new List<FloatingTextAnim>(12);
        private readonly List<PrepParticleAnim> _prepParticles = new List<PrepParticleAnim>(24);

        // Root & Shared UI
        private RectTransform _stageBox;
        private RectTransform _floatRoot;
        private RectTransform _prepFxRoot;
        private GameObject _toastBanner;
        private TMP_Text _toastText;

        // Header UI
        private TMP_Text _decorBadgeText;
        private TMP_Text _coinsText;
        private TMP_Text _shiftProgressText;
        private TMP_Text _buffPillText;
        private Button _crewSkinBtn;
        private readonly Dictionary<string, TMP_Text> _plantCountTexts = new Dictionary<string, TMP_Text>(4);

        // Ticket Rail UI
        private GameObject _ticketRailRoot;
        private readonly Button[] _ticketSlotBtns = new Button[CustomersPerShift];
        private readonly Image[] _ticketSlotBgs = new Image[CustomersPerShift];
        private readonly Image[] _ticketCustIcons = new Image[CustomersPerShift];
        private readonly Image[] _ticketDishIcons = new Image[CustomersPerShift];
        private readonly TMP_Text[] _ticketStatusTexts = new TMP_Text[CustomersPerShift];
        private readonly RectTransform[] _ticketPatFills = new RectTransform[CustomersPerShift];
        private readonly Image[] _ticketPatImgs = new Image[CustomersPerShift];

        // Bottom Station Nav UI
        private Button _navOrderBtn;
        private Button _navFryBtn;
        private Button _navBuildBtn;
        private TMP_Text _navOrderBadge;
        private TMP_Text _navFryBadge;
        private TMP_Text _navBuildBadge;
        private Button _shiftActionBtn;
        private Button _eatBuffBtn;

        // 1) Order Station UI (Dual-Camera: Collapsible Left Manager Window + Right Dining Hall)
        private GameObject _orderStationRoot;
        private GameObject _managerWindowRoot;
        private Button _managerExpandBtn;
        private bool _managerViewExpanded;
        private Image _crewImage;
        private RectTransform _crewRt;
        private Vector2 _crewBasePos;
        private GameObject _idleHintStrip;
        private TMP_Text _idleHintText;
        private Button _idleGoRunBtn;

        private GameObject _customerFocusRoot;
        private Image _custPortraitImg;
        private RectTransform _custPortraitRt;
        private Vector2 _custBasePos;
        private readonly Image[] _queueImgs = new Image[MaxOrderQueueSize];
        private readonly RectTransform[] _queueRts = new RectTransform[MaxOrderQueueSize];
        private readonly GameObject[] _queueBadgeRoots = new GameObject[MaxOrderQueueSize];
        private readonly TMP_Text[] _queueBadgeTexts = new TMP_Text[MaxOrderQueueSize];
        private readonly RectTransform[] _queuePatFills = new RectTransform[MaxOrderQueueSize];
        private readonly Image[] _queuePatImgs = new Image[MaxOrderQueueSize];

        private GameObject _orderTicketCard;
        private TMP_Text _custNameText;
        private TMP_Text _custLineText;
        private Image _custDishPreviewImg;
        private TMP_Text _custDishNameText;
        private TMP_Text _custCostHintText;
        private Button _takeOrderBtn;

        // Serve Result UI (Wooden Tray + Plated Dish + Nameplate Speech Bubble + Warm 3-Bar Score Card)
        private GameObject _serveTrayRoot;
        private RectTransform _serveTrayRt;
        private Image _serveTrayImg;
        private RectTransform _serveDishRoot;
        private readonly List<GameObject> _spawnedServeDishObjs = new List<GameObject>(10);
        private GameObject _serveBubbleRoot;
        private TMP_Text _serveBubbleNameText;
        private TMP_Text _serveBubbleLineText;
        private GameObject _serveScoreCard;
        private TMP_Text _serveScoreTitle;
        private readonly RectTransform[] _serveMetricFills = new RectTransform[3];
        private readonly TMP_Text[] _serveMetricPctTexts = new TMP_Text[3];
        private TMP_Text _serveEarnText;
        private Button _serveNextBtn;

        // 2) Prep Station UI (Single Centered Item + In-Place Transform + 4 Custom FX)
        private GameObject _prepStationRoot;
        private TMP_Text _prepHeaderText;
        private TMP_Text _prepSubText;
        private Image _prepCenterImg;
        private RectTransform _prepCenterRt;
        private TMP_Text _prepVerbText;
        private RectTransform _prepBarFill;
        private Button _prepTapAreaBtn;
        private Button _prepSkipBtn;

        // 3) Fry Station UI
        private GameObject _fryStationRoot;
        private readonly Button[] _fryBayBtns = new Button[2];
        private readonly Image[] _fryFoodImgs = new Image[2];
        private readonly RectTransform[] _fryFoodRts = new RectTransform[2];
        private readonly GameObject[] _fryBarRoots = new GameObject[2];
        private readonly RectTransform[] _fryZoneOverlays = new RectTransform[2];
        private readonly RectTransform[] _fryFillRts = new RectTransform[2];
        private readonly Image[] _fryFillImgs = new Image[2];
        private readonly RectTransform[] _fryNeedleRts = new RectTransform[2];
        private readonly TMP_Text[] _fryBayHintTexts = new TMP_Text[2];
        private GameObject _fryRightLockOverlay;
        private TMP_Text _fryPromptText;
        private Button _fryQuickDropBtn;

        // 4) Build Station UI
        private GameObject _buildStationRoot;
        private RectTransform _buildStackRoot;
        private Image _buildSwayImg;
        private RectTransform _buildSwayRt;
        private RectTransform _buildGuideLineRt;
        private TMP_Text _buildHeaderText;
        private TMP_Text _buildBaseHintText;
        private TMP_Text _buildRecipeListText;
        private TMP_Text _buildActionHintText;
        private Button _buildDropAreaBtn;
        private Button _buildServeBtn;
        private readonly List<GameObject> _spawnedStackObjs = new List<GameObject>(12);

        // Modals
        private GameObject _upgradeModal;
        private readonly TMP_Text[] _upgLevelTexts = new TMP_Text[3];
        private readonly TMP_Text[] _upgDescTexts = new TMP_Text[3];
        private readonly Button[] _upgBuyBtns = new Button[3];

        private GameObject _mealBuffModal;
        private readonly Image[] _mealDishCardBgs = new Image[6];
        private readonly Button[] _mealDishBtns = new Button[6];
        private readonly TMP_Text[] _mealDishMetaTexts = new TMP_Text[6];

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

        public void EnterThroughWindow(Action onRevealed = null)
        {
            if (IsTransitioning || _isOpen) return;
            Open();
            _onRevealed = onRevealed;
            BeginWindow(true);
        }

        private void BeginWindow(bool entering)
        {
            if (_window == null)
            {
                _windowInput = gameObject.AddComponent<CanvasGroup>();
                _window = gameObject.AddComponent<PortholeGraphic>();
                _windowMask = gameObject.AddComponent<Mask>();
                _windowMask.showMaskGraphic = false;
                var rim = DeepSeaThemeFactory.CreateFullRect("ShopPorthole", transform.parent);
                _rim = rim.gameObject.AddComponent<PortholeGraphic>();
            }
            _entering = entering;
            _windowTime = 0;
            IsTransitioning = true;
            _windowInput.interactable = false;
            _windowInput.blocksRaycasts = false;
            _window.enabled = true;
            _windowMask.enabled = true;
            _rim.transform.SetAsLastSibling();
            _rim.gameObject.SetActive(true);
            DrawWindow(entering ? 0 : 1);
        }

        private void DrawWindow(float amount)
        {
            _window.SetOpening(amount, false);
            _rim.SetOpening(amount, true);
        }

        private void EndWindow()
        {
            IsTransitioning = false;
            _windowInput.interactable = true;
            _windowInput.blocksRaycasts = true;
            _windowMask.enabled = false;
            _window.enabled = false;
            _rim.gameObject.SetActive(false);
            _openedFrame = Time.frameCount;
        }

        private void StepWindow()
        {
            float duration = _entering ? PortholeGraphic.EnterSeconds : PortholeGraphic.ExitSeconds;
            _windowTime += Time.unscaledDeltaTime;
            float progress = Mathf.SmoothStep(0, 1, _windowTime / duration);
            DrawWindow(_entering ? progress : 1 - progress);
            if (_windowTime < duration) return;
            EndWindow();
            if (!_entering)
            {
                Close(silent: true);
                return;
            }
            var callback = _onRevealed;
            _onRevealed = null;
            callback?.Invoke();
        }

        private void RequestReturn()
        {
            if (IsTransitioning || _choosingMode || !_isOpen) return;
            DeepSeaThemeFactory.ClearUiSelection();
            _audio?.PlaySfx("ui_move", -3f, .94f);
            BeginWindow(false);
        }

        private void OnDestroy()
        {
            if (_rim == null) return;
            if (Application.isPlaying) Destroy(_rim.gameObject);
            else DestroyImmediate(_rim.gameObject);
        }

        public void Open()
        {
            DeepSeaThemeFactory.ClearUiSelection();
            gameObject.SetActive(true);
            _isOpen = true;
            ShouldRestoreMenuBgm = true;
            _openedFrame = Time.frameCount;

            _save?.GrantShopStarterIfNeeded();
            ResetShiftState(refundPending: false);
            ClearTransientFx();

            _station = ShopStation.Order;
            _crewPose = "welcome";
            _crewPoseTimer = 0f;
            SetManagerViewExpanded(false, silent: true);

            if (_upgradeModal != null) _upgradeModal.SetActive(false);
            if (_mealBuffModal != null) _mealBuffModal.SetActive(false);
            if (_summaryModal != null) _summaryModal.SetActive(false);
            if (_toastBanner != null) _toastBanner.SetActive(false);

            SwitchStation(ShopStation.Order, silent: true);
            RefreshAllUi();
            _audio?.PlaySfx("ui_confirm", -2.0f, 1.04f);
        }

        public void Close(bool silent = false, bool restoreMenuBgm = true)
        {
            if (IsTransitioning) return;
            if (!_isOpen && !gameObject.activeSelf) return;
            DeepSeaThemeFactory.ClearUiSelection();
            ShouldRestoreMenuBgm = restoreMenuBgm;
            ResetShiftState(refundPending: true);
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
            if (IsTransitioning) EndWindow();
            _onRevealed = null;
            ClearTransientFx();
            _isOpen = false;
            gameObject.SetActive(false);
        }

        public void SetChoosingMode(bool choosing)
        {
            _choosingMode = choosing;
            // Don't let the Escape that dismissed the picker also close the shop.
            if (!choosing) _openedFrame = Time.frameCount;
        }

        private void Update()
        {
            if (IsTransitioning) { StepWindow(); return; }
            if (!_isOpen || _choosingMode) return;
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            _animTime += dt;

            if (_toastTimer > 0f)
            {
                _toastTimer -= dt;
                if (_toastTimer <= 0f && _toastBanner != null) _toastBanner.SetActive(false);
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

            // Gentle idle breathing bob
            if (_crewRt != null)
            {
                float bob = Mathf.Sin(_animTime * 2.8f) * 3.0f;
                _crewRt.anchoredPosition = _crewBasePos + new Vector2(0f, bob);
            }
            if (_custPortraitRt != null && _custPortraitImg != null && _custPortraitImg.gameObject.activeSelf)
            {
                float cbob = Mathf.Sin(_animTime * 2.4f + 1.1f) * 3.5f;
                _custPortraitRt.anchoredPosition = _custBasePos + new Vector2(0f, cbob);
            }
            UpdateOrderQueueAnimations(dt);
            UpdateOrderBadgePulse();

            UpdateFloatingTexts(dt);
            UpdateLiquidAnims(dt);
            UpdatePrepParticles(dt);
            HandleHotkeys();

            if (!_shiftActive) return;

            if (_station == ShopStation.Prep)
            {
                UpdatePrepStation(dt);
                return;
            }

            UpdateTicketsPatience(dt);
            UpdateStaggeredArrivals(dt);
            UpdateFryBays(dt);
            UpdateBuildSway(dt);

            if (_showingServeResult)
            {
                _serveTraySlide = Mathf.Min(1f, _serveTraySlide + dt * 4.5f);
                if (_serveTrayRt != null)
                {
                    float ease = 1f - Mathf.Pow(1f - _serveTraySlide, 3f);
                    _serveTrayRt.anchoredPosition = new Vector2(10f, Mathf.Lerp(-315f, -242f, ease));
                }

                _serveResultTimer -= dt;
                if (_serveResultTimer <= 0f)
                {
                    DismissServeResultAndAdvance();
                }
            }
        }

        private void HandleHotkeys()
        {
            if (Time.frameCount == _openedFrame) return;

            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (_upgradeModal != null && _upgradeModal.activeSelf) { _upgradeModal.SetActive(false); return; }
                if (_mealBuffModal != null && _mealBuffModal.activeSelf) { _mealBuffModal.SetActive(false); return; }
                if (_summaryModal != null && _summaryModal.activeSelf) { _summaryModal.SetActive(false); return; }
                RequestReturn();
                return;
            }

            bool modalOpen = (_upgradeModal != null && _upgradeModal.activeSelf)
                || (_mealBuffModal != null && _mealBuffModal.activeSelf)
                || (_summaryModal != null && _summaryModal.activeSelf);
            if (modalOpen) return;

            if (_shiftActive && _station != ShopStation.Prep)
            {
                if (Input.GetKeyDown(KeyCode.Alpha1)) SwitchStation(ShopStation.Order);
                else if (Input.GetKeyDown(KeyCode.Alpha2)) SwitchStation(ShopStation.Fry);
                else if (Input.GetKeyDown(KeyCode.Alpha3)) SwitchStation(ShopStation.Build);
            }

            if (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return))
            {
                if (!_shiftActive)
                {
                    if (CanCraftAnyDish()) StartShiftWithPrep();
                    else ShowToast("食材不足！先去深海跑酷收集食材再来开店吧~");
                    return;
                }

                switch (_station)
                {
                    case ShopStation.Prep:
                        OnPrepTap();
                        break;
                    case ShopStation.Order:
                        if (_showingServeResult) DismissServeResultAndAdvance();
                        else if (_waitingQueue.Count > 0) AcceptPendingOrder();
                        break;
                    case ShopStation.Fry:
                        OnFrySpaceAction();
                        break;
                    case ShopStation.Build:
                        OnBuildSpaceAction();
                        break;
                }
            }
        }

        // =========================================================================
        // STRICT INGREDIENT THRESHOLD & SHIFT LIFECYCLE
        // =========================================================================

        private bool CanCraftAnyDish()
        {
            if (_save == null) return false;
            for (int i = 0; i < CoreCatalogs.Dishes.Count; i++)
            {
                if (_save.HasIngredients(CoreCatalogs.Dishes[i].Cost)) return true;
            }
            return false;
        }

        private int EstimateMaxCraftableOrders(int maxCap = CustomersPerShift)
        {
            if (_save == null) return 0;
            int k = _save.GetIngredientCount("kelp");
            int n = _save.GetIngredientCount("nori");
            int sw = _save.GetIngredientCount("seaweed");
            int sa = _save.GetIngredientCount("star_algae");

            int count = 0;
            while (count < maxCap)
            {
                // Greedily pick the cheapest craftable dish to compute maximum possible dishes
                int bestCostSum = int.MaxValue;
                DishDef best = null;
                for (int i = 0; i < CoreCatalogs.Dishes.Count; i++)
                {
                    DishDef d = CoreCatalogs.Dishes[i];
                    if (k >= d.Cost.Kelp && n >= d.Cost.Nori && sw >= d.Cost.Seaweed && sa >= d.Cost.StarAlgae)
                    {
                        int sum = d.Cost.Kelp + d.Cost.Nori + d.Cost.Seaweed + d.Cost.StarAlgae;
                        if (sum < bestCostSum)
                        {
                            bestCostSum = sum;
                            best = d;
                        }
                    }
                }
                if (best == null) break;
                k -= best.Cost.Kelp;
                n -= best.Cost.Nori;
                sw -= best.Cost.Seaweed;
                sa -= best.Cost.StarAlgae;
                count++;
            }
            return count;
        }

        private void ResetShiftState(bool refundPending)
        {
            if (refundPending && _save != null)
            {
                for (int i = 0; i < _tickets.Count; i++)
                {
                    OrderTicket t = _tickets[i];
                    if (t.Phase != TicketPhase.Served)
                    {
                        DishDef d = CoreCatalogs.GetDish(t.DishId);
                        if (d != null) _save.RefundIngredients(d.Cost);
                    }
                }
            }

            _shiftActive = false;
            _prepState.Reset();
            _activePrepQueue.Clear();
            _prepIndex = 0;
            _prepTaps = 0;
            _prepAdvanceDelay = 0f;
            _prepShakeTimer = 0f;
            _prepFlashTimer = 0f;

            _shiftCustomerQueue.Clear();
            _waitingQueue.Clear();
            _shiftCustomerCursor = 0;
            _shiftTargetCustomers = CustomersPerShift;
            _nextArrivalTimer = 0f;
            _hasUnseenArrival = false;

            _tickets.Clear();
            _nextTicketNo = 1;
            _selectedTicketNo = -1;

            for (int i = 0; i < _fryBays.Length; i++)
            {
                _fryBays[i].Active = false;
                _fryBays[i].TicketNo = -1;
                _fryBays[i].DishId = string.Empty;
                _fryBays[i].Progress = 0f;
                _fryBays[i].ZoneCued = false;
            }

            _showingServeResult = false;
            _serveResultTimer = 0f;
            _serveTraySlide = 0f;
            _serveResultCustId = string.Empty;
            _serveResultDishId = string.Empty;
            _shiftRevenue = 0;
            _shiftServed = 0;
            _shiftCrispHits = 0;
            _shiftDisguiseHits = 0;
            _shiftTotalScoreSum = 0f;
            ClearSpawnedStackVisuals();
            ClearSpawnedServeDishVisuals();
        }

        private void StartShiftWithPrep()
        {
            if (_shiftActive)
            {
                FinishShiftEarly();
                return;
            }

            if (!CanCraftAnyDish())
            {
                ShowToast("食材不足！至少凑齐 1 道菜的食物原料才能开店营业~");
                _audio?.PlaySfx("ui_move", -3f, 0.82f);
                return;
            }

            ResetShiftState(refundPending: false);
            _shiftActive = true;
            _shiftTargetCustomers = Mathf.Clamp(EstimateMaxCraftableOrders(CustomersPerShift), 1, CustomersPerShift);

            // Build shift roster (up to _shiftTargetCustomers, ~25% rare/critic/blackwhale chance)
            BuildShiftCustomerRoster(_shiftTargetCustomers);

            // Build Pre-Shift Prep queue strictly from owned raw plants actually used by craftable dishes
            _activePrepQueue.Clear();
            for (int i = 0; i < PapaShopRecipes.PrepSteps.Length; i++)
            {
                PapaShopRecipes.PrepStepDef step = PapaShopRecipes.PrepSteps[i];
                if (_save != null && _save.GetIngredientCount(step.PlantId) > 0)
                {
                    _activePrepQueue.Add(step);
                }
            }
            if (_activePrepQueue.Count == 0)
            {
                CompletePrepPhase(handPrepped: false);
                return;
            }

            _prepIndex = 0;
            _prepTaps = 0;
            _prepAdvanceDelay = 0f;
            _audio?.PlaySfx("ui_confirm", -2f, 1.08f);

            SwitchStation(ShopStation.Prep, silent: true);
            RefreshPrepUi();
            RefreshAllUi();
        }

        private void BuildShiftCustomerRoster(int totalCount)
        {
            _shiftCustomerQueue.Clear();
            int decorLv = _save != null ? _save.Progress.shopDecorLv : 0;

            var regulars = new List<string> { "seahorse", "puffer", "turtle", "jelly", "octopus", "shark" };
            var specials = new List<string> { "crab", "blackwhale" };
            if (decorLv >= 1) specials.Add("angler");

            bool includeSpecial = UnityEngine.Random.value < 0.25f || (decorLv >= 2 && UnityEngine.Random.value < 0.25f);
            int specialSlot = includeSpecial ? UnityEngine.Random.Range(0, totalCount) : -1;

            for (int i = regulars.Count - 1; i > 0; i--)
            {
                int j = UnityEngine.Random.Range(0, i + 1);
                (regulars[i], regulars[j]) = (regulars[j], regulars[i]);
            }

            int regIdx = 0;
            for (int i = 0; i < totalCount; i++)
            {
                if (i == specialSlot)
                {
                    _shiftCustomerQueue.Add(specials[UnityEngine.Random.Range(0, specials.Count)]);
                }
                else
                {
                    _shiftCustomerQueue.Add(regulars[regIdx % regulars.Count]);
                    regIdx++;
                }
            }
            _shiftCustomerCursor = 0;
        }

        // =========================================================================
        // PRE-SHIFT QUICK-PREP (Single Centered Item + 4 Custom FX + In-Place Morph)
        // =========================================================================

        private void UpdatePrepStation(float dt)
        {
            if (_prepCenterRt != null)
            {
                Vector3 targetScale = _prepAdvanceDelay > 0f ? new Vector3(1.08f, 1.08f, 1f) : Vector3.one;
                _prepCenterRt.localScale = Vector3.Lerp(_prepCenterRt.localScale, targetScale, dt * 13f);

                if (_prepShakeTimer > 0f)
                {
                    _prepShakeTimer -= dt;
                    float rot = Mathf.Sin(_prepShakeTimer * 52f) * 16f * Mathf.Clamp01(_prepShakeTimer / 0.24f);
                    _prepCenterRt.localRotation = Quaternion.Euler(0f, 0f, rot);
                }
                else
                {
                    _prepCenterRt.localRotation = Quaternion.Lerp(_prepCenterRt.localRotation, Quaternion.identity, dt * 16f);
                }
            }

            if (_prepCenterImg != null)
            {
                if (_prepFlashTimer > 0f)
                {
                    _prepFlashTimer -= dt;
                    float k = Mathf.Clamp01(_prepFlashTimer / 0.22f);
                    _prepCenterImg.color = Color.Lerp(Color.white, new Color(1.0f, 0.82f, 0.56f, 1f), k);
                }
                else
                {
                    _prepCenterImg.color = Color.white;
                }
            }

            if (_prepAdvanceDelay > 0f)
            {
                _prepAdvanceDelay -= dt;
                if (_prepAdvanceDelay <= 0f)
                {
                    _prepIndex++;
                    _prepTaps = 0;
                    if (_prepIndex >= _activePrepQueue.Count)
                    {
                        CompletePrepPhase(handPrepped: true);
                    }
                    else
                    {
                        RefreshPrepUi();
                    }
                }
            }
        }

        private void OnPrepTap()
        {
            if (!_shiftActive || _station != ShopStation.Prep || _prepAdvanceDelay > 0f) return;
            if (_prepIndex < 0 || _prepIndex >= _activePrepQueue.Count) return;

            PapaShopRecipes.PrepStepDef step = _activePrepQueue[_prepIndex];
            _prepTaps++;
            _audio?.PlaySfx("shop_cook", -3f, 1.0f + _prepTaps * 0.12f);

            // Trigger custom visual effect per raw ingredient
            PlayPrepActionEffect(step);

            Vector2 centerPos = BuildBoardAnchor + new Vector2(0f, 40f);
            SpawnFloatingText($"{step.ActionVerb}! {_prepTaps}/{step.TapsRequired}", centerPos + new Vector2(0f, 75f), step.AccentColor, 26);

            if (_prepTaps >= step.TapsRequired)
            {
                _prepState.MarkPrepped(step.PlantId);
                _prepAdvanceDelay = 0.58f;
                if (_prepCenterImg != null && _uiCatalog != null)
                {
                    Sprite prepped = _uiCatalog.GetPapaLayerSprite(step.PreppedLayerKey);
                    if (prepped != null) _prepCenterImg.sprite = prepped;
                }
                if (_prepCenterRt != null) _prepCenterRt.localScale = new Vector3(1.26f, 1.26f, 1f);
                SpawnPrepBurstParticles(centerPos, DeepSeaThemeFactory.ColAccentGold, 10, 220f, 380f, 10f);
                SpawnFloatingText($"完成 -> {step.PreppedName}!", centerPos + new Vector2(0f, 118f), DeepSeaThemeFactory.ColAccentGold, 28);
                _audio?.PlaySfx("shop_crisp", -2f, 1.08f);
            }

            RefreshPrepUi();
        }

        private void PlayPrepActionEffect(PapaShopRecipes.PrepStepDef step)
        {
            Vector2 centerPos = BuildBoardAnchor + new Vector2(0f, 40f);
            switch (step.PlantId)
            {
                case "kelp":
                    // Quick-chop: diagonal silver slash line + jade leaf flecks + snappy squash
                    if (_prepCenterRt != null) _prepCenterRt.localScale = new Vector3(1.16f, 0.86f, 1f);
                    SpawnSlashLine(centerPos, _prepTaps % 2 == 0 ? -36f : 36f);
                    SpawnPrepBurstParticles(centerPos, step.AccentColor, 7, 170f, 420f, 9f);
                    break;
                case "seaweed":
                    // Press-mold: strong vertical squash + coral crumbs
                    if (_prepCenterRt != null) _prepCenterRt.localScale = new Vector3(1.28f, 0.64f, 1f);
                    SpawnPrepBurstParticles(centerPos + new Vector2(0f, -12f), step.AccentColor, 8, 160f, 460f, 8f);
                    break;
                case "nori":
                    // Roast: warm amber flash + rising steam puffs
                    if (_prepCenterRt != null) _prepCenterRt.localScale = new Vector3(1.12f, 1.10f, 1f);
                    _prepFlashTimer = 0.24f;
                    SpawnSteamPuffs(centerPos + new Vector2(0f, 20f), 6);
                    break;
                default:
                    // Shake star_algae: crisp rotational shake + indigo & gold starlight sparkles
                    _prepShakeTimer = 0.24f;
                    if (_prepCenterRt != null) _prepCenterRt.localScale = new Vector3(1.14f, 1.14f, 1f);
                    SpawnPrepBurstParticles(centerPos, step.AccentColor, 5, 130f, 60f, 8f);
                    SpawnPrepBurstParticles(centerPos, DeepSeaThemeFactory.ColAccentGold, 5, 150f, 40f, 7f);
                    break;
            }
        }

        private void SpawnSlashLine(Vector2 pos, float angleDeg)
        {
            if (_prepFxRoot == null) return;
            GameObject go = DeepSeaThemeFactory.CreateUiObject("SlashFX", _prepFxRoot);
            Image img = go.AddComponent<Image>();
            img.color = new Color(0.95f, 1.0f, 0.98f, 0.95f);
            img.raycastTarget = false;
            RectTransform rt = img.rectTransform;
            Place(rt, pos, new Vector2(230f, 8f));
            rt.localRotation = Quaternion.Euler(0f, 0f, angleDeg);
            _prepParticles.Add(new PrepParticleAnim
            {
                Img = img,
                Rt = rt,
                Vel = Vector2.zero,
                Gravity = 0f,
                Elapsed = 0f,
                Lifetime = 0.20f,
                SpinSpeed = 0f,
                BaseColor = img.color,
                StartScale = 0.7f,
                EndScale = 1.35f
            });
        }

        private void SpawnPrepBurstParticles(Vector2 origin, Color color, int count, float speed, float gravity, float size)
        {
            if (_prepFxRoot == null) return;
            for (int i = 0; i < count; i++)
            {
                GameObject go = DeepSeaThemeFactory.CreateUiObject("PrepP", _prepFxRoot);
                Image img = go.AddComponent<Image>();
                img.color = color;
                img.raycastTarget = false;
                RectTransform rt = img.rectTransform;
                float s = size * UnityEngine.Random.Range(0.75f, 1.35f);
                Place(rt, origin + new Vector2(UnityEngine.Random.Range(-28f, 28f), UnityEngine.Random.Range(-22f, 22f)), new Vector2(s, s));
                float ang = UnityEngine.Random.Range(0.2f, 2.95f);
                float spd = speed * UnityEngine.Random.Range(0.6f, 1.25f);
                _prepParticles.Add(new PrepParticleAnim
                {
                    Img = img,
                    Rt = rt,
                    Vel = new Vector2(Mathf.Cos(ang) * spd, Mathf.Sin(ang) * spd),
                    Gravity = gravity,
                    Elapsed = 0f,
                    Lifetime = UnityEngine.Random.Range(0.38f, 0.60f),
                    SpinSpeed = UnityEngine.Random.Range(-320f, 320f),
                    BaseColor = color,
                    StartScale = 1.0f,
                    EndScale = 0.25f
                });
            }
        }

        private void SpawnSteamPuffs(Vector2 origin, int count)
        {
            if (_prepFxRoot == null) return;
            Color steam = new Color(1.0f, 0.94f, 0.84f, 0.75f);
            for (int i = 0; i < count; i++)
            {
                GameObject go = DeepSeaThemeFactory.CreateUiObject("SteamP", _prepFxRoot);
                Image img = go.AddComponent<Image>();
                img.color = steam;
                img.raycastTarget = false;
                RectTransform rt = img.rectTransform;
                float s = UnityEngine.Random.Range(14f, 24f);
                Place(rt, origin + new Vector2(UnityEngine.Random.Range(-56f, 56f), UnityEngine.Random.Range(-10f, 18f)), new Vector2(s, s));
                _prepParticles.Add(new PrepParticleAnim
                {
                    Img = img,
                    Rt = rt,
                    Vel = new Vector2(UnityEngine.Random.Range(-22f, 22f), UnityEngine.Random.Range(65f, 115f)),
                    Gravity = -20f,
                    Elapsed = 0f,
                    Lifetime = UnityEngine.Random.Range(0.45f, 0.72f),
                    SpinSpeed = UnityEngine.Random.Range(-45f, 45f),
                    BaseColor = steam,
                    StartScale = 0.65f,
                    EndScale = 1.55f
                });
            }
        }

        private void UpdatePrepParticles(float dt)
        {
            for (int i = _prepParticles.Count - 1; i >= 0; i--)
            {
                PrepParticleAnim p = _prepParticles[i];
                p.Elapsed += dt;
                float t = p.Elapsed / Mathf.Max(0.05f, p.Lifetime);
                if (t >= 1f || p.Img == null)
                {
                    if (p.Img != null) Destroy(p.Img.gameObject);
                    _prepParticles.RemoveAt(i);
                    continue;
                }
                p.Vel.y -= p.Gravity * dt;
                p.Rt.anchoredPosition += p.Vel * dt;
                if (Mathf.Abs(p.SpinSpeed) > 0.1f)
                {
                    p.Rt.Rotate(0f, 0f, p.SpinSpeed * dt);
                }
                float sc = Mathf.Lerp(p.StartScale, p.EndScale, t);
                p.Rt.localScale = new Vector3(sc, sc, 1f);
                Color c = p.BaseColor;
                c.a = p.BaseColor.a * Mathf.Clamp01(1f - t * t);
                p.Img.color = c;
            }
        }

        private void OnPrepSkip()
        {
            if (!_shiftActive || _station != ShopStation.Prep) return;
            for (int i = 0; i < _activePrepQueue.Count; i++)
            {
                _prepState.MarkPrepped(_activePrepQueue[i].PlantId);
            }
            _audio?.PlaySfx("ui_move", -2f, 1.1f);
            CompletePrepPhase(handPrepped: false);
        }

        private void CompletePrepPhase(bool handPrepped)
        {
            _prepState.HandPreppedAll = handPrepped;
            ShowToast(handPrepped
                ? "★ 现切备菜完成！本轮顾客享 +10% 新鲜贝壳小费！"
                : "已一键快切备菜，开始接待海洋顾客！");
            _nextArrivalTimer = UnityEngine.Random.Range(10.0f, 14.0f);
            SummonNextPendingCustomer(fromBackgroundTimer: false);
            SwitchStation(ShopStation.Order, silent: true);
            RefreshAllUi();
        }

        // =========================================================================
        // ORDER STATION (Papa-Style 3-Customer Queue, Staggered Arrivals, Serve Result)
        // =========================================================================

        private static string SanitizeShopText(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return string.Empty;
            return raw.Replace("♪", "~").Replace("✨", "★");
        }

        private void UpdateStaggeredArrivals(float dt)
        {
            if (!_shiftActive || _station == ShopStation.Prep) return;

            // Gentle queue patience decay for customers waiting in line
            for (int i = 0; i < _waitingQueue.Count; i++)
            {
                WaitingCustomer wc = _waitingQueue[i];
                wc.QueuePatience = Mathf.Max(0f, wc.QueuePatience - dt * 0.45f);
            }

            if (_showingServeResult) return;

            bool hasMoreInRoster = _shiftCustomerCursor < _shiftCustomerQueue.Count;
            if (!hasMoreInRoster) return;

            // If shop is completely empty (no queued customer AND no unserved ticket), summon right away
            if (_waitingQueue.Count == 0 && FindAnyUnservedTicket() == null)
            {
                if (!SummonNextPendingCustomer(fromBackgroundTimer: false))
                {
                    CompleteShiftSummary();
                }
                else
                {
                    _nextArrivalTimer = UnityEngine.Random.Range(10.0f, 14.0f);
                }
                return;
            }

            if (_waitingQueue.Count >= MaxOrderQueueSize) return;

            _nextArrivalTimer -= dt;
            if (_nextArrivalTimer <= 0f)
            {
                _nextArrivalTimer = UnityEngine.Random.Range(10.0f, 14.0f);
                SummonNextPendingCustomer(fromBackgroundTimer: true);
            }
        }

        private bool SummonNextPendingCustomer(bool fromBackgroundTimer = false)
        {
            if (!_shiftActive) return false;
            if (_waitingQueue.Count >= MaxOrderQueueSize) return false;
            if (_shiftCustomerCursor >= _shiftCustomerQueue.Count) return false;

            // Ensure player still has enough craftable orders for queued + new customer
            int craftableRemaining = EstimateMaxCraftableOrders(MaxOrderQueueSize);
            if (craftableRemaining <= _waitingQueue.Count)
            {
                if (_waitingQueue.Count == 0 && FindAnyUnservedTicket() == null)
                {
                    _shiftCustomerCursor = _shiftCustomerQueue.Count;
                    ShowToast("背包原料已全部用完，本轮顺利打烊结算！");
                    CompleteShiftSummary();
                }
                return false;
            }

            string cid = _shiftCustomerQueue[_shiftCustomerCursor];
            ShopCustomerDef cdef = CoreCatalogs.GetCustomer(cid);
            if (!TryPickAffordableDishForCustomer(cdef, out string dishId))
            {
                _shiftCustomerCursor = _shiftCustomerQueue.Count;
                return false;
            }

            _shiftCustomerCursor++;

            bool crewLines = _useCrewUniform && cdef.LinesWaitCrew.Length > 0;
            string[] lines = crewLines ? cdef.LinesWaitCrew : cdef.LinesWait;
            string waitLine = lines.Length > 0
                ? SanitizeShopText(lines[UnityEngine.Random.Range(0, lines.Length)])
                : "来份招牌深海料理吧~";

            int slotIdx = _waitingQueue.Count;
            float maxQPat = Mathf.Max(28f, (cdef != null ? cdef.Patience : 30f) * 1.35f);
            var wc = new WaitingCustomer
            {
                CustomerId = cid,
                DishId = dishId,
                WaitLine = waitLine,
                QueuePatience = maxQPat,
                MaxQueuePatience = maxQPat,
                DisplayX = fromBackgroundTimer || slotIdx > 0 ? -460f : QueueSlotX[0],
                DisplayScale = QueueSlotScale[Mathf.Clamp(slotIdx, 0, MaxOrderQueueSize - 1)]
            };
            _waitingQueue.Add(wc);

            SetCrewPose("welcome", 1.8f);
            _audio?.PlaySfx("shop_zone_cue", -3.2f, 1.08f);

            if (fromBackgroundTimer && _station != ShopStation.Order)
            {
                _hasUnseenArrival = true;
                string cname = cdef != null ? cdef.Name : "新顾客";
                ShowToast($"叮铃！{cname} 推门入队（当前排队 {_waitingQueue.Count} 人），请切回 [1] 点单台接待！");
            }

            RefreshHeaderUi();
            RefreshBottomNavUi();
            if (_station == ShopStation.Order) RefreshOrderStationUi();
            return true;
        }

        private void UpdateOrderQueueAnimations(float dt)
        {
            if (!_shiftActive || _station != ShopStation.Order || _showingServeResult) return;

            for (int i = 0; i < MaxOrderQueueSize; i++)
            {
                if (_queueRts[i] == null || _queueImgs[i] == null) continue;
                if (i >= _waitingQueue.Count)
                {
                    if (_queueImgs[i].gameObject.activeSelf) _queueImgs[i].gameObject.SetActive(false);
                    continue;
                }

                WaitingCustomer wc = _waitingQueue[i];
                float targetX = QueueSlotX[i];
                float targetSc = QueueSlotScale[i];
                wc.DisplayX = Mathf.Lerp(wc.DisplayX, targetX, Mathf.Clamp01(dt * 8.5f));
                wc.DisplayScale = Mathf.Lerp(wc.DisplayScale, targetSc, Mathf.Clamp01(dt * 8.5f));

                GetCustomerCounterCalibration(wc.CustomerId, out float baseH, out float hideRatio);
                Sprite sp = _queueImgs[i].sprite;
                float aspect = (sp != null && sp.rect.height > 1f) ? (sp.rect.width / sp.rect.height) : 1f;
                float h = baseH * wc.DisplayScale;
                float w = h * aspect;
                _queueRts[i].sizeDelta = new Vector2(w, h);

                float bob = Mathf.Sin(_animTime * 2.3f + i * 1.4f) * (i == 0 ? 3.2f : 2.0f);
                float uy = OrderCounterEdgeUguiY + h * (0.5f - hideRatio);
                _queueRts[i].anchoredPosition = new Vector2(wc.DisplayX, uy + bob);

                if (i > 0 && _queuePatFills[i] != null && _queuePatImgs[i] != null)
                {
                    float r = wc.MaxQueuePatience > 0f ? Mathf.Clamp01(wc.QueuePatience / wc.MaxQueuePatience) : 1f;
                    _queuePatFills[i].anchorMax = new Vector2(r, 1f);
                    _queuePatImgs[i].color = r > 0.5f
                        ? new Color(0.28f, 0.86f, 0.62f, 1f)
                        : (r > 0.25f ? new Color(0.98f, 0.78f, 0.24f, 1f) : new Color(0.96f, 0.36f, 0.38f, 1f));
                }
            }
        }

        private void UpdateOrderBadgePulse()
        {
            if (_navOrderBadge == null || !_navOrderBadge.gameObject.activeSelf) return;
            if (_hasUnseenArrival && _station != ShopStation.Order)
            {
                float s = 1f + 0.14f * Mathf.Abs(Mathf.Sin(_animTime * 7.5f));
                _navOrderBadge.rectTransform.localScale = new Vector3(s, s, 1f);
                _navOrderBadge.color = Mathf.Sin(_animTime * 8f) > 0f
                    ? new Color(1.0f, 0.92f, 0.42f, 1f)
                    : new Color(1.0f, 0.58f, 0.24f, 1f);
            }
            else
            {
                _navOrderBadge.rectTransform.localScale = Vector3.one;
                _navOrderBadge.color = DeepSeaThemeFactory.ColAccentGold;
            }
        }

        private bool TryPickAffordableDishForCustomer(ShopCustomerDef cdef, out string dishId)
        {
            dishId = string.Empty;
            if (_save == null) return false;

            var affordablePreferred = new List<string>(4);
            var affordableAny = new List<string>(6);

            if (cdef != null && cdef.Preferred != null)
            {
                for (int i = 0; i < cdef.Preferred.Length; i++)
                {
                    DishDef d = CoreCatalogs.GetDish(cdef.Preferred[i]);
                    if (d != null && _save.HasIngredients(d.Cost))
                    {
                        affordablePreferred.Add(d.Id);
                    }
                }
            }

            if (affordablePreferred.Count > 0)
            {
                dishId = affordablePreferred[UnityEngine.Random.Range(0, affordablePreferred.Count)];
                return true;
            }

            for (int i = 0; i < CoreCatalogs.Dishes.Count; i++)
            {
                DishDef d = CoreCatalogs.Dishes[i];
                if (_save.HasIngredients(d.Cost))
                {
                    affordableAny.Add(d.Id);
                }
            }

            if (affordableAny.Count > 0)
            {
                dishId = affordableAny[UnityEngine.Random.Range(0, affordableAny.Count)];
                return true;
            }

            return false;
        }

        private void AcceptPendingOrder()
        {
            if (!_shiftActive || _waitingQueue.Count == 0 || _showingServeResult) return;

            WaitingCustomer head = _waitingQueue[0];
            ShopCustomerDef cdef = CoreCatalogs.GetCustomer(head.CustomerId);
            DishDef dish = CoreCatalogs.GetDish(head.DishId);

            // Re-validate ingredient stock in case earlier queued order consumed a shared plant
            if (dish == null || _save == null || !_save.HasIngredients(dish.Cost))
            {
                if (TryPickAffordableDishForCustomer(cdef, out string fallbackDish))
                {
                    head.DishId = fallbackDish;
                    dish = CoreCatalogs.GetDish(fallbackDish);
                }
                else
                {
                    _waitingQueue.Clear();
                    _shiftCustomerCursor = _shiftCustomerQueue.Count;
                    ShowToast("原料已耗尽，请先完成手头已接订单~");
                    RefreshAllUi();
                    return;
                }
            }

            if (dish == null || !_save.SpendIngredients(dish.Cost))
            {
                ShowToast("原料不足，无法接单！");
                return;
            }

            PapaShopRecipes.DishRecipeDef recipe = PapaShopRecipes.GetRecipe(head.DishId);
            int decorLv = _save.Progress.shopDecorLv;
            float patienceMult = decorLv >= 2 ? 1.25f : 1.05f;
            float maxPat = Mathf.Max(34f, (cdef != null ? cdef.Patience : 30f) * 1.45f * patienceMult);
            // Carry over a light portion of queue wait time into ticket patience
            float queueRatio = head.MaxQueuePatience > 0f ? Mathf.Clamp01(head.QueuePatience / head.MaxQueuePatience) : 1f;
            float startPat = Mathf.Lerp(maxPat * 0.72f, maxPat, queueRatio);

            var ticket = new OrderTicket
            {
                TicketNo = _nextTicketNo++,
                CustomerId = head.CustomerId,
                DishId = head.DishId,
                Patience = startPat,
                MaxPatience = maxPat,
                Phase = recipe.NeedsFry ? TicketPhase.NeedsFry : TicketPhase.NeedsBuild,
                FryScore = recipe.NeedsFry ? 0f : 100f,
                IsCrisp = !recipe.NeedsFry,
                NextBuildLayerIdx = 1
            };
            _tickets.Add(ticket);
            _selectedTicketNo = ticket.TicketNo;
            _waitingQueue.RemoveAt(0);

            // Re-check next waiting customer's dish affordability right away so ticket card stays valid
            if (_waitingQueue.Count > 0)
            {
                WaitingCustomer nextHead = _waitingQueue[0];
                DishDef nd = CoreCatalogs.GetDish(nextHead.DishId);
                if (nd == null || !_save.HasIngredients(nd.Cost))
                {
                    if (TryPickAffordableDishForCustomer(CoreCatalogs.GetCustomer(nextHead.CustomerId), out string altDish))
                    {
                        nextHead.DishId = altDish;
                    }
                    else
                    {
                        _waitingQueue.Clear();
                        _shiftCustomerCursor = _shiftCustomerQueue.Count;
                    }
                }
            }

            SetCrewPose("cook", 1.8f);
            _audio?.PlaySfx("shop_ticket", -3f);
            SpawnFloatingText($"已接单：{dish.Name}!", new Vector2(40f, 110f), DeepSeaThemeFactory.ColTitleJade, 24);

            if (_waitingQueue.Count > 0)
            {
                // Stay on Order station so player sees #2 smoothly step up to C-pos and can batch-take orders!
                ShowToast($"已接 {ticket.TicketNo}号单！下位顾客已补位，可继续接单或按 [2]/[3] 开始制作");
                RefreshAllUi();
            }
            else
            {
                SwitchStation(recipe.NeedsFry ? ShopStation.Fry : ShopStation.Build, silent: true);
                RefreshAllUi();
            }
        }

        private static void GetCustomerCounterCalibration(string custId, out float heightPx, out float hideRatio)
        {
            switch (custId)
            {
                case "seahorse":   heightPx = 340f; hideRatio = 0.24f; break;
                case "puffer":     heightPx = 305f; hideRatio = 0.14f; break;
                case "crab":       heightPx = 300f; hideRatio = 0.14f; break;
                case "turtle":     heightPx = 335f; hideRatio = 0.22f; break;
                case "jelly":      heightPx = 320f; hideRatio = 0.10f; break;
                case "octopus":    heightPx = 325f; hideRatio = 0.16f; break;
                case "shark":      heightPx = 355f; hideRatio = 0.24f; break;
                case "angler":     heightPx = 330f; hideRatio = 0.20f; break;
                case "blackwhale": heightPx = 360f; hideRatio = 0.25f; break;
                default:           heightPx = 325f; hideRatio = 0.18f; break;
            }
        }

        private void ApplyCustomerPortraitTransform(string custId, Sprite sp)
        {
            if (_custPortraitRt == null || _custPortraitImg == null) return;
            _custPortraitImg.sprite = sp;
            GetCustomerCounterCalibration(custId, out float targetH, out float hideRatio);
            float aspect = (sp != null && sp.rect.height > 1f) ? (sp.rect.width / sp.rect.height) : 1f;
            float w = targetH * aspect;
            _custPortraitRt.sizeDelta = new Vector2(w, targetH);
            // Position so bottom (hideRatio * targetH) sits cleanly below the opaque y=549 oak tabletop
            float uy = OrderCounterEdgeUguiY + targetH * (0.5f - hideRatio);
            _custBasePos = new Vector2(OrderCustomerCenterX, uy);
            _custPortraitRt.anchoredPosition = _custBasePos;
        }

        // =========================================================================
        // FRY STATION
        // =========================================================================

        private Vector2 GetGoldZone()
        {
            int fryerLv = _save != null ? _save.Progress.shopFryerLv : 0;
            return fryerLv switch
            {
                0 => new Vector2(0.66f, 0.86f),
                1 => new Vector2(0.56f, 0.88f),
                _ => new Vector2(0.46f, 0.92f)
            };
        }

        private int GetUnlockedFryBays()
        {
            int fryerLv = _save != null ? _save.Progress.shopFryerLv : 0;
            return fryerLv >= 1 ? 2 : 1;
        }

        private void OnFrySpaceAction()
        {
            Vector2 zone = GetGoldZone();
            for (int i = 0; i < _fryBays.Length; i++)
            {
                if (_fryBays[i].Active && _fryBays[i].Progress >= zone.x)
                {
                    OnFryBayClicked(i);
                    return;
                }
            }
            OrderTicket sel = GetSelectedTicket();
            if (sel != null && sel.Phase == TicketPhase.NeedsFry)
            {
                TryDropTicketIntoFreeFryBay(sel);
                return;
            }
            for (int i = 0; i < _fryBays.Length; i++)
            {
                if (_fryBays[i].Active && _fryBays[i].Progress >= 0.40f)
                {
                    OnFryBayClicked(i);
                    return;
                }
            }
        }

        private void OnFryBayClicked(int bayIdx)
        {
            if (!_shiftActive) return;
            if (bayIdx >= GetUnlockedFryBays())
            {
                ShowToast("升级「厨房炸锅升级 Lv.1」解锁右侧双联炉位！");
                return;
            }

            FryBayState bay = _fryBays[bayIdx];
            if (!bay.Active)
            {
                OrderTicket target = GetSelectedTicket();
                if (target == null || target.Phase != TicketPhase.NeedsFry)
                {
                    target = FindFirstTicketInPhase(TicketPhase.NeedsFry);
                }
                if (target != null)
                {
                    StartFryInBay(bayIdx, target);
                }
                else
                {
                    ShowToast("当前没有待煎炸的订单，去点单台接单或去组装台叠菜吧~");
                }
                return;
            }

            Vector2 zone = GetGoldZone();
            float p = bay.Progress;
            bool isCrisp = p >= zone.x && p <= zone.y;
            float fryScore;
            string verdict;
            Color col;
            if (isCrisp)
            {
                float mid = (zone.x + zone.y) * 0.5f;
                float dist = Mathf.Abs(p - mid) / Mathf.Max(0.01f, (zone.y - zone.x) * 0.5f);
                fryScore = Mathf.Lerp(100f, 94f, dist);
                verdict = $"★ 金脆出锅! {Mathf.RoundToInt(fryScore)}%";
                col = DeepSeaThemeFactory.ColAccentGold;
                _audio?.PlaySfx("shop_crisp", -1.5f, 1.08f);
            }
            else if (p < zone.x)
            {
                fryScore = Mathf.Clamp(Mathf.Lerp(52f, 84f, p / Mathf.Max(0.01f, zone.x)), 50f, 84f);
                verdict = $"略嫩出锅 {Mathf.RoundToInt(fryScore)}%";
                col = DeepSeaThemeFactory.ColTitleJade;
                _audio?.PlaySfx("shop_serve", -2.5f, 0.96f);
            }
            else
            {
                fryScore = Mathf.Clamp(Mathf.Lerp(82f, 58f, (p - zone.y) / Mathf.Max(0.01f, 1.25f - zone.y)), 55f, 82f);
                verdict = $"微焦出锅 {Mathf.RoundToInt(fryScore)}%";
                col = DeepSeaThemeFactory.ColTextDanger;
                _audio?.PlaySfx("shop_serve", -2.5f, 0.85f);
            }

            OrderTicket ticket = FindTicketByNo(bay.TicketNo);
            bay.Active = false;
            bay.TicketNo = -1;
            bay.DishId = string.Empty;
            bay.Progress = 0f;
            bay.ZoneCued = false;

            Vector2 bayPos = bayIdx == 0 ? FryLeftCenter : FryRightCenter;
            SpawnFloatingText(verdict, bayPos + new Vector2(0f, 86f), col, 26);

            if (ticket != null)
            {
                ticket.FryBayIndex = -1;
                ticket.FryScore = fryScore;
                ticket.IsCrisp = isCrisp;
                ticket.Phase = TicketPhase.NeedsBuild;
                _selectedTicketNo = ticket.TicketNo;

                bool anyOtherActive = _fryBays[0].Active || _fryBays[1].Active;
                if (!anyOtherActive)
                {
                    SwitchStation(ShopStation.Build, silent: true);
                }
            }

            RefreshAllUi();
        }

        private void TryDropTicketIntoFreeFryBay(OrderTicket ticket)
        {
            if (ticket == null || ticket.Phase != TicketPhase.NeedsFry) return;
            int maxBays = GetUnlockedFryBays();
            for (int i = 0; i < maxBays; i++)
            {
                if (!_fryBays[i].Active)
                {
                    StartFryInBay(i, ticket);
                    return;
                }
            }
            ShowToast("炉位已满，请先起锅一份！");
        }

        private void StartFryInBay(int bayIdx, OrderTicket ticket)
        {
            PapaShopRecipes.DishRecipeDef recipe = PapaShopRecipes.GetRecipe(ticket.DishId);
            FryBayState bay = _fryBays[bayIdx];
            bay.Active = true;
            bay.TicketNo = ticket.TicketNo;
            bay.DishId = ticket.DishId;
            bay.Progress = 0f;
            bay.Duration = Mathf.Max(2.2f, recipe.FryDurationSec);
            bay.ZoneCued = false;

            ticket.Phase = TicketPhase.Frying;
            ticket.FryBayIndex = bayIdx;
            _selectedTicketNo = ticket.TicketNo;

            _audio?.PlayFry();
            Vector2 bayPos = bayIdx == 0 ? FryLeftCenter : FryRightCenter;
            SpawnFloatingText($"下锅：{recipe.FryItemName}", bayPos + new Vector2(0f, 80f), DeepSeaThemeFactory.ColTextBright, 22);
            RefreshAllUi();
        }

        private void UpdateFryBays(float dt)
        {
            Vector2 zone = GetGoldZone();
            for (int i = 0; i < _fryBays.Length; i++)
            {
                FryBayState bay = _fryBays[i];
                if (!bay.Active) continue;

                bay.Progress += dt / Mathf.Max(0.5f, bay.Duration);
                if (!bay.ZoneCued && bay.Progress >= zone.x)
                {
                    bay.ZoneCued = true;
                    _audio?.PlaySfx("shop_zone_cue", -3f, 1.15f);
                }

                if (bay.Progress >= 1.25f)
                {
                    OnFryBayClicked(i);
                    continue;
                }
            }

            if (_station == ShopStation.Fry)
            {
                RefreshFryStationVisuals();
            }
        }

        // =========================================================================
        // BUILD STATION (Rhythm Drop-Stacking for All 6 Dishes)
        // =========================================================================

        private void UpdateBuildSway(float dt)
        {
            if (_station != ShopStation.Build) return;

            OrderTicket t = GetSelectedTicket();
            if (t == null || t.Phase != TicketPhase.NeedsBuild) return;

            PapaShopRecipes.DishRecipeDef recipe = PapaShopRecipes.GetRecipe(t.DishId);
            if (t.NextBuildLayerIdx >= recipe.BuildLayers.Length) return;

            PapaShopRecipes.BuildLayerDef curLayer = recipe.BuildLayers[t.NextBuildLayerIdx];
            if (curLayer.CollapsesPreviousIntoSelf || curLayer.IsLiquidFill) return;

            float speed = 2.45f + t.NextBuildLayerIdx * 0.16f;
            _swayPhase += dt * speed;
            float amp = 145f;
            _swayX = Mathf.Sin(_swayPhase) * amp;

            if (_buildSwayRt != null)
            {
                _buildSwayRt.anchoredPosition = BuildBoardAnchor + new Vector2(curLayer.OffsetX + _swayX, 252f);
            }
            if (_buildGuideLineRt != null)
            {
                _buildGuideLineRt.anchoredPosition = BuildBoardAnchor + new Vector2(curLayer.OffsetX, 110f);
            }
        }

        private void OnBuildSpaceAction()
        {
            OrderTicket t = GetSelectedTicket();
            if (t == null) return;
            if (t.Phase == TicketPhase.ReadyToServe)
            {
                ServeTicket(t);
                return;
            }
            if (t.Phase == TicketPhase.NeedsBuild)
            {
                DropCurrentBuildLayer();
            }
        }

        private void DropCurrentBuildLayer()
        {
            OrderTicket t = GetSelectedTicket();
            if (t == null || t.Phase != TicketPhase.NeedsBuild) return;

            PapaShopRecipes.DishRecipeDef recipe = PapaShopRecipes.GetRecipe(t.DishId);
            if (t.NextBuildLayerIdx >= recipe.BuildLayers.Length) return;

            PapaShopRecipes.BuildLayerDef layer = recipe.BuildLayers[t.NextBuildLayerIdx];
            bool isInPlaceAction = layer.CollapsesPreviousIntoSelf || layer.IsLiquidFill;
            float score;
            string verdict;
            Color col;
            if (isInPlaceAction)
            {
                score = 100f;
                verdict = layer.CollapsesPreviousIntoSelf ? "★ 卷紧成型!" : "★ 星光冰液注满!";
                col = DeepSeaThemeFactory.ColAccentGold;
                _audio?.PlaySfx("shop_crisp", -2.5f, 1.14f);
            }
            else
            {
                float absErr = Mathf.Abs(_swayX);
                if (absErr <= 22f)
                {
                    score = 100f;
                    verdict = "★ 完美居中!";
                    col = DeepSeaThemeFactory.ColAccentGold;
                    _audio?.PlaySfx("shop_crisp", -3f, 1.16f);
                }
                else if (absErr <= 52f)
                {
                    score = Mathf.Lerp(95f, 84f, (absErr - 22f) / 30f);
                    verdict = "精准落位!";
                    col = DeepSeaThemeFactory.ColTitleJade;
                    _audio?.PlaySfx("shop_serve", -3f, 1.08f);
                }
                else if (absErr <= 95f)
                {
                    score = Mathf.Lerp(82f, 68f, (absErr - 52f) / 43f);
                    verdict = "略偏一点";
                    col = DeepSeaThemeFactory.ColTextBone;
                    _audio?.PlaySfx("shop_cook", -3f, 0.95f);
                }
                else
                {
                    score = 60f;
                    verdict = "勉强稳住!";
                    col = DeepSeaThemeFactory.ColTextDanger;
                    _audio?.PlaySfx("shop_cook", -3f, 0.84f);
                }
            }

            t.StackScoreSum += score;
            t.StackCount++;
            t.StackScore = t.StackScoreSum / t.StackCount;

            float visualJitterX = (layer.IsLiquidFill || layer.CollapsesPreviousIntoSelf)
                ? 0f
                : Mathf.Clamp(_swayX * 0.24f, -26f, 26f);
            t.PlacedLayerOffsetX.Add(visualJitterX);
            t.NextBuildLayerIdx++;

            SpawnFloatingText(verdict, BuildBoardAnchor + new Vector2(layer.OffsetX, layer.OffsetY + 95f), col, 26);
            _swayPhase = UnityEngine.Random.Range(0f, 6.28f);

            if (t.NextBuildLayerIdx >= recipe.BuildLayers.Length)
            {
                t.Phase = TicketPhase.ReadyToServe;
                _audio?.PlaySfx("ui_confirm", -2f, 1.18f);
                SpawnFloatingText("摆盘完成！点击出餐上菜!", BuildBoardAnchor + new Vector2(0f, 165f), DeepSeaThemeFactory.ColAccentGold, 28);
            }

            RebuildBuildStackVisuals(animateLatestLiquid: layer.IsLiquidFill);
            RefreshAllUi();
        }

        // =========================================================================
        // SERVE & 3-METRIC PERCENTAGE SCORING
        // =========================================================================

        private void ServeTicket(OrderTicket t)
        {
            if (t == null || t.Phase != TicketPhase.ReadyToServe) return;

            DishDef dish = CoreCatalogs.GetDish(t.DishId);
            ShopCustomerDef cdef = CoreCatalogs.GetCustomer(t.CustomerId);
            int decorLv = _save != null ? _save.Progress.shopDecorLv : 0;
            int fryerLv = _save != null ? _save.Progress.shopFryerLv : 0;

            float waitRatio = t.MaxPatience > 0f ? Mathf.Clamp01(t.Patience / t.MaxPatience) : 1f;
            float waitScore = Mathf.Lerp(55f, 100f, waitRatio);
            float fryScore = Mathf.Clamp(t.FryScore, 50f, 100f);
            float stackScore = Mathf.Clamp(t.StackScore, 55f, 100f);
            float avgScore = (waitScore + fryScore + stackScore) / 3f;

            float basePrice = dish != null ? dish.Price : 12;
            float scoreMult = Mathf.Lerp(0.80f, 1.35f, (avgScore - 50f) / 50f);
            float tipMult = cdef != null ? cdef.TipMult : 1.0f;
            float decorMult = 1f + decorLv * 0.10f;
            float freshMult = 1f + _prepState.FreshTipBonus;
            float crispBonus = t.IsCrisp ? ((cdef != null ? cdef.CrispMult : 1.0f) * (fryerLv >= 2 ? 1.10f : 1.0f)) : 1.0f;
            float rushBonus = (cdef != null && cdef.RushBonus > 0f && waitRatio >= 0.50f) ? (1f + cdef.RushBonus) : 1.0f;

            int earned = Mathf.Max(5, Mathf.RoundToInt(basePrice * scoreMult * tipMult * decorMult * freshMult * crispBonus * rushBonus));

            t.Phase = TicketPhase.Served;
            _shiftServed++;
            _shiftRevenue += earned;
            _shiftTotalScoreSum += avgScore;
            if (t.IsCrisp) _shiftCrispHits++;
            bool isDisguise = t.CustomerId == "blackwhale";
            if (isDisguise) _shiftDisguiseHits++;

            if (_save != null)
            {
                _save.AddShellCoins(earned);
                _save.RecordShopInstant(servedDelta: 1, disguiseDelta: isDisguise ? 1 : 0, crispDelta: t.IsCrisp ? 1 : 0);
            }

            string eatLine = "太好吃啦！";
            if (cdef != null)
            {
                bool usePlain = !t.IsCrisp && cdef.LinesEatPlain.Length > 0;
                string[] pool = usePlain ? cdef.LinesEatPlain : cdef.LinesEat;
                if (pool.Length > 0) eatLine = SanitizeShopText(pool[UnityEngine.Random.Range(0, pool.Length)]);
            }

            _showingServeResult = true;
            _serveResultTimer = 5.5f;
            _serveTraySlide = 0f;
            _serveResultCustId = t.CustomerId;
            _serveResultDishId = t.DishId;
            _selectedTicketNo = -1;

            string custDisplayName = cdef != null ? cdef.Name : "顾客";
            if (_serveBubbleNameText != null) _serveBubbleNameText.text = custDisplayName;
            if (_serveBubbleLineText != null) _serveBubbleLineText.text = $"「{eatLine}」";

            int waitPct = Mathf.RoundToInt(waitScore);
            int fryPct = Mathf.RoundToInt(fryScore);
            int stackPct = Mathf.RoundToInt(stackScore);
            int[] pcts = { waitPct, fryPct, stackPct };
            for (int m = 0; m < 3; m++)
            {
                if (_serveMetricFills[m] != null)
                {
                    _serveMetricFills[m].anchorMax = new Vector2(Mathf.Clamp01(pcts[m] / 100f), 1f);
                }
                if (_serveMetricPctTexts[m] != null)
                {
                    _serveMetricPctTexts[m].text = $"{pcts[m]}%";
                }
            }

            if (_serveScoreTitle != null)
            {
                string rank = avgScore >= 92f ? "★ 完美神作" : (avgScore >= 80f ? "美味佳作" : "顺利出餐");
                _serveScoreTitle.text = $"{custDisplayName} · {rank} ({Mathf.RoundToInt(avgScore)}%)";
            }
            if (_serveEarnText != null)
            {
                string bonusParts = string.Empty;
                if (t.IsCrisp && _prepState.HandPreppedAll) bonusParts = " (★金脆 · 现切+10%)";
                else if (t.IsCrisp) bonusParts = " (★金脆)";
                else if (_prepState.HandPreppedAll) bonusParts = " (现切+10%)";
                _serveEarnText.text = $"实收 +{earned} 贝壳币{bonusParts}";
            }

            BuildServeDishOnTray(t.DishId);

            SetCrewPose("cheer", 2.4f);
            _audio?.PlaySfx("shop_coin", -1.5f, 1.08f);
            SwitchStation(ShopStation.Order, silent: true);
            RefreshAllUi();
        }

        private void ClearSpawnedServeDishVisuals()
        {
            for (int i = 0; i < _spawnedServeDishObjs.Count; i++)
            {
                if (_spawnedServeDishObjs[i] != null) Destroy(_spawnedServeDishObjs[i]);
            }
            _spawnedServeDishObjs.Clear();
        }

        private void BuildServeDishOnTray(string dishId)
        {
            ClearSpawnedServeDishVisuals();
            if (_serveDishRoot == null || _uiCatalog == null) return;

            PapaShopRecipes.DishRecipeDef recipe = PapaShopRecipes.GetRecipe(dishId);
            if (recipe == null || recipe.BuildLayers == null || recipe.BuildLayers.Length == 0) return;

            int startIdx = 0;
            for (int i = 0; i < recipe.BuildLayers.Length; i++)
            {
                if (recipe.BuildLayers[i].CollapsesPreviousIntoSelf) startIdx = i;
            }

            // Calibrated compact scale & anchor so dish sits cleanly on parchment liner below customer chin
            float dishScale = dishId switch
            {
                "fries" => 0.44f,
                "nuggets" => 0.44f,
                "soda" => 0.42f,
                "wrap" => 0.48f,
                "supreme" => 0.43f,
                _ => 0.46f
            };
            float baseOffsetY = dishId switch
            {
                "soda" => -12f,
                "wrap" => -12f,
                "fries" => -6f,
                "nuggets" => -8f,
                _ => -14f
            };

            for (int i = startIdx; i < recipe.BuildLayers.Length; i++)
            {
                PapaShopRecipes.BuildLayerDef l = recipe.BuildLayers[i];
                SpawnServeDishLayer($"ServeL_{i}_{l.LayerKey}", l.LayerKey, l.Scale * dishScale, new Vector2(l.OffsetX * dishScale, baseOffsetY + l.OffsetY * dishScale));
                if (!string.IsNullOrEmpty(l.OverlayLayerKey))
                {
                    PapaShopRecipes.BuildLayerDef baseL = recipe.BuildLayers[0];
                    SpawnServeDishLayer($"ServeOv_{l.OverlayLayerKey}", l.OverlayLayerKey, baseL.Scale * dishScale, new Vector2(baseL.OffsetX * dishScale, baseOffsetY + baseL.OffsetY * dishScale));
                }
            }
        }

        private void SpawnServeDishLayer(string name, string layerKey, float scale, Vector2 localPos)
        {
            Sprite sp = _uiCatalog.GetPapaLayerSprite(layerKey);
            if (sp == null) return;
            GameObject go = DeepSeaThemeFactory.CreateUiObject(name, _serveDishRoot);
            Image img = go.AddComponent<Image>();
            img.sprite = sp;
            img.preserveAspect = true;
            img.raycastTarget = false;
            RectTransform rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(sp.rect.width * scale, sp.rect.height * scale);
            rt.anchoredPosition = localPos;
            _spawnedServeDishObjs.Add(go);
        }

        private void DismissServeResultAndAdvance()
        {
            _showingServeResult = false;
            _serveResultTimer = 0f;
            ClearSpawnedServeDishVisuals();

            bool noMoreToSummon = _shiftCustomerCursor >= _shiftCustomerQueue.Count || !CanCraftAnyDish();
            if (noMoreToSummon && _waitingQueue.Count == 0 && FindAnyUnservedTicket() == null)
            {
                CompleteShiftSummary();
                return;
            }

            OrderTicket nextActive = FindAnyUnservedTicket();
            if (nextActive != null)
            {
                _selectedTicketNo = nextActive.TicketNo;
            }
            if (_waitingQueue.Count == 0)
            {
                SummonNextPendingCustomer(fromBackgroundTimer: false);
                _nextArrivalTimer = UnityEngine.Random.Range(10.0f, 14.0f);
            }
            RefreshAllUi();
        }

        private void FinishShiftEarly()
        {
            CompleteShiftSummary();
        }

        private void CompleteShiftSummary()
        {
            int served = _shiftServed;
            int target = _shiftTargetCustomers;
            int rev = _shiftRevenue;
            int crisp = _shiftCrispHits;
            int disguise = _shiftDisguiseHits;
            float avg = served > 0 ? (_shiftTotalScoreSum / served) : 0f;
            bool fresh = _prepState.HandPreppedAll;

            if (_save != null && rev > _save.Progress.shopBestRevenue)
            {
                _save.RecordShiftResult(0, rev, 0, 0);
            }

            ResetShiftState(refundPending: true);
            SwitchStation(ShopStation.Order, silent: true);
            RefreshAllUi();

            if (_summaryBodyText != null)
            {
                _summaryBodyText.text =
                    $"本轮接待顾客：<b>{served} / {target} 位</b>\n" +
                    $"综合平均评分：<b>{Mathf.RoundToInt(avg)}%</b>\n" +
                    $"★ 金脆完美出锅：<b>{crisp} 次</b>\n" +
                    $"营业前现切加成：<b>{(fresh ? "已激活 (+10% 小费)" : "已跳过")}</b>\n" +
                    $"本轮总收入：<b>+{rev} 贝壳币</b>" +
                    (disguise > 0 ? "\n<color=#ffd96b>★ 彩蛋达成：成功招待乔装黑鲸娘！</color>" : string.Empty);
            }
            if (_summaryModal != null) _summaryModal.SetActive(true);
            _audio?.PlaySfx("shop_coin", -1f, 1.02f);
        }

        private void UpdateTicketsPatience(float dt)
        {
            for (int i = 0; i < _tickets.Count; i++)
            {
                OrderTicket t = _tickets[i];
                if (t.Phase == TicketPhase.Served) continue;
                t.Patience = Mathf.Max(0f, t.Patience - dt);
            }
            RefreshTicketRailPatienceOnly();
        }

        // =========================================================================
        // STATION SWITCHING & HELPERS
        // =========================================================================

        private void SwitchStation(ShopStation next, bool silent = false)
        {
            _station = next;
            if (_orderStationRoot != null) _orderStationRoot.SetActive(next == ShopStation.Order);
            if (_prepStationRoot != null) _prepStationRoot.SetActive(next == ShopStation.Prep);
            if (_fryStationRoot != null) _fryStationRoot.SetActive(next == ShopStation.Fry);
            if (_buildStationRoot != null) _buildStationRoot.SetActive(next == ShopStation.Build);

            if (next == ShopStation.Build)
            {
                EnsureValidSelectedTicketForBuild();
                RebuildBuildStackVisuals(animateLatestLiquid: false);
            }
            else if (next == ShopStation.Fry)
            {
                RefreshFryStationVisuals();
            }
            else if (next == ShopStation.Order)
            {
                _hasUnseenArrival = false;
                RefreshOrderStationUi();
            }

            if (!silent) _audio?.PlaySfx("ui_move", -3.5f, 1.06f);
            RefreshBottomNavUi();
        }

        private void EnsureValidSelectedTicketForBuild()
        {
            OrderTicket sel = GetSelectedTicket();
            if (sel != null && (sel.Phase == TicketPhase.NeedsBuild || sel.Phase == TicketPhase.ReadyToServe))
            {
                return;
            }
            OrderTicket b = FindFirstTicketInPhase(TicketPhase.NeedsBuild) ?? FindFirstTicketInPhase(TicketPhase.ReadyToServe);
            if (b != null) _selectedTicketNo = b.TicketNo;
        }

        private OrderTicket GetSelectedTicket() => FindTicketByNo(_selectedTicketNo);

        private OrderTicket FindTicketByNo(int no)
        {
            for (int i = 0; i < _tickets.Count; i++)
            {
                if (_tickets[i].TicketNo == no) return _tickets[i];
            }
            return null;
        }

        private OrderTicket FindFirstTicketInPhase(TicketPhase phase)
        {
            for (int i = 0; i < _tickets.Count; i++)
            {
                if (_tickets[i].Phase == phase) return _tickets[i];
            }
            return null;
        }

        private OrderTicket FindAnyUnservedTicket()
        {
            for (int i = 0; i < _tickets.Count; i++)
            {
                if (_tickets[i].Phase != TicketPhase.Served) return _tickets[i];
            }
            return null;
        }

        private void SetCrewPose(string pose, float duration)
        {
            _crewPose = pose;
            _crewPoseTimer = duration;
            RefreshCrewVisual();
        }

        private void ShowToast(string msg)
        {
            if (_toastBanner == null || _toastText == null) return;
            _toastText.text = msg;
            _toastBanner.SetActive(true);
            _toastTimer = 2.6f;
        }

        private void SpawnFloatingText(string text, Vector2 anchoredPos, Color color, int fontSize = 24)
        {
            if (_floatRoot == null) return;
            TextMeshProUGUI lbl = DeepSeaThemeFactory.CreateLabel("FloatTxt", _floatRoot, _uiCatalog, text, fontSize, color, TextAlignmentOptions.Center, true, false);
            DeepSeaThemeFactory.ApplyCrispOutline(lbl);
            RectTransform rt = lbl.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(440f, 44f);
            rt.anchoredPosition = anchoredPos;
            _floatingTexts.Add(new FloatingTextAnim
            {
                Label = lbl,
                Rt = rt,
                Elapsed = 0f,
                StartPos = anchoredPos,
                BaseColor = color
            });
        }

        private void UpdateFloatingTexts(float dt)
        {
            for (int i = _floatingTexts.Count - 1; i >= 0; i--)
            {
                FloatingTextAnim f = _floatingTexts[i];
                f.Elapsed += dt;
                float p = f.Elapsed / 0.95f;
                if (p >= 1f || f.Label == null)
                {
                    if (f.Label != null) Destroy(f.Label.gameObject);
                    _floatingTexts.RemoveAt(i);
                    continue;
                }
                f.Rt.anchoredPosition = f.StartPos + new Vector2(0f, p * 54f);
                Color c = f.BaseColor;
                c.a = Mathf.Clamp01(1f - Mathf.Max(0f, (p - 0.55f) / 0.45f));
                f.Label.color = c;
            }
        }

        private void UpdateLiquidAnims(float dt)
        {
            for (int i = _liquidAnims.Count - 1; i >= 0; i--)
            {
                LiquidFillAnim a = _liquidAnims[i];
                if (a.Target == null)
                {
                    _liquidAnims.RemoveAt(i);
                    continue;
                }
                a.Elapsed += dt;
                float t = Mathf.Clamp01(a.Elapsed / Mathf.Max(0.05f, a.Duration));
                a.Target.fillAmount = Mathf.SmoothStep(0f, 1f, t);
                if (t >= 1f) _liquidAnims.RemoveAt(i);
            }
        }

        private void ClearTransientFx()
        {
            for (int i = 0; i < _floatingTexts.Count; i++)
            {
                if (_floatingTexts[i].Label != null) Destroy(_floatingTexts[i].Label.gameObject);
            }
            _floatingTexts.Clear();
            for (int i = 0; i < _prepParticles.Count; i++)
            {
                if (_prepParticles[i].Img != null) Destroy(_prepParticles[i].Img.gameObject);
            }
            _prepParticles.Clear();
            _liquidAnims.Clear();
        }

        // =========================================================================
        // UI REFRESH
        // =========================================================================

        private void RefreshAllUi()
        {
            RefreshHeaderUi();
            RefreshTicketRailUi();
            RefreshBottomNavUi();
            RefreshCrewVisual();

            if (_station == ShopStation.Order) RefreshOrderStationUi();
            else if (_station == ShopStation.Prep) RefreshPrepUi();
            else if (_station == ShopStation.Fry) RefreshFryStationVisuals();
            else if (_station == ShopStation.Build) RefreshBuildStationUi();

            if (_upgradeModal != null && _upgradeModal.activeSelf) RefreshUpgradesModal();
            if (_mealBuffModal != null && _mealBuffModal.activeSelf) RefreshMealBuffModal();
        }

        private void RefreshHeaderUi()
        {
            if (_save == null) return;
            int decorLv = _save.Progress.shopDecorLv;
            string shopTitle = decorLv >= 2 ? "金牌霓虹鲸堡店" : (decorLv >= 1 ? "暖光珊瑚鲸堡店" : "深海鲸堡小店");
            if (_decorBadgeText != null) _decorBadgeText.text = shopTitle;
            if (_coinsText != null) _coinsText.text = $"{_save.Progress.shellCoins} 贝壳";

            foreach (var kv in _plantCountTexts)
            {
                kv.Value.text = _save.GetIngredientCount(kv.Key).ToString();
            }

            if (_shiftProgressText != null)
            {
                if (_shiftActive)
                {
                    string freshTxt = _prepState.HandPreppedAll ? " · 现切+10%" : string.Empty;
                    _shiftProgressText.text = $"营业中  顾客 {_shiftServed}/{_shiftTargetCustomers}  ·  本轮 +{_shiftRevenue} 贝{freshTxt}";
                    _shiftProgressText.color = DeepSeaThemeFactory.ColAccentGold;
                }
                else
                {
                    int cap = EstimateMaxCraftableOrders(CustomersPerShift);
                    _shiftProgressText.text = cap > 0
                        ? $"食材充足 · 本轮预计可接待 {cap} 位顾客"
                        : "食材不足 · 请先下海跑酷收集食材";
                    _shiftProgressText.color = cap > 0 ? DeepSeaThemeFactory.ColTitleJade : DeepSeaThemeFactory.ColTextDanger;
                }
            }

            if (_buffPillText != null)
            {
                string bid = _save.Progress.activeMealBuff;
                DishDef bd = !string.IsNullOrEmpty(bid) ? CoreCatalogs.GetDish(bid) : null;
                _buffPillText.text = bd != null ? $"餐前Buff：{bd.BuffName}" : "餐前Buff：未装备";
                _buffPillText.color = bd != null ? DeepSeaThemeFactory.ColTitleJade : DeepSeaThemeFactory.ColTextMuted;
            }
        }

        private void RefreshCrewVisual()
        {
            if (_crewImage == null || _uiCatalog == null) return;
            if (_useCrewUniform)
            {
                _crewImage.sprite = _crewPose switch
                {
                    "cook" => _uiCatalog.crewCook != null ? _uiCatalog.crewCook : _uiCatalog.crewWelcome,
                    "serve" => _uiCatalog.crewServe != null ? _uiCatalog.crewServe : _uiCatalog.crewWelcome,
                    "cheer" => _uiCatalog.crewCheer != null ? _uiCatalog.crewCheer : _uiCatalog.crewWelcome,
                    _ => _uiCatalog.crewWelcome
                };
            }
            else
            {
                SkinPortraitSprites sp = _uiCatalog.GetSkinPortrait("default");
                _crewImage.sprite = sp.preview != null ? sp.preview : _uiCatalog.crewWelcome;
            }
            if (_crewSkinBtn != null)
            {
                DeepSeaThemeFactory.SetButtonText(_crewSkinBtn, _useCrewUniform ? "换私服" : "穿制服");
            }
        }

        private void RefreshTicketRailUi()
        {
            if (_ticketRailRoot == null) return;
            bool showRail = _shiftActive && _station != ShopStation.Prep;
            _ticketRailRoot.SetActive(showRail);
            if (!showRail) return;

            int activeCount = 0;
            for (int i = 0; i < CustomersPerShift && i < _tickets.Count; i++)
            {
                if (_tickets[i].Phase != TicketPhase.Served) activeCount++;
            }

            int visibleOrder = 0;
            float spacing = 208f;
            float startX = -0.5f * (Mathf.Max(1, activeCount) - 1) * spacing;

            for (int i = 0; i < CustomersPerShift; i++)
            {
                if (i >= _tickets.Count || _tickets[i].Phase == TicketPhase.Served)
                {
                    _ticketSlotBtns[i].gameObject.SetActive(false);
                    continue;
                }

                OrderTicket t = _tickets[i];
                _ticketSlotBtns[i].gameObject.SetActive(true);
                RectTransform slotRt = _ticketSlotBtns[i].GetComponent<RectTransform>();
                if (slotRt != null)
                {
                    slotRt.anchoredPosition = new Vector2(startX + visibleOrder * spacing, 0f);
                }
                visibleOrder++;
                bool sel = t.TicketNo == _selectedTicketNo;
                if (_uiCatalog != null)
                {
                    _ticketSlotBgs[i].sprite = sel && _uiCatalog.slotSlateSelected != null
                        ? _uiCatalog.slotSlateSelected
                        : _uiCatalog.slotSlate;
                    _ticketSlotBgs[i].color = Color.white;
                }
                else
                {
                    _ticketSlotBgs[i].color = sel
                        ? new Color(0.24f, 0.34f, 0.44f, 0.96f)
                        : new Color(0.11f, 0.15f, 0.21f, 0.90f);
                }

                if (_uiCatalog != null)
                {
                    CustomerSpritePair csp = _uiCatalog.GetCustomerSprites(t.CustomerId);
                    _ticketCustIcons[i].sprite = csp.waitSprite;
                    _ticketDishIcons[i].sprite = _uiCatalog.GetDishSprite(t.DishId);
                }

                string st = t.Phase switch
                {
                    TicketPhase.NeedsFry => "待煎炸",
                    TicketPhase.Frying => "煎炸中...",
                    TicketPhase.NeedsBuild => "可组装",
                    TicketPhase.ReadyToServe => "★ 可上菜!",
                    _ => "已完成"
                };
                _ticketStatusTexts[i].text = $"{t.TicketNo}号 {st}";
                _ticketStatusTexts[i].color = t.Phase == TicketPhase.ReadyToServe
                    ? DeepSeaThemeFactory.ColAccentGold
                    : (t.Phase == TicketPhase.NeedsBuild ? DeepSeaThemeFactory.ColTitleJade : DeepSeaThemeFactory.ColTextBone);
            }
            RefreshTicketRailPatienceOnly();
        }

        private void RefreshTicketRailPatienceOnly()
        {
            if (!_shiftActive || _station == ShopStation.Prep) return;
            for (int i = 0; i < _tickets.Count && i < CustomersPerShift; i++)
            {
                OrderTicket t = _tickets[i];
                if (t.Phase == TicketPhase.Served || _ticketPatFills[i] == null) continue;
                float r = t.MaxPatience > 0f ? Mathf.Clamp01(t.Patience / t.MaxPatience) : 1f;
                _ticketPatFills[i].anchorMax = new Vector2(r, 1f);
                _ticketPatImgs[i].color = r > 0.5f
                    ? new Color(0.28f, 0.86f, 0.62f, 1f)
                    : (r > 0.25f ? new Color(0.98f, 0.78f, 0.24f, 1f) : new Color(0.96f, 0.36f, 0.38f, 1f));
            }
        }

        private void RefreshBottomNavUi()
        {
            bool navActive = _shiftActive && _station != ShopStation.Prep;
            if (_navOrderBtn != null)
            {
                _navOrderBtn.interactable = navActive;
                DeepSeaThemeFactory.SetButtonFamily(_navOrderBtn, _uiCatalog, _station == ShopStation.Order ? "amber" : "slate");
            }
            if (_navFryBtn != null)
            {
                _navFryBtn.interactable = navActive;
                DeepSeaThemeFactory.SetButtonFamily(_navFryBtn, _uiCatalog, _station == ShopStation.Fry ? "amber" : "slate");
            }
            if (_navBuildBtn != null)
            {
                _navBuildBtn.interactable = navActive;
                DeepSeaThemeFactory.SetButtonFamily(_navBuildBtn, _uiCatalog, _station == ShopStation.Build ? "amber" : "slate");
            }

            if (_navOrderBadge != null)
            {
                bool hasPending = _shiftActive && _waitingQueue.Count > 0;
                _navOrderBadge.gameObject.SetActive(hasPending);
                if (hasPending)
                {
                    _navOrderBadge.text = _waitingQueue.Count > 1 ? $"排队{_waitingQueue.Count}" : "新客!";
                }
            }
            if (_navFryBadge != null)
            {
                bool needFry = FindFirstTicketInPhase(TicketPhase.NeedsFry) != null || _fryBays[0].Active || _fryBays[1].Active;
                _navFryBadge.gameObject.SetActive(navActive && needFry);
                _navFryBadge.text = (_fryBays[0].Active || _fryBays[1].Active) ? "火候!" : "待炸";
            }
            if (_navBuildBadge != null)
            {
                bool needBuild = FindFirstTicketInPhase(TicketPhase.NeedsBuild) != null || FindFirstTicketInPhase(TicketPhase.ReadyToServe) != null;
                _navBuildBadge.gameObject.SetActive(navActive && needBuild);
                _navBuildBadge.text = FindFirstTicketInPhase(TicketPhase.ReadyToServe) != null ? "上菜!" : "叠层";
            }

            if (_shiftActionBtn != null)
            {
                if (_shiftActive)
                {
                    _shiftActionBtn.interactable = true;
                    DeepSeaThemeFactory.SetButtonText(_shiftActionBtn, "结束营业");
                    DeepSeaThemeFactory.SetButtonFamily(_shiftActionBtn, _uiCatalog, "crimson");
                }
                else
                {
                    int cap = EstimateMaxCraftableOrders(CustomersPerShift);
                    _shiftActionBtn.interactable = cap > 0;
                    DeepSeaThemeFactory.SetButtonText(_shiftActionBtn, cap > 0 ? $"开始营业 ({cap}客)" : "食材不足");
                    DeepSeaThemeFactory.SetButtonFamily(_shiftActionBtn, _uiCatalog, cap > 0 ? "jade" : "slate");
                }
            }
        }

        private void RefreshOrderStationUi()
        {
            if (_idleHintStrip != null)
            {
                _idleHintStrip.SetActive(!_shiftActive);
                if (!_shiftActive)
                {
                    int cap = EstimateMaxCraftableOrders(CustomersPerShift);
                    if (_idleHintText != null)
                    {
                        _idleHintText.text = cap > 0
                            ? $"食材就绪！按 Space 或点右下角「开始营业 ({cap}客)」开启备菜与迎客"
                            : "食材不足！至少凑齐 1 道菜的食物原料才可开店营业";
                        _idleHintText.color = cap > 0 ? DeepSeaThemeFactory.ColAccentGold : DeepSeaThemeFactory.ColTextDanger;
                    }
                    if (_idleGoRunBtn != null)
                    {
                        _idleGoRunBtn.gameObject.SetActive(cap <= 0);
                    }
                }
            }

            bool showServe = _shiftActive && _showingServeResult;
            if (_serveScoreCard != null) _serveScoreCard.SetActive(showServe);
            if (_serveTrayRoot != null) _serveTrayRoot.SetActive(showServe);
            if (_serveBubbleRoot != null) _serveBubbleRoot.SetActive(showServe);

            bool hasQueue = _shiftActive && !_showingServeResult && _waitingQueue.Count > 0;
            bool showCustRoot = showServe || hasQueue;
            if (_customerFocusRoot != null) _customerFocusRoot.SetActive(showCustRoot);
            if (_orderTicketCard != null) _orderTicketCard.SetActive(hasQueue);

            if (_custPortraitImg != null) _custPortraitImg.gameObject.SetActive(showServe);
            for (int i = 0; i < MaxOrderQueueSize; i++)
            {
                if (_queueImgs[i] != null) _queueImgs[i].gameObject.SetActive(hasQueue && i < _waitingQueue.Count);
            }

            if (!showCustRoot) return;

            if (showServe)
            {
                CustomerSpritePair csp = _uiCatalog != null ? _uiCatalog.GetCustomerSprites(_serveResultCustId) : default;
                ApplyCustomerPortraitTransform(_serveResultCustId, csp.eatSprite != null ? csp.eatSprite : csp.waitSprite);
                return;
            }

            // Refresh all 1..3 queued customers behind oak counter
            for (int i = 0; i < _waitingQueue.Count && i < MaxOrderQueueSize; i++)
            {
                WaitingCustomer wc = _waitingQueue[i];
                CustomerSpritePair wsp = _uiCatalog != null ? _uiCatalog.GetCustomerSprites(wc.CustomerId) : default;
                if (_queueImgs[i] != null)
                {
                    _queueImgs[i].sprite = wsp.waitSprite;
                    float bright = 1f - QueueSlotDarken[i];
                    _queueImgs[i].color = new Color(bright, bright, bright, 1f);
                }
                if (_queueBadgeRoots[i] != null)
                {
                    bool showQBadge = i > 0;
                    _queueBadgeRoots[i].SetActive(showQBadge);
                    if (showQBadge && _queueBadgeTexts[i] != null)
                    {
                        _queueBadgeTexts[i].text = $"{i + 1}号排队";
                    }
                }
            }
            UpdateOrderQueueAnimations(0f);

            // Populate right-side cream order ticket card for head of queue (slot 0)
            WaitingCustomer head = _waitingQueue[0];
            ShopCustomerDef cdef = CoreCatalogs.GetCustomer(head.CustomerId);
            DishDef ddef = CoreCatalogs.GetDish(head.DishId);

            if (_custNameText != null)
            {
                string specialTag = (head.CustomerId == "blackwhale" || head.CustomerId == "crab" || head.CustomerId == "angler")
                    ? "  <color=#ffd96b>★ 稀客</color>" : string.Empty;
                _custNameText.text = $"{(cdef != null ? cdef.Name : head.CustomerId)}{specialTag}";
            }
            if (_custLineText != null) _custLineText.text = $"「{head.WaitLine}」";
            if (_custDishPreviewImg != null)
            {
                _custDishPreviewImg.sprite = _uiCatalog != null ? _uiCatalog.GetDishSprite(head.DishId) : null;
            }
            if (_custDishNameText != null) _custDishNameText.text = ddef != null ? ddef.Name : head.DishId;
            if (_custCostHintText != null)
            {
                _custCostHintText.text = $"消耗：{CoreCatalogs.FormatCost(ddef != null ? ddef.Cost : default)}";
            }
        }

        private void RefreshPrepUi()
        {
            if (_prepIndex < 0 || _prepIndex >= _activePrepQueue.Count) return;
            PapaShopRecipes.PrepStepDef step = _activePrepQueue[_prepIndex];

            if (_prepHeaderText != null)
            {
                _prepHeaderText.text = $"营业前快切备菜 ({_prepIndex + 1}/{_activePrepQueue.Count}) · 亲手完成享本轮 +10% 新鲜小费";
            }
            if (_prepSubText != null)
            {
                _prepSubText.text = _prepAdvanceDelay > 0f
                    ? $"已加工为半成品【{step.PreppedName}】!"
                    : $"加工原食材【{step.RawName}】 -> 【{step.PreppedName}】";
            }
            if (_prepCenterImg != null && _uiCatalog != null && _prepAdvanceDelay <= 0f)
            {
                _prepCenterImg.sprite = _uiCatalog.GetPlantIcon(step.PlantId);
            }
            if (_prepVerbText != null)
            {
                _prepVerbText.text = _prepAdvanceDelay > 0f
                    ? $"★ {step.PreppedName} 已收入备料筐!"
                    : $"点击菜板 / 按 Space {step.ActionVerb} ({_prepTaps}/{step.TapsRequired})";
            }
            if (_prepBarFill != null)
            {
                float ratio = step.TapsRequired > 0 ? Mathf.Clamp01((float)_prepTaps / step.TapsRequired) : 1f;
                _prepBarFill.anchorMax = new Vector2(ratio, 1f);
            }
        }

        private void RefreshFryStationVisuals()
        {
            Vector2 zone = GetGoldZone();
            int maxBays = GetUnlockedFryBays();
            if (_fryRightLockOverlay != null) _fryRightLockOverlay.SetActive(maxBays < 2);

            for (int i = 0; i < 2; i++)
            {
                FryBayState bay = _fryBays[i];
                bool unlocked = i < maxBays;
                _fryFoodImgs[i].gameObject.SetActive(unlocked && bay.Active);
                _fryBarRoots[i].SetActive(unlocked && bay.Active);

                if (!unlocked)
                {
                    _fryBayHintTexts[i].text = string.Empty;
                    continue;
                }

                if (!bay.Active)
                {
                    _fryBayHintTexts[i].text = i == 0 ? "左炉空闲 · 点此下锅" : "右炉空闲 · 点此下锅";
                    _fryBayHintTexts[i].color = DeepSeaThemeFactory.ColTextBone;
                    continue;
                }

                PapaShopRecipes.DishRecipeDef recipe = PapaShopRecipes.GetRecipe(bay.DishId);
                bool inZone = bay.Progress >= zone.x && bay.Progress <= zone.y;
                bool cookedLook = bay.Progress >= zone.x * 0.92f;
                if (_uiCatalog != null)
                {
                    string key = cookedLook ? recipe.FryCookedLayerKey : recipe.FryRawLayerKey;
                    _fryFoodImgs[i].sprite = _uiCatalog.GetPapaLayerSprite(key);
                }

                float sizzle = 1f + Mathf.Sin(_animTime * 18f + i) * 0.025f;
                _fryFoodRts[i].localScale = new Vector3(sizzle, sizzle, 1f);
                _fryFoodImgs[i].color = bay.Progress > zone.y
                    ? new Color(0.76f, 0.56f, 0.44f, 1f)
                    : (inZone ? new Color(1.06f, 1.02f, 0.92f, 1f) : Color.white);

                _fryZoneOverlays[i].anchorMin = new Vector2(zone.x, 0f);
                _fryZoneOverlays[i].anchorMax = new Vector2(Mathf.Min(1f, zone.y), 1f);
                float pVis = Mathf.Clamp01(bay.Progress);
                _fryFillRts[i].anchorMax = new Vector2(pVis, 1f);
                _fryFillImgs[i].color = inZone
                    ? new Color(0.98f, 0.78f, 0.24f, 1f)
                    : (bay.Progress > zone.y ? new Color(0.96f, 0.36f, 0.34f, 1f) : new Color(0.32f, 0.78f, 0.96f, 1f));
                _fryNeedleRts[i].anchorMin = new Vector2(pVis, 0f);
                _fryNeedleRts[i].anchorMax = new Vector2(pVis, 1f);
                _fryNeedleRts[i].anchoredPosition = Vector2.zero;

                _fryBayHintTexts[i].text = inZone
                    ? "★ 金脆区！立刻点击 / Space 起锅!"
                    : (bay.Progress > zone.y ? "要糊啦！快起锅!" : $"煎炸 {recipe.FryItemName} 中...");
                _fryBayHintTexts[i].color = inZone ? DeepSeaThemeFactory.ColAccentGold : DeepSeaThemeFactory.ColTextBright;
            }

            OrderTicket pendingFry = GetSelectedTicket();
            if (pendingFry == null || pendingFry.Phase != TicketPhase.NeedsFry)
            {
                pendingFry = FindFirstTicketInPhase(TicketPhase.NeedsFry);
            }
            if (_fryQuickDropBtn != null)
            {
                bool canDrop = pendingFry != null && ((!_fryBays[0].Active) || (maxBays >= 2 && !_fryBays[1].Active));
                _fryQuickDropBtn.gameObject.SetActive(canDrop);
                if (canDrop)
                {
                    DishDef d = CoreCatalogs.GetDish(pendingFry.DishId);
                    DeepSeaThemeFactory.SetButtonText(_fryQuickDropBtn, $"下锅：{(d != null ? d.Name : pendingFry.DishId)} (Space)");
                }
            }
            if (_fryPromptText != null)
            {
                _fryPromptText.text = (_fryBays[0].Active || _fryBays[1].Active)
                    ? "观察火候条，在金色区间按 Space 或点击炉位起锅拿 ★金脆！"
                    : (pendingFry != null ? "点击空闲炉位或下方按钮，将待炸半成品下锅！" : "所有炸物已完成，可切去 [3] 组装台叠菜啦~");
            }
        }

        private void RefreshBuildStationUi()
        {
            OrderTicket t = GetSelectedTicket();
            bool valid = t != null && (t.Phase == TicketPhase.NeedsBuild || t.Phase == TicketPhase.ReadyToServe);
            if (!valid)
            {
                if (_buildHeaderText != null) _buildHeaderText.text = "组装台空闲 · 请先在点单台接单或等待煎炸起锅";
                if (_buildBaseHintText != null) _buildBaseHintText.text = string.Empty;
                if (_buildRecipeListText != null) _buildRecipeListText.text = "暂无待组装订单";
                if (_buildSwayImg != null) _buildSwayImg.gameObject.SetActive(false);
                if (_buildGuideLineRt != null) _buildGuideLineRt.gameObject.SetActive(false);
                if (_buildServeBtn != null) _buildServeBtn.gameObject.SetActive(false);
                if (_buildActionHintText != null) _buildActionHintText.text = string.Empty;
                ClearSpawnedStackVisuals();
                return;
            }

            DishDef ddef = CoreCatalogs.GetDish(t.DishId);
            PapaShopRecipes.DishRecipeDef recipe = PapaShopRecipes.GetRecipe(t.DishId);
            bool done = t.Phase == TicketPhase.ReadyToServe || t.NextBuildLayerIdx >= recipe.BuildLayers.Length;

            if (_buildHeaderText != null)
            {
                string crisp = t.IsCrisp ? " ★金脆" : string.Empty;
                _buildHeaderText.text = $"正在组装【{(ddef != null ? ddef.Name : t.DishId)}】{crisp}  ·  叠层精度 {Mathf.RoundToInt(t.StackScore)}%";
            }
            if (_buildBaseHintText != null) _buildBaseHintText.text = recipe.BasePackHint;

            if (_buildRecipeListText != null)
            {
                var lines = new List<string>(recipe.BuildLayers.Length + 1) { "<color=#ffd96b><b>配方顺序（自下而上）</b></color>" };
                for (int i = 0; i < recipe.BuildLayers.Length; i++)
                {
                    PapaShopRecipes.BuildLayerDef l = recipe.BuildLayers[i];
                    if (i < t.NextBuildLayerIdx)
                    {
                        lines.Add($"<color=#7df0de>[已放] {l.Label}</color>");
                    }
                    else if (i == t.NextBuildLayerIdx && !done)
                    {
                        lines.Add($"<color=#ffcf66><b>> {l.Label}</b></color>");
                    }
                    else
                    {
                        lines.Add($"<color=#b8c6cc>- {l.Label}</color>");
                    }
                }
                _buildRecipeListText.text = string.Join("\n", lines);
            }

            bool isInPlaceNext = !done && (recipe.BuildLayers[t.NextBuildLayerIdx].CollapsesPreviousIntoSelf || recipe.BuildLayers[t.NextBuildLayerIdx].IsLiquidFill);

            if (_buildServeBtn != null) _buildServeBtn.gameObject.SetActive(done);
            if (_buildSwayImg != null)
            {
                bool showSway = !done && !isInPlaceNext;
                _buildSwayImg.gameObject.SetActive(showSway);
                if (showSway && _uiCatalog != null)
                {
                    PapaShopRecipes.BuildLayerDef cur = recipe.BuildLayers[t.NextBuildLayerIdx];
                    Sprite sp = _uiCatalog.GetPapaLayerSprite(cur.LayerKey);
                    _buildSwayImg.sprite = sp;
                    if (sp != null)
                    {
                        _buildSwayRt.sizeDelta = new Vector2(sp.rect.width * cur.Scale, sp.rect.height * cur.Scale);
                    }
                }
            }
            if (_buildGuideLineRt != null) _buildGuideLineRt.gameObject.SetActive(!done && !isInPlaceNext);
            if (_buildActionHintText != null)
            {
                if (done)
                {
                    _buildActionHintText.text = "摆盘完美收官！按 Space 或点击右侧「出餐上菜！」";
                }
                else if (recipe.BuildLayers[t.NextBuildLayerIdx].CollapsesPreviousIntoSelf)
                {
                    _buildActionHintText.text = "食材已铺齐！按 Space 或点击菜板，一口气卷紧海藻手卷！";
                }
                else if (recipe.BuildLayers[t.NextBuildLayerIdx].IsLiquidFill)
                {
                    _buildActionHintText.text = "高脚杯已就位！按 Space 或点击菜板，注入星光气泡冰液！";
                }
                else
                {
                    _buildActionHintText.text = $"看准居中时机，按 Space 或点击菜板放下【{recipe.BuildLayers[t.NextBuildLayerIdx].Label}】！";
                }
            }
        }

        private void ClearSpawnedStackVisuals()
        {
            for (int i = 0; i < _spawnedStackObjs.Count; i++)
            {
                if (_spawnedStackObjs[i] != null) Destroy(_spawnedStackObjs[i]);
            }
            _spawnedStackObjs.Clear();
            _liquidAnims.Clear();
        }

        private void RebuildBuildStackVisuals(bool animateLatestLiquid)
        {
            ClearSpawnedStackVisuals();
            OrderTicket t = GetSelectedTicket();
            if (t == null || _buildStackRoot == null || _uiCatalog == null) return;
            if (t.Phase != TicketPhase.NeedsBuild && t.Phase != TicketPhase.ReadyToServe) return;

            PapaShopRecipes.DishRecipeDef recipe = PapaShopRecipes.GetRecipe(t.DishId);
            int count = Mathf.Clamp(t.NextBuildLayerIdx, 1, recipe.BuildLayers.Length);

            int startIdx = 0;
            for (int i = 0; i < count; i++)
            {
                if (recipe.BuildLayers[i].CollapsesPreviousIntoSelf) startIdx = i;
            }

            for (int i = startIdx; i < count; i++)
            {
                PapaShopRecipes.BuildLayerDef l = recipe.BuildLayers[i];
                float jitterX = (i > 0 && (i - 1) < t.PlacedLayerOffsetX.Count) ? t.PlacedLayerOffsetX[i - 1] : 0f;

                Image img = SpawnLayerImage($"Stack_{i}_{l.LayerKey}", l.LayerKey, l.Scale, new Vector2(l.OffsetX + jitterX, l.OffsetY));
                if (img != null && l.IsLiquidFill && animateLatestLiquid && i == count - 1)
                {
                    img.type = Image.Type.Filled;
                    img.fillMethod = Image.FillMethod.Vertical;
                    img.fillOrigin = (int)Image.OriginVertical.Bottom;
                    img.fillAmount = 0f;
                    _liquidAnims.Add(new LiquidFillAnim { Target = img, Elapsed = 0f, Duration = 0.45f });
                }

                if (!string.IsNullOrEmpty(l.OverlayLayerKey))
                {
                    PapaShopRecipes.BuildLayerDef baseL = recipe.BuildLayers[0];
                    SpawnLayerImage($"Overlay_{l.OverlayLayerKey}", l.OverlayLayerKey, baseL.Scale, new Vector2(baseL.OffsetX, baseL.OffsetY));
                }
            }

            RefreshBuildStationUi();
        }

        private Image SpawnLayerImage(string name, string layerKey, float scale, Vector2 offsetFromBoard)
        {
            Sprite sp = _uiCatalog.GetPapaLayerSprite(layerKey);
            if (sp == null) return null;
            GameObject go = DeepSeaThemeFactory.CreateUiObject(name, _buildStackRoot);
            Image img = go.AddComponent<Image>();
            img.sprite = sp;
            img.preserveAspect = true;
            img.raycastTarget = false;
            RectTransform rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(sp.rect.width * scale, sp.rect.height * scale);
            rt.anchoredPosition = BuildBoardAnchor + offsetFromBoard;
            _spawnedStackObjs.Add(go);
            return img;
        }

        // =========================================================================
        // UPGRADES & MEAL BUFF MODALS
        // =========================================================================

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
                    DeepSeaThemeFactory.SetButtonText(_upgBuyBtns[i], "已满级 [OK]");
                    DeepSeaThemeFactory.SetButtonFamily(_upgBuyBtns[i], _uiCatalog, "jade");
                }
                else
                {
                    int cost = u.Costs[Mathf.Clamp(lv, 0, u.Costs.Length - 1)];
                    bool affordable = coins >= cost;
                    _upgBuyBtns[i].interactable = affordable;
                    DeepSeaThemeFactory.SetButtonText(_upgBuyBtns[i], $"{cost} 贝壳升级");
                    DeepSeaThemeFactory.SetButtonFamily(_upgBuyBtns[i], _uiCatalog, affordable ? "jade" : "slate");
                }
            }
        }

        private void RefreshMealBuffModal()
        {
            if (_save == null) return;
            string activeBuff = _save.Progress.activeMealBuff;
            for (int i = 0; i < 6 && i < CoreCatalogs.Dishes.Count; i++)
            {
                DishDef d = CoreCatalogs.Dishes[i];
                bool canAfford = _save.HasIngredients(d.Cost);
                bool equipped = activeBuff == d.Id;
                if (_mealDishCardBgs[i] != null && _uiCatalog != null)
                {
                    _mealDishCardBgs[i].sprite = equipped && _uiCatalog.slotSlateEquipped != null
                        ? _uiCatalog.slotSlateEquipped
                        : _uiCatalog.slotSlate;
                }
                _mealDishBtns[i].interactable = canAfford && !equipped;
                DeepSeaThemeFactory.SetButtonFamily(_mealDishBtns[i], _uiCatalog, equipped ? "jade" : (canAfford ? "aqua" : "slate"));
                DeepSeaThemeFactory.SetButtonText(_mealDishBtns[i], equipped ? "已装备 [OK]" : (canAfford ? "吃一份！" : "食材不足"));
                _mealDishMetaTexts[i].text = $"<b>{d.Name}</b>  <color=#7df0de>[{d.BuffName}]</color>\n{d.BuffDesc}\n<color=#ffd96b>原料：{CoreCatalogs.FormatCost(d.Cost)}</color>";
            }
        }

        private void OnEatDishForBuff(string dishId)
        {
            if (_save == null) return;
            DishDef d = CoreCatalogs.GetDish(dishId);
            if (d == null || !_save.SpendIngredients(d.Cost))
            {
                ShowToast("食材不足，先去深海跑酷收集食材吧~");
                return;
            }
            _save.SetActiveMealBuff(dishId);
            _audio?.PlaySfx("shop_meal", -2f);
            ShowToast($"已享用【{d.Name}】！下局生效：{d.BuffName}");
            RefreshAllUi();
        }

        // =========================================================================
        // UI CONSTRUCTION (1280x720 Centered Stage)
        // =========================================================================

        private void BuildUi()
        {
            RectTransform root = GetComponent<RectTransform>();
            if (root == null) root = gameObject.AddComponent<RectTransform>();
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.one;
            root.offsetMin = Vector2.zero;
            root.offsetMax = Vector2.zero;

            DeepSeaThemeFactory.CreateDimOverlay("ShopDimBg", root, new Color(0.01f, 0.03f, 0.06f, 0.88f), true);

            GameObject stageGo = DeepSeaThemeFactory.CreateUiObject("ShopStageBox", root);
            _stageBox = stageGo.GetComponent<RectTransform>();
            _stageBox.anchorMin = _stageBox.anchorMax = new Vector2(0.5f, 0.5f);
            _stageBox.sizeDelta = new Vector2(StageW, StageH);
            _stageBox.anchoredPosition = Vector2.zero;
            stageGo.AddComponent<RectMask2D>();

            BuildOrderStationUi(_stageBox);
            BuildPrepStationUi(_stageBox);
            BuildFryStationUi(_stageBox);
            BuildBuildStationUi(_stageBox);

            BuildTopHeaderBar(_stageBox);
            BuildTicketRail(_stageBox);
            BuildBottomNavBar(_stageBox);

            _floatRoot = DeepSeaThemeFactory.CreateFullRect("FloatLayer", _stageBox);

            Image tbg = DeepSeaThemeFactory.CreateSlicedPanel("ToastBanner", _stageBox, _uiCatalog != null ? _uiCatalog.shopBeamWood : null, Color.white, false);
            GameObject toastGo = tbg.gameObject;
            RectTransform trt = tbg.rectTransform;
            trt.anchorMin = trt.anchorMax = new Vector2(0.5f, 0.5f);
            trt.sizeDelta = new Vector2(700f, 48f);
            trt.anchoredPosition = new Vector2(0f, 204f);
            _toastText = DeepSeaThemeFactory.CreateLabel("ToastTxt", toastGo.transform, _uiCatalog, string.Empty, 18, DeepSeaThemeFactory.ColAccentGold, TextAlignmentOptions.Center, true, false);
            DeepSeaThemeFactory.ApplyCrispOutline(_toastText);
            Stretch(_toastText.rectTransform, 14f, 4f);
            _toastBanner = toastGo;
            _toastBanner.SetActive(false);

            BuildUpgradeModal(_stageBox);
            BuildMealBuffModal(_stageBox);
            BuildSummaryModal(_stageBox);
        }

        private void BuildTopHeaderBar(Transform parent)
        {
            Image bg = DeepSeaThemeFactory.CreateSlicedPanel("TopHeader", parent, _uiCatalog != null ? _uiCatalog.shopBeamWood : null, Color.white, true);
            GameObject bar = bg.gameObject;
            RectTransform rt = bg.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.sizeDelta = new Vector2(StageW, 56f);
            rt.anchoredPosition = Vector2.zero;

            Image trim = DeepSeaThemeFactory.CreateUiObject("TopTrim", bar.transform).AddComponent<Image>();
            trim.color = new Color(0.84f, 0.67f, 0.36f, 0.75f);
            trim.raycastTarget = false;
            RectTransform trt = trim.rectTransform;
            trt.anchorMin = new Vector2(0f, 0f);
            trt.anchorMax = new Vector2(1f, 0f);
            trt.pivot = new Vector2(0.5f, 0f);
            trt.sizeDelta = new Vector2(0f, 2f);
            trt.anchoredPosition = Vector2.zero;

            _decorBadgeText = DeepSeaThemeFactory.CreateLabel("ShopTitle", bar.transform, _uiCatalog, "深海鲸堡小店", 20, DeepSeaThemeFactory.ColAccentGold, TextAlignmentOptions.MidlineLeft, true, false);
            DeepSeaThemeFactory.ApplyCrispOutline(_decorBadgeText);
            Place(_decorBadgeText.rectTransform, new Vector2(-512f, 0f), new Vector2(205f, 36f));

            string[] plants = CoreCatalogs.AllPlantIds;
            for (int i = 0; i < plants.Length; i++)
            {
                string pid = plants[i];
                float x = -388f + i * 76f;
                // Warm dark-oak recessed slot with fine copper rim matching shopBeamWood
                GameObject borderGo = DeepSeaThemeFactory.CreateUiObject($"PlantRim_{pid}", bar.transform);
                Place(borderGo.GetComponent<RectTransform>(), new Vector2(x, 0f), new Vector2(70f, 36f));
                Image rimImg = borderGo.AddComponent<Image>();
                rimImg.color = new Color(0.69f, 0.50f, 0.28f, 0.90f);
                rimImg.raycastTarget = false;

                GameObject pill = DeepSeaThemeFactory.CreateUiObject($"Plant_{pid}", borderGo.transform);
                Stretch(pill.GetComponent<RectTransform>(), 2f, 2f);
                Image pillBg = pill.AddComponent<Image>();
                pillBg.color = new Color(0.15f, 0.09f, 0.05f, 0.88f);
                pillBg.raycastTarget = false;

                Image ic = DeepSeaThemeFactory.CreateUiObject("Ic", pill.transform).AddComponent<Image>();
                ic.sprite = _uiCatalog != null ? _uiCatalog.GetPlantIcon(pid) : null;
                ic.preserveAspect = true;
                Place(ic.rectTransform, new Vector2(-16f, 0f), new Vector2(28f, 28f));

                TMP_Text cnt = DeepSeaThemeFactory.CreateLabel("Cnt", pill.transform, _uiCatalog, "0", 16, DeepSeaThemeFactory.ColTextBright, TextAlignmentOptions.MidlineLeft, true, false);
                Place(cnt.rectTransform, new Vector2(18f, 0f), new Vector2(34f, 28f));
                _plantCountTexts[pid] = cnt;
            }

            _shiftProgressText = DeepSeaThemeFactory.CreateLabel("ShiftProg", bar.transform, _uiCatalog, string.Empty, 16, DeepSeaThemeFactory.ColTextMuted, TextAlignmentOptions.Center, true, false);
            Place(_shiftProgressText.rectTransform, new Vector2(76f, 0f), new Vector2(360f, 34f));

            _coinsText = DeepSeaThemeFactory.CreateLabel("Coins", bar.transform, _uiCatalog, "0 贝壳", 18, DeepSeaThemeFactory.ColAccentGold, TextAlignmentOptions.MidlineRight, true, false);
            DeepSeaThemeFactory.ApplyCrispOutline(_coinsText);
            Place(_coinsText.rectTransform, new Vector2(280f, 0f), new Vector2(130f, 34f));

            _crewSkinBtn = DeepSeaThemeFactory.CreatePixelButton("CrewSkinBtn", bar.transform, _uiCatalog, "换私服", "slate", 14, () =>
            {
                _useCrewUniform = !_useCrewUniform;
                RefreshCrewVisual();
            }, _audio);
            Place(_crewSkinBtn.GetComponent<RectTransform>(), new Vector2(400f, 0f), new Vector2(82f, 36f));

            Button upgBtn = DeepSeaThemeFactory.CreatePixelButton("UpgradeBtn", bar.transform, _uiCatalog, "升级小店", "amber", 14, () =>
            {
                RefreshUpgradesModal();
                _upgradeModal.SetActive(true);
            }, _audio);
            Place(upgBtn.GetComponent<RectTransform>(), new Vector2(495f, 0f), new Vector2(96f, 36f));

            Button closeBtn = DeepSeaThemeFactory.CreatePixelButton("CloseBtn", bar.transform, _uiCatalog, "返回", "crimson", 14, RequestReturn, _audio);
            Place(closeBtn.GetComponent<RectTransform>(), new Vector2(588f, 0f), new Vector2(74f, 36f));
        }

        private void BuildTicketRail(Transform parent)
        {
            _ticketRailRoot = DeepSeaThemeFactory.CreateUiObject("TicketRail", parent);
            RectTransform rt = _ticketRailRoot.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.sizeDelta = new Vector2(860f, 68f);
            rt.anchoredPosition = new Vector2(0f, -58f);

            for (int i = 0; i < CustomersPerShift; i++)
            {
                int idx = i;
                Image bg = DeepSeaThemeFactory.CreateSlicedPanel($"TicketSlot_{i}", _ticketRailRoot.transform, _uiCatalog != null ? _uiCatalog.slotSlate : null, Color.white, true);
                GameObject slot = bg.gameObject;
                Place(bg.rectTransform, new Vector2(-312f + i * 208f, 0f), new Vector2(198f, 62f));
                Button btn = slot.AddComponent<Button>();
                btn.targetGraphic = bg;
                btn.onClick.AddListener(() =>
                {
                    if (idx < _tickets.Count && _tickets[idx].Phase != TicketPhase.Served)
                    {
                        _selectedTicketNo = _tickets[idx].TicketNo;
                        OrderTicket sel = _tickets[idx];
                        if (sel.Phase == TicketPhase.NeedsFry || sel.Phase == TicketPhase.Frying) SwitchStation(ShopStation.Fry);
                        else if (sel.Phase == TicketPhase.NeedsBuild || sel.Phase == TicketPhase.ReadyToServe) SwitchStation(ShopStation.Build);
                        RefreshAllUi();
                    }
                });

                Image cIc = DeepSeaThemeFactory.CreateUiObject("CustIc", slot.transform).AddComponent<Image>();
                cIc.preserveAspect = true;
                cIc.raycastTarget = false;
                Place(cIc.rectTransform, new Vector2(-68f, 4f), new Vector2(42f, 42f));

                Image dIc = DeepSeaThemeFactory.CreateUiObject("DishIc", slot.transform).AddComponent<Image>();
                dIc.preserveAspect = true;
                dIc.raycastTarget = false;
                Place(dIc.rectTransform, new Vector2(-24f, 4f), new Vector2(38f, 38f));

                TMP_Text st = DeepSeaThemeFactory.CreateLabel("Status", slot.transform, _uiCatalog, "1号 待煎炸", 14, DeepSeaThemeFactory.ColTextBone, TextAlignmentOptions.Left, true, false);
                Place(st.rectTransform, new Vector2(46f, 6f), new Vector2(98f, 26f));

                GameObject pb = DeepSeaThemeFactory.CreateUiObject("PatBg", slot.transform);
                Place(pb.GetComponent<RectTransform>(), new Vector2(0f, -22f), new Vector2(178f, 7f));
                pb.AddComponent<Image>().color = new Color(0.05f, 0.08f, 0.12f, 1f);

                GameObject pf = DeepSeaThemeFactory.CreateUiObject("PatFill", pb.transform);
                Image pfImg = pf.AddComponent<Image>();
                pfImg.color = new Color(0.28f, 0.86f, 0.62f, 1f);
                RectTransform pfrt = pfImg.rectTransform;
                pfrt.anchorMin = Vector2.zero;
                pfrt.anchorMax = Vector2.one;
                pfrt.offsetMin = Vector2.zero;
                pfrt.offsetMax = Vector2.zero;

                _ticketSlotBtns[i] = btn;
                _ticketSlotBgs[i] = bg;
                _ticketCustIcons[i] = cIc;
                _ticketDishIcons[i] = dIc;
                _ticketStatusTexts[i] = st;
                _ticketPatFills[i] = pfrt;
                _ticketPatImgs[i] = pfImg;
                slot.SetActive(false);
            }
            _ticketRailRoot.SetActive(false);
        }

        private void BuildBottomNavBar(Transform parent)
        {
            Image bg = DeepSeaThemeFactory.CreateSlicedPanel("BottomNav", parent, _uiCatalog != null ? _uiCatalog.shopBeamWood : null, Color.white, true);
            GameObject bar = bg.gameObject;
            RectTransform rt = bg.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.sizeDelta = new Vector2(StageW, 62f);
            rt.anchoredPosition = Vector2.zero;

            Image trim = DeepSeaThemeFactory.CreateUiObject("BotTrim", bar.transform).AddComponent<Image>();
            trim.color = new Color(0.84f, 0.67f, 0.36f, 0.78f);
            trim.raycastTarget = false;
            RectTransform trt = trim.rectTransform;
            trt.anchorMin = new Vector2(0f, 1f);
            trt.anchorMax = new Vector2(1f, 1f);
            trt.pivot = new Vector2(0.5f, 1f);
            trt.sizeDelta = new Vector2(0f, 2f);
            trt.anchoredPosition = Vector2.zero;

            _navOrderBtn = CreateNavStationBtn(bar.transform, "[1] 点单台", new Vector2(-470f, 0f), () => SwitchStation(ShopStation.Order), out _navOrderBadge);
            _navFryBtn = CreateNavStationBtn(bar.transform, "[2] 煎炸台", new Vector2(-285f, 0f), () => SwitchStation(ShopStation.Fry), out _navFryBadge);
            _navBuildBtn = CreateNavStationBtn(bar.transform, "[3] 组装台", new Vector2(-100f, 0f), () => SwitchStation(ShopStation.Build), out _navBuildBadge);

            _buffPillText = DeepSeaThemeFactory.CreateLabel("BuffPill", bar.transform, _uiCatalog, "餐前Buff：未装备", 15, DeepSeaThemeFactory.ColTextMuted, TextAlignmentOptions.Center, true, false);
            Place(_buffPillText.rectTransform, new Vector2(125f, 0f), new Vector2(210f, 32f));

            _eatBuffBtn = DeepSeaThemeFactory.CreatePixelButton("EatBuffBtn", bar.transform, _uiCatalog, "吃一顿再跑", "aqua", 15, () =>
            {
                RefreshMealBuffModal();
                _mealBuffModal.SetActive(true);
            }, _audio);
            Place(_eatBuffBtn.GetComponent<RectTransform>(), new Vector2(325f, 0f), new Vector2(142f, 42f));

            _shiftActionBtn = DeepSeaThemeFactory.CreatePixelButton("ShiftActionBtn", bar.transform, _uiCatalog, "开始营业", "jade", 16, StartShiftWithPrep, _audio);
            Place(_shiftActionBtn.GetComponent<RectTransform>(), new Vector2(510f, 0f), new Vector2(186f, 44f));
        }

        private Button CreateNavStationBtn(Transform parent, string label, Vector2 pos, Action onClick, out TMP_Text badge)
        {
            Button btn = DeepSeaThemeFactory.CreatePixelButton($"Nav_{label}", parent, _uiCatalog, label, "slate", 16, onClick, _audio);
            Place(btn.GetComponent<RectTransform>(), pos, new Vector2(166f, 44f));

            badge = DeepSeaThemeFactory.CreateLabel("Badge", btn.transform, _uiCatalog, "!", 13, DeepSeaThemeFactory.ColAccentGold, TextAlignmentOptions.Right, true, false);
            DeepSeaThemeFactory.ApplyCrispOutline(badge);
            Place(badge.rectTransform, new Vector2(46f, 10f), new Vector2(64f, 20f));
            badge.gameObject.SetActive(false);
            return btn;
        }

        // ---- 1) ORDER STATION (Dual-Camera Seamless v9) ----
        private void BuildOrderStationUi(Transform parent)
        {
            _orderStationRoot = DeepSeaThemeFactory.CreateUiObject("OrderStation", parent);
            Stretch(_orderStationRoot.GetComponent<RectTransform>(), 0f, 0f);

            // Layer 1: Seamless First-Person Behind-Counter Dining Hall Background
            Image bg = DeepSeaThemeFactory.CreateUiObject("OrderBg", _orderStationRoot.transform).AddComponent<Image>();
            bg.sprite = _uiCatalog != null && _uiCatalog.shopStationOrder != null ? _uiCatalog.shopStationOrder : (_uiCatalog != null ? _uiCatalog.shopBg : null);
            bg.raycastTarget = false;
            Stretch(bg.rectTransform, 0f, 0f);

            // Layer 2: Customers Outside Counter (cleanly behind opaque y=549 oak counter foreground!)
            _customerFocusRoot = DeepSeaThemeFactory.CreateUiObject("CustomerFocus", _orderStationRoot.transform);
            Stretch(_customerFocusRoot.GetComponent<RectTransform>(), 0f, 0f);

            // Back-to-front painter's order for 3-customer left perspective queue: slot 2 (door) -> slot 1 -> slot 0 (C-pos)
            for (int q = MaxOrderQueueSize - 1; q >= 0; q--)
            {
                Image qImg = DeepSeaThemeFactory.CreateUiObject($"QueueCust_{q}", _customerFocusRoot.transform).AddComponent<Image>();
                qImg.preserveAspect = true;
                qImg.raycastTarget = false;
                RectTransform qRt = qImg.rectTransform;
                Place(qRt, new Vector2(QueueSlotX[q], -60f), new Vector2(320f, 320f));
                qImg.gameObject.SetActive(false);

                _queueImgs[q] = qImg;
                _queueRts[q] = qRt;

                // Mini queue tag + patience bar above waiting #2 & #3
                if (q > 0)
                {
                    GameObject bRoot = DeepSeaThemeFactory.CreateUiObject($"QueueBadge_{q}", qImg.transform);
                    RectTransform brt = bRoot.GetComponent<RectTransform>();
                    brt.anchorMin = brt.anchorMax = new Vector2(0.5f, 1f);
                    brt.pivot = new Vector2(0.5f, 0f);
                    brt.sizeDelta = new Vector2(94f, 24f);
                    brt.anchoredPosition = new Vector2(0f, 4f);
                    bRoot.AddComponent<Image>().color = new Color(0.09f, 0.12f, 0.16f, 0.90f);

                    TMP_Text bTxt = DeepSeaThemeFactory.CreateLabel("QTxt", bRoot.transform, _uiCatalog, $"{q + 1}号排队", 12, DeepSeaThemeFactory.ColTextBone, TextAlignmentOptions.Center, true, false);
                    Place(bTxt.rectTransform, new Vector2(0f, 3f), new Vector2(88f, 16f));

                    GameObject pBg = DeepSeaThemeFactory.CreateUiObject("QPatBg", bRoot.transform);
                    Place(pBg.GetComponent<RectTransform>(), new Vector2(0f, -8f), new Vector2(84f, 4f));
                    pBg.AddComponent<Image>().color = new Color(0.06f, 0.08f, 0.11f, 1f);

                    GameObject pFill = DeepSeaThemeFactory.CreateUiObject("QPatFill", pBg.transform);
                    Image pfImg = pFill.AddComponent<Image>();
                    pfImg.color = new Color(0.28f, 0.86f, 0.62f, 1f);
                    RectTransform pfrt = pfImg.rectTransform;
                    pfrt.anchorMin = Vector2.zero;
                    pfrt.anchorMax = Vector2.one;
                    pfrt.offsetMin = Vector2.zero;
                    pfrt.offsetMax = Vector2.zero;

                    _queueBadgeRoots[q] = bRoot;
                    _queueBadgeTexts[q] = bTxt;
                    _queuePatFills[q] = pfrt;
                    _queuePatImgs[q] = pfImg;
                }
            }

            // Dedicated Serve-Result Customer Portrait (eating expression at C-pos)
            _custPortraitImg = DeepSeaThemeFactory.CreateUiObject("CustPortrait", _customerFocusRoot.transform).AddComponent<Image>();
            _custPortraitImg.preserveAspect = true;
            _custPortraitImg.raycastTarget = false;
            _custPortraitRt = _custPortraitImg.rectTransform;
            Place(_custPortraitRt, new Vector2(OrderCustomerCenterX, -60f), new Vector2(320f, 320f));
            _custPortraitImg.gameObject.SetActive(false);
            _customerFocusRoot.SetActive(false);

            // Layer 3: 100% Opaque Foreground Oak Counter + Relocated Right Brass Bell
            Image fgCounter = DeepSeaThemeFactory.CreateUiObject("OrderCounterFg", _orderStationRoot.transform).AddComponent<Image>();
            fgCounter.sprite = _uiCatalog != null ? _uiCatalog.shopStationOrderFg : null;
            fgCounter.raycastTarget = false;
            Stretch(fgCounter.rectTransform, 0f, 0f);

            // Layer 3.5: Wooden Serving Tray + Plated Dish on front oak counter during Serve Result
            _serveTrayRoot = DeepSeaThemeFactory.CreateUiObject("ServeTrayRoot", _orderStationRoot.transform);
            _serveTrayRt = _serveTrayRoot.GetComponent<RectTransform>();
            Place(_serveTrayRt, new Vector2(10f, -242f), new Vector2(240f, 130f));

            GameObject trayShadow = DeepSeaThemeFactory.CreateUiObject("TrayShadow", _serveTrayRoot.transform);
            Place(trayShadow.GetComponent<RectTransform>(), new Vector2(0f, -48f), new Vector2(214f, 22f));
            Image shImg = trayShadow.AddComponent<Image>();
            shImg.color = new Color(0.08f, 0.03f, 0.01f, 0.42f);
            shImg.raycastTarget = false;

            _serveTrayImg = DeepSeaThemeFactory.CreateUiObject("TrayImg", _serveTrayRoot.transform).AddComponent<Image>();
            _serveTrayImg.sprite = _uiCatalog != null ? _uiCatalog.GetPapaLayerSprite("serve_tray") : null;
            _serveTrayImg.preserveAspect = true;
            _serveTrayImg.raycastTarget = false;
            Place(_serveTrayImg.rectTransform, Vector2.zero, new Vector2(228f, 116f));

            GameObject serveDishGo = DeepSeaThemeFactory.CreateUiObject("ServeDishRoot", _serveTrayRoot.transform);
            _serveDishRoot = serveDishGo.GetComponent<RectTransform>();
            Place(_serveDishRoot, new Vector2(0f, 10f), new Vector2(220f, 180f));
            _serveTrayRoot.SetActive(false);

            // Layer 3.6: Cream Speech Bubble with Speaker Nameplate above Customer during Serve Result
            _serveBubbleRoot = DeepSeaThemeFactory.CreateUiObject("ServeBubbleRoot", _orderStationRoot.transform);
            Place(_serveBubbleRoot.GetComponent<RectTransform>(), new Vector2(-62f, 174f), new Vector2(390f, 66f));
            _serveBubbleRoot.AddComponent<Image>().color = new Color(0.42f, 0.27f, 0.13f, 1f);

            GameObject bubTail = DeepSeaThemeFactory.CreateUiObject("BubTail", _serveBubbleRoot.transform);
            RectTransform btRt = bubTail.GetComponent<RectTransform>();
            Place(btRt, new Vector2(68f, -31f), new Vector2(18f, 18f));
            btRt.localRotation = Quaternion.Euler(0f, 0f, 45f);
            bubTail.AddComponent<Image>().color = new Color(0.42f, 0.27f, 0.13f, 1f);

            GameObject bubInner = DeepSeaThemeFactory.CreateUiObject("BubInner", _serveBubbleRoot.transform);
            Stretch(bubInner.GetComponent<RectTransform>(), 3f, 3f);
            bubInner.AddComponent<Image>().color = new Color(0.98f, 0.94f, 0.85f, 0.98f);

            GameObject bubTailIn = DeepSeaThemeFactory.CreateUiObject("BubTailIn", _serveBubbleRoot.transform);
            RectTransform btiRt = bubTailIn.GetComponent<RectTransform>();
            Place(btiRt, new Vector2(68f, -27f), new Vector2(14f, 14f));
            btiRt.localRotation = Quaternion.Euler(0f, 0f, 45f);
            bubTailIn.AddComponent<Image>().color = new Color(0.98f, 0.94f, 0.85f, 0.98f);

            GameObject namePlate = DeepSeaThemeFactory.CreateUiObject("SpeakerPlate", _serveBubbleRoot.transform);
            Place(namePlate.GetComponent<RectTransform>(), new Vector2(-106f, 32f), new Vector2(152f, 26f));
            namePlate.AddComponent<Image>().color = new Color(0.85f, 0.68f, 0.38f, 1f);
            GameObject namePlateIn = DeepSeaThemeFactory.CreateUiObject("SpeakerPlateIn", namePlate.transform);
            Stretch(namePlateIn.GetComponent<RectTransform>(), 2f, 2f);
            namePlateIn.AddComponent<Image>().color = new Color(0.31f, 0.18f, 0.09f, 1f);
            _serveBubbleNameText = DeepSeaThemeFactory.CreateLabel("SpeakerName", namePlateIn.transform, _uiCatalog, string.Empty, 13, DeepSeaThemeFactory.ColAccentGold, TextAlignmentOptions.Center, true, false);
            Stretch(_serveBubbleNameText.rectTransform, 4f, 0f);

            _serveBubbleLineText = DeepSeaThemeFactory.CreateLabel("BubbleLine", bubInner.transform, _uiCatalog, string.Empty, 16, new Color(0.22f, 0.13f, 0.07f, 1f), TextAlignmentOptions.Center, true, true);
            Stretch(_serveBubbleLineText.rectTransform, 16f, 6f);
            _serveBubbleRoot.SetActive(false);

            // Layer 4: Collapsible Left 1/3 Brass-Framed Manager View (Default Collapsed!)
            _managerExpandBtn = DeepSeaThemeFactory.CreatePixelButton("ExpandManagerBtn", _orderStationRoot.transform, _uiCatalog, "店长视角", "amber", 15, () => SetManagerViewExpanded(true), _audio);
            Place(_managerExpandBtn.GetComponent<RectTransform>(), new Vector2(-548f, 266f), new Vector2(132f, 40f));

            GameObject mgrOuter = DeepSeaThemeFactory.CreateUiObject("ManagerFrameOuter", _orderStationRoot.transform);
            _managerWindowRoot = mgrOuter;
            Place(mgrOuter.GetComponent<RectTransform>(), new Vector2(-442f, 54f), new Vector2(358f, 474f));
            mgrOuter.AddComponent<Image>().color = new Color(0.23f, 0.14f, 0.08f, 1f);

            GameObject mgrBrass = DeepSeaThemeFactory.CreateUiObject("ManagerFrameBrass", mgrOuter.transform);
            Stretch(mgrBrass.GetComponent<RectTransform>(), 4f, 4f);
            mgrBrass.AddComponent<Image>().color = new Color(0.83f, 0.66f, 0.36f, 1f);

            GameObject mgrViewport = DeepSeaThemeFactory.CreateUiObject("ManagerViewport", mgrBrass.transform);
            Stretch(mgrViewport.GetComponent<RectTransform>(), 3f, 3f);
            mgrViewport.AddComponent<RectMask2D>();

            Image mgrBg = DeepSeaThemeFactory.CreateUiObject("MgrBg", mgrViewport.transform).AddComponent<Image>();
            mgrBg.sprite = _uiCatalog != null ? _uiCatalog.shopStationManagerBg : null;
            mgrBg.raycastTarget = false;
            Stretch(mgrBg.rectTransform, 0f, 0f);

            _crewImage = DeepSeaThemeFactory.CreateUiObject("CrewHero", mgrViewport.transform).AddComponent<Image>();
            _crewImage.preserveAspect = true;
            _crewImage.raycastTarget = false;
            _crewImage.color = new Color(1.0f, 0.97f, 0.92f, 1f);
            _crewRt = _crewImage.rectTransform;
            _crewBasePos = new Vector2(48f, -66f);
            Place(_crewRt, _crewBasePos, new Vector2(272f, 272f));

            Image mgrFg = DeepSeaThemeFactory.CreateUiObject("MgrFg", mgrViewport.transform).AddComponent<Image>();
            mgrFg.sprite = _uiCatalog != null ? _uiCatalog.shopStationManagerFg : null;
            mgrFg.raycastTarget = false;
            Stretch(mgrFg.rectTransform, 0f, 0f);

            Button mgrHideBtn = DeepSeaThemeFactory.CreatePixelButton("CollapseManagerBtn", mgrViewport.transform, _uiCatalog, "收起", "crimson", 13, () => SetManagerViewExpanded(false), _audio);
            Place(mgrHideBtn.GetComponent<RectTransform>(), new Vector2(124f, 206f), new Vector2(78f, 32f));

            SetManagerViewExpanded(false, silent: true);

            // Cozy wooden nameplate strip on foreground oak tabletop
            Image stripBg = DeepSeaThemeFactory.CreateSlicedPanel("IdleHintStrip", _orderStationRoot.transform, _uiCatalog != null ? _uiCatalog.shopBeamWood : null, Color.white, true);
            _idleHintStrip = stripBg.gameObject;
            Place(stripBg.rectTransform, new Vector2(-40f, -242f), new Vector2(780f, 56f));

            _idleHintText = DeepSeaThemeFactory.CreateLabel("IdleHintTxt", _idleHintStrip.transform, _uiCatalog, string.Empty, 17, DeepSeaThemeFactory.ColAccentGold, TextAlignmentOptions.Center, true, false);
            DeepSeaThemeFactory.ApplyCrispOutline(_idleHintText);
            Place(_idleHintText.rectTransform, new Vector2(-65f, 0f), new Vector2(600f, 38f));

            _idleGoRunBtn = DeepSeaThemeFactory.CreatePixelButton("IdleGoRunBtn", _idleHintStrip.transform, _uiCatalog, "出发收集!", "jade", 15, () =>
            {
                OnStartRunRequested?.Invoke();
            }, _audio);
            Place(_idleGoRunBtn.GetComponent<RectTransform>(), new Vector2(304f, 0f), new Vector2(130f, 40f));
            _idleGoRunBtn.gameObject.SetActive(false);

            // Right-Side Cream Paper Order Ticket (Papa's Burgeria classic style)
            _orderTicketCard = DeepSeaThemeFactory.CreateUiObject("OrderTicketCard", _orderStationRoot.transform);
            Place(_orderTicketCard.GetComponent<RectTransform>(), new Vector2(455f, 84f), new Vector2(322f, 294f));
            _orderTicketCard.AddComponent<Image>().color = new Color(0.44f, 0.29f, 0.16f, 1f);

            GameObject paper = DeepSeaThemeFactory.CreateUiObject("PaperInner", _orderTicketCard.transform);
            Stretch(paper.GetComponent<RectTransform>(), 4f, 4f);
            paper.AddComponent<Image>().color = new Color(0.97f, 0.93f, 0.83f, 0.97f);

            GameObject headBand = DeepSeaThemeFactory.CreateUiObject("HeadBand", paper.transform);
            Place(headBand.GetComponent<RectTransform>(), new Vector2(0f, 118f), new Vector2(292f, 36f));
            headBand.AddComponent<Image>().color = new Color(0.25f, 0.17f, 0.11f, 1f);

            _custNameText = DeepSeaThemeFactory.CreateLabel("CustName", headBand.transform, _uiCatalog, string.Empty, 19, DeepSeaThemeFactory.ColAccentGold, TextAlignmentOptions.Center, true, false);
            Stretch(_custNameText.rectTransform, 8f, 2f);

            _custLineText = DeepSeaThemeFactory.CreateLabel("CustLine", paper.transform, _uiCatalog, string.Empty, 15, new Color(0.28f, 0.19f, 0.12f, 1f), TextAlignmentOptions.Left, false, true);
            Place(_custLineText.rectTransform, new Vector2(0f, 66f), new Vector2(286f, 54f));

            GameObject dishRow = DeepSeaThemeFactory.CreateUiObject("DishRow", paper.transform);
            Place(dishRow.GetComponent<RectTransform>(), new Vector2(0f, -12f), new Vector2(290f, 82f));
            dishRow.AddComponent<Image>().color = new Color(0.90f, 0.84f, 0.71f, 1f);

            _custDishPreviewImg = DeepSeaThemeFactory.CreateUiObject("DishIc", dishRow.transform).AddComponent<Image>();
            _custDishPreviewImg.preserveAspect = true;
            Place(_custDishPreviewImg.rectTransform, new Vector2(-102f, 0f), new Vector2(66f, 66f));

            _custDishNameText = DeepSeaThemeFactory.CreateLabel("DishName", dishRow.transform, _uiCatalog, string.Empty, 18, new Color(0.18f, 0.11f, 0.07f, 1f), TextAlignmentOptions.Left, true, false);
            Place(_custDishNameText.rectTransform, new Vector2(36f, 16f), new Vector2(196f, 28f));

            _custCostHintText = DeepSeaThemeFactory.CreateLabel("CostHint", dishRow.transform, _uiCatalog, string.Empty, 13, new Color(0.42f, 0.29f, 0.18f, 1f), TextAlignmentOptions.Left, false, false);
            Place(_custCostHintText.rectTransform, new Vector2(36f, -16f), new Vector2(196f, 26f));

            _takeOrderBtn = DeepSeaThemeFactory.CreatePixelButton("TakeOrderBtn", paper.transform, _uiCatalog, "接单制作！(Space)", "jade", 17, AcceptPendingOrder, _audio, playConfirm: false);
            Place(_takeOrderBtn.GetComponent<RectTransform>(), new Vector2(0f, -100f), new Vector2(246f, 48f));
            _orderTicketCard.SetActive(false);

            // Warm Wood Papa-Style 3-Bar Score Card
            _serveScoreCard = DeepSeaThemeFactory.CreateUiObject("ServeScoreCard", _orderStationRoot.transform);
            Place(_serveScoreCard.GetComponent<RectTransform>(), new Vector2(435f, 65f), new Vector2(376f, 308f));
            _serveScoreCard.AddComponent<Image>().color = new Color(0.74f, 0.57f, 0.31f, 1f);

            GameObject scOuter = DeepSeaThemeFactory.CreateUiObject("ScoreOuter", _serveScoreCard.transform);
            Stretch(scOuter.GetComponent<RectTransform>(), 3f, 3f);
            scOuter.AddComponent<Image>().color = new Color(0.17f, 0.11f, 0.06f, 0.98f);

            GameObject scInner = DeepSeaThemeFactory.CreateUiObject("ScoreInner", scOuter.transform);
            Stretch(scInner.GetComponent<RectTransform>(), 4f, 4f);
            scInner.AddComponent<Image>().color = new Color(0.13f, 0.08f, 0.05f, 0.96f);

            _serveScoreTitle = DeepSeaThemeFactory.CreateLabel("ScoreTitle", scInner.transform, _uiCatalog, string.Empty, 19, DeepSeaThemeFactory.ColAccentGold, TextAlignmentOptions.Center, true, false);
            DeepSeaThemeFactory.ApplyCrispOutline(_serveScoreTitle);
            Place(_serveScoreTitle.rectTransform, new Vector2(0f, 118f), new Vector2(342f, 34f));

            GameObject scDiv = DeepSeaThemeFactory.CreateUiObject("ScoreDiv", scInner.transform);
            Place(scDiv.GetComponent<RectTransform>(), new Vector2(0f, 94f), new Vector2(326f, 2f));
            scDiv.AddComponent<Image>().color = new Color(0.55f, 0.40f, 0.21f, 0.85f);

            string[] metricLabels = { "等待评分", "火候金脆", "叠层精度" };
            Color[] metricColors =
            {
                new Color(0.28f, 0.86f, 0.62f, 1f),
                new Color(0.98f, 0.78f, 0.24f, 1f),
                new Color(0.30f, 0.78f, 0.96f, 1f)
            };
            for (int m = 0; m < 3; m++)
            {
                float rowY = 64f - m * 38f;
                TMP_Text mLbl = DeepSeaThemeFactory.CreateLabel($"MLbl_{m}", scInner.transform, _uiCatalog, metricLabels[m], 15, DeepSeaThemeFactory.ColTextBone, TextAlignmentOptions.MidlineLeft, true, false);
                Place(mLbl.rectTransform, new Vector2(-120f, rowY), new Vector2(86f, 26f));

                GameObject mBg = DeepSeaThemeFactory.CreateUiObject($"MBarBg_{m}", scInner.transform);
                Place(mBg.GetComponent<RectTransform>(), new Vector2(18f, rowY), new Vector2(184f, 16f));
                mBg.AddComponent<Image>().color = new Color(0.07f, 0.05f, 0.03f, 1f);

                GameObject mFill = DeepSeaThemeFactory.CreateUiObject($"MBarFill_{m}", mBg.transform);
                Image mfImg = mFill.AddComponent<Image>();
                mfImg.color = metricColors[m];
                RectTransform mfrt = mfImg.rectTransform;
                mfrt.anchorMin = Vector2.zero;
                mfrt.anchorMax = Vector2.one;
                mfrt.offsetMin = new Vector2(2f, 2f);
                mfrt.offsetMax = new Vector2(-2f, -2f);
                _serveMetricFills[m] = mfrt;

                TMP_Text mPct = DeepSeaThemeFactory.CreateLabel($"MPct_{m}", scInner.transform, _uiCatalog, "100%", 15, metricColors[m], TextAlignmentOptions.MidlineRight, true, false);
                Place(mPct.rectTransform, new Vector2(140f, rowY), new Vector2(54f, 26f));
                _serveMetricPctTexts[m] = mPct;
            }

            GameObject earnBox = DeepSeaThemeFactory.CreateUiObject("EarnBox", scInner.transform);
            Place(earnBox.GetComponent<RectTransform>(), new Vector2(0f, -52f), new Vector2(328f, 36f));
            earnBox.AddComponent<Image>().color = new Color(0.23f, 0.15f, 0.08f, 1f);
            _serveEarnText = DeepSeaThemeFactory.CreateLabel("EarnTxt", earnBox.transform, _uiCatalog, string.Empty, 15, DeepSeaThemeFactory.ColAccentGold, TextAlignmentOptions.Center, true, false);
            Stretch(_serveEarnText.rectTransform, 8f, 2f);

            _serveNextBtn = DeepSeaThemeFactory.CreatePixelButton("ServeNextBtn", scInner.transform, _uiCatalog, "继续营业 (Space)", "amber", 16, DismissServeResultAndAdvance, _audio);
            Place(_serveNextBtn.GetComponent<RectTransform>(), new Vector2(0f, -108f), new Vector2(228f, 46f));
            _serveScoreCard.SetActive(false);
        }

        // ---- 2) PREP STATION (Single Centered Item + In-Place Morph + 4 FX) ----
        private void BuildPrepStationUi(Transform parent)
        {
            _prepStationRoot = DeepSeaThemeFactory.CreateUiObject("PrepStation", parent);
            Stretch(_prepStationRoot.GetComponent<RectTransform>(), 0f, 0f);

            Image bg = DeepSeaThemeFactory.CreateUiObject("PrepBg", _prepStationRoot.transform).AddComponent<Image>();
            bg.sprite = _uiCatalog != null ? _uiCatalog.shopStationBuild : null;
            bg.raycastTarget = false;
            Stretch(bg.rectTransform, 0f, 0f);

            Image hdrBg = DeepSeaThemeFactory.CreateSlicedPanel("PrepHdr", _prepStationRoot.transform, _uiCatalog != null ? _uiCatalog.shopBeamWood : null, Color.white, false);
            GameObject hdr = hdrBg.gameObject;
            Place(hdrBg.rectTransform, new Vector2(-40f, 240f), new Vector2(750f, 82f));

            _prepHeaderText = DeepSeaThemeFactory.CreateLabel("PrepH1", hdr.transform, _uiCatalog, string.Empty, 21, DeepSeaThemeFactory.ColAccentGold, TextAlignmentOptions.Center, true, false);
            DeepSeaThemeFactory.ApplyCrispOutline(_prepHeaderText);
            Place(_prepHeaderText.rectTransform, new Vector2(0f, 16f), new Vector2(710f, 32f));

            _prepSubText = DeepSeaThemeFactory.CreateLabel("PrepSub", hdr.transform, _uiCatalog, string.Empty, 16, DeepSeaThemeFactory.ColTitleJade, TextAlignmentOptions.Center, true, false);
            Place(_prepSubText.rectTransform, new Vector2(0f, -18f), new Vector2(710f, 26f));

            _prepSkipBtn = DeepSeaThemeFactory.CreatePixelButton("PrepSkipBtn", _prepStationRoot.transform, _uiCatalog, "一键快切跳过 >>", "slate", 15, OnPrepSkip, _audio);
            Place(_prepSkipBtn.GetComponent<RectTransform>(), new Vector2(495f, 240f), new Vector2(174f, 44f));

            // Clickable cutting board area
            GameObject tapArea = DeepSeaThemeFactory.CreateUiObject("PrepTapArea", _prepStationRoot.transform);
            Place(tapArea.GetComponent<RectTransform>(), BuildBoardAnchor + new Vector2(0f, 38f), new Vector2(660f, 270f));
            Image tapBg = tapArea.AddComponent<Image>();
            tapBg.color = new Color(1f, 1f, 1f, 0.001f);
            _prepTapAreaBtn = tapArea.AddComponent<Button>();
            _prepTapAreaBtn.targetGraphic = tapBg;
            _prepTapAreaBtn.onClick.AddListener(OnPrepTap);

            // Single Centered Item (210x210 raw -> transforms in-place to 210x210 prepped!)
            _prepCenterImg = DeepSeaThemeFactory.CreateUiObject("PrepCenterItem", _prepStationRoot.transform).AddComponent<Image>();
            _prepCenterImg.preserveAspect = true;
            _prepCenterImg.raycastTarget = false;
            _prepCenterRt = _prepCenterImg.rectTransform;
            Place(_prepCenterRt, BuildBoardAnchor + new Vector2(0f, 40f), new Vector2(210f, 210f));

            // FX particle overlay layer right over cutting board
            _prepFxRoot = DeepSeaThemeFactory.CreateFullRect("PrepFxRoot", _prepStationRoot.transform);

            GameObject barBg = DeepSeaThemeFactory.CreateUiObject("PrepBarBg", _prepStationRoot.transform);
            Place(barBg.GetComponent<RectTransform>(), BuildBoardAnchor + new Vector2(0f, -92f), new Vector2(420f, 18f));
            barBg.AddComponent<Image>().color = new Color(0.08f, 0.11f, 0.16f, 0.94f);

            GameObject barFill = DeepSeaThemeFactory.CreateUiObject("PrepBarFill", barBg.transform);
            Image bfImg = barFill.AddComponent<Image>();
            bfImg.color = DeepSeaThemeFactory.ColTitleJade;
            _prepBarFill = bfImg.rectTransform;
            _prepBarFill.anchorMin = Vector2.zero;
            _prepBarFill.anchorMax = new Vector2(0f, 1f);
            _prepBarFill.offsetMin = Vector2.zero;
            _prepBarFill.offsetMax = Vector2.zero;

            _prepVerbText = DeepSeaThemeFactory.CreateLabel("PrepVerb", _prepStationRoot.transform, _uiCatalog, string.Empty, 22, DeepSeaThemeFactory.ColTextBright, TextAlignmentOptions.Center, true, false);
            DeepSeaThemeFactory.ApplyCrispOutline(_prepVerbText);
            Place(_prepVerbText.rectTransform, BuildBoardAnchor + new Vector2(0f, -124f), new Vector2(560f, 34f));

            _prepStationRoot.SetActive(false);
        }

        // ---- 3) FRY STATION ----
        private void BuildFryStationUi(Transform parent)
        {
            _fryStationRoot = DeepSeaThemeFactory.CreateUiObject("FryStation", parent);
            Stretch(_fryStationRoot.GetComponent<RectTransform>(), 0f, 0f);

            Image bg = DeepSeaThemeFactory.CreateUiObject("FryBg", _fryStationRoot.transform).AddComponent<Image>();
            bg.sprite = _uiCatalog != null ? _uiCatalog.shopStationFry : null;
            bg.raycastTarget = false;
            Stretch(bg.rectTransform, 0f, 0f);

            Vector2[] centers = { FryLeftCenter, FryRightCenter };
            for (int i = 0; i < 2; i++)
            {
                int bayIdx = i;
                GameObject bayGo = DeepSeaThemeFactory.CreateUiObject($"FryBay_{i}", _fryStationRoot.transform);
                Place(bayGo.GetComponent<RectTransform>(), centers[i], new Vector2(360f, 220f));
                Image hitImg = bayGo.AddComponent<Image>();
                hitImg.color = new Color(1f, 1f, 1f, 0.001f);
                Button bayBtn = bayGo.AddComponent<Button>();
                bayBtn.targetGraphic = hitImg;
                bayBtn.onClick.AddListener(() => OnFryBayClicked(bayIdx));
                _fryBayBtns[i] = bayBtn;

                Image food = DeepSeaThemeFactory.CreateUiObject("Food", bayGo.transform).AddComponent<Image>();
                food.preserveAspect = true;
                food.raycastTarget = false;
                Place(food.rectTransform, Vector2.zero, new Vector2(210f, 165f));
                _fryFoodImgs[i] = food;
                _fryFoodRts[i] = food.rectTransform;

                GameObject barRoot = DeepSeaThemeFactory.CreateUiObject("Gauge", bayGo.transform);
                Place(barRoot.GetComponent<RectTransform>(), new Vector2(0f, -94f), new Vector2(310f, 22f));
                barRoot.AddComponent<Image>().color = new Color(0.06f, 0.08f, 0.12f, 0.94f);

                GameObject fill = DeepSeaThemeFactory.CreateUiObject("Fill", barRoot.transform);
                Image fImg = fill.AddComponent<Image>();
                RectTransform fRt = fImg.rectTransform;
                fRt.anchorMin = Vector2.zero;
                fRt.anchorMax = new Vector2(0f, 1f);
                fRt.offsetMin = Vector2.zero;
                fRt.offsetMax = Vector2.zero;

                GameObject zoneOv = DeepSeaThemeFactory.CreateUiObject("GoldZone", barRoot.transform);
                Image zImg = zoneOv.AddComponent<Image>();
                zImg.color = new Color(1f, 0.85f, 0.25f, 0.42f);
                RectTransform zRt = zImg.rectTransform;
                zRt.anchorMin = new Vector2(0.65f, 0f);
                zRt.anchorMax = new Vector2(0.85f, 1f);
                zRt.offsetMin = Vector2.zero;
                zRt.offsetMax = Vector2.zero;

                GameObject needle = DeepSeaThemeFactory.CreateUiObject("Needle", barRoot.transform);
                Image nImg = needle.AddComponent<Image>();
                nImg.color = Color.white;
                RectTransform nRt = nImg.rectTransform;
                nRt.anchorMin = new Vector2(0f, 0f);
                nRt.anchorMax = new Vector2(0f, 1f);
                nRt.sizeDelta = new Vector2(4f, 6f);

                TMP_Text hint = DeepSeaThemeFactory.CreateLabel("Hint", bayGo.transform, _uiCatalog, string.Empty, 17, DeepSeaThemeFactory.ColTextBright, TextAlignmentOptions.Center, true, false);
                DeepSeaThemeFactory.ApplyCrispOutline(hint);
                Place(hint.rectTransform, new Vector2(0f, 92f), new Vector2(340f, 30f));

                _fryBarRoots[i] = barRoot;
                _fryFillRts[i] = fRt;
                _fryFillImgs[i] = fImg;
                _fryZoneOverlays[i] = zRt;
                _fryNeedleRts[i] = nRt;
                _fryBayHintTexts[i] = hint;
            }

            Image lkBg = DeepSeaThemeFactory.CreateSlicedPanel("RightLock", _fryStationRoot.transform, _uiCatalog != null ? _uiCatalog.shopBeamWood : null, Color.white, false);
            _fryRightLockOverlay = lkBg.gameObject;
            Place(lkBg.rectTransform, FryRightCenter, new Vector2(290f, 72f));
            TMP_Text lkTxt = DeepSeaThemeFactory.CreateLabel("LkTxt", _fryRightLockOverlay.transform, _uiCatalog, "升级炸锅 Lv.1 解锁右炉", 16, DeepSeaThemeFactory.ColAccentGold, TextAlignmentOptions.Center, true, false);
            DeepSeaThemeFactory.ApplyCrispOutline(lkTxt);
            Stretch(lkTxt.rectTransform, 14f, 10f);

            _fryPromptText = DeepSeaThemeFactory.CreateLabel("FryPrompt", _fryStationRoot.transform, _uiCatalog, string.Empty, 18, DeepSeaThemeFactory.ColAccentGold, TextAlignmentOptions.Center, true, false);
            DeepSeaThemeFactory.ApplyCrispOutline(_fryPromptText);
            Place(_fryPromptText.rectTransform, new Vector2(0f, 180f), new Vector2(820f, 34f));

            _fryQuickDropBtn = DeepSeaThemeFactory.CreatePixelButton("QuickDropBtn", _fryStationRoot.transform, _uiCatalog, "下锅煎炸", "jade", 17, () =>
            {
                OrderTicket t = GetSelectedTicket();
                if (t == null || t.Phase != TicketPhase.NeedsFry) t = FindFirstTicketInPhase(TicketPhase.NeedsFry);
                TryDropTicketIntoFreeFryBay(t);
            }, _audio, playConfirm: false);
            Place(_fryQuickDropBtn.GetComponent<RectTransform>(), new Vector2(0f, 126f), new Vector2(320f, 48f));

            _fryStationRoot.SetActive(false);
        }

        // ---- 4) BUILD STATION ----
        private void BuildBuildStationUi(Transform parent)
        {
            _buildStationRoot = DeepSeaThemeFactory.CreateUiObject("BuildStation", parent);
            Stretch(_buildStationRoot.GetComponent<RectTransform>(), 0f, 0f);

            Image bg = DeepSeaThemeFactory.CreateUiObject("BuildBg", _buildStationRoot.transform).AddComponent<Image>();
            bg.sprite = _uiCatalog != null ? _uiCatalog.shopStationBuild : null;
            bg.raycastTarget = false;
            Stretch(bg.rectTransform, 0f, 0f);

            Image guide = DeepSeaThemeFactory.CreateUiObject("GuideLine", _buildStationRoot.transform).AddComponent<Image>();
            guide.color = new Color(1f, 0.90f, 0.48f, 0.28f);
            guide.raycastTarget = false;
            _buildGuideLineRt = guide.rectTransform;
            Place(_buildGuideLineRt, BuildBoardAnchor + new Vector2(0f, 110f), new Vector2(4f, 240f));

            GameObject dropArea = DeepSeaThemeFactory.CreateUiObject("DropArea", _buildStationRoot.transform);
            Place(dropArea.GetComponent<RectTransform>(), new Vector2(0f, -40f), new Vector2(760f, 440f));
            Image daImg = dropArea.AddComponent<Image>();
            daImg.color = new Color(1f, 1f, 1f, 0.001f);
            _buildDropAreaBtn = dropArea.AddComponent<Button>();
            _buildDropAreaBtn.targetGraphic = daImg;
            _buildDropAreaBtn.onClick.AddListener(OnBuildSpaceAction);

            _buildStackRoot = DeepSeaThemeFactory.CreateFullRect("BuildStackRoot", _buildStationRoot.transform);

            _buildSwayImg = DeepSeaThemeFactory.CreateUiObject("SwayLayer", _buildStationRoot.transform).AddComponent<Image>();
            _buildSwayImg.preserveAspect = true;
            _buildSwayImg.raycastTarget = false;
            _buildSwayRt = _buildSwayImg.rectTransform;
            Place(_buildSwayRt, BuildBoardAnchor + new Vector2(0f, 252f), new Vector2(180f, 140f));

            _buildHeaderText = DeepSeaThemeFactory.CreateLabel("BuildHdr", _buildStationRoot.transform, _uiCatalog, string.Empty, 20, DeepSeaThemeFactory.ColAccentGold, TextAlignmentOptions.Center, true, false);
            DeepSeaThemeFactory.ApplyCrispOutline(_buildHeaderText);
            Place(_buildHeaderText.rectTransform, new Vector2(0f, 194f), new Vector2(780f, 32f));

            _buildBaseHintText = DeepSeaThemeFactory.CreateLabel("BaseHint", _buildStationRoot.transform, _uiCatalog, string.Empty, 14, DeepSeaThemeFactory.ColTextBone, TextAlignmentOptions.Center, true, false);
            DeepSeaThemeFactory.ApplyCrispOutline(_buildBaseHintText);
            Place(_buildBaseHintText.rectTransform, new Vector2(0f, 166f), new Vector2(720f, 24f));

            // Right-side warm wooden 9-slice recipe board (matches shopBeamWood theme cleanly!)
            Image cardBg = DeepSeaThemeFactory.CreateSlicedPanel("RecipeCard", _buildStationRoot.transform, _uiCatalog != null ? _uiCatalog.shopBeamWood : null, Color.white, false);
            GameObject card = cardBg.gameObject;
            Place(cardBg.rectTransform, new Vector2(475f, 32f), new Vector2(282f, 240f));

            _buildRecipeListText = DeepSeaThemeFactory.CreateLabel("RecipeList", card.transform, _uiCatalog, string.Empty, 15, DeepSeaThemeFactory.ColTextBone, TextAlignmentOptions.TopLeft, false, true);
            DeepSeaThemeFactory.ApplyCrispOutline(_buildRecipeListText);
            Stretch(_buildRecipeListText.rectTransform, 24f, 22f);

            _buildActionHintText = DeepSeaThemeFactory.CreateLabel("BuildHint", _buildStationRoot.transform, _uiCatalog, string.Empty, 18, DeepSeaThemeFactory.ColTextBright, TextAlignmentOptions.Center, true, false);
            DeepSeaThemeFactory.ApplyCrispOutline(_buildActionHintText);
            Place(_buildActionHintText.rectTransform, new Vector2(0f, -258f), new Vector2(820f, 30f));

            _buildServeBtn = DeepSeaThemeFactory.CreatePixelButton("BuildServeBtn", _buildStationRoot.transform, _uiCatalog, "出餐上菜！(Space)", "jade", 20, () => ServeTicket(GetSelectedTicket()), _audio);
            Place(_buildServeBtn.GetComponent<RectTransform>(), new Vector2(475f, -172f), new Vector2(246f, 56f));
            _buildServeBtn.gameObject.SetActive(false);

            _buildStationRoot.SetActive(false);
        }

        // ---- MODALS ----
        private void BuildUpgradeModal(Transform parent)
        {
            _upgradeModal = DeepSeaThemeFactory.CreateUiObject("UpgradeModal", parent);
            Stretch(_upgradeModal.GetComponent<RectTransform>(), 0f, 0f);
            DeepSeaThemeFactory.CreateDimOverlay("Scrim", _upgradeModal.transform, new Color(0f, 0f, 0f, 0.72f), true);

            Image boxImg = DeepSeaThemeFactory.CreateSlicedPanel("Box", _upgradeModal.transform, _uiCatalog != null ? _uiCatalog.panelFrame : null, Color.white, true);
            GameObject box = boxImg.gameObject;
            Place(boxImg.rectTransform, Vector2.zero, new Vector2(780f, 480f));

            TMP_Text title = DeepSeaThemeFactory.CreateLabel("Title", box.transform, _uiCatalog, "小店设备与装潢升级", 24, DeepSeaThemeFactory.ColAccentGold, TextAlignmentOptions.Center, true, false);
            DeepSeaThemeFactory.ApplyCrispOutline(title);
            Place(title.rectTransform, new Vector2(0f, 194f), new Vector2(520f, 38f));

            for (int i = 0; i < 3 && i < CoreCatalogs.ShopUpgrades.Count; i++)
            {
                ShopUpgradeDef u = CoreCatalogs.ShopUpgrades[i];
                string trackId = u.Id;
                Image rowImg = DeepSeaThemeFactory.CreateSlicedPanel($"Row_{u.Id}", box.transform, _uiCatalog != null ? _uiCatalog.slotSlate : null, Color.white, false);
                GameObject row = rowImg.gameObject;
                Place(rowImg.rectTransform, new Vector2(0f, 92f - i * 112f), new Vector2(710f, 98f));

                TMP_Text nm = DeepSeaThemeFactory.CreateLabel("Nm", row.transform, _uiCatalog, u.Name, 19, DeepSeaThemeFactory.ColTitleJade, TextAlignmentOptions.Left, true, false);
                Place(nm.rectTransform, new Vector2(-190f, 24f), new Vector2(280f, 28f));

                TMP_Text lv = DeepSeaThemeFactory.CreateLabel("Lv", row.transform, _uiCatalog, "Lv.0", 16, DeepSeaThemeFactory.ColAccentGold, TextAlignmentOptions.Left, true, false);
                Place(lv.rectTransform, new Vector2(20f, 24f), new Vector2(120f, 26f));

                TMP_Text desc = DeepSeaThemeFactory.CreateLabel("Desc", row.transform, _uiCatalog, string.Empty, 14, DeepSeaThemeFactory.ColTextBone, TextAlignmentOptions.Left, false, true);
                Place(desc.rectTransform, new Vector2(-90f, -18f), new Vector2(480f, 44f));

                Button buy = DeepSeaThemeFactory.CreatePixelButton("Buy", row.transform, _uiCatalog, "升级", "jade", 15, () =>
                {
                    if (_save != null && _save.UpgradeShopTrack(trackId))
                    {
                        _audio?.PlaySfx("shop_coin", -1.5f, 1.12f);
                        ShowToast($"升级成功：{u.Name}!");
                        RefreshAllUi();
                    }
                }, _audio);
                Place(buy.GetComponent<RectTransform>(), new Vector2(252f, 0f), new Vector2(158f, 46f));

                _upgLevelTexts[i] = lv;
                _upgDescTexts[i] = desc;
                _upgBuyBtns[i] = buy;
            }

            Button close = DeepSeaThemeFactory.CreatePixelButton("CloseUpg", box.transform, _uiCatalog, "关闭", "slate", 16, () => _upgradeModal.SetActive(false), _audio);
            Place(close.GetComponent<RectTransform>(), new Vector2(0f, -196f), new Vector2(150f, 42f));
            _upgradeModal.SetActive(false);
        }

        private void BuildMealBuffModal(Transform parent)
        {
            _mealBuffModal = DeepSeaThemeFactory.CreateUiObject("MealBuffModal", parent);
            Stretch(_mealBuffModal.GetComponent<RectTransform>(), 0f, 0f);
            DeepSeaThemeFactory.CreateDimOverlay("Scrim", _mealBuffModal.transform, new Color(0f, 0f, 0f, 0.72f), true);

            Image boxImg = DeepSeaThemeFactory.CreateSlicedPanel("Box", _mealBuffModal.transform, _uiCatalog != null ? _uiCatalog.panelFrame : null, Color.white, true);
            GameObject box = boxImg.gameObject;
            Place(boxImg.rectTransform, Vector2.zero, new Vector2(944f, 560f));

            TMP_Text title = DeepSeaThemeFactory.CreateLabel("Title", box.transform, _uiCatalog, "吃一顿再跑 · 装备下局深海 Buff", 24, DeepSeaThemeFactory.ColAccentGold, TextAlignmentOptions.Center, true, false);
            DeepSeaThemeFactory.ApplyCrispOutline(title);
            Place(title.rectTransform, new Vector2(0f, 236f), new Vector2(620f, 36f));

            for (int i = 0; i < 6 && i < CoreCatalogs.Dishes.Count; i++)
            {
                DishDef d = CoreCatalogs.Dishes[i];
                string did = d.Id;
                int col = i % 2;
                int row = i / 2;
                Image cardBg = DeepSeaThemeFactory.CreateSlicedPanel($"Meal_{did}", box.transform, _uiCatalog != null ? _uiCatalog.slotSlate : null, Color.white, false);
                GameObject card = cardBg.gameObject;
                Place(cardBg.rectTransform, new Vector2(col == 0 ? -218f : 218f, 118f - row * 124f), new Vector2(422f, 112f));
                _mealDishCardBgs[i] = cardBg;

                Image ic = DeepSeaThemeFactory.CreateUiObject("Ic", card.transform).AddComponent<Image>();
                ic.sprite = _uiCatalog != null ? _uiCatalog.GetDishSprite(did) : null;
                ic.preserveAspect = true;
                Place(ic.rectTransform, new Vector2(-164f, 0f), new Vector2(66f, 66f));

                TMP_Text meta = DeepSeaThemeFactory.CreateLabel("Meta", card.transform, _uiCatalog, string.Empty, 13, DeepSeaThemeFactory.ColTextBone, TextAlignmentOptions.Left, false, true);
                Place(meta.rectTransform, new Vector2(-12f, 0f), new Vector2(220f, 92f));

                Button eat = DeepSeaThemeFactory.CreatePixelButton("Eat", card.transform, _uiCatalog, "吃一份！", "aqua", 14, () => OnEatDishForBuff(did), _audio, playConfirm: false);
                Place(eat.GetComponent<RectTransform>(), new Vector2(148f, 0f), new Vector2(96f, 44f));

                _mealDishBtns[i] = eat;
                _mealDishMetaTexts[i] = meta;
            }

            Button goRun = DeepSeaThemeFactory.CreatePixelButton("GoRunBtn", box.transform, _uiCatalog, "立刻下海跑酷！", "jade", 18, () =>
            {
                OnStartRunRequested?.Invoke();
            }, _audio);
            Place(goRun.GetComponent<RectTransform>(), new Vector2(-105f, -228f), new Vector2(200f, 46f));

            Button close = DeepSeaThemeFactory.CreatePixelButton("CloseBuff", box.transform, _uiCatalog, "关闭", "slate", 16, () => _mealBuffModal.SetActive(false), _audio);
            Place(close.GetComponent<RectTransform>(), new Vector2(125f, -228f), new Vector2(150f, 46f));
            _mealBuffModal.SetActive(false);
        }

        private void BuildSummaryModal(Transform parent)
        {
            _summaryModal = DeepSeaThemeFactory.CreateUiObject("SummaryModal", parent);
            Stretch(_summaryModal.GetComponent<RectTransform>(), 0f, 0f);
            DeepSeaThemeFactory.CreateDimOverlay("Scrim", _summaryModal.transform, new Color(0f, 0f, 0f, 0.72f), true);

            Image boxImg = DeepSeaThemeFactory.CreateSlicedPanel("Box", _summaryModal.transform, _uiCatalog != null ? _uiCatalog.panelFrame : null, Color.white, true);
            GameObject box = boxImg.gameObject;
            Place(boxImg.rectTransform, Vector2.zero, new Vector2(560f, 380f));

            TMP_Text title = DeepSeaThemeFactory.CreateLabel("Title", box.transform, _uiCatalog, "★ 本轮营业打烊总结 ★", 25, DeepSeaThemeFactory.ColAccentGold, TextAlignmentOptions.Center, true, false);
            DeepSeaThemeFactory.ApplyCrispOutline(title);
            Place(title.rectTransform, new Vector2(0f, 138f), new Vector2(480f, 40f));

            _summaryBodyText = DeepSeaThemeFactory.CreateLabel("Body", box.transform, _uiCatalog, string.Empty, 17, DeepSeaThemeFactory.ColTextBone, TextAlignmentOptions.Center, false, true);
            Place(_summaryBodyText.rectTransform, new Vector2(0f, 12f), new Vector2(470f, 165f));

            Button again = DeepSeaThemeFactory.CreatePixelButton("AgainBtn", box.transform, _uiCatalog, "再来一轮营业！", "jade", 17, () =>
            {
                _summaryModal.SetActive(false);
                if (CanCraftAnyDish()) StartShiftWithPrep();
                else ShowToast("食材已用完，先去深海跑酷收集食材吧~");
            }, _audio);
            Place(again.GetComponent<RectTransform>(), new Vector2(-100f, -126f), new Vector2(190f, 48f));

            Button ok = DeepSeaThemeFactory.CreatePixelButton("OkBtn", box.transform, _uiCatalog, "返回大厅", "slate", 16, () => _summaryModal.SetActive(false), _audio);
            Place(ok.GetComponent<RectTransform>(), new Vector2(120f, -126f), new Vector2(150f, 48f));
            _summaryModal.SetActive(false);
        }

        private void SetManagerViewExpanded(bool expanded, bool silent = false)
        {
            _managerViewExpanded = expanded;
            if (_managerWindowRoot != null) _managerWindowRoot.SetActive(expanded);
            if (_managerExpandBtn != null) _managerExpandBtn.gameObject.SetActive(!expanded);
            if (!silent) _audio?.PlaySfx("ui_move", -3.0f, expanded ? 1.08f : 0.94f);
        }

        private static void Place(RectTransform rt, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
        }

        private static void Stretch(RectTransform rt, float hPad, float vPad)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(hPad, vPad);
            rt.offsetMax = new Vector2(-hPad, -vPad);
        }
    }
}
