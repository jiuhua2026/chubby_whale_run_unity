using System;
using ChubbyWhale.Config;
using ChubbyWhale.FX;
using UnityEngine;
using UnityEngine.UI;

namespace ChubbyWhale.UI
{
    /// <summary>
    /// Full-screen 320x180 pixel-dissolve curtain (matches Godot TransitionOverlay.gd).
    /// Advances via unscaledDeltaTime so transitions run even while paused, firing onMid at frame >= 21.
    /// </summary>
    public sealed class TransitionCurtain : MonoBehaviour
    {
        private const int MidFrameIndex = 21;

        [SerializeField] private FxCatalogSO fxCatalog;

        private Canvas _canvas;
        private Image _curtainImage;
        private Sprite[] _frames;
        private float _fps = 20f;

        private bool _playing;
        private bool _midFired;
        private float _elapsed;
        private float _speedScale = 2.4f;
        private Action _onMid;

        public bool IsPlaying => _playing;

        public void Initialize(FxCatalogSO catalog)
        {
            fxCatalog = catalog;
            EnsureBuilt();
            SetHidden();
        }

        public void PlayDissolve(Action onMid, float speedScale = 2.4f)
        {
            if (_playing)
            {
                return;
            }

            EnsureBuilt();
            if (_frames == null || _frames.Length == 0)
            {
                onMid?.Invoke();
                return;
            }

            _onMid = onMid;
            _speedScale = Mathf.Max(speedScale, 0.1f);
            _elapsed = 0f;
            _midFired = false;
            _playing = true;

            _curtainImage.enabled = true;
            _curtainImage.sprite = _frames[0];
            _canvas.enabled = true;
            gameObject.SetActive(true);
        }

        private void Update()
        {
            if (!_playing || _frames == null || _frames.Length == 0)
            {
                return;
            }

            _elapsed += Time.unscaledDeltaTime * _speedScale;
            int idx = Mathf.FloorToInt(_elapsed * _fps);
            if (idx >= _frames.Length)
            {
                FireMidOnce();
                _playing = false;
                SetHidden();
                return;
            }

            int clamped = Mathf.Clamp(idx, 0, _frames.Length - 1);
            _curtainImage.sprite = _frames[clamped];
            if (!_midFired && clamped >= MidFrameIndex)
            {
                FireMidOnce();
            }
        }

        private void FireMidOnce()
        {
            if (_midFired) return;
            _midFired = true;
            Action cb = _onMid;
            _onMid = null;
            cb?.Invoke();
        }

        private void EnsureBuilt()
        {
            if (_canvas == null)
            {
                _canvas = DeepSeaThemeFactory.ConfigureScreenCanvas(gameObject, 220, addRaycaster: true);
            }

            if (_curtainImage == null)
            {
                RectTransform rt = DeepSeaThemeFactory.CreateFullRect("DissolveImage", transform);
                _curtainImage = rt.gameObject.AddComponent<Image>();
                _curtainImage.preserveAspect = false;
                _curtainImage.raycastTarget = true;
                _curtainImage.enabled = false;
            }

            if (_frames == null && fxCatalog != null && fxCatalog.TryGet("ui/pixel_dissolve", out FxSpecEntry entry))
            {
                _fps = Mathf.Max(1f, entry.fps);
                _frames = PixelFxPlayer.GetOrBuildFrames(entry);
            }
        }

        private void SetHidden()
        {
            if (_curtainImage != null) _curtainImage.enabled = false;
            if (_canvas != null) _canvas.enabled = false;
        }
    }
}
