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
    /// 4-Act cinematic Opening Intro matching Godot OpeningIntro.gd:
    /// Act 1 (0..2.2s) wide seabed chase -> Act 2 (2.2..4.45s) zoom + Chaser stalking ->
    /// Act 3 (4.45..5.75s) wave & Chaser lunge screen-wipe -> Act 4 (5.20..7.75s) splash settle + handoff to MainMenu.
    /// </summary>
    public sealed class OpeningIntroView : MonoBehaviour
    {
        private const string IntroLineMain = "深海暗流之下 —— 别回头，拼命游。";
        private static readonly string[] IntroLinesEaster =
        {
            "蓝鲸娘：“等一下……怎么每次片头定格都是我被揪尾巴啊？！”",
            "黑鲸娘：“抓住啦！其实这游戏该叫《大肥鱼捕食日记》才对——嗷呜！”",
            "蓝鲸娘：“导演！这片头我重游第几遍了，尾巴都要抽筋了……”",
            "黑鲸娘：“深渊无退路，肥鱼岂能遁逃？——咬！”"
        };

        private const float TAct2 = 2.20f;
        private const float TWipeStart = 4.45f;
        private const float TWipeWhoosh = 4.40f;
        private const float TImpact = 5.20f;
        private const float TWipeEnd = 5.75f;
        private const float THandoff = 6.95f;
        private const float TTotal = 7.75f;

        private struct BubbleDrop
        {
            public bool active;
            public float x;
            public float y;
            public float vx;
            public float vy;
            public float r;
            public float t;
            public float life;
        }

        public event Action OnRevealReady;
        public event Action OnFinished;

        private static Sprite _softShadowSprite;
        private static Sprite _subVignetteSprite;

        private SaveService _save;
        private AudioService _audio;
        private UiSpriteCatalogSO _uiCatalog;

        private RectTransform _rootRt;
        private CanvasGroup _rootGroup;
        private GameObject _chaseStage;
        private RectTransform _worldRt;
        private RawImage _horizonRaw;
        private RectTransform _kelpRt;
        private RawImage _kelpRaw;
        private Image _blueRunner;
        private Image _blackRunner;
        private Image _blueShadow;
        private Image _blackShadow;

        private readonly BubbleDrop[] _bubbles = new BubbleDrop[26];
        private readonly Image[] _bubbleImages = new Image[26];

        private RectTransform _splashClipRt;
        private CanvasGroup _splashGroup;
        private RectTransform _splashStageRt;
        private RectTransform _splashImageRt;
        private Image _splashVignette;
        private TMP_Text _subtitleLabel;

        private GameObject _wipeLayer;
        private RectTransform _waveRt;
        private RectTransform _rushRt;

        private Image _flashRect;
        private Image _fadeVeil;
        private TMP_Text _skipLabel;

        private bool _playing;
        private bool _skipping;
        private bool _isReplay;
        private float _t;
        private float _skipFadeT;
        private float _bgScroll;
        private float _kelpScroll;
        private bool _whooshPlayed;
        private bool _impactPlayed;
        private bool _handoffStarted;
        private float _shakeAmp;

        public bool IsPlaying => _playing || _skipping;

        public void Initialize(SaveService save, AudioService audio, UiSpriteCatalogSO uiCatalog)
        {
            _save = save;
            _audio = audio;
            _uiCatalog = uiCatalog;
            BuildUi();
            gameObject.SetActive(false);
        }

        public void Play(bool isReplay = false)
        {
            if (_rootRt == null) BuildUi();

            _isReplay = isReplay;
            _t = 0f;
            _skipping = false;
            _playing = true;
            _bgScroll = 0f;
            _kelpScroll = 0f;
            _whooshPlayed = false;
            _impactPlayed = false;
            _handoffStarted = false;
            _shakeAmp = 0f;

            for (int i = 0; i < _bubbles.Length; i++)
            {
                _bubbles[i].active = false;
                if (_bubbleImages[i] != null) _bubbleImages[i].enabled = false;
            }

            if (_isReplay && _save != null)
            {
                int idx = Mathf.Abs(_save.Settings.introReplayCount - 1) % IntroLinesEaster.Length;
                _subtitleLabel.text = IntroLinesEaster[idx];
            }
            else
            {
                _subtitleLabel.text = IntroLineMain;
            }

            _chaseStage.SetActive(true);
            _wipeLayer.SetActive(false);
            _splashClipRt.sizeDelta = Vector2.zero;
            _splashGroup.alpha = 1f;
            if (_rootGroup != null) _rootGroup.alpha = 1f;
            _fadeVeil.color = new Color(0.01f, 0.03f, 0.07f, 1f);
            _flashRect.color = new Color(0.82f, 0.97f, 1.0f, 0f);
            _skipLabel.gameObject.SetActive(true);
            _rootRt.anchoredPosition = Vector2.zero;

            gameObject.SetActive(true);
            UpdateVisuals(0f);

            _audio?.StopAll();
            _audio?.PlaySfx("intro_buildup", -1.5f);
        }

        public void SeekForAudit(float targetSec, bool isReplay = false)
        {
            if (_rootRt == null) BuildUi();
            _isReplay = isReplay;
            _playing = false;
            _skipping = false;
            _t = Mathf.Clamp(targetSec, 0f, TTotal);
            _bgScroll = Mathf.Repeat(_t * 0.08f, 1f);
            _kelpScroll = Mathf.Repeat(_t * 0.45f, 1f);
            _whooshPlayed = _t >= TWipeWhoosh;
            _impactPlayed = _t >= TImpact;
            _handoffStarted = _t >= THandoff;
            _shakeAmp = 0f;
            _splashGroup.alpha = 1f;
            _subtitleLabel.text = isReplay ? IntroLinesEaster[0] : IntroLineMain;
            gameObject.SetActive(true);
            UpdateVisuals(0f);
        }

        private void Update()
        {
            if (_skipping)
            {
                _skipFadeT += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(_skipFadeT / 0.22f);
                if (_rootGroup != null) _rootGroup.alpha = 1f - u;
                else _splashGroup.alpha = 1f - u;
                if (u >= 1f)
                {
                    _skipping = false;
                    gameObject.SetActive(false);
                    if (_rootGroup != null) _rootGroup.alpha = 1f;
                    _splashGroup.alpha = 1f;
                    OnFinished?.Invoke();
                }
                return;
            }

            if (!_playing) return;

            if (_t >= 0.18f)
            {
                if (Input.GetKeyDown(KeyCode.Space)
                    || Input.GetKeyDown(KeyCode.Return)
                    || Input.GetKeyDown(KeyCode.KeypadEnter)
                    || Input.GetKeyDown(KeyCode.Escape)
                    || Input.GetMouseButtonDown(0))
                {
                    TriggerSkip();
                    return;
                }
            }

            float dt = Time.unscaledDeltaTime;
            _t += dt;
            UpdateVisuals(dt);

            if (_t >= TTotal)
            {
                _playing = false;
                gameObject.SetActive(false);
                _rootRt.anchoredPosition = Vector2.zero;
                MarkSeen();
                OnFinished?.Invoke();
            }
        }

        private void TriggerSkip()
        {
            if (_skipping) return;
            _playing = false;
            _skipping = true;
            _skipFadeT = 0f;
            _skipLabel.gameObject.SetActive(false);
            _audio?.StopSfx();
            _audio?.PlaySfx("ui_confirm", -4.0f);
            MarkSeen();
            OnRevealReady?.Invoke();
        }

        private void MarkSeen()
        {
            if (_save != null && !_save.Settings.introSeen)
            {
                _save.Settings.introSeen = true;
                _save.SaveSettings();
            }
        }

        private void UpdateVisuals(float dt)
        {
            // 1) Initial fade-in from dark veil
            float veilA = _t < 0.28f ? Mathf.Clamp01(1f - _t / 0.28f) : 0f;
            _fadeVeil.color = new Color(0.01f, 0.03f, 0.07f, veilA);

            if (_t < THandoff - 0.3f)
            {
                _skipLabel.gameObject.SetActive(true);
                Color sc = _skipLabel.color;
                sc.a = 0.55f + 0.25f * Mathf.Sin(_t * 4f);
                _skipLabel.color = sc;
            }
            else
            {
                _skipLabel.gameObject.SetActive(false);
            }

            // 2) Cue audio
            if (!_whooshPlayed && _t >= TWipeWhoosh)
            {
                _whooshPlayed = true;
                _audio?.PlaySfx("intro_whoosh", 0.5f);
            }

            if (!_impactPlayed && _t >= TImpact)
            {
                _impactPlayed = true;
                _audio?.PlaySfx("intro_impact", 1.0f);
                _flashRect.color = new Color(0.82f, 0.97f, 1.0f, 0.36f);
                float shakeScale = _save != null ? _save.Settings.shakeScale : 1f;
                _shakeAmp = 13f * shakeScale;
            }

            if (_flashRect.color.a > 0f)
            {
                Color fc = _flashRect.color;
                fc.a = Mathf.Max(0f, fc.a - 1.65f * dt);
                _flashRect.color = fc;
            }

            if (_shakeAmp > 0.1f)
            {
                _shakeAmp = Mathf.MoveTowards(_shakeAmp, 0f, 46f * dt);
                _rootRt.anchoredPosition = new Vector2(
                    UnityEngine.Random.Range(-_shakeAmp, _shakeAmp),
                    UnityEngine.Random.Range(-_shakeAmp, _shakeAmp));
            }
            else
            {
                _rootRt.anchoredPosition = Vector2.zero;
            }

            Vector2 sz = _rootRt != null ? _rootRt.rect.size : Vector2.zero;
            if (sz.x < 10f || sz.y < 10f) sz = new Vector2(1280f, 720f);
            float cover = Mathf.Max(sz.x / 1280f, sz.y / 720f);
            float stageOx = (sz.x - 1280f * cover) * 0.5f;
            float stageOy = (sz.y - 720f * cover) * 0.5f;

            // 3) Act 1..2 camera zoom & scrolling matching Godot focus (640,360) -> (530,428) top-down
            float pChase = Mathf.Clamp01(_t / TWipeStart);
            float zoom = Mathf.Lerp(1.0f, 1.35f, Mathf.Pow(pChase, 0.92f));
            float totalZoom = zoom * cover;
            Vector2 focusUnity = Vector2.Lerp(new Vector2(640f, 360f), new Vector2(530f, 720f - 428f), pChase);
            _worldRt.localScale = new Vector3(totalZoom, totalZoom, 1f);
            _worldRt.anchoredPosition = sz * 0.5f - focusUnity * totalZoom;

            float bgSpd = Mathf.Lerp(115f, 210f, pChase);
            float kelpSpd = Mathf.Lerp(560f, 980f, pChase);
            float texW = _horizonRaw.texture != null ? _horizonRaw.texture.width : 1920f;
            float kelpW = _kelpRaw.texture != null ? _kelpRaw.texture.width : 1536f;
            float kelpH = _kelpRaw.texture != null ? _kelpRaw.texture.height : 256f;
            _bgScroll = Mathf.Repeat(_bgScroll + (bgSpd * dt) / Mathf.Max(1f, texW), 1f);
            _kelpScroll = Mathf.Repeat(_kelpScroll + (kelpSpd * dt) / Mathf.Max(1f, kelpW), 1f);
            _horizonRaw.uvRect = new Rect(_bgScroll, 0f, 1280f / Mathf.Max(1f, texW), 1f);

            float kelpScale = Mathf.Lerp(0.92f, 1.08f, pChase) * cover;
            if (_kelpRt != null)
            {
                _kelpRt.sizeDelta = new Vector2(sz.x, kelpH * kelpScale);
                _kelpRt.anchoredPosition = new Vector2(0f, -10f * cover);
                _kelpRaw.uvRect = new Rect(_kelpScroll, 0f, sz.x / Mathf.Max(1f, kelpW * kelpScale), 1f);
            }

            // Runners (coordinates in 1280x720 with bottom-left origin on World stage)
            float blueX = Mathf.Lerp(270f, 625f, Mathf.Pow(pChase, 0.85f));
            if (_uiCatalog != null && _uiCatalog.introBlueRun != null && _uiCatalog.introBlueRun.Length > 0)
            {
                int bIdx = Mathf.FloorToInt(_t * Mathf.Lerp(13f, 18f, pChase)) % _uiCatalog.introBlueRun.Length;
                Sprite bs = _uiCatalog.introBlueRun[bIdx];
                if (bs != null)
                {
                    _blueRunner.sprite = bs;
                    _blueRunner.rectTransform.sizeDelta = new Vector2(bs.rect.width * 0.62f, bs.rect.height * 0.62f);
                    _blueRunner.rectTransform.anchoredPosition = new Vector2(blueX, 720f - 566f);
                }
            }
            _blueShadow.rectTransform.anchoredPosition = new Vector2(blueX, 720f - 565f);

            float chaserP = Mathf.Clamp01((_t - 1.95f) / (TWipeStart - 1.95f));
            float chaserA = Mathf.Clamp01((_t - 1.95f) / 0.45f);
            float blkX = Mathf.Lerp(-40f, 345f, chaserP);
            float blkY = 556f + Mathf.Sin(_t * 6.5f) * 4.5f;
            if (_uiCatalog != null && _uiCatalog.introBlackRun != null && _uiCatalog.introBlackRun.Length > 0)
            {
                int kIdx = Mathf.FloorToInt(_t * 10f) % _uiCatalog.introBlackRun.Length;
                Sprite ks = _uiCatalog.introBlackRun[kIdx];
                if (ks != null)
                {
                    _blackRunner.sprite = ks;
                    _blackRunner.rectTransform.sizeDelta = new Vector2(ks.rect.width * 0.57f, ks.rect.height * 0.57f);
                    _blackRunner.rectTransform.anchoredPosition = new Vector2(blkX, 720f - blkY);
                }
            }
            _blackRunner.color = new Color(1f, 1f, 1f, chaserA);
            _blackShadow.color = new Color(0.01f, 0.05f, 0.11f, 0.30f * chaserA);
            _blackShadow.rectTransform.anchoredPosition = new Vector2(blkX - 2f, 720f - 565f);

            StepBubbles(dt, blueX);

            // 4) Act 3 Screen wipe + reveal (vertical sizeDelta MUST remain 0 on vertically-stretched SplashClip)
            if (_t < TWipeStart)
            {
                _wipeLayer.SetActive(false);
                _splashClipRt.sizeDelta = Vector2.zero;
                _chaseStage.SetActive(true);
            }
            else if (_t <= TWipeEnd)
            {
                float wp = Mathf.Clamp01((_t - TWipeStart) / (TWipeEnd - TWipeStart));
                float easeWp = wp * wp * (3f - 2f * wp);
                float waveX = Mathf.Lerp(-1620f, 1420f, easeWp);
                _wipeLayer.SetActive(true);
                _waveRt.sizeDelta = new Vector2(1600f * cover, 720f * cover);
                _waveRt.anchoredPosition = new Vector2(stageOx + waveX * cover, stageOy);
                float arcY = (-49f + Mathf.Sin(wp * Mathf.PI) * 26f) * cover;
                _rushRt.sizeDelta = new Vector2(852f * cover, 824f * cover);
                _rushRt.anchoredPosition = new Vector2(stageOx + (waveX + 830f) * cover, stageOy + arcY);

                float revealX = Mathf.Clamp(stageOx + (waveX + 680f) * cover, 0f, sz.x);
                _splashClipRt.sizeDelta = new Vector2(revealX, 0f);
                _chaseStage.SetActive(revealX < sz.x - 8f);
            }
            else
            {
                _wipeLayer.SetActive(false);
                _chaseStage.SetActive(false);
                _splashClipRt.sizeDelta = new Vector2(sz.x, 0f);
            }

            // 5) Act 4 Splash settle + subtitle + handoff (SplashStage locks aspect without 2x crop)
            if (_splashStageRt != null)
            {
                _splashStageRt.sizeDelta = sz;
            }
            if (_splashImageRt != null)
            {
                _splashImageRt.sizeDelta = new Vector2(1280f * cover, 720f * cover);
                float sp = _t >= TImpact ? Mathf.Clamp01((_t - TImpact) / (THandoff - TImpact)) : 0f;
                float easeOut = 1f - Mathf.Pow(1f - sp, 3f);
                float splashScale = Mathf.Lerp(1.055f, 1.000f, easeOut);
                _splashImageRt.localScale = new Vector3(splashScale, splashScale, 1f);
            }

            float subA = 0f;
            if (_t >= TImpact)
            {
                if (_t < TImpact + 0.30f) subA = (_t - TImpact) / 0.30f;
                else if (_t < THandoff - 0.45f) subA = 1f;
                else if (_t < THandoff - 0.05f) subA = Mathf.Clamp01(1f - (_t - (THandoff - 0.45f)) / 0.40f);
            }
            _splashVignette.color = new Color(1f, 1f, 1f, subA);
            Color stc = _subtitleLabel.color;
            stc.a = subA;
            _subtitleLabel.color = stc;

            if (!_handoffStarted && _t >= THandoff)
            {
                _handoffStarted = true;
                OnRevealReady?.Invoke();
            }

            _splashGroup.alpha = _t >= THandoff
                ? 1f - Mathf.Clamp01((_t - THandoff) / (TTotal - THandoff))
                : 1f;
        }

        private void StepBubbles(float dt, float emitterX)
        {
            if (dt > 0f && _t < TWipeEnd && UnityEngine.Random.value < dt * 14f)
            {
                for (int i = 0; i < _bubbles.Length; i++)
                {
                    if (!_bubbles[i].active)
                    {
                        _bubbles[i] = new BubbleDrop
                        {
                            active = true,
                            x = emitterX - UnityEngine.Random.Range(8f, 26f),
                            y = (720f - 532f) + UnityEngine.Random.Range(4f, 42f),
                            vx = -UnityEngine.Random.Range(60f, 160f),
                            vy = UnityEngine.Random.Range(35f, 95f),
                            r = UnityEngine.Random.Range(5f, 14f),
                            t = 0f,
                            life = UnityEngine.Random.Range(0.60f, 1.20f)
                        };
                        break;
                    }
                }
            }

            for (int i = 0; i < _bubbles.Length; i++)
            {
                if (!_bubbles[i].active)
                {
                    if (_bubbleImages[i] != null) _bubbleImages[i].enabled = false;
                    continue;
                }

                _bubbles[i].t += dt;
                if (_bubbles[i].t >= _bubbles[i].life)
                {
                    _bubbles[i].active = false;
                    if (_bubbleImages[i] != null) _bubbleImages[i].enabled = false;
                    continue;
                }

                _bubbles[i].x += _bubbles[i].vx * dt;
                _bubbles[i].y += _bubbles[i].vy * dt;

                Image img = _bubbleImages[i];
                if (img != null)
                {
                    float u = _bubbles[i].t / _bubbles[i].life;
                    img.enabled = true;
                    img.rectTransform.anchoredPosition = new Vector2(_bubbles[i].x, _bubbles[i].y);
                    img.rectTransform.sizeDelta = new Vector2(_bubbles[i].r * 2f, _bubbles[i].r * 2f);
                    img.color = new Color(1f, 1f, 1f, (1f - u) * 0.72f);
                }
            }
        }

        private static void EnsureProceduralSprites()
        {
            if (_softShadowSprite == null)
            {
                const int w = 128;
                const int h = 32;
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                for (int y = 0; y < h; y++)
                {
                    float ny = ((y + 0.5f) / h - 0.5f) * 2f;
                    for (int x = 0; x < w; x++)
                    {
                        float nx = ((x + 0.5f) / w - 0.5f) * 2f;
                        float r = Mathf.Sqrt(nx * nx + ny * ny);
                        float a = 1f - Mathf.SmoothStep(0.32f, 1.0f, r);
                        tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                    }
                }
                tex.Apply();
                _softShadowSprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
            }

            if (_subVignetteSprite == null)
            {
                const int h = 128;
                var tex = new Texture2D(4, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                for (int y = 0; y < h; y++)
                {
                    // bottom (y=0) dark 0.62f -> top (y=127) transparent
                    float t = y / (float)(h - 1);
                    float a = Mathf.Lerp(0.62f, 0f, Mathf.Pow(t, 0.78f));
                    Color c = new Color(0.01f, 0.03f, 0.07f, a);
                    for (int x = 0; x < 4; x++) tex.SetPixel(x, y, c);
                }
                tex.Apply();
                _subVignetteSprite = Sprite.Create(tex, new Rect(0, 0, 4, h), new Vector2(0.5f, 0.5f), 100f);
            }
        }

        private void BuildUi()
        {
            for (int i = transform.childCount - 1; i >= 0; i--) Destroy(transform.GetChild(i).gameObject);
            EnsureProceduralSprites();

            DeepSeaThemeFactory.ConfigureScreenCanvas(gameObject, 250, addRaycaster: true);

            _rootRt = DeepSeaThemeFactory.CreateFullRect("IntroRoot", transform);
            _rootGroup = _rootRt.gameObject.AddComponent<CanvasGroup>();
            var blockerImg = _rootRt.gameObject.AddComponent<Image>();
            blockerImg.sprite = DeepSeaThemeFactory.WhitePixelSprite;
            blockerImg.color = new Color(0f, 0f, 0f, 0f);
            blockerImg.raycastTarget = true;

            // Stage 1..2
            _chaseStage = DeepSeaThemeFactory.CreateFullRect("ChaseStage", _rootRt).gameObject;
            DeepSeaThemeFactory.CreateDimOverlay("AbyssBg", _chaseStage.transform, new Color(0.015f, 0.055f, 0.115f, 1f), false);

            GameObject worldGo = DeepSeaThemeFactory.CreateUiObject("World", _chaseStage.transform);
            _worldRt = worldGo.GetComponent<RectTransform>();
            _worldRt.anchorMin = Vector2.zero;
            _worldRt.anchorMax = Vector2.zero;
            _worldRt.pivot = Vector2.zero;
            _worldRt.anchoredPosition = Vector2.zero;
            _worldRt.sizeDelta = new Vector2(1280f, 720f);

            var hGo = DeepSeaThemeFactory.CreateFullRect("HorizonBg", _worldRt);
            _horizonRaw = hGo.gameObject.AddComponent<RawImage>();
            _horizonRaw.texture = _uiCatalog != null ? _uiCatalog.introHorizonTex : null;
            _horizonRaw.color = _horizonRaw.texture != null ? Color.white : new Color(0.02f, 0.06f, 0.12f, 1f);
            _horizonRaw.raycastTarget = false;

            for (int i = 0; i < _bubbleImages.Length; i++)
            {
                GameObject bGo = DeepSeaThemeFactory.CreateUiObject($"Bubble_{i}", _worldRt);
                var bImg = bGo.AddComponent<Image>();
                bImg.sprite = _uiCatalog != null ? _uiCatalog.introBubbleSprite : DeepSeaThemeFactory.WhitePixelSprite;
                bImg.raycastTarget = false;
                bImg.enabled = false;
                bImg.rectTransform.anchorMin = Vector2.zero;
                bImg.rectTransform.anchorMax = Vector2.zero;
                _bubbleImages[i] = bImg;
            }

            _blackShadow = CreateShadow("BlackShadow", _worldRt, 76f, 16f, 0.30f);
            _blueShadow = CreateShadow("BlueShadow", _worldRt, 60f, 14f, 0.36f);

            _blackRunner = CreateRunnerImage("BlackRunner", _worldRt);
            _blueRunner = CreateRunnerImage("BlueRunner", _worldRt);

            GameObject kGo = DeepSeaThemeFactory.CreateUiObject("FgKelp", _chaseStage.transform);
            _kelpRt = kGo.GetComponent<RectTransform>();
            _kelpRt.anchorMin = Vector2.zero;
            _kelpRt.anchorMax = Vector2.zero;
            _kelpRt.pivot = Vector2.zero;
            _kelpRt.anchoredPosition = new Vector2(0f, -10f);
            _kelpRt.sizeDelta = new Vector2(1280f, 236f);
            _kelpRaw = kGo.AddComponent<RawImage>();
            _kelpRaw.texture = _uiCatalog != null ? _uiCatalog.fgKelpTex : null;
            _kelpRaw.color = _kelpRaw.texture != null ? Color.white : Color.clear;
            _kelpRaw.raycastTarget = false;

            // Stage 4 Splash clipped from left by wave reveal (sizeDelta.y MUST be 0 when vertically stretched)
            GameObject clipGo = DeepSeaThemeFactory.CreateUiObject("SplashClip", _rootRt);
            _splashClipRt = clipGo.GetComponent<RectTransform>();
            _splashClipRt.anchorMin = new Vector2(0f, 0f);
            _splashClipRt.anchorMax = new Vector2(0f, 1f);
            _splashClipRt.pivot = new Vector2(0f, 0.5f);
            _splashClipRt.anchoredPosition = Vector2.zero;
            _splashClipRt.sizeDelta = Vector2.zero;
            clipGo.AddComponent<RectMask2D>();
            _splashGroup = clipGo.AddComponent<CanvasGroup>();

            GameObject splashStageGo = DeepSeaThemeFactory.CreateUiObject("SplashStage", _splashClipRt);
            _splashStageRt = splashStageGo.GetComponent<RectTransform>();
            _splashStageRt.anchorMin = new Vector2(0f, 0.5f);
            _splashStageRt.anchorMax = new Vector2(0f, 0.5f);
            _splashStageRt.pivot = new Vector2(0f, 0.5f);
            _splashStageRt.anchoredPosition = Vector2.zero;
            _splashStageRt.sizeDelta = new Vector2(1280f, 720f);

            GameObject splashImgGo = DeepSeaThemeFactory.CreateUiObject("SplashImg", _splashStageRt);
            _splashImageRt = splashImgGo.GetComponent<RectTransform>();
            _splashImageRt.anchorMin = new Vector2(0.5f, 0.5f);
            _splashImageRt.anchorMax = new Vector2(0.5f, 0.5f);
            _splashImageRt.pivot = new Vector2(0.5f, 0.5f);
            _splashImageRt.anchoredPosition = Vector2.zero;
            _splashImageRt.sizeDelta = new Vector2(1280f, 720f);
            var splashImg = splashImgGo.AddComponent<Image>();
            splashImg.sprite = _uiCatalog != null ? _uiCatalog.titleSplash2x : null;
            splashImg.preserveAspect = false;
            splashImg.raycastTarget = false;

            GameObject vigGo = DeepSeaThemeFactory.CreateUiObject("SubVignette", _splashStageRt);
            var vigRt = vigGo.GetComponent<RectTransform>();
            vigRt.anchorMin = new Vector2(0f, 0f);
            vigRt.anchorMax = new Vector2(1f, 0f);
            vigRt.pivot = new Vector2(0.5f, 0f);
            vigRt.anchoredPosition = Vector2.zero;
            vigRt.sizeDelta = new Vector2(0f, 190f);
            _splashVignette = vigGo.AddComponent<Image>();
            _splashVignette.sprite = _subVignetteSprite;
            _splashVignette.color = new Color(1f, 1f, 1f, 0f);
            _splashVignette.raycastTarget = false;

            _subtitleLabel = DeepSeaThemeFactory.CreateLabel("Subtitle", _splashStageRt, _uiCatalog, string.Empty, 22, DeepSeaThemeFactory.ColTextBone, TextAlignmentOptions.Center, true, false);
            DeepSeaThemeFactory.ApplyCrispOutline(_subtitleLabel);
            RectTransform subRt = _subtitleLabel.rectTransform;
            subRt.anchorMin = new Vector2(0f, 0f);
            subRt.anchorMax = new Vector2(1f, 0f);
            subRt.pivot = new Vector2(0.5f, 0f);
            subRt.anchoredPosition = new Vector2(0f, 28f);
            subRt.sizeDelta = new Vector2(-160f, 44f);

            // Stage 3 Wave Wipe + Rush
            _wipeLayer = DeepSeaThemeFactory.CreateFullRect("WipeLayer", _rootRt).gameObject;
            GameObject wvGo = DeepSeaThemeFactory.CreateUiObject("WaveSprite", _wipeLayer.transform);
            _waveRt = wvGo.GetComponent<RectTransform>();
            _waveRt.anchorMin = Vector2.zero;
            _waveRt.anchorMax = Vector2.zero;
            _waveRt.pivot = Vector2.zero;
            _waveRt.sizeDelta = new Vector2(1600f, 720f);
            var wvImg = wvGo.AddComponent<Image>();
            wvImg.sprite = _uiCatalog != null ? _uiCatalog.chaserWipeWave : null;
            wvImg.raycastTarget = false;

            GameObject rshGo = DeepSeaThemeFactory.CreateUiObject("RushSprite", _wipeLayer.transform);
            _rushRt = rshGo.GetComponent<RectTransform>();
            _rushRt.anchorMin = Vector2.zero;
            _rushRt.anchorMax = Vector2.zero;
            _rushRt.pivot = Vector2.zero;
            _rushRt.sizeDelta = new Vector2(852f, 824f);
            var rshImg = rshGo.AddComponent<Image>();
            rshImg.sprite = _uiCatalog != null ? _uiCatalog.chaserWipeRush : null;
            rshImg.raycastTarget = false;
            _wipeLayer.SetActive(false);

            // Flash + Veil + Skip label
            _flashRect = DeepSeaThemeFactory.CreateDimOverlay("ImpactFlash", _rootRt, new Color(0.82f, 0.97f, 1.0f, 0f), false);
            _fadeVeil = DeepSeaThemeFactory.CreateDimOverlay("FadeVeil", _rootRt, new Color(0.01f, 0.03f, 0.07f, 1f), false);

            _skipLabel = DeepSeaThemeFactory.CreateLabel("SkipHint", _rootRt, _uiCatalog, "空格 / 点击 跳过", 13, new Color(0.92f, 0.96f, 0.94f, 0.92f), TextAlignmentOptions.Right, false, false);
            DeepSeaThemeFactory.ApplyCrispOutline(_skipLabel);
            RectTransform skipRt = _skipLabel.rectTransform;
            skipRt.anchorMin = new Vector2(1f, 0f);
            skipRt.anchorMax = new Vector2(1f, 0f);
            skipRt.pivot = new Vector2(1f, 0f);
            skipRt.anchoredPosition = new Vector2(-22f, 18f);
            skipRt.sizeDelta = new Vector2(220f, 28f);
        }

        private static Image CreateRunnerImage(string name, Transform parent)
        {
            GameObject go = DeepSeaThemeFactory.CreateUiObject(name, parent);
            var img = go.AddComponent<Image>();
            img.raycastTarget = false;
            RectTransform rt = img.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.zero;
            rt.pivot = new Vector2(0.5f, 0f);
            return img;
        }

        private static Image CreateShadow(string name, Transform parent, float w, float h, float alpha)
        {
            GameObject go = DeepSeaThemeFactory.CreateUiObject(name, parent);
            var img = go.AddComponent<Image>();
            img.sprite = _softShadowSprite != null ? _softShadowSprite : DeepSeaThemeFactory.WhitePixelSprite;
            img.color = new Color(0.01f, 0.05f, 0.11f, alpha);
            img.raycastTarget = false;
            RectTransform rt = img.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.zero;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(w, h);
            return img;
        }
    }
}
