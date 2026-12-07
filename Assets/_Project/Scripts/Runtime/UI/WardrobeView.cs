using System;
using ChubbyWhale.Config;
using ChubbyWhale.Services;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ChubbyWhale.UI
{
    /// <summary>
    /// Deep-sea Wardrobe & Artwork Gallery modal.
    /// Left column displays the preview stage (with silhouette tint for locked skins, animated mini runner,
    /// unlock progress bar, and Equip action); right column holds the 3x2 framed portrait wall.
    /// </summary>
    public sealed class WardrobeView : MonoBehaviour
    {
        public event Action<string> OnSkinEquipped;
        public event Action OnClosed;

        private static Sprite _stageGradSprite;
        private static Sprite _stageSpotSprite;

        private SaveService _save;
        private AudioService _audio;
        private UiSpriteCatalogSO _uiCatalog;

        private bool _isOpen;
        private int _openedFrame = -1;
        private int _selectedIndex;
        private float _animTime;

        private RectTransform _headerPillRt;
        private TMP_Text _headerCountText;
        private Image _previewImage;
        private RectTransform _previewRt;
        private const float MiniRunnerX = 52f;
        private const float MiniRunnerFloorY = 38f;
        private Image _miniRunnerImage;
        private Image _badgePanel;
        private TMP_Text _badgeText;
        private GameObject _lockStampGo;
        private TMP_Text _skinTitleText;
        private TMP_Text _skinDescText;
        private TMP_Text _condText;
        private TMP_Text _progText;
        private RectTransform _progFillRt;
        private Image _progFillImg;
        private Image _progSpecImg;
        private Button _equipBtn;

        private readonly Image[] _cardFrames = new Image[6];
        private readonly Image[] _cardAvatars = new Image[6];
        private readonly TMP_Text[] _cardNames = new TMP_Text[6];
        private readonly TMP_Text[] _cardStatuses = new TMP_Text[6];
        private readonly Image[] _cardTagBgs = new Image[6];
        private readonly TMP_Text[] _cardTagTexts = new TMP_Text[6];

        private readonly Image[] _bubbles = new Image[6];
        private readonly float[] _bubbleBaseX = new float[6];
        private readonly float[] _bubbleY = new float[6];
        private readonly float[] _bubbleSpd = new float[6];
        private readonly float[] _bubblePhase = new float[6];

        public bool IsOpen => _isOpen;

        public void Initialize(SaveService save, AudioService audio, UiSpriteCatalogSO uiCatalog)
        {
            _save = save;
            _audio = audio;
            _uiCatalog = uiCatalog;
            BuildUi();
            HideImmediate();
        }

        public void Open()
        {
            DeepSeaThemeFactory.ClearUiSelection();
            gameObject.SetActive(true);
            _isOpen = true;
            _openedFrame = Time.frameCount;

            string equipped = _save != null ? _save.Progress.equippedSkin : "default";
            _selectedIndex = 0;
            for (int i = 0; i < CoreCatalogs.Artworks.Count; i++)
            {
                if (CoreCatalogs.Artworks[i].Id == equipped)
                {
                    _selectedIndex = i;
                    break;
                }
            }

            RefreshAll();
            _audio?.PlaySfx("ui_confirm", -2.0f, 1.04f);
        }

        public void Close(bool silent = false)
        {
            if (!_isOpen && !gameObject.activeSelf) return;
            DeepSeaThemeFactory.ClearUiSelection();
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
            _isOpen = false;
            gameObject.SetActive(false);
        }

        private void Update()
        {
            if (!_isOpen) return;

            float dt = Time.unscaledDeltaTime;
            _animTime += dt;
            UpdateStageAnimations(dt);

            if (Time.frameCount == _openedFrame) return;

            if (Input.GetKeyDown(KeyCode.Escape))
            {
                Close();
                return;
            }

            int nextIdx = _selectedIndex;
            int total = Mathf.Min(CoreCatalogs.Artworks.Count, 6);
            if (Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.D))
            {
                nextIdx = (_selectedIndex + 1) % total;
            }
            else if (Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.A))
            {
                nextIdx = (_selectedIndex + total - 1) % total;
            }
            else if (Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.S))
            {
                nextIdx = (_selectedIndex + 3) % total;
            }
            else if (Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.W))
            {
                nextIdx = (_selectedIndex + total - 3) % total;
            }

            if (nextIdx != _selectedIndex)
            {
                SelectCard(nextIdx);
                return;
            }

            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.E))
            {
                OnEquipPressed();
            }
        }

        private void UpdateStageAnimations(float dt)
        {
            for (int i = 0; i < _bubbles.Length; i++)
            {
                if (_bubbles[i] == null) continue;
                _bubbleY[i] += _bubbleSpd[i] * dt;
                if (_bubbleY[i] > 195f)
                {
                    _bubbleY[i] = 16f;
                }
                float x = _bubbleBaseX[i] + Mathf.Sin(_animTime * 2.1f + _bubblePhase[i]) * 5f;
                _bubbles[i].rectTransform.anchoredPosition = new Vector2(x, _bubbleY[i]);
            }

            if (_miniRunnerImage != null && _miniRunnerImage.gameObject.activeSelf)
            {
                if (_uiCatalog != null)
                {
                    ArtworkDef sel = CoreCatalogs.Artworks[Mathf.Clamp(_selectedIndex, 0, CoreCatalogs.Artworks.Count - 1)];
                    Sprite[] frames = (sel.Id == "cozy_knit" && _uiCatalog.introCozyRun != null && _uiCatalog.introCozyRun.Length > 0 && _uiCatalog.introCozyRun[0] != null)
                        ? _uiCatalog.introCozyRun
                        : _uiCatalog.introBlueRun;
                    if (frames != null && frames.Length > 0)
                    {
                        int f = Mathf.FloorToInt(_animTime * 9f) % frames.Length;
                        if (frames[f] != null) _miniRunnerImage.sprite = frames[f];
                    }
                }
                _miniRunnerImage.rectTransform.anchoredPosition = new Vector2(MiniRunnerX, MiniRunnerFloorY);
            }

            if (_previewRt != null)
            {
                float bob = Mathf.Sin(_animTime * 2.1f) * 3f;
                _previewRt.offsetMin = new Vector2(0f, 32f + bob);
                _previewRt.offsetMax = new Vector2(0f, -10f + bob);
            }
        }

        private void BuildUi()
        {
            RectTransform rootRt = GetComponent<RectTransform>();
            if (rootRt == null) rootRt = gameObject.AddComponent<RectTransform>();
            rootRt.anchorMin = Vector2.zero;
            rootRt.anchorMax = Vector2.one;
            rootRt.offsetMin = Vector2.zero;
            rootRt.offsetMax = Vector2.zero;

            Image scrim = DeepSeaThemeFactory.CreateDimOverlay("Scrim", transform, DeepSeaThemeFactory.ColDimScrim, true);
            var scrimBtn = scrim.gameObject.AddComponent<Button>();
            scrimBtn.transition = Selectable.Transition.None;
            scrimBtn.navigation = new Navigation { mode = Navigation.Mode.None };
            scrimBtn.onClick.AddListener(() => Close());

            Image panelImg = DeepSeaThemeFactory.CreateSlicedPanel(
                "Panel", transform, _uiCatalog != null ? _uiCatalog.panelFrame : null, Color.white, true);
            RectTransform panelRt = panelImg.rectTransform;
            panelRt.anchorMin = new Vector2(0.5f, 0.5f);
            panelRt.anchorMax = new Vector2(0.5f, 0.5f);
            panelRt.pivot = new Vector2(0.5f, 0.5f);
            panelRt.sizeDelta = new Vector2(900f, 558f);

            // Header bar (1:1 Godot WardrobePanel: left recessed pill + centered title + right close '×')
            GameObject headerGo = DeepSeaThemeFactory.CreateUiObject("Header", panelRt);
            var headerRt = headerGo.GetComponent<RectTransform>();
            headerRt.anchorMin = new Vector2(0f, 1f);
            headerRt.anchorMax = new Vector2(1f, 1f);
            headerRt.pivot = new Vector2(0.5f, 1f);
            headerRt.anchoredPosition = new Vector2(0f, -18f);
            headerRt.sizeDelta = new Vector2(-48f, 36f);

            var title = DeepSeaThemeFactory.CreateLabel(
                "Title", headerRt, _uiCatalog, "深海换装衣橱", 26,
                DeepSeaThemeFactory.ColTitleJade, TextAlignmentOptions.Center, true, false);
            title.overflowMode = TextOverflowModes.Overflow;
            title.rectTransform.anchorMin = Vector2.zero;
            title.rectTransform.anchorMax = Vector2.one;
            title.rectTransform.offsetMin = Vector2.zero;
            title.rectTransform.offsetMax = Vector2.zero;

            Image headerPill = DeepSeaThemeFactory.CreateSlicedPanel(
                "UnlockedPillBox", headerRt, _uiCatalog != null ? _uiCatalog.statSlot : null, Color.white, false);
            _headerPillRt = headerPill.rectTransform;
            _headerPillRt.anchorMin = new Vector2(0f, 0.5f);
            _headerPillRt.anchorMax = new Vector2(0f, 0.5f);
            _headerPillRt.pivot = new Vector2(0f, 0.5f);
            _headerPillRt.anchoredPosition = Vector2.zero;
            _headerPillRt.sizeDelta = new Vector2(184f, 28f);

            _headerCountText = DeepSeaThemeFactory.CreateLabel(
                "UnlockedPill", _headerPillRt, _uiCatalog, "造型 1/6 · 成就 0/26", 13,
                DeepSeaThemeFactory.ColTextBone, TextAlignmentOptions.Center, false, false);
            _headerCountText.overflowMode = TextOverflowModes.Overflow;
            _headerCountText.rectTransform.anchorMin = Vector2.zero;
            _headerCountText.rectTransform.anchorMax = Vector2.one;
            _headerCountText.rectTransform.offsetMin = new Vector2(10f, 2f);
            _headerCountText.rectTransform.offsetMax = new Vector2(-10f, -2f);

            Button backBtn = DeepSeaThemeFactory.CreatePixelButton(
                "BackBtn", headerRt, _uiCatalog, "×", "slate", 14, () => Close(), _audio);
            var backRt = backBtn.GetComponent<RectTransform>();
            backRt.anchorMin = new Vector2(1f, 0.5f);
            backRt.anchorMax = new Vector2(1f, 0.5f);
            backRt.pivot = new Vector2(1f, 0.5f);
            backRt.anchoredPosition = Vector2.zero;
            backRt.sizeDelta = new Vector2(30f, 28f);

            RectTransform divRt = DeepSeaThemeFactory.CreateDivider("Divider", panelRt);
            divRt.anchorMin = new Vector2(0f, 1f);
            divRt.anchorMax = new Vector2(1f, 1f);
            divRt.pivot = new Vector2(0.5f, 1f);
            divRt.anchoredPosition = new Vector2(0f, -60f);
            divRt.sizeDelta = new Vector2(-48f, 2f);

            // Left Preview Column (404px wide matching Godot WardrobePanel)
            GameObject leftCol = DeepSeaThemeFactory.CreateUiObject("LeftColumn", panelRt);
            var leftRt = leftCol.GetComponent<RectTransform>();
            leftRt.anchorMin = new Vector2(0f, 0f);
            leftRt.anchorMax = new Vector2(0f, 1f);
            leftRt.pivot = new Vector2(0f, 0.5f);
            leftRt.anchoredPosition = new Vector2(24f, -12f);
            leftRt.sizeDelta = new Vector2(404f, -118f);

            BuildStagePreview(leftRt);

            _skinTitleText = DeepSeaThemeFactory.CreateLabel(
                "SkinTitle", leftRt, _uiCatalog, "", 22, DeepSeaThemeFactory.ColAccentGold, TextAlignmentOptions.Left, true, false);
            _skinTitleText.overflowMode = TextOverflowModes.Overflow;
            _skinTitleText.rectTransform.anchorMin = new Vector2(0f, 1f);
            _skinTitleText.rectTransform.anchorMax = new Vector2(1f, 1f);
            _skinTitleText.rectTransform.pivot = new Vector2(0.5f, 1f);
            _skinTitleText.rectTransform.anchoredPosition = new Vector2(0f, -264f);
            _skinTitleText.rectTransform.sizeDelta = new Vector2(0f, 26f);

            _skinDescText = DeepSeaThemeFactory.CreateLabel(
                "SkinDesc", leftRt, _uiCatalog, "", 13, DeepSeaThemeFactory.ColTextBone, TextAlignmentOptions.TopLeft, false);
            _skinDescText.rectTransform.anchorMin = new Vector2(0f, 1f);
            _skinDescText.rectTransform.anchorMax = new Vector2(1f, 1f);
            _skinDescText.rectTransform.pivot = new Vector2(0.5f, 1f);
            _skinDescText.rectTransform.anchoredPosition = new Vector2(0f, -294f);
            _skinDescText.rectTransform.sizeDelta = new Vector2(0f, 34f);

            // Condition Progress Slot (recessed slate matching Godot DeepSeaTheme)
            Image condSlot = DeepSeaThemeFactory.CreateSlicedPanel(
                "CondSlot", leftRt, _uiCatalog != null ? (_uiCatalog.statSlot != null ? _uiCatalog.statSlot : _uiCatalog.slotSlate) : null, Color.white, false);
            var condRt = condSlot.rectTransform;
            condRt.anchorMin = new Vector2(0f, 1f);
            condRt.anchorMax = new Vector2(1f, 1f);
            condRt.pivot = new Vector2(0.5f, 1f);
            condRt.anchoredPosition = new Vector2(0f, -332f);
            condRt.sizeDelta = new Vector2(0f, 54f);

            _condText = DeepSeaThemeFactory.CreateLabel(
                "CondText", condRt, _uiCatalog, "", 13, DeepSeaThemeFactory.ColTextMuted, TextAlignmentOptions.Left, false, false);
            _condText.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            _condText.rectTransform.anchorMax = new Vector2(0.76f, 1f);
            _condText.rectTransform.offsetMin = new Vector2(10f, 2f);
            _condText.rectTransform.offsetMax = new Vector2(0f, -5f);

            _progText = DeepSeaThemeFactory.CreateLabel(
                "ProgText", condRt, _uiCatalog, "", 13, DeepSeaThemeFactory.ColTextBone, TextAlignmentOptions.Right, false, false);
            _progText.rectTransform.anchorMin = new Vector2(0.74f, 0.5f);
            _progText.rectTransform.anchorMax = new Vector2(1f, 1f);
            _progText.rectTransform.offsetMin = new Vector2(0f, 2f);
            _progText.rectTransform.offsetMax = new Vector2(-10f, -5f);

            Image barBg = DeepSeaThemeFactory.CreateSlicedPanel("ProgBg", condRt, null, new Color(0.02f, 0.04f, 0.08f, 0.98f), false);
            var barBgRt = barBg.rectTransform;
            barBgRt.anchorMin = new Vector2(0f, 0f);
            barBgRt.anchorMax = new Vector2(1f, 0f);
            barBgRt.pivot = new Vector2(0.5f, 0f);
            barBgRt.anchoredPosition = new Vector2(0f, 10f);
            barBgRt.sizeDelta = new Vector2(-20f, 12f);

            RectTransform barPitRt = DeepSeaThemeFactory.CreateFullRect("Pit", barBgRt);
            barPitRt.offsetMin = new Vector2(2f, 2f);
            barPitRt.offsetMax = new Vector2(-2f, -2f);

            _progFillImg = DeepSeaThemeFactory.CreateSlicedPanel("ProgFill", barPitRt, null, new Color(0.26f, 0.78f, 0.58f, 1f), false);
            _progFillRt = _progFillImg.rectTransform;
            _progFillRt.anchorMin = Vector2.zero;
            _progFillRt.anchorMax = new Vector2(0f, 1f);
            _progFillRt.offsetMin = Vector2.zero;
            _progFillRt.offsetMax = Vector2.zero;

            _progSpecImg = DeepSeaThemeFactory.CreateSlicedPanel("Spec", _progFillRt, null, new Color(0.64f, 0.98f, 0.78f, 1f), false);
            _progSpecImg.rectTransform.anchorMin = new Vector2(0f, 1f);
            _progSpecImg.rectTransform.anchorMax = new Vector2(1f, 1f);
            _progSpecImg.rectTransform.pivot = new Vector2(0.5f, 1f);
            _progSpecImg.rectTransform.offsetMin = new Vector2(0f, -2.5f);
            _progSpecImg.rectTransform.offsetMax = Vector2.zero;

            _equipBtn = DeepSeaThemeFactory.CreatePixelButton(
                "EquipBtn", leftRt, _uiCatalog, "穿戴出航 ▶", "amber", 15, OnEquipPressed, _audio, false);
            var eqRt = _equipBtn.GetComponent<RectTransform>();
            eqRt.anchorMin = new Vector2(0f, 1f);
            eqRt.anchorMax = new Vector2(0f, 1f);
            eqRt.pivot = new Vector2(0f, 1f);
            eqRt.anchoredPosition = new Vector2(0f, -394f);
            eqRt.sizeDelta = new Vector2(236f, 40f);

            // Right 3x2 Portrait Grid (138x158 cards, 12px spacing matching Godot WardrobePanel.gd)
            GameObject gridGo = DeepSeaThemeFactory.CreateUiObject("RightGrid", panelRt);
            var gridRt = gridGo.GetComponent<RectTransform>();
            gridRt.anchorMin = new Vector2(1f, 0.5f);
            gridRt.anchorMax = new Vector2(1f, 0.5f);
            gridRt.pivot = new Vector2(1f, 0.5f);
            gridRt.anchoredPosition = new Vector2(-24f, -14f);
            gridRt.sizeDelta = new Vector2(438f, 328f);

            var glg = gridGo.AddComponent<GridLayoutGroup>();
            glg.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            glg.constraintCount = 3;
            glg.cellSize = new Vector2(138f, 158f);
            glg.spacing = new Vector2(12f, 12f);
            glg.childAlignment = TextAnchor.MiddleCenter;

            for (int i = 0; i < 6; i++)
            {
                BuildPortraitCard(gridRt, i);
            }

            // Keycap Footer (1:1 Godot Fig 1)
            RectTransform footerRt = DeepSeaThemeFactory.CreateKeycapFooter("Footer", panelRt, _uiCatalog, new[]
            {
                ("方向键", "挑选造型", false),
                ("E / Enter", "换上出战", true),
                ("ESC", "返回", false)
            }).GetComponent<RectTransform>();
            footerRt.anchorMin = new Vector2(0.5f, 0f);
            footerRt.anchorMax = new Vector2(0.5f, 0f);
            footerRt.pivot = new Vector2(0.5f, 0f);
            footerRt.anchoredPosition = new Vector2(0f, 14f);
        }

        private static void EnsureStageBackdropSprites()
        {
            if (_stageGradSprite == null)
            {
                var tex = new Texture2D(4, 128, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                Color topCol = new Color(0.075f, 0.220f, 0.365f, 1f);
                Color midCol = new Color(0.042f, 0.132f, 0.238f, 1f);
                Color botCol = new Color(0.024f, 0.068f, 0.135f, 1f);
                for (int y = 0; y < 128; y++)
                {
                    float tTopDown = 1f - (y / 127f);
                    Color c = tTopDown < 0.56f
                        ? Color.Lerp(topCol, midCol, tTopDown / 0.56f)
                        : Color.Lerp(midCol, botCol, (tTopDown - 0.56f) / 0.44f);
                    for (int x = 0; x < 4; x++) tex.SetPixel(x, y, c);
                }
                tex.Apply();
                _stageGradSprite = Sprite.Create(tex, new Rect(0, 0, 4, 128), new Vector2(0.5f, 0.5f), 100f);
            }

            if (_stageSpotSprite == null)
            {
                const int sz = 128;
                var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                Color c0 = new Color(0.36f, 0.80f, 1.0f, 0.30f);
                Color c1 = new Color(0.20f, 0.56f, 0.82f, 0.10f);
                Color c2 = new Color(0.10f, 0.30f, 0.50f, 0f);
                for (int y = 0; y < sz; y++)
                {
                    float v = 1f - (y / (float)(sz - 1));
                    for (int x = 0; x < sz; x++)
                    {
                        float u = x / (float)(sz - 1);
                        float d = Mathf.Clamp01(Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.38f)) / 0.56f);
                        Color c = d < 0.5f ? Color.Lerp(c0, c1, d * 2f) : Color.Lerp(c1, c2, (d - 0.5f) * 2f);
                        tex.SetPixel(x, y, c);
                    }
                }
                tex.Apply();
                _stageSpotSprite = Sprite.Create(tex, new Rect(0, 0, sz, sz), new Vector2(0.5f, 0.5f), 100f);
            }
        }

        private void BuildStagePreview(Transform leftRt)
        {
            EnsureStageBackdropSprites();

            GameObject stageGo = DeepSeaThemeFactory.CreateUiObject("Stage", leftRt);
            var stageRt = stageGo.GetComponent<RectTransform>();
            stageRt.anchorMin = new Vector2(0f, 1f);
            stageRt.anchorMax = new Vector2(1f, 1f);
            stageRt.pivot = new Vector2(0.5f, 1f);
            stageRt.anchoredPosition = Vector2.zero;
            stageRt.sizeDelta = new Vector2(0f, 258f);

            GameObject stageBgGo = DeepSeaThemeFactory.CreateUiObject("StageBg", stageRt);
            var bgRt = stageBgGo.GetComponent<RectTransform>();
            bgRt.anchorMin = Vector2.zero;
            bgRt.anchorMax = Vector2.one;
            bgRt.offsetMin = new Vector2(10f, 10f);
            bgRt.offsetMax = new Vector2(-10f, -10f);
            Image bgMask = stageBgGo.AddComponent<Image>();
            bgMask.sprite = DeepSeaThemeFactory.WhitePixelSprite;
            bgMask.color = new Color(0.024f, 0.068f, 0.135f, 1f);
            bgMask.raycastTarget = false;
            stageBgGo.AddComponent<RectMask2D>();

            // Clean deep-sea gradient + radial spotlight matching Godot WardrobePanel.gd
            Image gradImg = DeepSeaThemeFactory.CreateFullRect("Grad", bgRt).gameObject.AddComponent<Image>();
            gradImg.sprite = _stageGradSprite;
            gradImg.raycastTarget = false;

            Image spotImg = DeepSeaThemeFactory.CreateFullRect("Spotlight", bgRt).gameObject.AddComponent<Image>();
            spotImg.sprite = _stageSpotSprite;
            spotImg.raycastTarget = false;

            // 3-layer stone platform ledge at bottom (exact Godot floor_rect / top_face / cyan rim)
            Image floorImg = DeepSeaThemeFactory.CreateSlicedPanel("Floor", bgRt, null, new Color(0.052f, 0.105f, 0.185f, 0.98f), false);
            floorImg.rectTransform.anchorMin = new Vector2(0f, 0f);
            floorImg.rectTransform.anchorMax = new Vector2(1f, 0f);
            floorImg.rectTransform.pivot = new Vector2(0.5f, 0f);
            floorImg.rectTransform.sizeDelta = new Vector2(0f, 38f);

            Image floorTopFace = DeepSeaThemeFactory.CreateSlicedPanel("FloorTopFace", bgRt, null, new Color(0.11f, 0.24f, 0.38f, 0.98f), false);
            floorTopFace.rectTransform.anchorMin = new Vector2(0f, 0f);
            floorTopFace.rectTransform.anchorMax = new Vector2(1f, 0f);
            floorTopFace.rectTransform.pivot = new Vector2(0.5f, 0f);
            floorTopFace.rectTransform.anchoredPosition = new Vector2(0f, 24f);
            floorTopFace.rectTransform.sizeDelta = new Vector2(0f, 14f);

            Image floorRim = DeepSeaThemeFactory.CreateSlicedPanel("FloorRim", bgRt, null, new Color(0.38f, 0.82f, 0.98f, 0.65f), false);
            floorRim.rectTransform.anchorMin = new Vector2(0f, 0f);
            floorRim.rectTransform.anchorMax = new Vector2(1f, 0f);
            floorRim.rectTransform.pivot = new Vector2(0.5f, 0f);
            floorRim.rectTransform.anchoredPosition = new Vector2(0f, 38f);
            floorRim.rectTransform.sizeDelta = new Vector2(0f, 2f);

            // Floating ambient bubbles
            Sprite bubbleSpr = _uiCatalog != null ? _uiCatalog.introBubbleSprite : null;
            for (int i = 0; i < _bubbles.Length; i++)
            {
                GameObject bGo = DeepSeaThemeFactory.CreateUiObject($"Bubble_{i}", bgRt);
                var bImg = bGo.AddComponent<Image>();
                bImg.sprite = bubbleSpr != null ? bubbleSpr : DeepSeaThemeFactory.WhitePixelSprite;
                bImg.color = new Color(0.76f, 0.94f, 1f, 0.28f);
                bImg.raycastTarget = false;
                float sz = 8f + (i * 5) % 9;
                bImg.rectTransform.anchorMin = Vector2.zero;
                bImg.rectTransform.anchorMax = Vector2.zero;
                bImg.rectTransform.sizeDelta = new Vector2(sz, sz);
                _bubbleBaseX[i] = 28f + i * 60f;
                _bubbleY[i] = 30f + (i * 57) % 165;
                _bubbleSpd[i] = 16f + (i % 3) * 6f;
                _bubblePhase[i] = i * 1.3f;
                bImg.rectTransform.anchoredPosition = new Vector2(_bubbleBaseX[i], _bubbleY[i]);
                _bubbles[i] = bImg;
            }

            // Full illustration preview (centered horizontally inside stage with breathing space matching Godot Fig 1)
            GameObject prevGo = DeepSeaThemeFactory.CreateUiObject("PreviewSprite", bgRt);
            _previewImage = prevGo.AddComponent<Image>();
            _previewImage.preserveAspect = true;
            _previewImage.raycastTarget = false;
            _previewRt = _previewImage.rectTransform;
            _previewRt.anchorMin = Vector2.zero;
            _previewRt.anchorMax = Vector2.one;
            _previewRt.offsetMin = new Vector2(0f, 32f);
            _previewRt.offsetMax = new Vector2(0f, -10f);

            // Mini runner standing cleanly on the stone ledge at bottom-left
            GameObject miniGo = DeepSeaThemeFactory.CreateUiObject("MiniRunner", bgRt);
            _miniRunnerImage = miniGo.AddComponent<Image>();
            _miniRunnerImage.preserveAspect = true;
            _miniRunnerImage.raycastTarget = false;
            var mRt = _miniRunnerImage.rectTransform;
            mRt.anchorMin = Vector2.zero;
            mRt.anchorMax = Vector2.zero;
            mRt.pivot = new Vector2(0.5f, 0f);
            mRt.sizeDelta = new Vector2(68f, 68f);
            mRt.anchoredPosition = new Vector2(MiniRunnerX, MiniRunnerFloorY);

            // Lock stamp (deterministic pill)
            Image lockPill = DeepSeaThemeFactory.CreateSlicedPanel(
                "LockStamp", bgRt, _uiCatalog != null ? _uiCatalog.slotSlate : null, new Color(0.08f, 0.14f, 0.22f, 0.94f), false);
            lockPill.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            lockPill.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            lockPill.rectTransform.sizeDelta = new Vector2(188f, 34f);
            TMP_Text lockLbl = DeepSeaThemeFactory.CreateLabel("Txt", lockPill.transform, _uiCatalog, "尚未解锁 · 神秘剪影", 13,
                DeepSeaThemeFactory.ColTextBone, TextAlignmentOptions.Center, false, false);
            lockLbl.rectTransform.anchorMin = Vector2.zero;
            lockLbl.rectTransform.anchorMax = Vector2.one;
            lockLbl.rectTransform.offsetMin = new Vector2(8f, 2f);
            lockLbl.rectTransform.offsetMax = new Vector2(-8f, -2f);
            _lockStampGo = lockPill.gameObject;

            // Top-right badge cleanly inside stone stage frame (sized deterministically without ContentSizeFitter)
            _badgePanel = DeepSeaThemeFactory.CreateSlicedPanel(
                "BadgePanel", bgRt, _uiCatalog != null ? _uiCatalog.slotSlate : null, Color.white, false);
            _badgePanel.rectTransform.anchorMin = new Vector2(1f, 1f);
            _badgePanel.rectTransform.anchorMax = new Vector2(1f, 1f);
            _badgePanel.rectTransform.pivot = new Vector2(1f, 1f);
            _badgePanel.rectTransform.anchoredPosition = new Vector2(-8f, -8f);
            _badgePanel.rectTransform.sizeDelta = new Vector2(116f, 24f);
            _badgeText = DeepSeaThemeFactory.CreateLabel(
                "BadgeTxt", _badgePanel.transform, _uiCatalog, "", 12, DeepSeaThemeFactory.ColTextBone, TextAlignmentOptions.Center, false, false);
            _badgeText.rectTransform.anchorMin = Vector2.zero;
            _badgeText.rectTransform.anchorMax = Vector2.one;
            _badgeText.rectTransform.offsetMin = new Vector2(8f, 2f);
            _badgeText.rectTransform.offsetMax = new Vector2(-8f, -2f);

            // Outer stone frame rim on top (true embedded viewport border like Godot StageRim)
            Image rim = DeepSeaThemeFactory.CreateSlicedPanel(
                "StageRim", stageRt, _uiCatalog != null ? _uiCatalog.stageFrame : null, Color.white, false);
            rim.rectTransform.anchorMin = Vector2.zero;
            rim.rectTransform.anchorMax = Vector2.one;
            rim.rectTransform.offsetMin = Vector2.zero;
            rim.rectTransform.offsetMax = Vector2.zero;
        }

        private void BuildPortraitCard(Transform parent, int index)
        {
            Image frame = DeepSeaThemeFactory.CreateSlicedPanel(
                $"Card_{index}", parent, _uiCatalog != null ? _uiCatalog.slotSlate : null, Color.white, true);
            Button btn = frame.gameObject.AddComponent<Button>();
            btn.targetGraphic = frame;
            btn.transition = Selectable.Transition.ColorTint;
            btn.colors = new ColorBlock
            {
                normalColor = Color.white,
                highlightedColor = new Color(1.06f, 1.12f, 1.18f, 1f),
                pressedColor = new Color(0.88f, 0.94f, 1f, 1f),
                selectedColor = Color.white,
                disabledColor = Color.white,
                colorMultiplier = 1f,
                fadeDuration = 0.08f
            };
            var nav = btn.navigation;
            nav.mode = Navigation.Mode.None;
            btn.navigation = nav;
            int idx = index;
            btn.onClick.AddListener(() =>
            {
                if (_selectedIndex == idx && _equipBtn != null && _equipBtn.interactable)
                {
                    OnEquipPressed();
                }
                else
                {
                    SelectCard(idx);
                }
            });
            DeepSeaThemeFactory.AddHoverHook(frame.gameObject, () =>
            {
                if (!_isOpen || _selectedIndex == idx) return;
                SelectCard(idx);
            });
            if (_audio != null)
            {
                var hook = frame.gameObject.AddComponent<UiButtonAudioHook>();
                hook.Initialize(btn, _audio);
            }

            var vlg = frame.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(10, 10, 8, 6);
            vlg.spacing = 5f;
            vlg.childAlignment = TextAnchor.UpperCenter;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            // Inner recessed portrait box (118x110 matching Godot WardrobePanel.gd av_box so 128x128 avatars center symmetrically)
            Image avBox = DeepSeaThemeFactory.CreateSlicedPanel(
                "AvBox", frame.transform, _uiCatalog != null ? _uiCatalog.statSlot : null, Color.white, false);
            var avBoxLe = avBox.gameObject.AddComponent<LayoutElement>();
            avBoxLe.preferredWidth = 118f;
            avBoxLe.preferredHeight = 110f;

            GameObject avGo = DeepSeaThemeFactory.CreateUiObject("Avatar", avBox.transform);
            Image avImg = avGo.AddComponent<Image>();
            avImg.preserveAspect = true;
            avImg.raycastTarget = false;
            var avRt = avImg.rectTransform;
            avRt.anchorMin = Vector2.zero;
            avRt.anchorMax = Vector2.one;
            avRt.offsetMin = new Vector2(4f, 4f);
            avRt.offsetMax = new Vector2(-4f, -4f);

            // Top-right corner compact status pill inside recessed portrait frame (sliced frame + deterministic size)
            Image tagBg = DeepSeaThemeFactory.CreateSlicedPanel(
                "Tag", avBox.transform, _uiCatalog != null ? _uiCatalog.slotSlate : null, Color.white, false);
            tagBg.rectTransform.anchorMin = new Vector2(1f, 1f);
            tagBg.rectTransform.anchorMax = new Vector2(1f, 1f);
            tagBg.rectTransform.pivot = new Vector2(1f, 1f);
            tagBg.rectTransform.anchoredPosition = new Vector2(-3f, -3f);
            tagBg.rectTransform.sizeDelta = new Vector2(46f, 20f);

            TMP_Text tagTxt = DeepSeaThemeFactory.CreateLabel("TagTxt", tagBg.transform, _uiCatalog, "", 10, DeepSeaThemeFactory.ColTitleJade, TextAlignmentOptions.Center, false, false);
            tagTxt.overflowMode = TextOverflowModes.Overflow;
            tagTxt.rectTransform.anchorMin = Vector2.zero;
            tagTxt.rectTransform.anchorMax = Vector2.one;
            tagTxt.rectTransform.offsetMin = new Vector2(3f, 1f);
            tagTxt.rectTransform.offsetMax = new Vector2(-3f, -1f);

            TMP_Text statTxt = DeepSeaThemeFactory.CreateLabel("LockTxt", avBox.transform, _uiCatalog, "", 11, DeepSeaThemeFactory.ColTextMuted, TextAlignmentOptions.Center, false, false);
            statTxt.rectTransform.anchorMin = new Vector2(0f, 0f);
            statTxt.rectTransform.anchorMax = new Vector2(1f, 0f);
            statTxt.rectTransform.pivot = new Vector2(0.5f, 0f);
            statTxt.rectTransform.anchoredPosition = new Vector2(0f, 4f);
            statTxt.rectTransform.sizeDelta = new Vector2(-8f, 16f);

            TMP_Text nameTxt = DeepSeaThemeFactory.CreateLabel("Name", frame.transform, _uiCatalog, "", 13, DeepSeaThemeFactory.ColTextBone, TextAlignmentOptions.Center, false, false);
            nameTxt.gameObject.AddComponent<LayoutElement>().preferredHeight = 20f;

            _cardFrames[index] = frame;
            _cardAvatars[index] = avImg;
            _cardNames[index] = nameTxt;
            _cardStatuses[index] = statTxt;
            _cardTagBgs[index] = tagBg;
            _cardTagTexts[index] = tagTxt;
        }

        private void SelectCard(int idx)
        {
            _selectedIndex = Mathf.Clamp(idx, 0, CoreCatalogs.Artworks.Count - 1);
            _audio?.PlaySfx("ui_move", -3.0f, 1.05f);
            RefreshAll();
        }

        private void RefreshAll()
        {
            int unlockedAchCount = _save != null ? _save.UnlockedAchievementCount : 0;
            string equipped = _save != null ? _save.Progress.equippedSkin : "default";
            int unlockedSkins = 0;

            for (int i = 0; i < CoreCatalogs.Artworks.Count && i < 6; i++)
            {
                ArtworkDef art = CoreCatalogs.Artworks[i];
                bool unlocked = _save != null ? _save.IsSkinUnlocked(art.Id) : art.UnlockAchievements == 0;
                if (unlocked) unlockedSkins++;
                bool isEquipped = unlocked && art.Playable && equipped == art.Id;
                bool isSelected = i == _selectedIndex;

                if (_uiCatalog != null)
                {
                    _cardFrames[i].sprite = isSelected
                        ? (_uiCatalog.slotSlateSelected != null ? _uiCatalog.slotSlateSelected : _uiCatalog.slotSlate)
                        : (isEquipped && _uiCatalog.slotSlateEquipped != null ? _uiCatalog.slotSlateEquipped : _uiCatalog.slotSlate);

                    SkinPortraitSprites spr = _uiCatalog.GetSkinPortrait(art.Id);
                    _cardAvatars[i].sprite = spr.avatar != null ? spr.avatar : spr.preview;
                }

                _cardAvatars[i].color = unlocked ? Color.white : new Color(0.03f, 0.08f, 0.16f, 0.94f);
                _cardNames[i].text = unlocked ? art.Name : "？？？";
                _cardNames[i].color = isSelected ? DeepSeaThemeFactory.ColAccentGold : DeepSeaThemeFactory.ColTextBone;

                if (isEquipped)
                {
                    _cardStatuses[i].text = string.Empty;
                    if (_uiCatalog != null && _uiCatalog.slotSlateEquipped != null) _cardTagBgs[i].sprite = _uiCatalog.slotSlateEquipped;
                    _cardTagBgs[i].color = Color.white;
                    _cardTagTexts[i].text = "★出战";
                    _cardTagTexts[i].color = DeepSeaThemeFactory.ColTitleJade;
                }
                else if (unlocked && art.Playable)
                {
                    _cardStatuses[i].text = string.Empty;
                    if (_uiCatalog != null && _uiCatalog.slotSlateSelected != null) _cardTagBgs[i].sprite = _uiCatalog.slotSlateSelected;
                    _cardTagBgs[i].color = Color.white;
                    _cardTagTexts[i].text = "实机";
                    _cardTagTexts[i].color = DeepSeaThemeFactory.ColAccentGold;
                }
                else if (unlocked)
                {
                    _cardStatuses[i].text = string.Empty;
                    if (_uiCatalog != null && _uiCatalog.slotSlate != null) _cardTagBgs[i].sprite = _uiCatalog.slotSlate;
                    _cardTagBgs[i].color = Color.white;
                    _cardTagTexts[i].text = "预览";
                    _cardTagTexts[i].color = DeepSeaThemeFactory.ColTextBone;
                }
                else
                {
                    _cardStatuses[i].text = string.Empty;
                    if (_uiCatalog != null && _uiCatalog.slotSlate != null) _cardTagBgs[i].sprite = _uiCatalog.slotSlate;
                    _cardTagBgs[i].color = Color.white;
                    _cardTagTexts[i].text = $"{art.UnlockAchievements}成就";
                    _cardTagTexts[i].color = DeepSeaThemeFactory.ColTextMuted;
                }
                DeepSeaThemeFactory.FitPillToText(_cardTagBgs[i].rectTransform, _cardTagTexts[i], 12f, 20f, 34f, 64f);
            }

            _headerCountText.text = $"造型 {unlockedSkins}/{CoreCatalogs.Artworks.Count} · 成就 {unlockedAchCount}/{CoreCatalogs.Achievements.Count}";
            if (_headerPillRt != null)
            {
                DeepSeaThemeFactory.FitPillToText(_headerPillRt, _headerCountText, 22f, 28f, 150f, 240f);
            }

            // Refresh Selected Stage
            ArtworkDef sel = CoreCatalogs.Artworks[Mathf.Clamp(_selectedIndex, 0, CoreCatalogs.Artworks.Count - 1)];
            bool selUnlocked = _save != null ? _save.IsSkinUnlocked(sel.Id) : sel.UnlockAchievements == 0;
            bool selEquipped = selUnlocked && sel.Playable && equipped == sel.Id;

            if (_uiCatalog != null)
            {
                SkinPortraitSprites selSpr = _uiCatalog.GetSkinPortrait(sel.Id);
                _previewImage.sprite = selSpr.preview != null ? selSpr.preview : selSpr.avatar;
            }
            _previewImage.color = selUnlocked ? Color.white : new Color(0.03f, 0.08f, 0.16f, 0.95f);
            _lockStampGo.SetActive(!selUnlocked);
            _miniRunnerImage.gameObject.SetActive(selUnlocked && sel.Playable);

            _skinTitleText.text = selUnlocked ? sel.Name : "神秘深海造型";
            _skinTitleText.color = DeepSeaThemeFactory.ColAccentGold;
            _skinDescText.text = selUnlocked ? sel.Desc : $"解锁条件：累计达成 {sel.UnlockAchievements} 项成就后显形。";

            int req = Mathf.Max(1, sel.UnlockAchievements);
            float ratio = selUnlocked ? 1f : Mathf.Clamp01((float)unlockedAchCount / req);
            _condText.text = !selUnlocked
                ? "成就里程碑"
                : (sel.UnlockAchievements <= 0 ? "初始伙伴" : "成就条件已达成");
            _progText.text = sel.UnlockAchievements <= 0 ? "已就绪" : $"{unlockedAchCount} / {sel.UnlockAchievements}";
            _progText.color = selUnlocked ? DeepSeaThemeFactory.ColTitleJade : DeepSeaThemeFactory.ColTextBone;
            _progFillRt.anchorMax = new Vector2(ratio, 1f);
            _progFillImg.color = selUnlocked ? new Color(0.26f, 0.78f, 0.58f, 1f) : new Color(0.20f, 0.66f, 0.88f, 1f);
            if (_progSpecImg != null)
            {
                _progSpecImg.color = selUnlocked ? new Color(0.64f, 0.98f, 0.78f, 1f) : new Color(0.56f, 0.94f, 1.0f, 1f);
            }

            if (!selUnlocked)
            {
                if (_uiCatalog != null && _uiCatalog.slotSlate != null) _badgePanel.sprite = _uiCatalog.slotSlate;
                _badgePanel.color = Color.white;
                _badgeText.text = "未解锁";
                _badgeText.color = DeepSeaThemeFactory.ColTextMuted;
            }
            else if (selEquipped)
            {
                if (_uiCatalog != null && _uiCatalog.slotSlateEquipped != null) _badgePanel.sprite = _uiCatalog.slotSlateEquipped;
                _badgePanel.color = Color.white;
                _badgeText.text = "★ 当前出战";
                _badgeText.color = DeepSeaThemeFactory.ColTitleJade;
            }
            else if (sel.Playable)
            {
                if (_uiCatalog != null && _uiCatalog.slotSlateSelected != null) _badgePanel.sprite = _uiCatalog.slotSlateSelected;
                _badgePanel.color = Color.white;
                _badgeText.text = "✓ 已实装实机";
                _badgeText.color = DeepSeaThemeFactory.ColAccentGold;
            }
            else
            {
                if (_uiCatalog != null && _uiCatalog.slotSlate != null) _badgePanel.sprite = _uiCatalog.slotSlate;
                _badgePanel.color = Color.white;
                _badgeText.text = "❖ 造型预览";
                _badgeText.color = DeepSeaThemeFactory.ColTextBone;
            }
            DeepSeaThemeFactory.FitPillToText(_badgePanel.rectTransform, _badgeText, 20f, 24f, 68f, 156f);

            if (selEquipped)
            {
                _equipBtn.interactable = false;
                DeepSeaThemeFactory.SetButtonText(_equipBtn, "✓ 当前已穿戴");
                DeepSeaThemeFactory.SetButtonFamily(_equipBtn, _uiCatalog, "slate");
            }
            else if (selUnlocked && sel.Playable)
            {
                _equipBtn.interactable = true;
                DeepSeaThemeFactory.SetButtonText(_equipBtn, "穿戴出航 ▶");
                DeepSeaThemeFactory.SetButtonFamily(_equipBtn, _uiCatalog, "amber");
            }
            else if (selUnlocked)
            {
                _equipBtn.interactable = false;
                DeepSeaThemeFactory.SetButtonText(_equipBtn, "实机动作制作中");
                DeepSeaThemeFactory.SetButtonFamily(_equipBtn, _uiCatalog, "slate");
            }
            else
            {
                _equipBtn.interactable = false;
                DeepSeaThemeFactory.SetButtonText(_equipBtn, $"还差 {Mathf.Max(1, sel.UnlockAchievements - unlockedAchCount)} 项成就解锁");
                DeepSeaThemeFactory.SetButtonFamily(_equipBtn, _uiCatalog, "slate");
            }
        }

        private void OnEquipPressed()
        {
            if (_save == null) return;
            ArtworkDef sel = CoreCatalogs.Artworks[Mathf.Clamp(_selectedIndex, 0, CoreCatalogs.Artworks.Count - 1)];
            if (!_save.CanEquipSkin(sel.Id))
            {
                _audio?.PlaySfx("ui_move", -4.0f, 0.85f);
                return;
            }
            if (_save.SetEquippedSkin(sel.Id))
            {
                _audio?.PlaySfx("ui_confirm", -1.0f, 1.05f);
                OnSkinEquipped?.Invoke(sel.Id);
                RefreshAll();
            }
        }
    }
}
