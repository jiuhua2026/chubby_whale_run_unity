Shader "ChubbyWhale/ChaserOutline"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Body Tint", Color) = (1,1,1,1)
        _OutlineColor ("Outline Color", Color) = (0.40, 0.82, 1.0, 0.30)
        _OutlinePx ("Outline Width (px)", Range(0, 4)) = 1.3
        _AlphaCutoff ("Inner Fringe Cutoff", Range(0, 0.9)) = 0.56
    }

    SubShader
    {
        Tags
        {
            "Queue"="Transparent"
            "IgnoreProjector"="True"
            "RenderType"="Transparent"
            "PreviewType"="Plane"
            "CanUseSpriteAtlas"="True"
        }

        Cull Off
        Lighting Off
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata_t
            {
                float4 vertex   : POSITION;
                float4 color    : COLOR;
                float2 texcoord : TEXCOORD0;
            };

            struct v2f
            {
                float4 vertex   : SV_POSITION;
                fixed4 color    : COLOR;
                float2 texcoord : TEXCOORD0;
            };

            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            fixed4 _Color;
            fixed4 _OutlineColor;
            float _OutlinePx;
            float _AlphaCutoff;

            v2f vert(appdata_t IN)
            {
                v2f OUT;
                OUT.vertex = UnityObjectToClipPos(IN.vertex);
                OUT.texcoord = IN.texcoord;
                OUT.color = IN.color * _Color;
                return OUT;
            }

            float SampleAlpha(float2 uv)
            {
                if (uv.x < 0.0 || uv.x > 1.0 || uv.y < 0.0 || uv.y > 1.0)
                    return 0.0;
                return tex2D(_MainTex, uv).a;
            }

            fixed4 frag(v2f IN) : SV_Target
            {
                fixed4 tex = tex2D(_MainTex, IN.texcoord);
                float2 stepUv = _MainTex_TexelSize.xy * _OutlinePx;

                float a0 = SampleAlpha(IN.texcoord + float2( stepUv.x,  0.0));
                float a1 = SampleAlpha(IN.texcoord + float2(-stepUv.x,  0.0));
                float a2 = SampleAlpha(IN.texcoord + float2( 0.0,  stepUv.y));
                float a3 = SampleAlpha(IN.texcoord + float2( 0.0, -stepUv.y));
                float a4 = SampleAlpha(IN.texcoord + float2( 0.71 * stepUv.x,  0.71 * stepUv.y));
                float a5 = SampleAlpha(IN.texcoord + float2(-0.71 * stepUv.x,  0.71 * stepUv.y));
                float a6 = SampleAlpha(IN.texcoord + float2( 0.71 * stepUv.x, -0.71 * stepUv.y));
                float a7 = SampleAlpha(IN.texcoord + float2(-0.71 * stepUv.x, -0.71 * stepUv.y));
                float nMax = max(max(max(a0, a1), max(a2, a3)), max(max(a4, a5), max(a6, a7)));
                float nAvg = (a0 + a1 + a2 + a3 + a4 + a5 + a6 + a7) * 0.125;

                float masterFade = IN.color.a;
                float bodyMask = smoothstep(_AlphaCutoff, _AlphaCutoff + 0.24, tex.a);
                fixed3 bodyRgb = tex.rgb * IN.color.rgb;
                float bodyAlpha = smoothstep(0.48, 0.84, tex.a) * masterFade;

                float softRim = smoothstep(0.08, 0.78, lerp(nAvg, nMax, 0.45));
                float rimMask = softRim * (1.0 - smoothstep(0.50, 0.85, tex.a));
                float rimEnable = saturate(_OutlineColor.a * 4.0);
                fixed3 outRgb = lerp(bodyRgb, _OutlineColor.rgb, (1.0 - bodyMask) * rimEnable);
                float outAlpha = max(bodyAlpha, rimMask * _OutlineColor.a * masterFade);

                return fixed4(outRgb, outAlpha);
            }
            ENDCG
        }
    }

    Fallback "Sprites/Default"
}
