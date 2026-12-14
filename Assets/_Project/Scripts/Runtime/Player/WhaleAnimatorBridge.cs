using ChubbyWhale.Config;
using UnityEngine;

namespace ChubbyWhale.Player
{
    /// <summary>
    /// Drives a child SpriteRenderer using baked anchorX/anchorY metadata so the player's foot contact
    /// stays pinned at the parent Transform origin across varying frame dimensions.
    /// </summary>
    public sealed class WhaleAnimatorBridge
    {
        private readonly SpriteRenderer _renderer;
        private readonly float _baseScale;
        private readonly GameConfigSO _config;

        private WhaleSkinAnimationSO _skin;
        private string _currentAction = string.Empty;
        private float _frameIndex;
        private float _timeAcc;

        public float LastFps { get; private set; }
        public float LastFpsRaw { get; private set; }
        public string CurrentAction => _currentAction;
        public int CurrentFrameIndex => Mathf.FloorToInt(_frameIndex);
        public bool IsLoaded => _skin != null && _skin.run != null && _skin.run.frames != null && _skin.run.frames.Length > 0;

        public WhaleAnimatorBridge(SpriteRenderer renderer, GameConfigSO config, WhaleSkinAnimationSO initialSkin)
        {
            _renderer = renderer;
            _config = config;
            _baseScale = config != null ? config.characterScale : 0.85f;
            _skin = initialSkin;
        }

        public void SetSkin(WhaleSkinAnimationSO skin)
        {
            if (skin == null || skin == _skin)
            {
                return;
            }

            _skin = skin;
            if (!string.IsNullOrEmpty(_currentAction) && HasClip(_currentAction))
            {
                _frameIndex = 0f;
                _timeAcc = 0f;
                ApplyFrame(0);
            }
        }

        public bool HasClip(string action)
        {
            if (_skin == null) return false;
            WhaleAnimClipData clip = _skin.GetClip(action);
            return clip != null && clip.frames != null && clip.frames.Length > 0;
        }

        public int FrameCount(string action)
        {
            if (_skin == null) return 0;
            WhaleAnimClipData clip = _skin.GetClip(action);
            return clip != null && clip.frames != null ? clip.frames.Length : 0;
        }

        public void Play(string action, float deltaTime, float fps, int forcedFrameIndex = -1, float fpsRaw = -1f)
        {
            if (!HasClip(action)) return;

            WhaleAnimClipData clip = _skin.GetClip(action);
            int count = clip.frames.Length;

            if (_currentAction != action)
            {
                _currentAction = action;
                _frameIndex = 0f;
                _timeAcc = 0f;
            }

            if (forcedFrameIndex >= 0)
            {
                _frameIndex = Mathf.Clamp(forcedFrameIndex, 0, count - 1);
                LastFps = 0f;
                LastFpsRaw = 0f;
            }
            else
            {
                LastFps = fps;
                LastFpsRaw = fpsRaw < 0f ? fps : fpsRaw;
                _timeAcc += deltaTime * Mathf.Max(fps, 0.01f);
                while (_timeAcc >= 1f)
                {
                    _timeAcc -= 1f;
                    _frameIndex = (_frameIndex + 1f) % count;
                }
            }

            int idx = Mathf.Clamp(Mathf.FloorToInt(_frameIndex), 0, count - 1);
            ApplyFrame(idx);
        }

        private void ApplyFrame(int index)
        {
            if (_renderer == null || _skin == null) return;

            WhaleAnimClipData clip = _skin.GetClip(_currentAction);
            if (clip == null || clip.frames == null || index < 0 || index >= clip.frames.Length) return;

            WhaleAnimFrame fr = clip.frames[index];
            _renderer.sprite = fr.sprite;

            float scale = _baseScale;
            if (clip.scaleMultiplier > 0.01f)
            {
                scale *= clip.scaleMultiplier;
            }
            if (fr.frameScale > 0.01f)
            {
                scale *= fr.frameScale;
            }
            bool uniform = _config != null ? _config.animUniformHeight : true;
            if (uniform && _currentAction == "run" && clip.uniformHeight && clip.medianHeightPx > 0f && fr.heightPx > 0f)
            {
                scale *= clip.medianHeightPx / fr.heightPx;
            }

            Transform t = _renderer.transform;
            t.localScale = new Vector3(scale, scale, 1f);

            // Sprite pivot is centered at (w/2, h/2); anchorY is measured top-down in source JSON.
            float offsetXPx = (fr.widthPx * 0.5f - fr.anchorXPx);
            float offsetYPx = (fr.anchorYPx - fr.heightPx * 0.5f);
            t.localPosition = new Vector3(
                (offsetXPx * scale) / GameConfigSO.PixelsPerUnit,
                (offsetYPx * scale) / GameConfigSO.PixelsPerUnit,
                0f);
        }
    }
}
