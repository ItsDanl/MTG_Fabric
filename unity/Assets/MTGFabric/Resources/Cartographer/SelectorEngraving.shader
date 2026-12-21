Shader "MTGFabric/UI/SelectorEngraving"
{
    Properties {
        [PerRendererData] _MainTex ("Artwork", 2D) = "white" {}
    }
    SubShader {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" }
        Cull Off Lighting Off ZWrite Off ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        Pass {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            struct Input { float4 vertex : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Output {
                float4 position : SV_POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
                float2 canvas : TEXCOORD1;
            };
            sampler2D _MainTex;
            float4 _ClipRect;

            Output vert(Input v) {
                Output o;
                o.position = UnityObjectToClipPos(v.vertex);
                o.color = v.color;
                o.uv = v.uv;
                o.canvas = v.vertex.xy;
                return o;
            }

            fixed4 frag(Output i) : SV_Target {
                fixed4 texel = tex2D(_MainTex, i.uv);
                // Keep inked engraving strokes. The two neutral atlas backgrounds
                // cluster at 20–25 sRGB; filter narrow neutrals out of the UI only.
                float3 srgb = texel.rgb;
                #ifndef UNITY_COLORSPACE_GAMMA
                srgb = LinearToGammaSpace(srgb);
                #endif
                float peak = max(srgb.r, max(srgb.g, srgb.b));
                float floorValue = min(srgb.r, min(srgb.g, srgb.b));
                float ink = max(smoothstep(0.115, 0.27, peak),
                                smoothstep(0.026, 0.11, peak - floorValue));
                fixed4 color = texel * i.color;
                color.a *= ink;
                #ifdef UNITY_UI_CLIP_RECT
                color.a *= UnityGet2DClipping(i.canvas, _ClipRect);
                #endif
                return color;
            }
            ENDCG
        }
    }
}
