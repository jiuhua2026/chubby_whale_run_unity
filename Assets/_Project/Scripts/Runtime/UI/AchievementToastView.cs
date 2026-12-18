using System.Collections.Generic;
using ChubbyWhale.Config;
using ChubbyWhale.Services;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ChubbyWhale.UI
{
    /// <summary>
    /// Top slide-down achievement banner queuing unlocks smoothly using unscaledDeltaTime
    /// so active runs are never interrupted (mirrors Godot AchievementToast.gd).
    /// </summary>
    public sealed class AchievementToastView : MonoBehaviour
    {
        private const float HoldSec = 3.2f;
        private const float HiddenY = 96f;
        private const float ShownY = -56f;

        private struct QueuedToast
        {
            public AchievementDef ach;
            public string artworkId;
        }

        private readonly Queue<QueuedToast> _queue = new Queue<QueuedToast>();

        private SaveService _save;
        private AudioService _audio;
        private GameStateService _state;
        private UiSpriteCatalogSO _uiCatalog;

        private Canvas _canvas;
        private RectTransform _cardRt;
        private CanvasGroup _cardGroup;
        private TMP_Text _titleLabel;
        private TMP_Text _subLabel;

        private bool _showing;
        private float _stateTimer;
        private int _animPhase; // 0=idle, 1=in, 2=hold, 3=out

        public void Initialize(SaveService save, AudioService audio, UiSpriteCatalogSO uiCatalog, GameStateService state = null)
        {
            if (_save != null)
            {
                _save.OnAchievementUnlocked -= HandleAchievementUnlocked;
            }

            _save = save;
            _audio = audio;
            _state = state;
            _uiCatalog = uiCatalog;

            EnsureBuilt();
            if (_save != null)
            {
                _save.OnAchievementUnlocked += HandleAchievementUnlocked;
            }
        }

        private void OnDestroy()
        {
            if (_save != null)
            {
                _save.OnAchievementUnlocked -= HandleAchievementUnlocked;
            }
        }

        private void HandleAchievementUnlocked(AchievementDef ach, string artId)
        {
            if (ach == null) return;
            _queue.Enqueue(new QueuedToast { ach = ach, artworkId = artId ?? string.Empty });
            if (!_showing)
            {
                // In runs the result panel owns the single shared record/achievement cue.
                if (_state != null && _state.IsMenu) _audio?.PlaySfx("record", -3f);
                PopNext();
            }
        }

        private void Update()
        {
            if (!_showing || _cardRt == null)
            {
                return;
            }

            float dt = Time.unscaledDeltaTime;
            _stateTimer += dt;

            if (_animPhase == 1)
            {
                float u = Mathf.Clamp01(_stateTimer / 0.28f);
                const float c1 = 1.70158f;
                const float c3 = c1 + 1f;
                float u1 = u - 1f;
                float easeBackOut = 1f + c3 * u1 * u1 * u1 + c1 * u1 * u1;
                _cardRt.anchoredPosition = new Vector2(0f, Mathf.LerpUnclamped(HiddenY, ShownY, easeBackOut));
                _cardGroup.alpha = u;
                if (u >= 1f)
                {
                    _cardRt.anchoredPosition = new Vector2(0f, ShownY);
                    _animPhase = 2;
                    _stateTimer = 0f;
                }
            }
            else if (_animPhase == 2)
            {
                if (_stateTimer >= HoldSec)
                {
                    _animPhase = 3;
                    _stateTimer = 0f;
                }
            }
            else if (_animPhase == 3)
            {
                float u = Mathf.Clamp01(_stateTimer / 0.24f);
                float easeIn = u * u;
                _cardRt.anchoredPosition = new Vector2(0f, Mathf.Lerp(ShownY, HiddenY, easeIn));
                _cardGroup.alpha = 1f - u;
                if (u >= 1f)
                {
                    PopNext();
                }
            }
        }

        private void PopNext()
        {
            if (_queue.Count == 0)
            {
                _showing = false;
                _animPhase = 0;
                if (_cardRt != null) _cardRt.gameObject.SetActive(false);
                return;
            }

            QueuedToast item = _queue.Dequeue();
            _showing = true;
            _animPhase = 1;
            _stateTimer = 0f;

            _titleLabel.text = $"成就达成 · {item.ach.Name}";
            if (!string.IsNullOrEmpty(item.artworkId))
            {
                ArtworkDef art = CoreCatalogs.GetArtwork(item.artworkId);
                _subLabel.text = $"解锁新造型：{art?.Name ?? item.artworkId}（可在主菜单「换装」查看）";
            }
            else
            {
                string prefix = item.ach.Tag == "彩蛋" ? "彩蛋成就" : "深海成就";
                _subLabel.text = $"{prefix}已收录至「设置 → 成就图鉴」（{item.ach.Desc}）";
            }

            _cardRt.gameObject.SetActive(true);
            LayoutRebuilder.ForceRebuildLayoutImmediate(_cardRt);
            _cardRt.anchoredPosition = new Vector2(0f, HiddenY);
            _cardGroup.alpha = 0f;
        }

        private void EnsureBuilt()
        {
            if (_canvas != null) return;

            _canvas = DeepSeaThemeFactory.ConfigureScreenCanvas(gameObject, 210, addRaycaster: false);

            // Outer 2px gold frame hugging content (1:1 Godot AchievementToast.gd)
            Image bg = DeepSeaThemeFactory.CreateSlicedPanel(
                "ToastCard",
                transform,
                null,
                DeepSeaThemeFactory.ColAccentGold,
                raycastTarget: false);
            _cardRt = bg.rectTransform;
            _cardRt.anchorMin = new Vector2(0.5f, 1f);
            _cardRt.anchorMax = new Vector2(0.5f, 1f);
            _cardRt.pivot = new Vector2(0.5f, 1f);
            _cardRt.anchoredPosition = new Vector2(0f, HiddenY);
            _cardRt.sizeDelta = new Vector2(440f, 68f);

            var borderHlg = bg.gameObject.AddComponent<HorizontalLayoutGroup>();
            borderHlg.padding = new RectOffset(2, 2, 2, 2);
            borderHlg.childControlWidth = true;
            borderHlg.childControlHeight = true;
            borderHlg.childForceExpandWidth = true;
            borderHlg.childForceExpandHeight = true;

            var csf = bg.gameObject.AddComponent<ContentSizeFitter>();
            csf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _cardGroup = bg.gameObject.AddComponent<CanvasGroup>();
            _cardGroup.alpha = 0f;
            _cardGroup.blocksRaycasts = false;

            Image inner = DeepSeaThemeFactory.CreateSlicedPanel(
                "InnerBg",
                bg.transform,
                null,
                new Color(0.04f, 0.09f, 0.11f, 0.96f),
                raycastTarget: false);
            inner.gameObject.AddComponent<LayoutElement>().minWidth = 440f;

            var vlg = inner.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(18, 18, 10, 10);
            vlg.spacing = 3f;
            vlg.childAlignment = TextAnchor.MiddleCenter;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            _titleLabel = DeepSeaThemeFactory.CreateLabel(
                "Title",
                inner.transform,
                _uiCatalog,
                string.Empty,
                22,
                DeepSeaThemeFactory.ColAccentGold,
                TextAlignmentOptions.Center,
                forceDisplayFont: true,
                wordWrap: false);
            _titleLabel.overflowMode = TextOverflowModes.Overflow;

            _subLabel = DeepSeaThemeFactory.CreateLabel(
                "Sub",
                inner.transform,
                _uiCatalog,
                string.Empty,
                13,
                DeepSeaThemeFactory.ColTextBone,
                TextAlignmentOptions.Center,
                forceDisplayFont: false,
                wordWrap: false);
            _subLabel.overflowMode = TextOverflowModes.Overflow;

            _cardRt.gameObject.SetActive(false);
        }
    }
}
