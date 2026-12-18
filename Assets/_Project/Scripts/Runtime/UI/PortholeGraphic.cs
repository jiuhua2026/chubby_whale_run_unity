using UnityEngine;
using UnityEngine.UI;

namespace ChubbyWhale.UI
{
    // One circular stencil on the actual shop and a matching foreground rim.
    // Both use canvas coordinates, so the stage and its child layout stay untouched.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class PortholeGraphic : MaskableGraphic
    {
        public const float EnterSeconds = .75f;
        public const float ExitSeconds = .50f;
        private const int Segments = 128;
        private float _open;
        private bool _rim;

        public void SetOpening(float open, bool rim)
        {
            _open = Mathf.Clamp01(open);
            _rim = rim;
            raycastTarget = rim;
            SetVerticesDirty();
        }

        public static float Radius(Vector2 size, float progress)
        {
            float maxRadius = size.magnitude * .5f + 110;
            return maxRadius * Mathf.Pow(Mathf.Clamp01(progress), 1.14f);
        }

        private static Color Hex(int rgb, float alpha = 1)
            => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb,
                (byte)Mathf.RoundToInt(255 * Mathf.Clamp01(alpha)));

        private static Vector2 Dir(float angle) => new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));

        private static void Disc(VertexHelper vh, Vector2 center, float radius, Color tint, int sides)
        {
            int start = vh.currentVertCount;
            vh.AddVert(center, tint, Vector2.zero);
            for (int i = 0; i < sides; i++)
                vh.AddVert(center + Dir(i * 2f * Mathf.PI / sides) * radius, tint, Vector2.zero);
            for (int i = 0; i < sides; i++)
                vh.AddTriangle(start, start + 1 + (i+1)%sides, start + 1 + i);
        }

        private static void Band(VertexHelper vh, Vector2 center, float inner, float outer,
            Color inside, Color outside, bool brass = false)
        {
            int start = vh.currentVertCount;
            for (int i = 0; i < Segments; i++)
            {
                float angle = i * 2f * Mathf.PI / Segments;
                Vector2 unit = Dir(angle);
                float glint = brass ? .77f + .23f * Mathf.Cos(3f*angle + .4f) : 1f;
                var a = inside * glint;
                var b = outside * glint;
                a.a = inside.a;
                b.a = outside.a;
                vh.AddVert(center + unit * inner, a, Vector2.zero);
                vh.AddVert(center + unit * outer, b, Vector2.zero);
            }
            for (int i = 0; i < Segments; i++)
            {
                int j = start + i*2, k = start + (i+1)%Segments*2;
                vh.AddTriangle(j, k, j+1);
                vh.AddTriangle(j+1, k, k+1);
            }
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect rect = rectTransform.rect;
            Vector2 center = rect.center + new Vector2(-167,74)*(1-_open);
            float radius = Radius(rect.size, _open);
            if (!_rim)
            {
                Disc(vh, center, Mathf.Max(.01f, radius), Color.white, Segments);
                return;
            }

            float peak = Mathf.Sin(_open * Mathf.PI);
            Color shade = Hex(0x000C1A, .55f*peak);
            Band(vh, center, radius, rect.size.magnitude + 240, shade, shade);
            Band(vh, center, radius*.55f, radius, Hex(0x196789,0), Hex(0x003B58,.58f*peak));
            float alpha = Mathf.Clamp01(radius/42);
            float scale = Mathf.Clamp01(radius/70);
            Color dark = Hex(0x381D18,alpha), light = Hex(0xFFE5A1,alpha);
            Band(vh,center,radius-5*scale,radius,Hex(0x9EF9FF,alpha),Hex(0x20546C,alpha));
            Band(vh,center,radius,radius+28*scale,dark,dark);
            Band(vh,center,radius+3*scale,radius+24*scale,light,Hex(0xD68737,alpha),true);
            Band(vh,center,radius+5*scale,radius+7*scale,light,light);
            Band(vh,center,radius+20*scale,radius+22*scale,dark,dark);
            Band(vh,center,radius+24*scale,radius+25*scale,light,light);
            for (int i = 0; i < 16; i++)
            {
                Vector2 pos = center + Dir(i*Mathf.PI/8-.16f*(1-_open))*(radius+13*scale);
                if (i%4==0)
                {
                    Disc(vh,pos,10*scale,dark,4);
                    Disc(vh,pos,8*scale,light,4);
                    Disc(vh,pos,5*scale,Hex(0x1B96A1,alpha),4);
                }
                else
                {
                    Disc(vh,pos,5*scale,dark,8);
                    Disc(vh,pos+Vector2.up,3.5f*scale,Hex(0xDF9C4F,alpha),8);
                }
                Disc(vh,pos+Vector2.up*2,1.6f*scale,light,6);
            }
            for (int i = 0; i < 12; i++)
            {
                var pos = center + Dir(i*Mathf.PI/6-.23f*_open)*(radius+37+i*41%61) + Vector2.up*(34*_open);
                float r = 2 + i%7;
                Disc(vh,pos,r,Hex(0x86EBFF,.7f*peak),12);
                Disc(vh,pos,r-1,Hex(0x10536B,.8f*peak),12);
                Disc(vh,pos+Vector2.up*(r*.5f),1.3f,Hex(0xffffff,peak),6);
            }
        }
    }
}
