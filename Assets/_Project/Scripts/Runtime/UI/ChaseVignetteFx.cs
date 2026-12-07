using UnityEngine;
using UnityEngine.UI;

namespace ChubbyWhale.UI
{
    /// <summary>
    /// Full-screen 4-edge gradient vignette driven smoothly by Chaser proximity pressure [0..1].
    /// Mirrors Godot ChaseVignette.gd (SIDE=0.26, TOP=0.24, EDGE_ALPHA=0.5, pow(t, 1.7)).
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class ChaseVignetteFx : MaskableGraphic
    {
        private const int Bands = 18;
        private const float SideRatio = 0.26f;
        private const float TopRatio = 0.24f;
        private const float EdgeAlpha = 0.5f;

        [Range(0f, 1f)]
        [SerializeField] private float strength;
        [SerializeField] private Color baseColor = new Color(0.01f, 0.03f, 0.06f, 1f);
        [SerializeField] private Color enrageTintColor = new Color(0.14f, 0.01f, 0.04f, 1f);
        [Range(0f, 1f)]
        [SerializeField] private float enrageBlend;

        public float Strength
        {
            get => strength;
            set
            {
                float clamped = Mathf.Clamp01(value);
                if (!Mathf.Approximately(clamped, strength))
                {
                    strength = clamped;
                    SetVerticesDirty();
                }
            }
        }

        public float EnrageBlend
        {
            get => enrageBlend;
            set
            {
                float clamped = Mathf.Clamp01(value);
                if (!Mathf.Approximately(clamped, enrageBlend))
                {
                    enrageBlend = clamped;
                    SetVerticesDirty();
                }
            }
        }

        protected override void Awake()
        {
            base.Awake();
            raycastTarget = false;
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (strength <= 0.002f)
            {
                return;
            }

            Rect r = GetPixelAdjustedRect();
            if (r.width <= 1f || r.height <= 1f)
            {
                return;
            }

            float w = r.width * SideRatio;
            float h = r.height * TopRatio;
            float maxAlpha = strength * EdgeAlpha;
            Color rgb = Color.Lerp(baseColor, enrageTintColor, enrageBlend);

            for (int i = 0; i < Bands; i++)
            {
                float t0 = (float)i / Bands;
                float t1 = (float)(i + 1) / Bands;
                float a0 = maxAlpha * Mathf.Pow(1f - t0, 1.7f);
                float a1 = maxAlpha * Mathf.Pow(1f - t1, 1.7f);
                Color outer = new Color(rgb.r, rgb.g, rgb.b, a0);
                Color inner = new Color(rgb.r, rgb.g, rgb.b, a1);

                // Left band (outer = left edge t0=0 -> inner = w*t1)
                float lx0 = r.xMin + w * t0;
                float lx1 = r.xMin + w * t1;
                AddGradientQuad(vh, lx0, r.yMin, lx1, r.yMax, outer, outer, inner, inner);

                // Right band (outer = right edge -> inner = right - w*t1)
                float rx0 = r.xMax - w * t1;
                float rx1 = r.xMax - w * t0;
                AddGradientQuad(vh, rx0, r.yMin, rx1, r.yMax, inner, inner, outer, outer);

                // Bottom band (outer = bottom edge -> inner = bottom + h*t1)
                float by0 = r.yMin + h * t0;
                float by1 = r.yMin + h * t1;
                AddGradientQuad(vh, r.xMin, by0, r.xMax, by1, outer, inner, inner, outer);

                // Top band (outer = top edge -> inner = top - h*t1)
                float ty0 = r.yMax - h * t1;
                float ty1 = r.yMax - h * t0;
                AddGradientQuad(vh, r.xMin, ty0, r.xMax, ty1, inner, outer, outer, inner);
            }
        }

        private static void AddGradientQuad(
            VertexHelper vh,
            float x0,
            float y0,
            float x1,
            float y1,
            Color bl,
            Color tl,
            Color tr,
            Color br)
        {
            int idx = vh.currentVertCount;
            vh.AddVert(new Vector3(x0, y0, 0f), bl, Vector2.zero);
            vh.AddVert(new Vector3(x0, y1, 0f), tl, Vector2.up);
            vh.AddVert(new Vector3(x1, y1, 0f), tr, Vector2.one);
            vh.AddVert(new Vector3(x1, y0, 0f), br, Vector2.right);
            vh.AddTriangle(idx, idx + 1, idx + 2);
            vh.AddTriangle(idx, idx + 2, idx + 3);
        }
    }
}
