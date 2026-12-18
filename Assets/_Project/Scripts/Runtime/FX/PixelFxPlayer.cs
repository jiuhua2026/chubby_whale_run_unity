using System;
using System.Collections.Generic;
using ChubbyWhale.Config;
using UnityEngine;

namespace ChubbyWhale.FX
{
    /// <summary>
    /// Sprite-sheet VFX player matching Godot PixelFxPlayer.gd (nearest-neighbor, semantic origin pivot,
    /// looping ambient or auto-disabling one-shot playback).
    /// </summary>
    [RequireComponent(typeof(SpriteRenderer))]
    public sealed class PixelFxPlayer : MonoBehaviour
    {
        private static readonly Dictionary<string, Sprite[]> FrameCache = new Dictionary<string, Sprite[]>();

        public event Action OnFinished;

        private SpriteRenderer _sr;
        private FxSpecEntry _spec;
        private Sprite[] _frames;
        private float _time;
        private int _currentFrame = -1;
        private bool _oneShot;
        private bool _autoDestroy;
        private float _speedScale = 1f;
        private bool _done;
        private bool _autoAdvance = true;

        public bool AutoAdvance
        {
            get => _autoAdvance;
            set => _autoAdvance = value;
        }

        public SpriteRenderer Renderer => _sr != null ? _sr : (_sr = GetComponent<SpriteRenderer>());
        public int CurrentFrame => _currentFrame;

        public bool Play(
            FxCatalogSO catalog,
            string key,
            bool oneShot = false,
            float speedScale = 1f,
            float normalizedPhase = 0f,
            bool autoDestroy = true,
            string sortingLayer = "VFXForeground",
            int sortingOrder = 0)
        {
            if (catalog == null || !catalog.TryGet(key, out FxSpecEntry entry))
            {
                return false;
            }

            _sr = Renderer;
            _sr.sortingLayerName = sortingLayer;
            _sr.sortingOrder = sortingOrder;

            _spec = entry;
            _frames = GetOrBuildFrames(entry);
            if (_frames == null || _frames.Length == 0)
            {
                return false;
            }

            _oneShot = oneShot;
            _autoDestroy = autoDestroy;
            _speedScale = Mathf.Max(speedScale, 0.01f);
            _done = false;

            float duration = _frames.Length / Mathf.Max(entry.fps, 1f);
            _time = Mathf.Clamp01(normalizedPhase) * duration;
            _currentFrame = -1;
            ApplyFrame(0);
            Advance(0f);
            return true;
        }

        public void SetPlaybackSpeed(float speed) => _speedScale = Mathf.Max(0.01f, speed);

        public void SetFlippedX(bool flipX)
        {
            if (_sr == null) _sr = GetComponent<SpriteRenderer>();
            if (_sr != null) _sr.flipX = flipX;
        }

        public void Advance(float dt)
        {
            if (_spec == null || _frames == null || _frames.Length == 0 || _done)
            {
                return;
            }

            _time += dt * _speedScale;
            int total = _frames.Length;
            int rawIdx = Mathf.FloorToInt(_time * _spec.fps);

            if (_oneShot)
            {
                if (rawIdx >= total)
                {
                    ApplyFrame(total - 1);
                    _done = true;
                    OnFinished?.Invoke();
                    if (_autoDestroy)
                    {
                        Destroy(gameObject);
                    }
                    else
                    {
                        gameObject.SetActive(false);
                    }
                    return;
                }

                ApplyFrame(Mathf.Clamp(rawIdx, 0, total - 1));
            }
            else
            {
                int idx = ((rawIdx % total) + total) % total;
                ApplyFrame(idx);
            }
        }

        private void Awake()
        {
            _sr = GetComponent<SpriteRenderer>();
        }

        private void Update()
        {
            if (_autoAdvance)
            {
                Advance(Time.deltaTime);
            }
        }

        private void ApplyFrame(int idx)
        {
            if (idx == _currentFrame || _sr == null || _frames == null)
            {
                return;
            }

            _currentFrame = idx;
            _sr.sprite = _frames[idx];
        }

        public static Sprite[] GetOrBuildFrames(FxSpecEntry entry)
        {
            Texture2D tex = entry.texture;
            if (tex == null)
            {
                return Array.Empty<Sprite>();
            }

            string cacheKey = $"{entry.key}_{tex.GetInstanceID()}_{tex.width}x{tex.height}";
            if (FrameCache.TryGetValue(cacheKey, out Sprite[] cached))
            {
                return cached;
            }

            int cols = Mathf.Max(1, entry.columns);
            int count = Mathf.Max(1, entry.frameCount);
            int rows = Mathf.Max(1, Mathf.CeilToInt((float)count / cols));

            // Respect actual imported texture scale in case a platform ever caps maxTextureSize
            float expectedW = cols * entry.frameWidth;
            float scaleX = expectedW > 0f ? (tex.width / expectedW) : 1f;
            float expectedH = rows * entry.frameHeight;
            float scaleY = expectedH > 0f ? (tex.height / expectedH) : scaleX;

            float fw = entry.frameWidth * scaleX;
            float fh = entry.frameHeight * scaleY;
            float ppu = GameConfigSO.PixelsPerUnit * scaleX;

            // Convert top-left originPx to bottom-left normalized Sprite pivot
            Vector2 pivot = new Vector2(
                entry.originPx.x / Mathf.Max(1f, entry.frameWidth),
                1f - (entry.originPx.y / Mathf.Max(1f, entry.frameHeight)));

            var sprites = new Sprite[count];
            for (int i = 0; i < count; i++)
            {
                int row = i / cols;
                int col = i % cols;
                float x = col * fw;
                float y = tex.height - (row + 1) * fh;
                if (x + fw > tex.width + 0.5f || y < -0.5f)
                {
                    sprites[i] = sprites[Mathf.Max(0, i - 1)];
                    continue;
                }

                sprites[i] = Sprite.Create(
                    tex,
                    new Rect(x, Mathf.Max(0f, y), Mathf.Min(fw, tex.width - x), Mathf.Min(fh, tex.height)),
                    pivot,
                    ppu,
                    0,
                    SpriteMeshType.FullRect);
            }

            FrameCache[cacheKey] = sprites;
            return sprites;
        }
    }
}
