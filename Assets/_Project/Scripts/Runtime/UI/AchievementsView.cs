using System;
using System.Collections.Generic;
using ChubbyWhale.Config;
using ChubbyWhale.Services;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ChubbyWhale.UI
{
    /// <summary>
    /// Deep-sea Achievements Gallery modal with overall milestone tracker, category filter tabs,
    /// and a 2-column scrollable grid of all 26 achievements.
    /// </summary>
    public sealed class AchievementsView : MonoBehaviour
    {
        private static readonly string[] CategoryTabs = { "全部", "历程", "技巧", "追击", "Boss", "小店", "彩蛋" };

        private sealed class CardRefs
        {
            public string AchId;
            public string Tag;
            public GameObject Root;
            public Image CardFrame;
            public Image BadgeIcon;
            public TMP_Text NameText;
            public TMP_Text StatusText;
            public RectTransform BarFillRt;
            public Image BarFillImg;
            public TMP_Text ProgText;
        }

        private static readonly Dictionary<string, Sprite> CachedBadgeSprites = new Dictionary<string, Sprite>();

        public event Action OnClosed;

        private SaveService _save;
        private AudioService _audio;
        private UiSpriteCatalogSO _uiCatalog;

        private bool _isOpen;
        private int _openedFrame = -1;
        private int _selectedTabIndex;

        private TMP_Text _summaryText;
        private RectTransform _totalBarFillRt;
        private ScrollRect _scrollRect;
        private readonly Button[] _tabButtons = new Button[CategoryTabs.Length];
        private readonly TMP_Text[] _tabLabels = new TMP_Text[CategoryTabs.Length];
        private readonly List<CardRefs> _cards = new List<CardRefs>(32);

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
            _selectedTabIndex = 0;
            if (_scrollRect != null) _scrollRect.verticalNormalizedPosition = 1f;
            RefreshAll();
            if (_scrollRect != null && _scrollRect.content != null)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(_scrollRect.content);
            }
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
            if (!_isOpen || Time.frameCount == _openedFrame) return;

            if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.Return)
                || Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetKeyDown(KeyCode.Space))
            {
                Close();
                return;
            }

            if (Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.A))
            {
                SelectTab((_selectedTabIndex + CategoryTabs.Length - 1) % CategoryTabs.Length);
            }
            else if (Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.D))
            {
                SelectTab((_selectedTabIndex + 1) % CategoryTabs.Length);
            }
            else if (_scrollRect != null)
            {
                if (Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.S))
                {
                    _scrollRect.verticalNormalizedPosition = Mathf.Clamp01(_scrollRect.verticalNormalizedPosition - 0.14f);
                }
                else if (Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.W))
                {
                    _scrollRect.verticalNormalizedPosition = Mathf.Clamp01(_scrollRect.verticalNormalizedPosition + 0.14f);
                }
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
            panelRt.sizeDelta = new Vector2(936f, 610f);

            // Header row: centered title + right close button matching Godot AchievementsPanel.gd
            GameObject headerGo = DeepSeaThemeFactory.CreateUiObject("Header", panelRt);
            var headerRt = headerGo.GetComponent<RectTransform>();
            headerRt.anchorMin = new Vector2(0f, 1f);
            headerRt.anchorMax = new Vector2(1f, 1f);
            headerRt.pivot = new Vector2(0.5f, 1f);
            headerRt.anchoredPosition = new Vector2(0f, -18f);
            headerRt.sizeDelta = new Vector2(-48f, 36f);

            var title = DeepSeaThemeFactory.CreateLabel(
                "Title", headerRt, _uiCatalog, "深海成就图鉴", 24, DeepSeaThemeFactory.ColTitleJade, TextAlignmentOptions.Center, true, false);
            title.rectTransform.anchorMin = Vector2.zero;
            title.rectTransform.anchorMax = Vector2.one;
            title.rectTransform.offsetMin = Vector2.zero;
            title.rectTransform.offsetMax = Vector2.zero;

            Button backBtn = DeepSeaThemeFactory.CreatePixelButton(
                "BackBtn", headerRt, _uiCatalog, "×", "slate", 15, () => Close(), _audio);
            var backRt = backBtn.GetComponent<RectTransform>();
            backRt.anchorMin = new Vector2(1f, 0.5f);
            backRt.anchorMax = new Vector2(1f, 0.5f);
            backRt.pivot = new Vector2(1f, 0.5f);
            backRt.anchoredPosition = Vector2.zero;
            backRt.sizeDelta = new Vector2(34f, 30f);

            RectTransform divRt = DeepSeaThemeFactory.CreateDivider("Divider", panelRt);
            divRt.anchorMin = new Vector2(0f, 1f);
            divRt.anchorMax = new Vector2(1f, 1f);
            divRt.pivot = new Vector2(0.5f, 1f);
            divRt.anchoredPosition = new Vector2(0f, -60f);
            divRt.sizeDelta = new Vector2(-48f, 2f);

            // Centered summary stats + milestone hint matching Godot AchievementsPanel.gd
            _summaryText = DeepSeaThemeFactory.CreateLabel(
                "SummaryText", panelRt, _uiCatalog, "", 13, DeepSeaThemeFactory.ColTextBone, TextAlignmentOptions.Center, false, false);
            _summaryText.enableAutoSizing = true;
            _summaryText.fontSizeMin = 10f;
            _summaryText.fontSizeMax = 13f;
            _summaryText.rectTransform.anchorMin = new Vector2(0f, 1f);
            _summaryText.rectTransform.anchorMax = new Vector2(1f, 1f);
            _summaryText.rectTransform.pivot = new Vector2(0.5f, 1f);
            _summaryText.rectTransform.anchoredPosition = new Vector2(0f, -66f);
            _summaryText.rectTransform.sizeDelta = new Vector2(-48f, 22f);

            // Full-width total achievement bar
            Image totalBg = DeepSeaThemeFactory.CreateSlicedPanel("TotalBg", panelRt, null, new Color(0.02f, 0.05f, 0.09f, 0.95f), false);
            totalBg.rectTransform.anchorMin = new Vector2(0f, 1f);
            totalBg.rectTransform.anchorMax = new Vector2(1f, 1f);
            totalBg.rectTransform.pivot = new Vector2(0.5f, 1f);
            totalBg.rectTransform.anchoredPosition = new Vector2(0f, -92f);
            totalBg.rectTransform.sizeDelta = new Vector2(-48f, 8f);

            Image totalFill = DeepSeaThemeFactory.CreateSlicedPanel("TotalFill", totalBg.rectTransform, null, DeepSeaThemeFactory.ColAccentGold, false);
            _totalBarFillRt = totalFill.rectTransform;
            _totalBarFillRt.anchorMin = Vector2.zero;
            _totalBarFillRt.anchorMax = new Vector2(0f, 1f);
            _totalBarFillRt.offsetMin = Vector2.zero;
            _totalBarFillRt.offsetMax = Vector2.zero;

            // Category Tabs
            GameObject tabsGo = DeepSeaThemeFactory.CreateUiObject("Tabs", panelRt);
            var tabsRt = tabsGo.GetComponent<RectTransform>();
            tabsRt.anchorMin = new Vector2(0f, 1f);
            tabsRt.anchorMax = new Vector2(1f, 1f);
            tabsRt.pivot = new Vector2(0.5f, 1f);
            tabsRt.anchoredPosition = new Vector2(0f, -108f);
            tabsRt.sizeDelta = new Vector2(-48f, 34f);

            var tabHlg = tabsGo.AddComponent<HorizontalLayoutGroup>();
            tabHlg.spacing = 8f;
            tabHlg.childControlWidth = true;
            tabHlg.childControlHeight = true;
            tabHlg.childForceExpandWidth = true;

            for (int i = 0; i < CategoryTabs.Length; i++)
            {
                int ti = i;
                Button tb = DeepSeaThemeFactory.CreatePixelButton(
                    $"Tab_{CategoryTabs[i]}", tabsRt, _uiCatalog, CategoryTabs[i], "slate", 13,
                    () => SelectTab(ti), _audio);
                _tabButtons[i] = tb;
                _tabLabels[i] = tb.GetComponentInChildren<TMP_Text>();
                if (_tabLabels[i] != null)
                {
                    _tabLabels[i].enableAutoSizing = true;
                    _tabLabels[i].fontSizeMin = 10f;
                    _tabLabels[i].fontSizeMax = 13f;
                }
            }

            // ScrollView with 2-Column Grid
            GameObject scrollGo = DeepSeaThemeFactory.CreateUiObject("ScrollArea", panelRt);
            var scrollRt = scrollGo.GetComponent<RectTransform>();
            scrollRt.anchorMin = new Vector2(0f, 0f);
            scrollRt.anchorMax = new Vector2(1f, 1f);
            scrollRt.offsetMin = new Vector2(24f, 54f);
            scrollRt.offsetMax = new Vector2(-24f, -154f);

            Image scrollBg = scrollGo.AddComponent<Image>();
            scrollBg.sprite = DeepSeaThemeFactory.WhitePixelSprite;
            scrollBg.color = new Color(0.02f, 0.05f, 0.08f, 0.45f);
            scrollGo.AddComponent<RectMask2D>();

            _scrollRect = scrollGo.AddComponent<ScrollRect>();
            _scrollRect.horizontal = false;
            _scrollRect.vertical = true;
            _scrollRect.scrollSensitivity = 32f;
            _scrollRect.movementType = ScrollRect.MovementType.Clamped;

            GameObject contentGo = DeepSeaThemeFactory.CreateUiObject("Content", scrollRt);
            var contentRt = contentGo.GetComponent<RectTransform>();
            contentRt.anchorMin = new Vector2(0f, 1f);
            contentRt.anchorMax = new Vector2(1f, 1f);
            contentRt.pivot = new Vector2(0.5f, 1f);
            contentRt.anchoredPosition = Vector2.zero;
            contentRt.sizeDelta = new Vector2(0f, 400f);

            var glg = contentGo.AddComponent<GridLayoutGroup>();
            glg.padding = new RectOffset(8, 8, 8, 8);
            glg.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            glg.constraintCount = 2;
            glg.cellSize = new Vector2(428f, 88f);
            glg.spacing = new Vector2(12f, 10f);

            var csf = contentGo.AddComponent<ContentSizeFitter>();
            csf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _scrollRect.content = contentRt;

            for (int i = 0; i < CoreCatalogs.Achievements.Count; i++)
            {
                BuildCard(contentRt, CoreCatalogs.Achievements[i]);
            }

            RectTransform footerRt = DeepSeaThemeFactory.CreateKeycapFooter("Footer", panelRt, _uiCatalog, new[]
            {
                ("←→", "切换分类", false),
                ("↑↓", "上下浏览", false),
                ("ESC", "返回设置", true)
            }).GetComponent<RectTransform>();
            footerRt.anchorMin = new Vector2(0.5f, 0f);
            footerRt.anchorMax = new Vector2(0.5f, 0f);
            footerRt.pivot = new Vector2(0.5f, 0f);
            footerRt.anchoredPosition = new Vector2(0f, 14f);
        }

        private void BuildCard(Transform parent, AchievementDef def)
        {
            Image frame = DeepSeaThemeFactory.CreateSlicedPanel(
                $"Ach_{def.Id}", parent, _uiCatalog != null ? _uiCatalog.slotSlate : null, Color.white, false);

            // Left circular metallic BadgeIcon (procedural 1:1 port of Godot AchievementsPanel BadgeIcon)
            GameObject badgeGo = DeepSeaThemeFactory.CreateUiObject("BadgeIcon", frame.transform);
            Image badgeIcon = badgeGo.AddComponent<Image>();
            badgeIcon.sprite = GetBadgeSprite(def.Tag, false);
            badgeIcon.preserveAspect = true;
            badgeIcon.raycastTarget = false;
            badgeIcon.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            badgeIcon.rectTransform.anchorMax = new Vector2(0f, 0.5f);
            badgeIcon.rectTransform.pivot = new Vector2(0f, 0.5f);
            badgeIcon.rectTransform.anchoredPosition = new Vector2(12f, 0f);
            badgeIcon.rectTransform.sizeDelta = new Vector2(48f, 48f);

            // Top row: Name + [Tag] + Status (separated cleanly to prevent long-name overlap)
            TMP_Text nameLbl = DeepSeaThemeFactory.CreateLabel(
                "Name", frame.transform, _uiCatalog, def.Name, 16, DeepSeaThemeFactory.ColTextBone, TextAlignmentOptions.Left, true, false);
            nameLbl.enableAutoSizing = true;
            nameLbl.fontSizeMin = 12f;
            nameLbl.fontSizeMax = 16f;
            nameLbl.rectTransform.anchorMin = new Vector2(0f, 1f);
            nameLbl.rectTransform.anchorMax = new Vector2(0.65f, 1f);
            nameLbl.rectTransform.offsetMin = new Vector2(70f, -28f);
            nameLbl.rectTransform.offsetMax = new Vector2(0f, -8f);

            TMP_Text statusLbl = DeepSeaThemeFactory.CreateLabel(
                "Status", frame.transform, _uiCatalog, $"[{def.Tag}]", 11, DeepSeaThemeFactory.ColTextMuted, TextAlignmentOptions.Right, false, false);
            statusLbl.rectTransform.anchorMin = new Vector2(0.66f, 1f);
            statusLbl.rectTransform.anchorMax = new Vector2(1f, 1f);
            statusLbl.rectTransform.offsetMin = new Vector2(0f, -28f);
            statusLbl.rectTransform.offsetMax = new Vector2(-12f, -8f);

            // Description
            TMP_Text descLbl = DeepSeaThemeFactory.CreateLabel(
                "Desc", frame.transform, _uiCatalog, def.Desc, 12, DeepSeaThemeFactory.ColTextMuted, TextAlignmentOptions.Left);
            descLbl.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            descLbl.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            descLbl.rectTransform.offsetMin = new Vector2(70f, -12f);
            descLbl.rectTransform.offsetMax = new Vector2(-12f, 10f);

            // Bottom progress bar + counter
            Image barBg = DeepSeaThemeFactory.CreateSlicedPanel("BarBg", frame.transform, null, new Color(0.02f, 0.05f, 0.08f, 0.95f), false);
            barBg.rectTransform.anchorMin = new Vector2(0f, 0f);
            barBg.rectTransform.anchorMax = new Vector2(1f, 0f);
            barBg.rectTransform.offsetMin = new Vector2(70f, 12f);
            barBg.rectTransform.offsetMax = new Vector2(-110f, 20f);

            Image barFill = DeepSeaThemeFactory.CreateSlicedPanel("BarFill", barBg.rectTransform, null, DeepSeaThemeFactory.ColTitleJade, false);
            barFill.rectTransform.anchorMin = Vector2.zero;
            barFill.rectTransform.anchorMax = new Vector2(0f, 1f);
            barFill.rectTransform.offsetMin = Vector2.zero;
            barFill.rectTransform.offsetMax = Vector2.zero;

            TMP_Text progLbl = DeepSeaThemeFactory.CreateLabel(
                "Prog", frame.transform, _uiCatalog, "", 12, DeepSeaThemeFactory.ColTextMuted, TextAlignmentOptions.Right, false, false);
            progLbl.overflowMode = TextOverflowModes.Overflow;
            progLbl.enableAutoSizing = true;
            progLbl.fontSizeMin = 10f;
            progLbl.fontSizeMax = 12f;
            progLbl.rectTransform.anchorMin = new Vector2(1f, 0f);
            progLbl.rectTransform.anchorMax = new Vector2(1f, 0f);
            progLbl.rectTransform.pivot = new Vector2(1f, 0f);
            progLbl.rectTransform.anchoredPosition = new Vector2(-12f, 8f);
            progLbl.rectTransform.sizeDelta = new Vector2(92f, 18f);

            _cards.Add(new CardRefs
            {
                AchId = def.Id,
                Tag = def.Tag,
                Root = frame.gameObject,
                CardFrame = frame,
                BadgeIcon = badgeIcon,
                NameText = nameLbl,
                StatusText = statusLbl,
                BarFillRt = barFill.rectTransform,
                BarFillImg = barFill,
                ProgText = progLbl
            });
        }

        private void SelectTab(int idx)
        {
            _selectedTabIndex = Mathf.Clamp(idx, 0, CategoryTabs.Length - 1);
            if (_scrollRect != null) _scrollRect.verticalNormalizedPosition = 1f;
            _audio?.PlaySfx("ui_move", -3.0f, 1.06f);
            RefreshAll();
            if (_scrollRect != null && _scrollRect.content != null)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(_scrollRect.content);
            }
        }

        private void RefreshAll()
        {
            int unlockedCount = _save != null ? _save.UnlockedAchievementCount : 0;
            int totalCount = CoreCatalogs.Achievements.Count;
            int pct = totalCount > 0 ? Mathf.RoundToInt(100f * unlockedCount / totalCount) : 0;
            _totalBarFillRt.anchorMax = new Vector2(totalCount > 0 ? Mathf.Clamp01((float)unlockedCount / totalCount) : 0f, 1f);

            ArtworkDef nextSkin = CoreCatalogs.GetNextLockedSkinMilestone(unlockedCount);
            string nextHint = nextSkin != null
                ? $"再解锁 {nextSkin.UnlockAchievements - unlockedCount} 项点亮「{nextSkin.Name}」"
                : "全部造型已达标";

            int distM = _save != null && _save.Progress != null ? _save.Progress.totalDistM : 0;
            int nearMiss = _save != null && _save.Progress != null ? _save.Progress.totalNearMisses : 0;
            int dashes = _save != null && _save.Progress != null ? _save.Progress.totalDashes : 0;

            _summaryText.text = $"成就达成 {unlockedCount} / {totalCount}（{pct}%）  ·  {nextHint}  ·  累计 {distM} m · 擦身 {nearMiss} 次 · 冲刺 {dashes} 次";
            _summaryText.color = nextSkin == null ? DeepSeaThemeFactory.ColAccentGold : DeepSeaThemeFactory.ColTextBone;

            for (int i = 0; i < _tabButtons.Length; i++)
            {
                string cat = CategoryTabs[i];
                int catTotal = 0;
                int catDone = 0;
                for (int k = 0; k < _cards.Count; k++)
                {
                    if (cat == "全部" || _cards[k].Tag == cat)
                    {
                        catTotal++;
                        if (_save != null && _save.IsAchievementUnlocked(_cards[k].AchId)) catDone++;
                    }
                }
                if (_tabLabels[i] != null)
                {
                    _tabLabels[i].text = cat == "全部" ? $"全部 ({catTotal})" : $"{cat} ({catDone}/{catTotal})";
                }
                DeepSeaThemeFactory.SetButtonFamily(_tabButtons[i], _uiCatalog, i == _selectedTabIndex ? "amber" : "slate");
            }

            string filterTag = CategoryTabs[_selectedTabIndex];
            for (int i = 0; i < _cards.Count; i++)
            {
                CardRefs c = _cards[i];
                bool match = filterTag == "全部" || c.Tag == filterTag;
                c.Root.SetActive(match);
                if (!match) continue;

                bool done = _save != null && _save.IsAchievementUnlocked(c.AchId);
                AchievementProgressInfo info = _save != null
                    ? _save.GetAchievementProgress(c.AchId)
                    : new AchievementProgressInfo(0, 1, 0, 0, false, 0f, "0/1");

                if (_uiCatalog != null)
                {
                    c.CardFrame.sprite = done && _uiCatalog.slotSlateEquipped != null ? _uiCatalog.slotSlateEquipped : _uiCatalog.slotSlate;
                }
                c.CardFrame.color = Color.white;
                c.NameText.color = done ? DeepSeaThemeFactory.ColAccentGold : DeepSeaThemeFactory.ColTextBone;
                c.StatusText.text = done ? $"[{c.Tag}] ✓ 已达成" : $"[{c.Tag}] 未解锁";
                c.StatusText.color = done ? DeepSeaThemeFactory.ColTitleJade : DeepSeaThemeFactory.ColTextMuted;
                c.BadgeIcon.sprite = GetBadgeSprite(c.Tag, done);
                c.BadgeIcon.color = Color.white;
                c.BarFillRt.anchorMax = new Vector2(info.Ratio, 1f);
                c.BarFillImg.color = done ? DeepSeaThemeFactory.ColTitleJade : new Color(0.28f, 0.56f, 0.54f, 0.95f);
                c.ProgText.text = info.Text;
                c.ProgText.color = done ? DeepSeaThemeFactory.ColTitleJade : DeepSeaThemeFactory.ColTextMuted;
            }
        }

        private static Sprite GetBadgeSprite(string tag, bool unlocked)
        {
            string key = $"{tag}_{(unlocked ? 1 : 0)}";
            if (CachedBadgeSprites.TryGetValue(key, out Sprite cached) && cached != null)
            {
                return cached;
            }

            const int size = 96;
            const float half = size * 0.5f;
            const float coordScale = 2f; // 48px Godot logical canvas -> 96px crisp texture
            const float outerR = 20.16f; // 0.42 * 48
            const float aa = 0.55f;

            Color bg = unlocked ? new Color(0.09f, 0.22f, 0.34f, 0.95f) : new Color(0.04f, 0.08f, 0.14f, 0.95f);
            Color ring = unlocked ? new Color(1.00f, 0.84f, 0.42f, 0.95f) : new Color(0.24f, 0.38f, 0.52f, 0.60f);
            Color fg = unlocked ? new Color(1.00f, 0.90f, 0.52f, 1.00f) : new Color(0.32f, 0.46f, 0.60f, 0.72f);
            Color acc = unlocked ? new Color(0.45f, 0.92f, 0.98f, 1.00f) : new Color(0.24f, 0.38f, 0.52f, 0.55f);
            Color pearlHi = unlocked ? new Color(1.00f, 0.98f, 0.90f, 0.90f) : bg;
            Color bossGem = unlocked ? new Color(0.95f, 0.25f, 0.42f, 1.00f) : bg;

            Vector2[] skillPoly =
            {
                new Vector2(-11f, 5f), new Vector2(-1f, -10f), new Vector2(3f, -1f),
                new Vector2(12f, -6f), new Vector2(2f, 10f), new Vector2(-3f, 2f)
            };
            Vector2[] chaseTri =
            {
                new Vector2(0f, -11f), new Vector2(11f, 9f), new Vector2(-11f, 9f)
            };
            Vector2[] bossCrown =
            {
                new Vector2(-11f, 7f), new Vector2(-10f, -7f), new Vector2(-4f, 0f),
                new Vector2(0f, -11f), new Vector2(4f, 0f), new Vector2(10f, -7f), new Vector2(11f, 7f)
            };
            Vector2[] compassStar =
            {
                new Vector2(0f, -12f), new Vector2(4f, -4f), new Vector2(12f, 0f), new Vector2(4f, 4f),
                new Vector2(0f, 12f), new Vector2(-4f, 4f), new Vector2(-12f, 0f), new Vector2(-4f, -4f)
            };

            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            var pixels = new Color32[size * size];

            for (int y = 0; y < size; y++)
            {
                // Invert Y so py matches Godot BadgeIcon coordinates (+Y downward from center)
                float py = (half - (y + 0.5f)) / coordScale;
                for (int x = 0; x < size; x++)
                {
                    float px = ((x + 0.5f) - half) / coordScale;
                    Vector2 p = new Vector2(px, py);
                    float dist = p.magnitude;

                    float circleAlpha = Mathf.Clamp01((outerR - dist + aa) / (2f * aa));
                    if (circleAlpha <= 0f)
                    {
                        pixels[y * size + x] = new Color32(0, 0, 0, 0);
                        continue;
                    }

                    Color col = new Color(bg.r, bg.g, bg.b, bg.a * circleAlpha);

                    switch (tag)
                    {
                        case "技巧":
                        {
                            float pSd = PolygonSignedDistance(p, skillPoly);
                            col = BlendCoverage(col, fg, CoverageFromSignedDist(pSd, aa));
                            float ang = Mathf.Atan2(py, px);
                            if (ang >= -Mathf.PI * 0.8f && ang <= -Mathf.PI * 0.15f)
                            {
                                float arcDist = Mathf.Abs(dist - outerR * 0.58f) - 1.0f;
                                col = BlendCoverage(col, acc, CoverageFromSignedDist(arcDist, aa));
                            }
                            break;
                        }
                        case "追击":
                        {
                            float triSd = PolygonSignedDistance(p, chaseTri);
                            col = BlendCoverage(col, fg, CoverageFromSignedDist(triSd, aa));
                            float lineSd = SegmentDistance(p, new Vector2(0f, -4f), new Vector2(0f, 2f)) - 1.25f;
                            col = BlendCoverage(col, bg, CoverageFromSignedDist(lineSd, aa));
                            float dotSd = Vector2.Distance(p, new Vector2(0f, 5.5f)) - 1.6f;
                            col = BlendCoverage(col, bg, CoverageFromSignedDist(dotSd, aa));
                            break;
                        }
                        case "彩蛋":
                        {
                            float orbSd = dist - 8.0f;
                            col = BlendCoverage(col, acc, CoverageFromSignedDist(orbSd, aa));
                            float haloSd = Mathf.Abs(dist - 11.0f) - 0.9f;
                            col = BlendCoverage(col, fg, CoverageFromSignedDist(haloSd, aa));
                            float specSd = Vector2.Distance(p, new Vector2(-2.5f, -2.5f)) - 2.2f;
                            col = BlendCoverage(col, pearlHi, CoverageFromSignedDist(specSd, aa));
                            break;
                        }
                        case "Boss":
                        {
                            float crownSd = PolygonSignedDistance(p, bossCrown);
                            col = BlendCoverage(col, fg, CoverageFromSignedDist(crownSd, aa));
                            float gemSd = Vector2.Distance(p, new Vector2(0f, 2f)) - 3.0f;
                            col = BlendCoverage(col, bossGem, CoverageFromSignedDist(gemSd, aa));
                            break;
                        }
                        case "小店":
                        {
                            Vector2 arcCenter = new Vector2(0f, 1f);
                            float bunDist = Vector2.Distance(p, arcCenter);
                            if (py <= 1.25f)
                            {
                                float domeSd = Mathf.Abs(bunDist - 10.0f) - 2.75f;
                                col = BlendCoverage(col, fg, CoverageFromSignedDist(domeSd, aa));
                            }
                            float pattySd = SegmentDistance(p, new Vector2(-11f, 2f), new Vector2(11f, 2f)) - 1.5f;
                            col = BlendCoverage(col, acc, CoverageFromSignedDist(pattySd, aa));
                            float botSd = SegmentDistance(p, new Vector2(-10f, 6.5f), new Vector2(10f, 6.5f)) - 1.6f;
                            col = BlendCoverage(col, fg, CoverageFromSignedDist(botSd, aa));
                            break;
                        }
                        default:
                        {
                            float starSd = PolygonSignedDistance(p, compassStar);
                            col = BlendCoverage(col, fg, CoverageFromSignedDist(starSd, aa));
                            float coreSd = dist - 3.0f;
                            col = BlendCoverage(col, acc, CoverageFromSignedDist(coreSd, aa));
                            break;
                        }
                    }

                    // Outer metallic ring drawn over edges
                    float ringSd = Mathf.Abs(dist - outerR) - 1.0f;
                    col = BlendCoverage(col, ring, CoverageFromSignedDist(ringSd, aa));
                    pixels[y * size + x] = col;
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply();
            var spr = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
            CachedBadgeSprites[key] = spr;
            return spr;
        }

        private static float CoverageFromSignedDist(float sd, float aa)
        {
            return Mathf.Clamp01((aa - sd) / (2f * aa));
        }

        private static Color BlendCoverage(Color dst, Color src, float coverage)
        {
            if (coverage <= 0f) return dst;
            float a = src.a * coverage;
            return new Color(
                Mathf.Lerp(dst.r, src.r, a),
                Mathf.Lerp(dst.g, src.g, a),
                Mathf.Lerp(dst.b, src.b, a),
                Mathf.Max(dst.a, a));
        }

        private static float SegmentDistance(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 pa = p - a;
            Vector2 ba = b - a;
            float denom = Vector2.Dot(ba, ba);
            float h = denom > 1e-6f ? Mathf.Clamp01(Vector2.Dot(pa, ba) / denom) : 0f;
            return (pa - ba * h).magnitude;
        }

        private static float PolygonSignedDistance(Vector2 p, Vector2[] pts)
        {
            float minDistSq = float.MaxValue;
            bool inside = false;
            int n = pts.Length;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                Vector2 a = pts[j];
                Vector2 b = pts[i];
                if (((a.y > p.y) != (b.y > p.y)) &&
                    (p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y + 1e-6f) + a.x))
                {
                    inside = !inside;
                }
                Vector2 pa = p - a;
                Vector2 ba = b - a;
                float denom = Vector2.Dot(ba, ba);
                float h = denom > 1e-6f ? Mathf.Clamp01(Vector2.Dot(pa, ba) / denom) : 0f;
                float dSq = (pa - ba * h).sqrMagnitude;
                if (dSq < minDistSq) minDistSq = dSq;
            }
            float d = Mathf.Sqrt(minDistSq);
            return inside ? -d : d;
        }
    }
}
