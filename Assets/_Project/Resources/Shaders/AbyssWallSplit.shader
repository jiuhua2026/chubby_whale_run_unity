Shader "ChubbyWhale/AbyssWallSplit"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _SplitAmount ("Split Amount", Range(0, 1)) = 0
        _SplitOriginX ("Split Origin X", Float) = 0
        _SplitCenterY ("Split Center Y", Float) = 0
        _SplitOpenY ("Split Open Y", Float) = 0
        _SplitSlope ("Split Slope", Float) = 0.52
        _SplitPhase ("Split Phase", Float) = 0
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
                float2 worldPos : TEXCOORD1;
            };

            sampler2D _MainTex;
            fixed4 _Color;
            float _Surge, _Heat, _Wave, _Opening;
            float _SplitAmount;
            float _SplitOriginX;
            float _SplitCenterY;
            float _SplitOpenY;
            float _SplitSlope;
            float _SplitPhase;

            v2f vert(appdata_t IN)
            {
                v2f OUT;
                OUT.vertex = UnityObjectToClipPos(IN.vertex);
                OUT.texcoord = IN.texcoord;
                OUT.color = IN.color * _Color;
                float4 wp = mul(unity_ObjectToWorld, IN.vertex);
                OUT.worldPos = wp.xy;
                return OUT;
            }

            fixed4 frag(v2f IN) : SV_Target
            {
                fixed4 tex = tex2D(_MainTex, IN.texcoord);
                fixed4 c = tex * IN.color;
                if (_Surge > 0.5)
                {
                    if (_Wave > 0.5)
                    {
                        // V2 palette mapped to the original four wave layers.
                        float light = dot(tex.gb, float2(0.78, 0.22));
                        float hot = saturate((light * 255.0 - 55.0) / 49.0) * _Heat;
                        c.rgb = saturate((light * float3(1.12, 0.36, 1.66)
                            + hot * float3(204, 21, -64) / 255.0) * IN.color.bgb);
                    }
                    else c.rgb = float3(9, 4, 18) / 255.0;
                    if (_Opening < 1.0)
                        c.a *= saturate((_Opening * 760 - abs(IN.worldPos.y - _SplitCenterY) * 64) / 60);
                }

                if (_SplitAmount > 0.001)
                {
                    float dxLeft = max(0.0, _SplitOriginX - IN.worldPos.x);
                    // Gentle organic deep-sea liquid ripple along the parting boundary (zero jagged lightning)
                    float ripple = sin(IN.worldPos.x * 2.8 + _SplitPhase) * 0.14
                                 + cos(IN.worldPos.x * 5.6 - _SplitPhase * 1.3) * 0.07;

                    float gapHalf = _SplitOpenY + dxLeft * _SplitSlope * (0.28 + 0.72 * _SplitAmount) + ripple;
                    float distFromCenter = abs(IN.worldPos.y - _SplitCenterY);

                    // Wide ~54px (0.84u) soft fluid feather so curtain & vertical wave pillars part smoothly
                    float feather = 0.84;
                    float keepMask = saturate((distFromCenter - gapHalf + feather * 0.35) / feather);

                    // Subtle muted slate-cyan ocean mist lift inside the feathered parting seam
                    float edgeDist = (distFromCenter - gapHalf) / 0.36;
                    float edgeBand = exp(-edgeDist * edgeDist) * c.a * (1.0 - _SplitAmount * 0.65);
                    c.rgb = saturate(c.rgb + fixed3(0.09, 0.24, 0.35) * edgeBand);
                    c.a *= keepMask;
                }

                return c;
            }
            ENDCG
        }
    }
}
