using System.Collections.Generic;
using ChubbyWhale.Config;
using ChubbyWhale.Player;
using ChubbyWhale.Services;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ChubbyWhale.UI
{
    // The V4 atlas stores the tail in 64x48 cells, and two water palettes below it.
    internal sealed class WhaleTailHud
    {
        private readonly GameStateService _state;
        private readonly UiSpriteCatalogSO _ui;
        private readonly RawImage _tail, _bubble, _shield;
        private readonly Image _picked, _star, _meal;
        private readonly TMP_Text _total, _stars, _shieldCount, _buffName, _message;
        private readonly TMP_Text[] _amounts = new TMP_Text[3];
        private readonly CanvasGroup _details;
        private readonly RectTransform _status;
        private readonly RawImage[] _water = new RawImage[6];
        private readonly RawImage[] _dividers = new RawImage[5];
        private readonly List<(RawImage image, Sprite sprite, Rect pixels)> _fixedSlices =
            new List<(RawImage image, Sprite sprite, Rect pixels)>();
        private readonly GameObject _space, _dash;
        private readonly Image _sweep;
        private int _capacity, _count, _starCount, _lastItem, _cells, _lastShield = -1;
        private float _from, _age, _starAge, _detailAge, _buffAge;
        private bool _lost, _fullPulse;
        private string _buff;
        private static readonly Color Silver = new Color32(212, 213, 255, 255);
        private static readonly Color Coral = new Color32(255, 148, 111, 255);

        internal static void Place(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = rt.pivot = Vector2.up;
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
        }

        private static RectTransform Group(Transform parent, string name, float x, float y, float w, float h)
        {
            var rt = DeepSeaThemeFactory.CreateUiObject(name, parent).GetComponent<RectTransform>();
            Place(rt, x, y, w, h);
            return rt;
        }

        private static Image Icon(Transform parent, string name, Sprite sprite, float x, float y, float size)
        {
            var icon = Group(parent, name, x, y, size, size).gameObject.AddComponent<Image>();
            icon.sprite = sprite;
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            return icon;
        }

        private TMP_Text Label(Transform parent, string name, float x, float y, float w, int size)
        {
            var label = DeepSeaThemeFactory.CreateLabel(name, parent, _ui, "", size, Silver,
                TextAlignmentOptions.Left, false, false);
            Place(label.rectTransform, x, y, w, 22);
            DeepSeaThemeFactory.ApplyCrispOutline(label);
            return label;
        }

        private static void SetSlice(RawImage image, Sprite sprite, Rect pixels)
        {
            if (sprite == null) return;
            var texture = sprite.texture;
            // Source regions use top-left pixel coordinates. The UI atlas packs full
            // rectangles without rotation, and can scale them for the target platform.
            Rect packed = sprite.textureRect;
            Rect original = sprite.rect;
            float scaleX = packed.width / original.width;
            float scaleY = packed.height / original.height;
            image.texture = texture;
            image.uvRect = new Rect(
                (packed.xMin + pixels.xMin * scaleX) / texture.width,
                (packed.yMax - pixels.yMax * scaleY) / texture.height,
                pixels.width * scaleX / texture.width,
                pixels.height * scaleY / texture.height);
        }

        private RawImage Slice(Transform parent, string name, float x, float y, float w, float h,
            float sx, float sy, float sw, float sh, Sprite sprite, bool animated = false)
        {
            var image = Group(parent, name, x, y, w, h).gameObject.AddComponent<RawImage>();
            image.raycastTarget = false;
            if (sprite == null) { image.enabled = false; return image; }
            var pixels = new Rect(sx, sy, sw, sh);
            SetSlice(image, sprite, pixels);
            if (!animated) _fixedSlices.Add((image, sprite, pixels));
            return image;
        }

        public WhaleTailHud(Transform root, UiSpriteCatalogSO ui, GameStateService state)
        {
            _ui = ui;
            _state = state;
            var row = Group(root, "RowDash", 53, 35, 310, 26);
            var tube = Group(row, "ChargeTube", 0, 0, 184, 26);
            // Stretch only the plain middle of the original tube. Separators follow the active capacity.
            Slice(tube, "Left", 0, 0, 9, 26, 0, 0, 9, 26, ui?.dashTubeBase);
            Slice(tube, "Body", 9, 0, 166, 26, 10, 0, 28, 26, ui?.dashTubeBase);
            Slice(tube, "Right", 175, 0, 9, 26, 127, 0, 9, 26, ui?.dashTubeBase);
            for (int i = 0; i < _water.Length; i++)
            {
                _water[i] = Slice(tube, "Water" + i, 0, 6, 1, 14, 0, 256, 1, 14, ui?.whaleHud, animated: true);
                if (i > 0) _dividers[i-1] = Slice(tube, "Divider" + i, 0, 0, 4, 26, 46, 0, 4, 26, ui?.dashTubeOverlay);
            }
            _sweep = Icon(tube, "Sweep", DeepSeaThemeFactory.WhitePixelSprite, 0, 6, 4);
            _sweep.preserveAspect = false;
            _sweep.color = new Color(1,1,1,.40f);
            _space = DeepSeaThemeFactory.CreateKeycap("SpaceReady", row, ui, "SPACE", true, 12).gameObject;
            Place((RectTransform)_space.transform, 191, 0, 60, 26);
            var dash = Label(row, "Dashing", 191, 2, 78, 15);
            dash.text = "冲刺中";
            dash.color = DeepSeaThemeFactory.ColTitleJade;
            _dash = dash.gameObject;

            _tail = Slice(root, "WhaleTail", -7, 16, 64, 48, 0, 0, 64, 48, ui?.whaleHud, animated: true);
            _total = Label(root, "Cooler", 0, 67, 46, 17);
            _total.alignment = TextAlignmentOptions.Center;
            _status = Group(root, "Status", 58, 67, 280, 24);
            _star = Icon(_status, "StarAlgae", ui?.GetPlantIcon("star_algae"), 0, 0, 22);
            _star.rectTransform.pivot = Vector2.one * .5f;
            _star.rectTransform.anchoredPosition = new Vector2(11, -11);
            _stars = Label(_status, "Stars", 27, 0, 45, 16);
            _shield = Slice(_status, "Shield", 0, 1, 20, 20, 386, 200, 20, 20, ui?.whaleHud);
            _shieldCount = Label(_status, "ShieldCount", 0, 0, 24, 16);
            _meal = Icon(_status, "Meal", null, 0, -2, 26);
            _buffName = Label(_status, "Buff", 0, 0, 140, 14);

            var strip = Group(root, "PlantDetails", 58, 95, 300, 26);
            _details = strip.gameObject.AddComponent<CanvasGroup>();
            _details.blocksRaycasts = false;
            for (int i = 0; i < 3; i++)
            {
                string id = CoreCatalogs.BasicPlantIds[i];
                Icon(strip, id, ui?.GetPlantIcon(id), i*60, 2, 22);
                _amounts[i] = Label(strip, id + "Count", i*60+24, 2, 36, 15);
            }
            _message = Label(strip, "CapacityNotice", 180, 2, 130, 14);
            _bubble = Slice(root, "PickupBubble", 0, 0, 20, 20, 346, 200, 20, 20, ui?.whaleHud);
            _picked = Icon(_bubble.transform, "Ingredient", null, 3, 3, 14);
            Reset();
        }

        public void Reset()
        {
            _capacity = Mathf.Max(1, _state.BasicCap);
            _from = 0;
            _count = _state.BasicPlantsCount();
            _starCount = _state.GetPlantCount("star_algae");
            _age = _starAge = _detailAge = 10;
            _buffAge = 0;
            _lost = _fullPulse = false;
            _details.alpha = 0;
            _bubble.gameObject.SetActive(false);
            _buff = "";
            _meal.sprite = null;
            foreach (var dish in CoreCatalogs.Dishes)
                if (dish.BuffId == _state.ActiveRunBuff)
                {
                    _buff = dish.BuffName;
                    _meal.sprite = _ui?.GetDishSprite(dish.Id);
                    break;
                }
            _buffName.text = _buff;
            UpdateNumbers();
        }

        private void UpdateNumbers()
        {
            _total.text = $"{_count}/{_capacity}";
            _stars.text = $"{_starCount}/{_state.StarCap}";
            for (int i = 0; i < 3; i++) _amounts[i].text = "×" + _state.GetPlantCount(CoreCatalogs.BasicPlantIds[i]);
        }

        private float Fill => Mathf.SmoothStep(_from, _count, Mathf.InverseLerp(.03f, .26f, _age)) / _capacity;

        public void Changed(string id, bool lost)
        {
            if (string.IsNullOrEmpty(id)) { Reset(); return; }
            if (id == "star_algae")
            {
                _starAge = 0;
                _starCount = _state.GetPlantCount(id);
                _stars.color = lost ? Coral : DeepSeaThemeFactory.ColAccentGold;
                UpdateNumbers();
                return;
            }
            _from = Fill * _capacity;
            _count = _state.BasicPlantsCount();
            _lost = lost;
            _fullPulse = !lost && _count == _capacity;
            _lastItem = System.Array.IndexOf(CoreCatalogs.BasicPlantIds, id);
            _detailAge = .1f * _details.alpha;
            _age = 0;
            _picked.sprite = _ui?.GetPlantIcon(id);
            _message.text = lost ? CoreCatalogs.GetPlantName(id) + " −1" : _fullPulse ? "鲸尾兜已满" : "";
            _message.color = lost ? Coral : DeepSeaThemeFactory.ColAccentGold;
            UpdateNumbers();
        }

        public void Refresh(PlayerController player, float clock)
        {
            // Re-read the packed regions in case the atlas bound after UI construction.
            foreach (var slice in _fixedSlices)
                SetSlice(slice.image, slice.sprite, slice.pixels);
            float dt = Time.deltaTime;
            _age += dt;
            _starAge += dt;
            _detailAge += dt;
            _buffAge += dt;
            int cells = Mathf.Clamp(_state.EffectiveDashChargeMax(), 2, _water.Length);
            bool dash = player.IsDashing;
            bool ready = !dash && player.DashCharge >= cells;
            _space.SetActive(ready);
            _dash.SetActive(dash);
            float width = (164f - 4 * (cells - 1)) / cells;
            if (_cells != cells)
            {
                _cells = cells;
                for (int i = 0; i < _dividers.Length; i++)
                {
                    _dividers[i].gameObject.SetActive(i + 1 < cells);
                    _dividers[i].rectTransform.anchoredPosition = new Vector2(Mathf.Round(10 + (i+1)*(width+4)-4), 0);
                }
            }
            for (int i = 0; i < _water.Length; i++)
            {
                var water = _water[i];
                float q = dash ? player.DashRatio * cells : player.DashCharge;
                int w = Mathf.RoundToInt(width * Mathf.Clamp01(q - i));
                water.gameObject.SetActive(i < cells && w > 0);
                if (!water.gameObject.activeSelf || !water.texture) continue;
                int phase = (Mathf.FloorToInt(clock * 10) + i*3) % 16;
                var rt = water.rectTransform;
                rt.anchoredPosition = new Vector2(Mathf.Round(10 + i*(width+4)), -6);
                rt.sizeDelta = new Vector2(w, 14);
                SetSlice(water, _ui?.whaleHud, new Rect(ready || dash ? 96 : 0, 256 + phase*16, w, 14));
            }
            float sweep = Mathf.Repeat(clock, 1.65f) / .52f;
            _sweep.gameObject.SetActive(ready && sweep < 1);
            if (_sweep.gameObject.activeSelf) Place(_sweep.rectTransform, 10 + Mathf.Round(160*sweep), 6, 4, 14);

            bool show = !_state.IsSandbox;
            _total.gameObject.SetActive(show);
            _status.gameObject.SetActive(show);
            int frame = Mathf.Clamp(Mathf.RoundToInt(Fill*30), 0, 30);
            if (_fullPulse && _age >= .18f && _age < .42f) frame = 31 + Mathf.Min(5,(int)((_age-.18f)/.04f));
            SetSlice(_tail, _ui?.whaleHud, new Rect(frame%8*64, frame/8*48, 64, 48));
            float lift = Mathf.Sin(Mathf.PI*Mathf.Clamp01(_age/.28f));
            _tail.rectTransform.anchoredPosition = new Vector2(-7 + (_lost ? Mathf.Round(3*lift*Mathf.Sin(77*_age)) : 0), -16 + (_lost ? 0 : Mathf.Round(3*lift)));
            _total.color = _lost && _age < .5f ? Coral : _count >= _capacity ? DeepSeaThemeFactory.ColAccentGold : Color.white;

            bool pickup = show && !_lost && _age < .3f;
            _bubble.gameObject.SetActive(pickup);
            if (pickup)
            {
                float t = _age/.3f;
                _bubble.rectTransform.anchoredPosition = new Vector2(4+Mathf.Round(8*t), -4-Mathf.Round(36*t));
                _bubble.canvasRenderer.SetAlpha(Mathf.Clamp01(2*(1-t)));
                _picked.canvasRenderer.SetAlpha(Mathf.Clamp01(2*(1-t)));
            }
            _details.alpha = show ? Mathf.Clamp01(_detailAge/.1f)*Mathf.Clamp01((1.2f-_age)/.2f) : 0;
            for (int i = 0; i < 3; i++)
                _amounts[i].color = i == _lastItem ? (_lost ? Coral : Silver) : new Color32(189,226,236,255);
            bool stars = _state.StarCap > 0;
            _star.gameObject.SetActive(stars);
            _stars.gameObject.SetActive(stars);
            _star.rectTransform.localScale = Vector3.one * (1 + .2f*Mathf.Sin(Mathf.PI*Mathf.Clamp01(_starAge/.3f)));
            if (_starAge > .3f) _stars.color = Silver;
            int x = stars ? 73 : 0;
            bool shield = player.BubbleShield > 0;
            _shield.gameObject.SetActive(shield);
            _shieldCount.gameObject.SetActive(shield);
            if (shield)
            {
                _shield.rectTransform.anchoredPosition = new Vector2(x, -1);
                _shieldCount.rectTransform.anchoredPosition = new Vector2(x+25, 0);
                if (_lastShield != player.BubbleShield) _shieldCount.text = player.BubbleShield.ToString();
                x += 48;
            }
            _lastShield = player.BubbleShield;
            _meal.gameObject.SetActive(_meal.sprite != null);
            _buffName.gameObject.SetActive(_buff.Length > 0 && _buffAge < 3);
            _meal.rectTransform.anchoredPosition = new Vector2(x, 2);
            _buffName.rectTransform.anchoredPosition = new Vector2(x+31, 0);
        }
    }
}
