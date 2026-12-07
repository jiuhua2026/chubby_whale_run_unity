using System;
using ChubbyWhale.Config;
using ChubbyWhale.Services;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ChubbyWhale.UI
{
    /// <summary>
    /// In-run Pause overlay (Time.timeScale = 0) with Continue / Settings / Return to Menu.
    /// </summary>
    public sealed class PauseView : MonoBehaviour
    {
        public event Action OnResumed;
        public event Action OnSettingsRequested;
        public event Action OnMenuRequested;

        private GameStateService _gameState;
        private AudioService _audio;
        private UiSpriteCatalogSO _uiCatalog;

        private GameObject _body;
        private TMP_Text _infoLabel;
        private readonly Image[] _rowCards = new Image[3];
        private readonly TMP_Text[] _rowMarks = new TMP_Text[3];
        private readonly TMP_Text[] _rowLabels = new TMP_Text[3];
        private int _sel;
        private bool _isOpen;
        private int _openedFrame = -1;
        private int _childModalClosedFrame = -1;

        public bool IsOpen => _isOpen;

        public void Initialize(GameStateService gameState, AudioService audio, UiSpriteCatalogSO uiCatalog)
        {
            _gameState = gameState;
            _audio = audio;
            _uiCatalog = uiCatalog;
            BuildUi();
            gameObject.SetActive(false);
            _isOpen = false;
        }

        public void Open()
        {
            if (_body == null) BuildUi();
            DeepSeaThemeFactory.ClearUiSelection();
            _sel = 0;
            _isOpen = true;
            _openedFrame = Time.frameCount;
            _childModalClosedFrame = -1;
            _body.SetActive(true);
            gameObject.SetActive(true);
            Time.timeScale = 0f;
            _audio?.SetBgmMuffled(true, -5.0f, 650.0f, 0.2f);
            RefreshInfo();
            RefreshSelection();
            var panelRt = _body.transform.Find("Panel") as RectTransform;
            if (panelRt != null) LayoutRebuilder.ForceRebuildLayoutImmediate(panelRt);
            _audio?.PlaySfx("ui_move", -2.0f);
        }

        public void SetHiddenForChildModal(bool hidden)
        {
            if (_body != null) _body.SetActive(!hidden);
            if (!hidden) _childModalClosedFrame = Time.frameCount;
        }

        public void Resume()
        {
            if (!_isOpen) return;
            DeepSeaThemeFactory.ClearUiSelection();
            _isOpen = false;
            gameObject.SetActive(false);
            Time.timeScale = 1f;
            _audio?.SetBgmMuffled(false, fadeSec: 0.2f);
            _audio?.PlaySfx("ui_confirm", 0f);
            OnResumed?.Invoke();
        }

        public void ForceCloseWithoutResumeAudio()
        {
            DeepSeaThemeFactory.ClearUiSelection();
            _isOpen = false;
            gameObject.SetActive(false);
            Time.timeScale = 1f;
            _audio?.SetBgmMuffled(false, fadeSec: 0f);
        }

        private void Update()
        {
            if (!_isOpen || (_body != null && !_body.activeSelf)
                || Time.frameCount == _openedFrame || Time.frameCount == _childModalClosedFrame)
            {
                return;
            }

            if (Input.GetKeyDown(KeyCode.Escape))
            {
                Resume();
                return;
            }

            if (Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.W))
            {
                _sel = (_sel + 2) % 3;
                RefreshSelection();
                _audio?.PlaySfx("ui_move", -2.0f);
            }
            else if (Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.S))
            {
                _sel = (_sel + 1) % 3;
                RefreshSelection();
                _audio?.PlaySfx("ui_move", -2.0f);
            }
            else if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetKeyDown(KeyCode.Space))
            {
                ActivateRow(_sel);
            }
        }

        private void ActivateRow(int idx)
        {
            DeepSeaThemeFactory.ClearUiSelection();
            if (idx == 0)
            {
                Resume();
            }
            else if (idx == 1)
            {
                _audio?.PlaySfx("ui_confirm", -2.0f);
                SetHiddenForChildModal(true);
                OnSettingsRequested?.Invoke();
            }
            else if (idx == 2)
            {
                _audio?.PlaySfx("ui_confirm", -2.0f);
                ForceCloseWithoutResumeAudio();
                OnMenuRequested?.Invoke();
            }
        }

        private void RefreshInfo()
        {
            if (_infoLabel == null || _gameState == null) return;
            _infoLabel.text = $"已跑 {Mathf.RoundToInt(_gameState.DistanceUnits)} m　得分 {_gameState.Score}";
        }

        private void RefreshSelection()
        {
            for (int i = 0; i < 3; i++)
            {
                bool on = i == _sel;
                if (_rowCards[i] != null && _uiCatalog != null)
                {
                    _rowCards[i].sprite = on ? _uiCatalog.slotSlateSelected : _uiCatalog.slotSlate;
                }
                if (_rowMarks[i] != null)
                {
                    _rowMarks[i].text = on ? "▶" : string.Empty;
                }
                if (_rowLabels[i] != null)
                {
                    _rowLabels[i].color = on ? DeepSeaThemeFactory.ColAccentGold : DeepSeaThemeFactory.ColTextBone;
                }
            }
        }

        private void BuildUi()
        {
            for (int i = transform.childCount - 1; i >= 0; i--) Destroy(transform.GetChild(i).gameObject);

            _body = DeepSeaThemeFactory.CreateFullRect("Body", transform).gameObject;

            Image dim = DeepSeaThemeFactory.CreateDimOverlay("Dim", _body.transform, new Color(0.01f, 0.03f, 0.08f, 0.62f), true);
            var dimBtn = dim.gameObject.AddComponent<Button>();
            dimBtn.transition = Selectable.Transition.None;
            dimBtn.navigation = new Navigation { mode = Navigation.Mode.None };
            dimBtn.onClick.AddListener(Resume);

            Image panel = DeepSeaThemeFactory.CreateSlicedPanel("Panel", _body.transform, _uiCatalog != null ? _uiCatalog.panelFrame : null, Color.white, true);
            RectTransform prt = panel.rectTransform;
            prt.anchorMin = new Vector2(0.5f, 0.5f);
            prt.anchorMax = new Vector2(0.5f, 0.5f);
            prt.pivot = new Vector2(0.5f, 0.5f);
            prt.sizeDelta = new Vector2(440f, 0f);

            var panelCsf = panel.gameObject.AddComponent<ContentSizeFitter>();
            panelCsf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            panelCsf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var vlg = panel.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(28, 28, 22, 20);
            vlg.spacing = 10f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            TMP_Text title = DeepSeaThemeFactory.CreateLabel("Title", panel.transform, _uiCatalog, "深海航行暂停", 26, DeepSeaThemeFactory.ColTitleJade, TextAlignmentOptions.Center, true);
            title.gameObject.AddComponent<LayoutElement>().preferredHeight = 34f;

            DeepSeaThemeFactory.CreateDivider("Div1", panel.transform, 8f);

            Image infoBg = DeepSeaThemeFactory.CreateSlicedPanel("InfoSlot", panel.transform, _uiCatalog != null ? _uiCatalog.statSlot : null, Color.white, false);
            infoBg.gameObject.AddComponent<LayoutElement>().preferredHeight = 34f;
            _infoLabel = DeepSeaThemeFactory.CreateLabel("Info", infoBg.transform, _uiCatalog, string.Empty, 14, DeepSeaThemeFactory.ColTextBone, TextAlignmentOptions.Center, false, false);
            RectTransform irt = _infoLabel.rectTransform;
            irt.anchorMin = Vector2.zero;
            irt.anchorMax = Vector2.one;
            irt.offsetMin = new Vector2(12f, 4f);
            irt.offsetMax = new Vector2(-12f, -4f);

            string[] optNames = { "继续游戏", "设置", "返回主菜单" };
            for (int i = 0; i < 3; i++)
            {
                int captured = i;
                GameObject rowWrap = DeepSeaThemeFactory.CreateUiObject($"OptRow_{i}", panel.transform);
                rowWrap.AddComponent<LayoutElement>().preferredHeight = 40f;
                var rowH = rowWrap.AddComponent<HorizontalLayoutGroup>();
                rowH.childAlignment = TextAnchor.MiddleCenter;
                rowH.childControlWidth = true;
                rowH.childControlHeight = true;
                rowH.childForceExpandWidth = false;
                rowH.childForceExpandHeight = false;

                Image card = DeepSeaThemeFactory.CreateSlicedPanel($"Opt_{i}", rowWrap.transform, _uiCatalog != null ? _uiCatalog.slotSlate : null, Color.white, true);
                var cardLe = card.gameObject.AddComponent<LayoutElement>();
                cardLe.minWidth = 220f;
                cardLe.preferredWidth = 220f;
                cardLe.minHeight = 38f;
                cardLe.preferredHeight = 38f;
                cardLe.flexibleWidth = 0f;
                var btn = card.gameObject.AddComponent<Button>();
                btn.transition = Selectable.Transition.None;
                btn.navigation = new Navigation { mode = Navigation.Mode.None };
                btn.onClick.AddListener(() => ActivateRow(captured));
                DeepSeaThemeFactory.AddHoverHook(card.gameObject, () =>
                {
                    if (!_isOpen || (_body != null && !_body.activeSelf) || _sel == captured) return;
                    _sel = captured;
                    RefreshSelection();
                    _audio?.PlaySfx("ui_move", -4.0f);
                });

                var cardH = card.gameObject.AddComponent<HorizontalLayoutGroup>();
                cardH.padding = new RectOffset(14, 14, 5, 5);
                cardH.spacing = 4f;
                cardH.childAlignment = TextAnchor.MiddleLeft;
                cardH.childControlWidth = true;
                cardH.childControlHeight = true;
                cardH.childForceExpandWidth = false;
                cardH.childForceExpandHeight = true;

                TMP_Text mark = DeepSeaThemeFactory.CreateLabel("Mark", card.transform, _uiCatalog, string.Empty, 20, DeepSeaThemeFactory.ColAccentGold, TextAlignmentOptions.Center, false, false);
                var mLe = mark.gameObject.AddComponent<LayoutElement>();
                mLe.minWidth = 24f;
                mLe.preferredWidth = 24f;
                mLe.flexibleWidth = 0f;

                TMP_Text lbl = DeepSeaThemeFactory.CreateLabel("Label", card.transform, _uiCatalog, optNames[i], 20, DeepSeaThemeFactory.ColTextBone, TextAlignmentOptions.Left, false, false);
                lbl.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

                _rowCards[i] = card;
                _rowMarks[i] = mark;
                _rowLabels[i] = lbl;
            }

            var footer = DeepSeaThemeFactory.CreateKeycapFooter("Footer", panel.transform, _uiCatalog,
                ("↑↓", "选行", false),
                ("Enter", "确认", true),
                ("ESC", "继续", false));
            var fLe = footer.gameObject.AddComponent<LayoutElement>();
            fLe.minHeight = 32f;
            fLe.preferredHeight = 32f;
        }
    }
}
