using System;
using ChubbyWhale.Config;
using ChubbyWhale.Services;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ChubbyWhale.UI
{
    /// <summary>
    /// Title Main Menu matching Godot MainMenu.gd: full-screen cover art, top-right compact options
    /// (1 出海奔跑 / 2 鲸堡小店 / 3 换装 / 4 设置), and Mode Picker modal (Normal / Hard + active meal buff).
    /// </summary>
    public sealed class MainMenuView : MonoBehaviour
    {
        private static readonly (string title, string desc, int actionId)[] Options =
        {
            ("出海奔跑", "常规 / 困难 · 出航", 0),
            ("鲸堡小店", "做餐 · 赚贝壳 · Buff", -3),
            ("换装", "深海衣橱 · 皮肤", -2),
            ("设置", "音量 · 成就 · 重温", -1)
        };

        public event Action<GameMode> OnModeChosen;
        public event Action OnShopRequested;
        public event Action OnWardrobeRequested;
        public event Action OnSettingsRequested;

        private GameStateService _gameState;
        private SaveService _save;
        private AudioService _audio;
        private UiSpriteCatalogSO _uiCatalog;

        private Canvas _canvas;
        private CanvasGroup _rootGroup;
        private GameObject _uiColGo;
        private CanvasGroup _uiColGroup;
        private readonly TMP_Text[] _optionLabels = new TMP_Text[Options.Length];

        private GameObject _modePicker;
        private ShopView _pickerShop;
        private int _pickerOpenedFrame = -1;
        private readonly Image[] _modeCards = new Image[2];
        private readonly TMP_Text[] _modeTitles = new TMP_Text[2];
        private TMP_Text _modeBuffLabel;
        private int _selected;
        private int _modeSel;
        private bool _introBlocking;
        private bool _childModalOpen;
        private bool _fadingOut;
        private float _fadeTimer;
        private bool _revealingUi;
        private float _revealTimer;
        private float _revealDuration = 0.45f;

        public bool IsModePickerOpen => _modePicker != null && _modePicker.activeSelf;

        public void Initialize(
            GameStateService gameState,
            SaveService save,
            AudioService audio,
            UiSpriteCatalogSO uiCatalog)
        {
            _gameState = gameState;
            _save = save;
            _audio = audio;
            _uiCatalog = uiCatalog;

            BuildUi();
            RefreshOptions();
            if (_uiColGo != null) LayoutRebuilder.ForceRebuildLayoutImmediate(_uiColGo.GetComponent<RectTransform>());
        }

        public void SetIntroBlocking(bool blocking)
        {
            _introBlocking = blocking;
            _revealingUi = false;
            if (_uiColGo != null)
            {
                _uiColGo.SetActive(!blocking);
                if (_uiColGroup != null)
                {
                    _uiColGroup.alpha = blocking ? 0f : 1f;
                }
            }
        }

        public void RevealUi(float duration = 0.45f)
        {
            _introBlocking = false;
            if (_uiColGo == null) return;
            _uiColGo.SetActive(true);
            LayoutRebuilder.ForceRebuildLayoutImmediate(_uiColGo.GetComponent<RectTransform>());
            if (_uiColGroup == null) return;
            if (duration <= 0.001f)
            {
                _revealingUi = false;
                _uiColGroup.alpha = 1f;
                return;
            }
            _revealingUi = true;
            _revealTimer = 0f;
            _revealDuration = duration;
            _uiColGroup.alpha = 0f;
        }

        public void SetChildModalOpen(bool open)
        {
            _childModalOpen = open;
        }

        public void ShowMenu()
        {
            if (_canvas == null) BuildUi();
            ClearUiSelection();
            _fadingOut = false;
            _revealingUi = false;
            _rootGroup.alpha = 1f;
            if (_uiColGroup != null) _uiColGroup.alpha = 1f;
            _selected = 0;
            if (IsModePickerOpen) CloseModePicker();
            gameObject.SetActive(true);
            _canvas.enabled = true;
            RefreshOptions();
            if (_uiColGo != null) LayoutRebuilder.ForceRebuildLayoutImmediate(_uiColGo.GetComponent<RectTransform>());
        }

        public void BeginFadeOutForReady()
        {
            if (!gameObject.activeSelf) return;
            _fadingOut = true;
            _fadeTimer = 0f;
            if (IsModePickerOpen) CloseModePicker();
        }

        public void HideImmediate()
        {
            _fadingOut = false;
            _rootGroup.alpha = 1f;
            if (IsModePickerOpen) CloseModePicker();
            gameObject.SetActive(false);
        }

        private void Update()
        {
            if (_revealingUi && _uiColGroup != null)
            {
                _revealTimer += Time.unscaledDeltaTime;
                float ru = Mathf.Clamp01(_revealTimer / Mathf.Max(0.01f, _revealDuration));
                _uiColGroup.alpha = Mathf.Sin(ru * (Mathf.PI * 0.5f));
                if (ru >= 1f) _revealingUi = false;
            }

            if (_fadingOut)
            {
                _fadeTimer += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(_fadeTimer / 0.18f);
                _rootGroup.alpha = 1f - u;
                if (u >= 1f)
                {
                    HideImmediate();
                }
                return;
            }

            if (_gameState == null || !_gameState.IsMenu || _introBlocking || (_childModalOpen && _pickerShop == null))
            {
                return;
            }

            if (IsModePickerOpen)
            {
                if (_pickerOpenedFrame == Time.frameCount) return;
                if (Input.GetKeyDown(KeyCode.Escape))
                {
                    CloseModePicker();
                    _audio?.PlaySfx("ui_move", -2.0f);
                }
                else if (Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.W)
                    || Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.S))
                {
                    _modeSel = 1 - _modeSel;
                    RefreshModePicker();
                    _audio?.PlaySfx("ui_move", -2.0f);
                }
                else if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetKeyDown(KeyCode.Space))
                {
                    LaunchMode(_modeSel);
                }
                else if (Input.GetKeyDown(KeyCode.Alpha1) || Input.GetKeyDown(KeyCode.Keypad1))
                {
                    LaunchMode(0);
                }
                else if (Input.GetKeyDown(KeyCode.Alpha2) || Input.GetKeyDown(KeyCode.Keypad2))
                {
                    LaunchMode(1);
                }
                return;
            }

            if (Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.W))
            {
                _selected = (_selected - 1 + Options.Length) % Options.Length;
                RefreshOptions();
            if (_uiColGo != null) LayoutRebuilder.ForceRebuildLayoutImmediate(_uiColGo.GetComponent<RectTransform>());
                _audio?.PlaySfx("ui_move", -2.0f);
            }
            else if (Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.S))
            {
                _selected = (_selected + 1) % Options.Length;
                RefreshOptions();
            if (_uiColGo != null) LayoutRebuilder.ForceRebuildLayoutImmediate(_uiColGo.GetComponent<RectTransform>());
                _audio?.PlaySfx("ui_move", -2.0f);
            }
            else if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetKeyDown(KeyCode.Space))
            {
                ChooseOption(_selected);
            }
            else if (Input.GetKeyDown(KeyCode.Alpha1) || Input.GetKeyDown(KeyCode.Keypad1)) ChooseOption(0);
            else if (Input.GetKeyDown(KeyCode.Alpha2) || Input.GetKeyDown(KeyCode.Keypad2)) ChooseOption(1);
            else if (Input.GetKeyDown(KeyCode.Alpha3) || Input.GetKeyDown(KeyCode.Keypad3)) ChooseOption(2);
            else if (Input.GetKeyDown(KeyCode.Alpha4) || Input.GetKeyDown(KeyCode.Keypad4)) ChooseOption(3);
        }

        private static void ClearUiSelection()
        {
            if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject != null)
            {
                EventSystem.current.SetSelectedGameObject(null);
            }
        }

        private void ChooseOption(int idx)
        {
            if (IsModePickerOpen || _childModalOpen || _introBlocking || _fadingOut) return;
            if (idx < 0 || idx >= Options.Length) return;
            ClearUiSelection();
            _selected = idx;
            RefreshOptions();
            if (_uiColGo != null) LayoutRebuilder.ForceRebuildLayoutImmediate(_uiColGo.GetComponent<RectTransform>());

            int act = Options[idx].actionId;
            if (act == -3)
            {
                _audio?.PlaySfx("ui_confirm", -2.0f);
                OnShopRequested?.Invoke();
            }
            else if (act == -2)
            {
                _audio?.PlaySfx("ui_confirm", -2.0f);
                OnWardrobeRequested?.Invoke();
            }
            else if (act == -1)
            {
                _audio?.PlaySfx("ui_confirm", -2.0f);
                OnSettingsRequested?.Invoke();
            }
            else
            {
                OpenModePicker();
            }
        }

        public void OpenModePicker(ShopView shop = null)
        {
            if (IsModePickerOpen) return;
            _pickerOpenedFrame = Time.frameCount;
            _pickerShop = shop;
            if (shop != null)
            {
                shop.SetChoosingMode(true);
                // Keep the current station or meal panel underneath the shared picker.
                _modePicker.transform.SetParent(shop.transform, false);
            }
            ClearUiSelection();
            _modeSel = 0;
            _modePicker.SetActive(true);
            RefreshModePicker();
            var mpCard = _modePicker.transform.Find("Card") as RectTransform;
            if (mpCard != null) LayoutRebuilder.ForceRebuildLayoutImmediate(mpCard);
            _audio?.PlaySfx("ui_move", -2.0f);
        }

        private void CloseModePicker()
        {
            ClearUiSelection();
            _modePicker.SetActive(false);
            if (_pickerShop == null) return;
            _modePicker.transform.SetParent(transform, false);
            _pickerShop.SetChoosingMode(false);
            _pickerShop = null;
        }

        private void LaunchMode(int mi)
        {
            if (!IsModePickerOpen) return;
            CloseModePicker();
            GameMode target = mi == 0 ? GameMode.Normal : GameMode.Hard;
            _audio?.PlaySfx("ui_confirm", 0f);
            OnModeChosen?.Invoke(target);
        }

        private void RefreshOptions()
        {
            for (int i = 0; i < Options.Length; i++)
            {
                if (_optionLabels[i] == null) continue;
                bool on = i == _selected;
                _optionLabels[i].text = on ? $"▶  {Options[i].title}" : Options[i].title;
                _optionLabels[i].color = on ? DeepSeaThemeFactory.ColAccentGold : DeepSeaThemeFactory.ColTextBone;
            }
        }

        private void RefreshModePicker()
        {
            for (int i = 0; i < 2; i++)
            {
                bool on = i == _modeSel;
                if (_modeCards[i] != null && _uiCatalog != null)
                {
                    _modeCards[i].sprite = on ? _uiCatalog.slotSlateSelected : _uiCatalog.slotSlate;
                }
                if (_modeTitles[i] != null)
                {
                    _modeTitles[i].color = on ? DeepSeaThemeFactory.ColAccentGold : DeepSeaThemeFactory.ColTextBone;
                }
            }

            if (_modeBuffLabel != null && _save != null)
            {
                string buff = _save.Progress.activeMealBuff;
                _modeBuffLabel.text = string.IsNullOrEmpty(buff)
                    ? "提示：可在「鲸堡小店」吃下海味快餐获得出海 Buff"
                    : $"已享用出航Buff：{DescribeBuff(buff)}";
            }
        }

        private static string DescribeBuff(string dishOrBuffId)
        {
            for (int i = 0; i < CoreCatalogs.Dishes.Count; i++)
            {
                if (CoreCatalogs.Dishes[i].Id == dishOrBuffId || CoreCatalogs.Dishes[i].BuffId == dishOrBuffId)
                {
                    return $"{CoreCatalogs.Dishes[i].Name}（{CoreCatalogs.Dishes[i].BuffName}）";
                }
            }
            return dishOrBuffId;
        }

        private void BuildUi()
        {
            for (int i = transform.childCount - 1; i >= 0; i--) Destroy(transform.GetChild(i).gameObject);

            _canvas = DeepSeaThemeFactory.ConfigureScreenCanvas(gameObject, 200, addRaycaster: true);

            RectTransform rootRt = DeepSeaThemeFactory.CreateFullRect("MenuRoot", transform);
            _rootGroup = rootRt.gameObject.AddComponent<CanvasGroup>();

            // Background cover image with AspectRatioFitter EnvelopeParent (never squished on non-16:9 screens)
            RectTransform bgRt = DeepSeaThemeFactory.CreateFullRect("CoverBg", rootRt);
            var bgImg = bgRt.gameObject.AddComponent<Image>();
            bgImg.sprite = _uiCatalog != null ? _uiCatalog.titleScreenBg : null;
            bgImg.color = bgImg.sprite != null ? Color.white : new Color(0.03f, 0.08f, 0.14f, 1f);
            bgImg.preserveAspect = false;
            bgImg.raycastTarget = false;
            var arf = bgRt.gameObject.AddComponent<AspectRatioFitter>();
            arf.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            arf.aspectRatio = 16f / 9f;

            // Top-right compact column matching Godot MainMenu.gd
            _uiColGo = DeepSeaThemeFactory.CreateUiObject("TopRightMenu", rootRt);
            _uiColGroup = _uiColGo.AddComponent<CanvasGroup>();
            RectTransform colRt = _uiColGo.GetComponent<RectTransform>();
            colRt.anchorMin = new Vector2(1f, 1f);
            colRt.anchorMax = new Vector2(1f, 1f);
            colRt.pivot = new Vector2(1f, 1f);
            colRt.anchoredPosition = new Vector2(-24f, -16f);
            colRt.sizeDelta = new Vector2(246f, 0f);

            var colCsf = _uiColGo.AddComponent<ContentSizeFitter>();
            colCsf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            colCsf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var vlg = _uiColGo.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 12f;
            vlg.childAlignment = TextAnchor.UpperRight;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            TMP_Text gameTitle = DeepSeaThemeFactory.CreateLabel("GameTitle", _uiColGo.transform, _uiCatalog, "鲸鱼娘 · 跑酷", 30, DeepSeaThemeFactory.ColTitleJade, TextAlignmentOptions.Right, true);
            DeepSeaThemeFactory.ApplyCrispOutline(gameTitle);
            var gtLe = gameTitle.gameObject.AddComponent<LayoutElement>();
            gtLe.preferredHeight = 38f;

            GameObject spGo = DeepSeaThemeFactory.CreateUiObject("TitleSpacer", _uiColGo.transform);
            spGo.AddComponent<LayoutElement>().preferredHeight = 6f;

            for (int i = 0; i < Options.Length; i++)
            {
                int captured = i;
                GameObject grpGo = DeepSeaThemeFactory.CreateUiObject($"OptGroup_{i}", _uiColGo.transform);
                var grpImg = grpGo.AddComponent<Image>();
                grpImg.color = new Color(0f, 0f, 0f, 0f);
                var btn = grpGo.AddComponent<Button>();
                btn.transition = Selectable.Transition.None;
                btn.navigation = new Navigation { mode = Navigation.Mode.None };
                btn.onClick.AddListener(() => ChooseOption(captured));
                DeepSeaThemeFactory.AddHoverHook(grpGo, () =>
                {
                    if (_gameState == null || !_gameState.IsMenu || _introBlocking || _childModalOpen || IsModePickerOpen || _selected == captured) return;
                    _selected = captured;
                    RefreshOptions();
                    if (_uiColGo != null) LayoutRebuilder.ForceRebuildLayoutImmediate(_uiColGo.GetComponent<RectTransform>());
                    _audio?.PlaySfx("ui_move", -4.0f);
                });

                var gvlg = grpGo.AddComponent<VerticalLayoutGroup>();
                gvlg.spacing = 2f;
                gvlg.childControlWidth = true;
                gvlg.childControlHeight = true;
                gvlg.childForceExpandWidth = true;
                gvlg.childForceExpandHeight = false;

                TMP_Text ttl = DeepSeaThemeFactory.CreateLabel("Title", grpGo.transform, _uiCatalog, string.Empty, 23, DeepSeaThemeFactory.ColTextBone, TextAlignmentOptions.Right, true);
                DeepSeaThemeFactory.ApplyCrispOutline(ttl);
                ttl.gameObject.AddComponent<LayoutElement>().preferredHeight = 28f;

                TMP_Text desc = DeepSeaThemeFactory.CreateLabel("Desc", grpGo.transform, _uiCatalog, Options[i].desc, 14, DeepSeaThemeFactory.ColTextBone, TextAlignmentOptions.Right);
                DeepSeaThemeFactory.ApplyCrispOutline(desc);
                desc.gameObject.AddComponent<LayoutElement>().preferredHeight = 19f;

                _optionLabels[i] = ttl;
            }

            BuildModePicker(transform);
        }

        private void BuildModePicker(Transform parent)
        {
            _modePicker = DeepSeaThemeFactory.CreateFullRect("ModePicker", parent).gameObject;

            Image dim = DeepSeaThemeFactory.CreateDimOverlay("Dim", _modePicker.transform, new Color(0.01f, 0.03f, 0.08f, 0.58f), true);
            var dimBtn = dim.gameObject.AddComponent<Button>();
            dimBtn.transition = Selectable.Transition.None;
            dimBtn.navigation = new Navigation { mode = Navigation.Mode.None };
            dimBtn.onClick.AddListener(CloseModePicker);

            Image card = DeepSeaThemeFactory.CreateSlicedPanel("Card", _modePicker.transform, _uiCatalog != null ? _uiCatalog.panelFrame : null, Color.white, true);
            RectTransform cr = card.rectTransform;
            cr.anchorMin = new Vector2(0.5f, 0.5f);
            cr.anchorMax = new Vector2(0.5f, 0.5f);
            cr.pivot = new Vector2(0.5f, 0.5f);
            cr.sizeDelta = new Vector2(536f, 0f);

            var cardCsf = card.gameObject.AddComponent<ContentSizeFitter>();
            cardCsf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            cardCsf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var vlg = card.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(26, 26, 22, 18);
            vlg.spacing = 10f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            GameObject hdr = DeepSeaThemeFactory.CreateUiObject("Header", card.transform);
            hdr.AddComponent<LayoutElement>().preferredHeight = 32f;
            TMP_Text ttl = DeepSeaThemeFactory.CreateLabel("Title", hdr.transform, _uiCatalog, "选择出航难度", 24, DeepSeaThemeFactory.ColTitleJade, TextAlignmentOptions.Center, true);
            RectTransform trt = ttl.rectTransform;
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = Vector2.zero;
            trt.offsetMax = Vector2.zero;

            Button closeBtn = DeepSeaThemeFactory.CreatePixelButton("BtnClose", hdr.transform, _uiCatalog, "×", "slate", 15, CloseModePicker, _audio);
            RectTransform crt = closeBtn.GetComponent<RectTransform>();
            crt.anchorMin = new Vector2(1f, 0.5f);
            crt.anchorMax = new Vector2(1f, 0.5f);
            crt.pivot = new Vector2(1f, 0.5f);
            crt.anchoredPosition = Vector2.zero;
            crt.sizeDelta = new Vector2(28f, 28f);

            DeepSeaThemeFactory.CreateDivider("Div1", card.transform, 8f);

            // Recessed buff slot ABOVE mode cards matching Godot MainMenu.gd
            Image buffSlot = DeepSeaThemeFactory.CreateSlicedPanel(
                "BuffSlot", card.transform, _uiCatalog != null ? _uiCatalog.statSlot : null, Color.white, false);
            buffSlot.gameObject.AddComponent<LayoutElement>().preferredHeight = 32f;
            _modeBuffLabel = DeepSeaThemeFactory.CreateLabel("Buff", buffSlot.transform, _uiCatalog, string.Empty, 13, DeepSeaThemeFactory.ColAccentGold, TextAlignmentOptions.Center, false, false);
            _modeBuffLabel.enableAutoSizing = true;
            _modeBuffLabel.fontSizeMin = 10f;
            _modeBuffLabel.fontSizeMax = 13f;
            _modeBuffLabel.rectTransform.anchorMin = Vector2.zero;
            _modeBuffLabel.rectTransform.anchorMax = Vector2.one;
            _modeBuffLabel.rectTransform.offsetMin = new Vector2(12f, 4f);
            _modeBuffLabel.rectTransform.offsetMax = new Vector2(-12f, -4f);

            _modeCards[0] = CreateModeOptionCard(
                card.transform, 0, "1", false,
                _uiCatalog != null ? _uiCatalog.introBubbleSprite : null,
                "常规模式", "采集海带/紫菜/海藻，黑鲸娘常态追击",
                "标准出航", DeepSeaThemeFactory.ColTitleJade);
            _modeCards[1] = CreateModeOptionCard(
                card.transform, 1, "2", true,
                _uiCatalog != null ? _uiCatalog.iconWarnChase : null,
                "困难模式", "黑鲸娘红转黑狂暴弹幕，击破掉落星光藻",
                "+20% 得分", DeepSeaThemeFactory.ColAccentGold);

            var footer = DeepSeaThemeFactory.CreateKeycapFooter("Footer", card.transform, _uiCatalog,
                ("↑↓", "选难度", false),
                ("1 / 2", "直选", true),
                ("Enter", "出航", false),
                ("ESC", "返回", false));
            var footerLe = footer.gameObject.AddComponent<LayoutElement>();
            footerLe.minHeight = 32f;
            footerLe.preferredHeight = 32f;

            _modePicker.SetActive(false);
        }

        private Image CreateModeOptionCard(
            Transform parent,
            int idx,
            string keyText,
            bool cyanKey,
            Sprite iconSprite,
            string title,
            string desc,
            string badgeText,
            Color badgeColor)
        {
            Image slot = DeepSeaThemeFactory.CreateSlicedPanel($"ModeCard_{idx}", parent, _uiCatalog != null ? _uiCatalog.slotSlate : null, Color.white, true);
            slot.gameObject.AddComponent<LayoutElement>().preferredHeight = 68f;
            var btn = slot.gameObject.AddComponent<Button>();
            btn.transition = Selectable.Transition.None;
            btn.navigation = new Navigation { mode = Navigation.Mode.None };
            btn.onClick.AddListener(() => LaunchMode(idx));
            DeepSeaThemeFactory.AddHoverHook(slot.gameObject, () =>
            {
                if (!IsModePickerOpen || _modeSel == idx) return;
                _modeSel = idx;
                RefreshModePicker();
                _audio?.PlaySfx("ui_move", -4.0f);
            });
            if (_audio != null)
            {
                var hook = slot.gameObject.AddComponent<UiButtonAudioHook>();
                hook.Initialize(btn, _audio);
            }

            var hlg = slot.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(14, 14, 10, 10);
            hlg.spacing = 12f;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            DeepSeaThemeFactory.CreateKeycap("Key", slot.transform, _uiCatalog, keyText, cyanKey, 12);

            GameObject icGo = DeepSeaThemeFactory.CreateUiObject("Icon", slot.transform);
            var icLe = icGo.AddComponent<LayoutElement>();
            icLe.minWidth = 30f;
            icLe.preferredWidth = 30f;
            icLe.minHeight = 30f;
            icLe.preferredHeight = 30f;
            var icImg = icGo.AddComponent<Image>();
            icImg.sprite = iconSprite != null ? iconSprite : DeepSeaThemeFactory.WhitePixelSprite;
            icImg.preserveAspect = true;
            icImg.raycastTarget = false;

            GameObject textCol = DeepSeaThemeFactory.CreateUiObject("TextCol", slot.transform);
            textCol.AddComponent<LayoutElement>().flexibleWidth = 1f;
            var tv = textCol.AddComponent<VerticalLayoutGroup>();
            tv.spacing = 2f;
            tv.childControlWidth = true;
            tv.childControlHeight = true;
            tv.childForceExpandWidth = true;
            tv.childForceExpandHeight = false;

            TMP_Text t = DeepSeaThemeFactory.CreateLabel("Name", textCol.transform, _uiCatalog, title, 20, DeepSeaThemeFactory.ColTextBone, TextAlignmentOptions.Left, true, false);
            t.gameObject.AddComponent<LayoutElement>().preferredHeight = 26f;
            _modeTitles[idx] = t;

            TMP_Text d = DeepSeaThemeFactory.CreateLabel("Desc", textCol.transform, _uiCatalog, desc, 13, DeepSeaThemeFactory.ColTextMuted, TextAlignmentOptions.Left, false, false);
            d.enableAutoSizing = true;
            d.fontSizeMin = 10f;
            d.fontSizeMax = 13f;
            d.gameObject.AddComponent<LayoutElement>().preferredHeight = 20f;

            Image badgePill = DeepSeaThemeFactory.CreateSlicedPanel(
                "BadgePill", slot.transform, _uiCatalog != null ? _uiCatalog.statSlot : null, Color.white, false);
            TMP_Text bLbl = DeepSeaThemeFactory.CreateLabel("Txt", badgePill.transform, _uiCatalog, badgeText, 12, badgeColor, TextAlignmentOptions.Center, false, false);
            bLbl.overflowMode = TextOverflowModes.Overflow;
            bLbl.rectTransform.anchorMin = Vector2.zero;
            bLbl.rectTransform.anchorMax = Vector2.one;
            bLbl.rectTransform.offsetMin = new Vector2(8f, 3f);
            bLbl.rectTransform.offsetMax = new Vector2(-8f, -3f);
            DeepSeaThemeFactory.FitPillToText(badgePill.rectTransform, bLbl, 18f, 24f, 68f, 108f);
            var bLe = badgePill.gameObject.AddComponent<LayoutElement>();
            bLe.layoutPriority = 10;
            bLe.minWidth = badgePill.rectTransform.sizeDelta.x;
            bLe.preferredWidth = badgePill.rectTransform.sizeDelta.x;
            bLe.minHeight = 24f;
            bLe.preferredHeight = 24f;
            bLe.flexibleWidth = 0f;
            bLe.flexibleHeight = 0f;

            return slot;
        }
    }
}
