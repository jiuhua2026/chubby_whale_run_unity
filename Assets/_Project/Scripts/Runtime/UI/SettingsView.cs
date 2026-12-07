using System;
using System.Collections.Generic;
using ChubbyWhale.CameraSystem;
using ChubbyWhale.Config;
using ChubbyWhale.Services;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ChubbyWhale.UI
{
    /// <summary>
    /// Deep-sea Settings modal with 10-pip clickable BGM/SFX bars, 3-step shake intensity,
    /// fullscreen/windowed toggle, and optional Achievements & Replay Intro action buttons.
    /// </summary>
    public sealed class SettingsView : MonoBehaviour
    {
        private static readonly string[] ShakeTexts = { "关", "50%", "100%" };
        private static readonly float[] ShakeValues = { 0f, 0.5f, 1.0f };

        public event Action OnClosed;
        public event Action OnReplayIntroRequested;
        public event Action OnAchievementsRequested;

        private SaveService _save;
        private AudioService _audio;
        private FollowCamera2D _followCamera;
        private UiSpriteCatalogSO _uiCatalog;
        private bool _allowAchievements;
        private bool _allowIntroReplay;

        private bool _isOpen;
        private int _openedFrame = -1;
        private int _sel;
        private readonly List<string> _rowIds = new List<string>(6);
        private readonly List<Image> _rowCards = new List<Image>(6);
        private readonly List<TMP_Text> _rowLabels = new List<TMP_Text>(6);

        private Image _bgmBarFrame;
        private Image _sfxBarFrame;
        private readonly Image[] _bgmPips = new Image[10];
        private readonly Image[] _bgmPipSpecs = new Image[10];
        private readonly Image[] _sfxPips = new Image[10];
        private readonly Image[] _sfxPipSpecs = new Image[10];
        private readonly Button[] _shakeButtons = new Button[3];
        private readonly Button[] _screenButtons = new Button[2];
        private Button _achButton;
        private Button _replayButton;
        private TMP_Text _bgmValueText;
        private TMP_Text _sfxValueText;

        public bool IsOpen => _isOpen;

        public void Initialize(
            SaveService save,
            AudioService audio,
            FollowCamera2D followCamera,
            UiSpriteCatalogSO uiCatalog,
            bool allowAchievements = false,
            bool allowIntroReplay = false)
        {
            _save = save;
            _audio = audio;
            _followCamera = followCamera;
            _uiCatalog = uiCatalog;
            _allowAchievements = allowAchievements;
            _allowIntroReplay = allowIntroReplay;

            BuildUi();
            gameObject.SetActive(false);
            _isOpen = false;
        }

        public void Open()
        {
            Open(null, null);
        }

        public void Open(bool? allowAchievements, bool? allowIntroReplay)
        {
            bool rebuildNeeded = _rowCards.Count == 0;
            if (allowAchievements.HasValue && allowAchievements.Value != _allowAchievements)
            {
                _allowAchievements = allowAchievements.Value;
                rebuildNeeded = true;
            }
            if (allowIntroReplay.HasValue && allowIntroReplay.Value != _allowIntroReplay)
            {
                _allowIntroReplay = allowIntroReplay.Value;
                rebuildNeeded = true;
            }

            if (rebuildNeeded) BuildUi();
            DeepSeaThemeFactory.ClearUiSelection();
            _sel = 0;
            _isOpen = true;
            _openedFrame = Time.frameCount;
            gameObject.SetActive(true);
            RefreshVisuals();
            var panelRt = transform.Find("Panel") as RectTransform;
            if (panelRt != null) LayoutRebuilder.ForceRebuildLayoutImmediate(panelRt);
            _audio?.PlaySfx("ui_confirm", -2.0f);
        }

        public void Close()
        {
            if (!_isOpen) return;
            DeepSeaThemeFactory.ClearUiSelection();
            _isOpen = false;
            gameObject.SetActive(false);
            _audio?.PlaySfx("ui_confirm", -2.0f);
            OnClosed?.Invoke();
        }

        private void Update()
        {
            if (!_isOpen || Time.frameCount == _openedFrame) return;

            if (Input.GetKeyDown(KeyCode.Escape))
            {
                Close();
                return;
            }

            if (Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.W))
            {
                _sel = (_sel - 1 + _rowIds.Count) % _rowIds.Count;
                RefreshVisuals();
                _audio?.PlaySfx("ui_move", -2.0f);
            }
            else if (Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.S))
            {
                _sel = (_sel + 1) % _rowIds.Count;
                RefreshVisuals();
                _audio?.PlaySfx("ui_move", -2.0f);
            }
            else if (Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.A))
            {
                AdjustRow(_sel, -1);
            }
            else if (Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.D))
            {
                AdjustRow(_sel, 1);
            }
            else if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetKeyDown(KeyCode.Space))
            {
                AdjustRow(_sel, 1);
            }
        }

        private void AdjustRow(int idx, int dir)
        {
            if (idx < 0 || idx >= _rowIds.Count || _save == null) return;
            string id = _rowIds[idx];

            switch (id)
            {
                case "bgm_volume":
                    SetBgmRatio(_save.Settings.bgmVolume + dir * 0.1f);
                    break;
                case "sfx_volume":
                    SetSfxRatio(_save.Settings.sfxVolume + dir * 0.1f);
                    break;
                case "shake":
                    int curShake = NearestShakeIndex(_save.Settings.shakeScale);
                    int nextShake = (curShake + dir + ShakeValues.Length) % ShakeValues.Length;
                    SetShakeIndex(nextShake);
                    break;
                case "fullscreen":
                    SetFullscreen(!_save.Settings.fullscreen);
                    break;
                case "achievements":
                    Close();
                    OnAchievementsRequested?.Invoke();
                    break;
                case "intro_replay":
                    Close();
                    OnReplayIntroRequested?.Invoke();
                    break;
            }
        }

        private void SetBgmRatio(float val)
        {
            if (_save == null) return;
            _save.Settings.bgmVolume = Mathf.Clamp01(Mathf.Round(val * 10f) / 10f);
            _save.SaveSettings();
            _audio?.SetBusVolumes(_save.Settings.bgmVolume, _save.Settings.sfxVolume);
            _audio?.PlaySfx("ui_move", -3.0f);
            RefreshVisuals();
        }

        private void SetSfxRatio(float val)
        {
            if (_save == null) return;
            _save.Settings.sfxVolume = Mathf.Clamp01(Mathf.Round(val * 10f) / 10f);
            _save.SaveSettings();
            _audio?.SetBusVolumes(_save.Settings.bgmVolume, _save.Settings.sfxVolume);
            _audio?.PlaySfx("ui_move", -3.0f);
            RefreshVisuals();
        }

        private void SetShakeIndex(int idx)
        {
            if (_save == null) return;
            int clamped = Mathf.Clamp(idx, 0, ShakeValues.Length - 1);
            _save.Settings.shakeScale = ShakeValues[clamped];
            _save.SaveSettings();
            if (_followCamera != null) _followCamera.ShakeScale = _save.Settings.shakeScale;
            _audio?.PlaySfx("ui_confirm", -3.0f);
            RefreshVisuals();
        }

        private void SetFullscreen(bool fs)
        {
            if (_save == null) return;
            _save.Settings.fullscreen = fs;
            _save.SaveSettings();
            Screen.fullScreen = fs;
            _audio?.PlaySfx("ui_confirm", -3.0f);
            RefreshVisuals();
        }

        private static int NearestShakeIndex(float val)
        {
            int best = 2;
            float bestD = float.MaxValue;
            for (int i = 0; i < ShakeValues.Length; i++)
            {
                float d = Mathf.Abs(ShakeValues[i] - val);
                if (d < bestD)
                {
                    bestD = d;
                    best = i;
                }
            }
            return best;
        }

        private void RefreshVisuals()
        {
            if (_save == null) return;

            for (int i = 0; i < _rowCards.Count; i++)
            {
                if (_rowCards[i] == null) continue;
                bool sel = i == _sel;
                Sprite spr = sel
                    ? (_uiCatalog != null ? _uiCatalog.slotSlateSelected : null)
                    : (_uiCatalog != null ? _uiCatalog.slotSlate : null);
                if (spr != null) _rowCards[i].sprite = spr;
                _rowLabels[i].color = sel ? DeepSeaThemeFactory.ColAccentGold : DeepSeaThemeFactory.ColTextBone;
            }

            bool bgmFocused = _sel >= 0 && _sel < _rowIds.Count && _rowIds[_sel] == "bgm_volume";
            if (_bgmBarFrame != null)
            {
                _bgmBarFrame.color = bgmFocused
                    ? new Color(0.95f, 0.78f, 0.45f, 0.92f)
                    : new Color(0.20f, 0.36f, 0.54f, 0.88f);
            }
            int bgmFilled = Mathf.RoundToInt(_save.Settings.bgmVolume * 10f);
            for (int i = 0; i < 10; i++)
            {
                bool filled = i < bgmFilled;
                if (_bgmPips[i] != null)
                {
                    _bgmPips[i].color = filled
                        ? (bgmFocused ? new Color(0.92f, 0.70f, 0.32f, 1f) : new Color(0.28f, 0.86f, 0.98f, 1f))
                        : new Color(0.09f, 0.16f, 0.27f, 0.92f);
                }
                if (_bgmPipSpecs[i] != null)
                {
                    _bgmPipSpecs[i].gameObject.SetActive(filled);
                    if (filled)
                    {
                        _bgmPipSpecs[i].color = bgmFocused
                            ? new Color(1.0f, 0.92f, 0.62f, 1f)
                            : new Color(0.52f, 0.94f, 1.0f, 1f);
                    }
                }
            }
            if (_bgmValueText != null)
            {
                _bgmValueText.text = $"{bgmFilled * 10}%";
                _bgmValueText.color = bgmFocused ? DeepSeaThemeFactory.ColTextBright : DeepSeaThemeFactory.ColTextBone;
            }

            bool sfxFocused = _sel >= 0 && _sel < _rowIds.Count && _rowIds[_sel] == "sfx_volume";
            if (_sfxBarFrame != null)
            {
                _sfxBarFrame.color = sfxFocused
                    ? new Color(0.95f, 0.78f, 0.45f, 0.92f)
                    : new Color(0.20f, 0.36f, 0.54f, 0.88f);
            }
            int sfxFilled = Mathf.RoundToInt(_save.Settings.sfxVolume * 10f);
            for (int i = 0; i < 10; i++)
            {
                bool filled = i < sfxFilled;
                if (_sfxPips[i] != null)
                {
                    _sfxPips[i].color = filled
                        ? (sfxFocused ? new Color(0.92f, 0.70f, 0.32f, 1f) : new Color(0.46f, 0.92f, 0.72f, 1f))
                        : new Color(0.09f, 0.16f, 0.27f, 0.92f);
                }
                if (_sfxPipSpecs[i] != null)
                {
                    _sfxPipSpecs[i].gameObject.SetActive(filled);
                    if (filled)
                    {
                        _sfxPipSpecs[i].color = sfxFocused
                            ? new Color(1.0f, 0.92f, 0.62f, 1f)
                            : new Color(0.70f, 0.98f, 0.86f, 1f);
                    }
                }
            }
            if (_sfxValueText != null)
            {
                _sfxValueText.text = $"{sfxFilled * 10}%";
                _sfxValueText.color = sfxFocused ? DeepSeaThemeFactory.ColTextBright : DeepSeaThemeFactory.ColTextBone;
            }

            int shakeIdx = NearestShakeIndex(_save.Settings.shakeScale);
            for (int i = 0; i < _shakeButtons.Length; i++)
            {
                if (_shakeButtons[i] != null)
                {
                    DeepSeaThemeFactory.SetButtonFamily(_shakeButtons[i], _uiCatalog, i == shakeIdx ? "amber" : "slate");
                }
            }

            bool fs = _save.Settings.fullscreen;
            if (_screenButtons[0] != null) DeepSeaThemeFactory.SetButtonFamily(_screenButtons[0], _uiCatalog, !fs ? "amber" : "slate");
            if (_screenButtons[1] != null) DeepSeaThemeFactory.SetButtonFamily(_screenButtons[1], _uiCatalog, fs ? "amber" : "slate");

            string focusedId = _sel >= 0 && _sel < _rowIds.Count ? _rowIds[_sel] : string.Empty;
            if (_achButton != null)
            {
                DeepSeaThemeFactory.SetButtonText(_achButton, $"成就图鉴 ({_save.UnlockedAchievementCount}/{CoreCatalogs.Achievements.Count})");
                DeepSeaThemeFactory.SetButtonFamily(_achButton, _uiCatalog, focusedId == "achievements" ? "amber" : "aqua");
            }
            if (_replayButton != null)
            {
                DeepSeaThemeFactory.SetButtonText(_replayButton, "重温开场动画");
                DeepSeaThemeFactory.SetButtonFamily(_replayButton, _uiCatalog, focusedId == "intro_replay" ? "amber" : "slate");
            }
        }

        private void BuildUi()
        {
            for (int i = transform.childCount - 1; i >= 0; i--) Destroy(transform.GetChild(i).gameObject);
            _rowIds.Clear();
            _rowCards.Clear();
            _rowLabels.Clear();

            DeepSeaThemeFactory.CreateFullRect("Root", transform);

            // Dim scrim (click outside = close)
            Image dim = DeepSeaThemeFactory.CreateDimOverlay("Dim", transform, new Color(0.01f, 0.03f, 0.08f, 0.66f), true);
            var dimBtn = dim.gameObject.AddComponent<Button>();
            dimBtn.transition = Selectable.Transition.None;
            dimBtn.navigation = new Navigation { mode = Navigation.Mode.None };
            dimBtn.onClick.AddListener(Close);

            // Centered panel
            Image panel = DeepSeaThemeFactory.CreateSlicedPanel("Panel", transform, _uiCatalog != null ? _uiCatalog.panelFrame : null, Color.white, true);
            RectTransform prt = panel.rectTransform;
            prt.anchorMin = new Vector2(0.5f, 0.5f);
            prt.anchorMax = new Vector2(0.5f, 0.5f);
            prt.pivot = new Vector2(0.5f, 0.5f);
            prt.sizeDelta = new Vector2(580f, 0f);

            var panelCsf = panel.gameObject.AddComponent<ContentSizeFitter>();
            panelCsf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            panelCsf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var vlg = panel.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(28, 28, 22, 22);
            vlg.spacing = 10f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            // Header
            GameObject hdrGo = DeepSeaThemeFactory.CreateUiObject("Header", panel.transform);
            hdrGo.AddComponent<LayoutElement>().preferredHeight = 36f;
            TMP_Text title = DeepSeaThemeFactory.CreateLabel("Title", hdrGo.transform, _uiCatalog, "船舱设置", 26, DeepSeaThemeFactory.ColTitleJade, TextAlignmentOptions.Center, true);
            RectTransform trt = title.rectTransform;
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = Vector2.zero;
            trt.offsetMax = Vector2.zero;

            Button closeBtn = DeepSeaThemeFactory.CreatePixelButton("BtnClose", hdrGo.transform, _uiCatalog, "×", "slate", 16, Close, _audio);
            RectTransform crt = closeBtn.GetComponent<RectTransform>();
            crt.anchorMin = new Vector2(1f, 0.5f);
            crt.anchorMax = new Vector2(1f, 0.5f);
            crt.pivot = new Vector2(1f, 0.5f);
            crt.anchoredPosition = Vector2.zero;
            crt.sizeDelta = new Vector2(32f, 30f);

            DeepSeaThemeFactory.CreateDivider("Div1", panel.transform, 8f);

            // 1) BGM Volume
            int bgmRowIdx = _rowIds.Count;
            _bgmBarFrame = AddVolumeRow(panel.transform, "bgm_volume", "音乐音量", _bgmPips, _bgmPipSpecs, out _bgmValueText,
                () => { FocusRowSilent(bgmRowIdx); SetBgmRatio((_save?.Settings.bgmVolume ?? 0.8f) - 0.1f); },
                () => { FocusRowSilent(bgmRowIdx); SetBgmRatio((_save?.Settings.bgmVolume ?? 0.8f) + 0.1f); },
                v => { FocusRowSilent(bgmRowIdx); SetBgmRatio(v); },
                () => _save != null ? _save.Settings.bgmVolume : 0.8f);

            // 2) SFX Volume
            int sfxRowIdx = _rowIds.Count;
            _sfxBarFrame = AddVolumeRow(panel.transform, "sfx_volume", "音效音量", _sfxPips, _sfxPipSpecs, out _sfxValueText,
                () => { FocusRowSilent(sfxRowIdx); SetSfxRatio((_save?.Settings.sfxVolume ?? 0.8f) - 0.1f); },
                () => { FocusRowSilent(sfxRowIdx); SetSfxRatio((_save?.Settings.sfxVolume ?? 0.8f) + 0.1f); },
                v => { FocusRowSilent(sfxRowIdx); SetSfxRatio(v); },
                () => _save != null ? _save.Settings.sfxVolume : 0.8f);

            // 3) Shake
            int shakeRowIdx = _rowIds.Count;
            Transform shakeHost = AddSettingCard(panel.transform, "shake", "屏幕震动");
            for (int i = 0; i < ShakeTexts.Length; i++)
            {
                int captured = i;
                Button b = DeepSeaThemeFactory.CreatePixelButton($"Shake_{i}", shakeHost, _uiCatalog, ShakeTexts[i], "slate", 14, () =>
                {
                    FocusRowSilent(shakeRowIdx);
                    SetShakeIndex(captured);
                }, _audio);
                b.gameObject.AddComponent<LayoutElement>().preferredWidth = 64f;
                b.GetComponent<LayoutElement>().preferredHeight = 30f;
                _shakeButtons[i] = b;
            }

            // 4) Screen mode
            int screenRowIdx = _rowIds.Count;
            Transform screenHost = AddSettingCard(panel.transform, "fullscreen", "显示模式");
            string[] scrLabels = { "窗口", "全屏" };
            for (int i = 0; i < 2; i++)
            {
                bool targetFs = i == 1;
                Button b = DeepSeaThemeFactory.CreatePixelButton($"Screen_{i}", screenHost, _uiCatalog, scrLabels[i], "slate", 14, () =>
                {
                    FocusRowSilent(screenRowIdx);
                    SetFullscreen(targetFs);
                }, _audio);
                b.gameObject.AddComponent<LayoutElement>().preferredWidth = 96f;
                b.GetComponent<LayoutElement>().preferredHeight = 30f;
                _screenButtons[i] = b;
            }

            // Optional Actions
            if (_allowAchievements || _allowIntroReplay)
            {
                DeepSeaThemeFactory.CreateDivider("Div2", panel.transform, 8f);
                GameObject actGo = DeepSeaThemeFactory.CreateUiObject("Actions", panel.transform);
                actGo.AddComponent<LayoutElement>().preferredHeight = 42f;
                var hlg = actGo.AddComponent<HorizontalLayoutGroup>();
                hlg.spacing = 12f;
                hlg.childControlWidth = true;
                hlg.childControlHeight = true;
                hlg.childForceExpandWidth = true;

                if (_allowAchievements)
                {
                    int idx = _rowIds.Count;
                    _rowIds.Add("achievements");
                    _rowCards.Add(null);
                    _rowLabels.Add(null);
                    _achButton = DeepSeaThemeFactory.CreatePixelButton("BtnAch", actGo.transform, _uiCatalog, "成就图鉴", "aqua", 15, () => AdjustRow(idx, 1), _audio);
                    DeepSeaThemeFactory.AddHoverHook(_achButton.gameObject, () => FocusRowHover(idx));
                }

                if (_allowIntroReplay)
                {
                    int idx = _rowIds.Count;
                    _rowIds.Add("intro_replay");
                    _rowCards.Add(null);
                    _rowLabels.Add(null);
                    _replayButton = DeepSeaThemeFactory.CreatePixelButton("BtnReplay", actGo.transform, _uiCatalog, "重温开场动画", "slate", 15, () => AdjustRow(idx, 1), _audio);
                    DeepSeaThemeFactory.AddHoverHook(_replayButton.gameObject, () => FocusRowHover(idx));
                }
            }

            // Footer keycaps matching Godot SettingsPanel.gd Fig 6
            var footer = DeepSeaThemeFactory.CreateKeycapFooter(
                "Footer",
                panel.transform,
                _uiCatalog,
                ("↑↓", "选行", false),
                ("←→", "调节", true),
                ("Enter", "切换", false),
                ("ESC", "返回", false));
            var footerLe = footer.gameObject.AddComponent<LayoutElement>();
            footerLe.minHeight = 32f;
            footerLe.preferredHeight = 32f;
        }

        private void FocusRowSilent(int idx)
        {
            if (idx >= 0 && idx < _rowIds.Count) _sel = idx;
        }

        private void FocusRowHover(int idx)
        {
            if (!_isOpen || _sel == idx || idx < 0 || idx >= _rowIds.Count) return;
            _sel = idx;
            RefreshVisuals();
            _audio?.PlaySfx("ui_move", -4.0f);
        }

        private Transform AddSettingCard(Transform parent, string id, string displayName)
        {
            int rowIdx = _rowIds.Count;
            _rowIds.Add(id);

            Image card = DeepSeaThemeFactory.CreateSlicedPanel($"Row_{id}", parent, _uiCatalog != null ? _uiCatalog.slotSlate : null, Color.white, true);
            DeepSeaThemeFactory.AddHoverHook(card.gameObject, () => FocusRowHover(rowIdx));
            var cardLe = card.gameObject.AddComponent<LayoutElement>();
            cardLe.minHeight = 46f;
            cardLe.preferredHeight = 46f;
            var hlg = card.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(14, 14, 7, 7);
            hlg.spacing = 8f;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            TMP_Text lbl = DeepSeaThemeFactory.CreateLabel("Name", card.transform, _uiCatalog, displayName, 19, DeepSeaThemeFactory.ColTextBone, TextAlignmentOptions.Left, true);
            var lblLe = lbl.gameObject.AddComponent<LayoutElement>();
            lblLe.minWidth = 112f;
            lblLe.preferredWidth = 112f;
            lblLe.preferredHeight = 30f;

            var spacer = DeepSeaThemeFactory.CreateUiObject("Spacer", card.transform);
            var spLe = spacer.AddComponent<LayoutElement>();
            spLe.minWidth = 8f;
            spLe.flexibleWidth = 1f;
            spLe.preferredHeight = 20f;

            _rowCards.Add(card);
            _rowLabels.Add(lbl);
            return card.transform;
        }

        private Image AddVolumeRow(
            Transform parent,
            string id,
            string title,
            Image[] pips,
            Image[] pipSpecs,
            out TMP_Text valueText,
            Action onMinus,
            Action onPlus,
            Action<float> onPipSet,
            Func<float> getCurrentRatio)
        {
            Transform host = AddSettingCard(parent, id, title);

            Button minusBtn = DeepSeaThemeFactory.CreatePixelButton("Minus", host, _uiCatalog, "−", "slate", 16, onMinus, _audio);
            var mLe = minusBtn.gameObject.AddComponent<LayoutElement>();
            mLe.minWidth = 32f;
            mLe.preferredWidth = 32f;
            mLe.preferredHeight = 30f;

            // VolumePipBar framed slot (border + dark pit + 10 pips with top highlight matching Godot VolumePipBar)
            Image barFrame = DeepSeaThemeFactory.CreateSlicedPanel("Pips", host, null, new Color(0.20f, 0.36f, 0.54f, 0.88f), false);
            var pipLe = barFrame.gameObject.AddComponent<LayoutElement>();
            pipLe.minWidth = 186f;
            pipLe.preferredWidth = 186f;
            pipLe.preferredHeight = 22f;

            RectTransform pitRt = DeepSeaThemeFactory.CreateFullRect("Pit", barFrame.transform);
            pitRt.offsetMin = new Vector2(2f, 2f);
            pitRt.offsetMax = new Vector2(-2f, -2f);
            Image pitImg = pitRt.gameObject.AddComponent<Image>();
            pitImg.sprite = DeepSeaThemeFactory.WhitePixelSprite;
            pitImg.color = new Color(0.05f, 0.10f, 0.18f, 0.98f);
            pitImg.raycastTarget = false;

            var phlg = pitRt.gameObject.AddComponent<HorizontalLayoutGroup>();
            phlg.padding = new RectOffset(4, 4, 3, 3);
            phlg.spacing = 3f;
            phlg.childControlWidth = true;
            phlg.childControlHeight = true;
            phlg.childForceExpandWidth = true;
            phlg.childForceExpandHeight = true;

            for (int i = 0; i < 10; i++)
            {
                int captured = i + 1;
                GameObject pGo = DeepSeaThemeFactory.CreateUiObject($"Pip_{i}", pitRt);
                var pImg = pGo.AddComponent<Image>();
                pImg.sprite = DeepSeaThemeFactory.WhitePixelSprite;
                var pBtn = pGo.AddComponent<Button>();
                pBtn.transition = Selectable.Transition.None;
                pBtn.navigation = new Navigation { mode = Navigation.Mode.None };
                pBtn.onClick.AddListener(() =>
                {
                    if (captured == 1 && getCurrentRatio != null && Mathf.RoundToInt(getCurrentRatio() * 10f) == 1)
                    {
                        onPipSet(0f);
                    }
                    else
                    {
                        onPipSet(captured * 0.1f);
                    }
                });
                pips[i] = pImg;

                RectTransform specRt = DeepSeaThemeFactory.CreateFullRect("Spec", pGo.transform);
                specRt.anchorMin = new Vector2(0f, 1f);
                specRt.anchorMax = new Vector2(1f, 1f);
                specRt.pivot = new Vector2(0.5f, 1f);
                specRt.offsetMin = new Vector2(0f, -3f);
                specRt.offsetMax = Vector2.zero;
                var specImg = specRt.gameObject.AddComponent<Image>();
                specImg.sprite = DeepSeaThemeFactory.WhitePixelSprite;
                specImg.raycastTarget = false;
                pipSpecs[i] = specImg;
            }

            Button plusBtn = DeepSeaThemeFactory.CreatePixelButton("Plus", host, _uiCatalog, "+", "slate", 16, onPlus, _audio);
            var pLe = plusBtn.gameObject.AddComponent<LayoutElement>();
            pLe.minWidth = 32f;
            pLe.preferredWidth = 32f;
            pLe.preferredHeight = 30f;

            valueText = DeepSeaThemeFactory.CreateLabel("Val", host, _uiCatalog, "80%", 15, DeepSeaThemeFactory.ColTextBone, TextAlignmentOptions.Right);
            var vLe = valueText.gameObject.AddComponent<LayoutElement>();
            vLe.minWidth = 48f;
            vLe.preferredWidth = 48f;
            vLe.preferredHeight = 28f;
            return barFrame;
        }
    }
}
