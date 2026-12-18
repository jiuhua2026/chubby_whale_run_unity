using System;
using System.Collections.Generic;
using ChubbyWhale.Config;
using ChubbyWhale.Services;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ChubbyWhale.UI
{
    /// <summary>
    /// Deep-sea slate & cyan-amber UGUI builder helpers mirroring Godot DeepSeaTheme.gd.
    /// Produces crisp 9-slice panels, pixel buttons with hover/pressed states, keycap badges, and TMP text.
    /// </summary>
    public static class DeepSeaThemeFactory
    {
        public static readonly Color ColTextBone = new Color(0.96f, 0.98f, 0.96f, 1f);      // #f5faf5
        public static readonly Color ColTextBright = new Color(1.00f, 1.00f, 0.96f, 1f);    // #fffff5
        public static readonly Color ColTitleJade = new Color(0.49f, 0.94f, 0.87f, 1f);     // #7df0de
        public static readonly Color ColAccentGold = new Color(1.00f, 0.85f, 0.42f, 1f);    // #ffd96b
        public static readonly Color ColTextMuted = new Color(0.69f, 0.82f, 0.85f, 1f);     // #b0d1d9
        public static readonly Color ColTextDanger = new Color(1.00f, 0.48f, 0.50f, 1f);    // #ff7a80
        public static readonly Color ColTextDisabled = new Color(0.46f, 0.56f, 0.58f, 1f);
        public static readonly Color ColDimScrim = new Color(0.01f, 0.03f, 0.06f, 0.72f);

        private static Sprite _whiteSprite;
        private static readonly Dictionary<Material, Material> OutlineMaterialCache = new Dictionary<Material, Material>();
        private static readonly Dictionary<Material, Material> SubtleOutlineMaterialCache = new Dictionary<Material, Material>();

        public static Canvas ConfigureScreenCanvas(GameObject go, int sortingOrder, bool addRaycaster = true)
        {
            var canvas = go.GetComponent<Canvas>();
            if (canvas == null) canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingLayerName = "UI";
            canvas.sortingOrder = sortingOrder;

            var scaler = go.GetComponent<CanvasScaler>();
            if (scaler == null) scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(ResponsiveCanvasScaler.RefWidth, ResponsiveCanvasScaler.RefHeight);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1f;

            var resp = go.GetComponent<ResponsiveCanvasScaler>();
            if (resp == null) resp = go.AddComponent<ResponsiveCanvasScaler>();
            resp.ApplyIfDirty(true);

            if (addRaycaster && go.GetComponent<GraphicRaycaster>() == null)
            {
                go.AddComponent<GraphicRaycaster>();
            }
            return canvas;
        }

        public static void ApplyCrispOutline(TMP_Text tmp)
        {
            if (tmp == null || tmp.font == null || tmp.font.material == null) return;
            bool subtle = tmp.fontSize < 18f;
            var cache = subtle ? SubtleOutlineMaterialCache : OutlineMaterialCache;
            Material src = tmp.font.material;
            if (!cache.TryGetValue(src, out Material cached) || cached == null)
            {
                cached = new Material(src)
                {
                    name = src.name + (subtle ? "_SubtleOutline" : "_CrispOutline"),
                    hideFlags = HideFlags.DontSave
                };
                cached.EnableKeyword("OUTLINE_ON");
                cached.SetFloat(ShaderUtilities.ID_FaceDilate, subtle ? 0.03f : 0.04f);
                cached.SetFloat(ShaderUtilities.ID_OutlineWidth, subtle ? 0.055f : 0.09f);
                cached.SetFloat(ShaderUtilities.ID_OutlineSoftness, subtle ? 0.01f : 0.02f);
                cached.SetColor(ShaderUtilities.ID_OutlineColor, new Color32(4, 10, 20, 240));
                cached.EnableKeyword("UNDERLAY_ON");
                cached.SetColor(ShaderUtilities.ID_UnderlayColor, new Color32(2, 6, 14, 215));
                cached.SetFloat(ShaderUtilities.ID_UnderlayOffsetX, 0f);
                cached.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, subtle ? -0.45f : -0.58f);
                cached.SetFloat(ShaderUtilities.ID_UnderlayDilate, subtle ? 0.02f : 0.04f);
                cached.SetFloat(ShaderUtilities.ID_UnderlaySoftness, subtle ? 0.01f : 0.02f);
                cache[src] = cached;
            }
            tmp.fontSharedMaterial = cached;
        }

        public static void FitPillToText(RectTransform pillRt, TMP_Text label, float padX = 14f, float height = 22f, float minWidth = 40f, float maxWidth = 260f)
        {
            if (pillRt == null || label == null) return;
            Vector2 pref = label.GetPreferredValues(label.text ?? string.Empty, maxWidth, height);
            float w = Mathf.Clamp(Mathf.Ceil(pref.x) + padX, minWidth, maxWidth);
            pillRt.sizeDelta = new Vector2(w, height);
        }

        public static Sprite WhitePixelSprite
        {
            get
            {
                if (_whiteSprite == null)
                {
                    var tex = new Texture2D(1, 1, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
                    tex.SetPixel(0, 0, Color.white);
                    tex.Apply();
                    _whiteSprite = Sprite.Create(tex, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), 1f);
                }
                return _whiteSprite;
            }
        }

        public static GameObject CreateUiObject(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go;
        }

        public static RectTransform CreateFullRect(string name, Transform parent)
        {
            GameObject go = CreateUiObject(name, parent);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            return rt;
        }

        public static Image CreateDimOverlay(string name, Transform parent, Color color, bool blockRaycasts = true)
        {
            RectTransform rt = CreateFullRect(name, parent);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = WhitePixelSprite;
            img.color = color;
            img.raycastTarget = blockRaycasts;
            return img;
        }

        public static Image CreateSlicedPanel(
            string name,
            Transform parent,
            Sprite sprite,
            Color? tint = null,
            bool raycastTarget = true)
        {
            GameObject go = CreateUiObject(name, parent);
            var img = go.AddComponent<Image>();
            img.sprite = sprite != null ? sprite : WhitePixelSprite;
            img.type = sprite != null ? Image.Type.Sliced : Image.Type.Simple;
            img.pixelsPerUnitMultiplier = 1f;
            img.color = tint ?? Color.white;
            img.raycastTarget = raycastTarget;
            return img;
        }

        public static TextMeshProUGUI CreateLabel(
            string name,
            Transform parent,
            UiSpriteCatalogSO catalog,
            string text,
            int fontSize,
            Color color,
            TextAlignmentOptions align = TextAlignmentOptions.Left,
            bool forceDisplayFont = false,
            bool wordWrap = true)
        {
            GameObject go = CreateUiObject(name, parent);
            var tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = Mathf.Max(12, fontSize);
            tmp.color = color;
            tmp.alignment = align;
            tmp.raycastTarget = false;
            tmp.enableWordWrapping = wordWrap;
            tmp.overflowMode = wordWrap ? TextOverflowModes.Overflow : TextOverflowModes.Truncate;
            tmp.characterSpacing = fontSize <= 16 ? 3.5f : 1.5f;
            tmp.margin = Vector4.zero;

            if (catalog != null)
            {
                // Match Godot DeepSeaTheme: ZCOOLKuaiLe unified rounded UI font (LXGW as fallback)
                TMP_FontAsset chosen = catalog.displayFont != null ? catalog.displayFont : catalog.bodyFont;
                if (chosen != null)
                {
                    tmp.font = chosen;
                }
            }

            return tmp;
        }

        public static Button CreatePixelButton(
            string name,
            Transform parent,
            UiSpriteCatalogSO catalog,
            string labelText,
            string family = "slate",
            int fontSize = 16,
            Action onClick = null,
            AudioService audio = null,
            bool forceDisplayFont = false,
            bool playConfirm = true)
        {
            GameObject go = CreateUiObject(name, parent);
            var img = go.AddComponent<Image>();
            var btn = go.AddComponent<Button>();
            btn.targetGraphic = img;

            if (catalog != null && catalog.TryGetButtonFamily(family, out UiButtonFamilySprites fam))
            {
                img.sprite = fam.normal;
                img.type = Image.Type.Sliced;
                img.pixelsPerUnitMultiplier = 1f;
                btn.transition = Selectable.Transition.SpriteSwap;
                btn.spriteState = new SpriteState
                {
                    highlightedSprite = fam.hover != null ? fam.hover : fam.normal,
                    pressedSprite = fam.pressed != null ? fam.pressed : fam.normal,
                    selectedSprite = fam.hover != null ? fam.hover : fam.normal,
                    disabledSprite = fam.pressed != null ? fam.pressed : fam.normal
                };
            }
            else
            {
                img.sprite = WhitePixelSprite;
                img.color = new Color(0.16f, 0.24f, 0.34f, 0.95f);
            }

            Color textCol = GetButtonTextColor(family);
            TextMeshProUGUI lbl = CreateLabel("Label", go.transform, catalog, labelText, fontSize, textCol, TextAlignmentOptions.Center, forceDisplayFont, wordWrap: false);
            lbl.enableAutoSizing = true;
            lbl.fontSizeMin = Mathf.Max(9f, fontSize - 3f);
            lbl.fontSizeMax = Mathf.Max(12f, fontSize);
            RectTransform lblRt = lbl.rectTransform;
            lblRt.anchorMin = Vector2.zero;
            lblRt.anchorMax = Vector2.one;
            lblRt.offsetMin = new Vector2(8f, 2f);
            lblRt.offsetMax = new Vector2(-8f, -2f);

            var nav = btn.navigation;
            nav.mode = Navigation.Mode.None;
            btn.navigation = nav;

            if (onClick != null || audio != null)
            {
                btn.onClick.AddListener(() =>
                {
                    if (playConfirm) audio?.PlaySfx("ui_confirm", -3.0f);
                    onClick?.Invoke();
                });
            }

            if (audio != null)
            {
                var hoverHook = go.AddComponent<UiButtonAudioHook>();
                hoverHook.Initialize(btn, audio);
            }

            return btn;
        }

        public static void SetButtonText(Button btn, string text)
        {
            if (btn == null) return;
            var tmp = btn.GetComponentInChildren<TMP_Text>(true);
            if (tmp != null) tmp.text = text;
        }

        public static void SetButtonFamily(Button btn, UiSpriteCatalogSO catalog, string family)
        {
            if (btn == null || catalog == null) return;
            var img = btn.targetGraphic as Image;
            if (img != null && catalog.TryGetButtonFamily(family, out UiButtonFamilySprites fam))
            {
                img.sprite = fam.normal;
                btn.spriteState = new SpriteState
                {
                    highlightedSprite = fam.hover != null ? fam.hover : fam.normal,
                    pressedSprite = fam.pressed != null ? fam.pressed : fam.normal,
                    selectedSprite = fam.hover != null ? fam.hover : fam.normal,
                    disabledSprite = fam.pressed != null ? fam.pressed : fam.normal
                };
            }

            var tmp = btn.GetComponentInChildren<TMP_Text>(true);
            if (tmp != null)
            {
                tmp.color = btn.interactable ? GetButtonTextColor(family) : ColTextDisabled;
            }
        }

        public static RectTransform CreateKeycap(
            string name,
            Transform parent,
            UiSpriteCatalogSO catalog,
            string keyText,
            bool cyan = false,
            int fontSize = 12)
        {
            Sprite spr = catalog != null ? (cyan ? catalog.keycapCyanFrame : catalog.keycapFrame) : null;
            Image bg = CreateSlicedPanel(name, parent, spr, Color.white, raycastTarget: false);

            TextMeshProUGUI keyLbl = CreateLabel(
                "Key", bg.transform, catalog, keyText, fontSize,
                cyan ? ColTitleJade : ColTextBone, TextAlignmentOptions.Center, wordWrap: false);
            keyLbl.overflowMode = TextOverflowModes.Overflow;
            RectTransform lblRt = keyLbl.rectTransform;
            lblRt.anchorMin = Vector2.zero;
            lblRt.anchorMax = Vector2.one;
            lblRt.offsetMin = new Vector2(8f, 6f);
            lblRt.offsetMax = new Vector2(-8f, -3f);

            // ForceMeshUpdate + character-based fallback floor guarantee compact non-crushed sizing even while parent is inactive.
            keyLbl.ForceMeshUpdate(true, true);
            Vector2 pref = keyLbl.GetPreferredValues(keyText);
            float estW = EstimateKeycapTextWidth(keyText, Mathf.Max(12, fontSize));
            float textW = Mathf.Max(pref.x, estW);
            float w = Mathf.Clamp(Mathf.Ceil(textW) + 18f, 30f, 148f);
            float h = Mathf.Max(26f, Mathf.Ceil(Mathf.Max(pref.y, Mathf.Max(12, fontSize) * 1.25f)) + 10f);
            bg.rectTransform.sizeDelta = new Vector2(w, h);

            var le = bg.gameObject.AddComponent<LayoutElement>();
            le.layoutPriority = 10;
            le.minWidth = w;
            le.preferredWidth = w;
            le.flexibleWidth = 0f;
            le.minHeight = h;
            le.preferredHeight = h;
            le.flexibleHeight = 0f;

            return bg.rectTransform;
        }

        private static float EstimateKeycapTextWidth(string text, int fontSize)
        {
            if (string.IsNullOrEmpty(text)) return 0f;
            float sum = 0f;
            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];
                if (ch == ' ') sum += fontSize * 0.36f;
                else if (ch == '\u2190' || ch == '\u2191' || ch == '\u2192' || ch == '\u2193') sum += fontSize * 0.85f;
                else if (ch > 127) sum += fontSize * 1.05f;
                else sum += fontSize * 0.62f;
            }
            return sum;
        }

        public static HorizontalLayoutGroup CreateKeycapFooter(
            string name,
            Transform parent,
            UiSpriteCatalogSO catalog,
            params (string key, string desc, bool cyan)[] items)
        {
            GameObject rowGo = CreateUiObject(name, parent);
            var row = rowGo.AddComponent<HorizontalLayoutGroup>();
            row.childAlignment = TextAnchor.MiddleCenter;
            row.spacing = 18f;
            row.childControlWidth = true;
            row.childControlHeight = true;
            row.childForceExpandWidth = false;
            row.childForceExpandHeight = false;
            bool insideLayout = parent != null && parent.GetComponent<HorizontalOrVerticalLayoutGroup>() != null;
            if (!insideLayout)
            {
                var rowCsf = rowGo.AddComponent<ContentSizeFitter>();
                rowCsf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
                rowCsf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            }

            for (int i = 0; i < items.Length; i++)
            {
                var item = items[i];
                GameObject pairGo = CreateUiObject($"Pair_{i}", rowGo.transform);
                var pair = pairGo.AddComponent<HorizontalLayoutGroup>();
                pair.spacing = 6f;
                pair.childAlignment = TextAnchor.MiddleCenter;
                pair.childControlWidth = true;
                pair.childControlHeight = true;
                pair.childForceExpandWidth = false;
                pair.childForceExpandHeight = false;

                CreateKeycap("Cap", pairGo.transform, catalog, item.key, item.cyan, 12);
                TMP_Text desc = CreateLabel("Desc", pairGo.transform, catalog, item.desc, 13, ColTextMuted, TextAlignmentOptions.Left, wordWrap: false);
                desc.overflowMode = TextOverflowModes.Overflow;
            }

            return row;
        }

        public static RectTransform CreateDivider(string name, Transform parent, float height = 8f)
        {
            GameObject go = CreateUiObject(name, parent);
            var rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(0f, height);

            var le = go.AddComponent<LayoutElement>();
            le.minHeight = height;
            le.preferredHeight = height;

            var lineGo = CreateUiObject("Line", go.transform);
            var lineRt = lineGo.GetComponent<RectTransform>();
            lineRt.anchorMin = new Vector2(0f, 0.5f);
            lineRt.anchorMax = new Vector2(1f, 0.5f);
            lineRt.offsetMin = new Vector2(6f, -1f);
            lineRt.offsetMax = new Vector2(-6f, 1f);
            var lineImg = lineGo.AddComponent<Image>();
            lineImg.sprite = WhitePixelSprite;
            lineImg.color = new Color(0.26f, 0.48f, 0.68f, 0.55f);
            lineImg.raycastTarget = false;

            var gemGo = CreateUiObject("Diamond", go.transform);
            var gemRt = gemGo.GetComponent<RectTransform>();
            gemRt.anchorMin = new Vector2(0.5f, 0.5f);
            gemRt.anchorMax = new Vector2(0.5f, 0.5f);
            gemRt.sizeDelta = new Vector2(7f, 7f);
            gemRt.localEulerAngles = new Vector3(0f, 0f, 45f);
            var gemImg = gemGo.AddComponent<Image>();
            gemImg.sprite = WhitePixelSprite;
            gemImg.color = new Color(0.95f, 0.78f, 0.45f, 0.95f);
            gemImg.raycastTarget = false;

            return rt;
        }

        public static Color GetButtonTextColor(string family)
        {
            return family switch
            {
                "amber" => ColAccentGold,
                "aqua" => ColTitleJade,
                "jade" => new Color(0.76f, 0.96f, 0.80f, 1f),
                "crimson" => new Color(1.0f, 0.80f, 0.78f, 1f),
                _ => ColTextBone
            };
        }

        public static void AddHoverHook(GameObject go, Action onEnter)
        {
            if (go == null || onEnter == null) return;
            var hook = go.GetComponent<UiPointerHoverHook>() ?? go.AddComponent<UiPointerHoverHook>();
            hook.Initialize(onEnter);
        }

        public static void ClearUiSelection()
        {
            if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject != null)
            {
                EventSystem.current.SetSelectedGameObject(null);
            }
        }
    }

    internal sealed class UiPointerHoverHook : MonoBehaviour, IPointerEnterHandler
    {
        private Action _onEnter;

        public void Initialize(Action onEnter)
        {
            _onEnter = onEnter;
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            _onEnter?.Invoke();
        }
    }

    internal sealed class UiButtonAudioHook : MonoBehaviour, IPointerEnterHandler
    {
        private Button _button;
        private AudioService _audio;

        public void Initialize(Button button, AudioService audio)
        {
            _button = button;
            _audio = audio;
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (_button != null && _button.interactable)
            {
                _audio?.PlaySfx("ui_move", -8.0f, 1.12f);
            }
        }
    }
}
