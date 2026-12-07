using UnityEngine;
using UnityEngine.UI;

namespace ChubbyWhale.UI
{
    /// <summary>
    /// Automatically adapts CanvasScaler MatchWidthOrHeight to mirror Godot's
    /// canvas_items + expand (for >=16:9 widescreen) while switching to width-match
    /// on narrower screens (<16:9) so wide UI modals never clip horizontally.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CanvasScaler))]
    public sealed class ResponsiveCanvasScaler : MonoBehaviour
    {
        public const float RefWidth = 1280f;
        public const float RefHeight = 720f;
        public const float RefAspect = RefWidth / RefHeight;

        private CanvasScaler _scaler;
        private int _lastW = -1;
        private int _lastH = -1;

        private void Awake()
        {
            _scaler = GetComponent<CanvasScaler>();
            ApplyIfDirty(true);
        }

        private void OnEnable()
        {
            if (_scaler == null) _scaler = GetComponent<CanvasScaler>();
            ApplyIfDirty(true);
        }

        private void Update()
        {
            ApplyIfDirty(false);
        }

        public void ApplyIfDirty(bool force)
        {
            if (_scaler == null) return;

            int w = Screen.width;
            int h = Screen.height;
            if (!force && w == _lastW && h == _lastH) return;

            _lastW = w;
            _lastH = h;

            _scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            _scaler.referenceResolution = new Vector2(RefWidth, RefHeight);
            _scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;

            float aspect = h > 0 ? (float)w / h : RefAspect;
            // >= 16:9: lock 720p vertical height and expand width naturally.
            // < 16:9: lock 1280px horizontal width so modals fit without left/right clipping.
            _scaler.matchWidthOrHeight = aspect >= RefAspect - 0.002f ? 1f : 0f;
        }
    }
}
