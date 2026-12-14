Shader "Anseong/SteelGlass"
{
    Properties { _MainTex ("Instrument atlas", 2D) = "white" {} }
    SubShader
    {
        Tags { "Queue"="Transparent+42" "RenderType"="Transparent" "IgnoreProjector"="True" "DisableBatching"="True" }
        Cull Off ZWrite Off ZTest LEqual
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            struct Input {
                float4 vertex : POSITION;
                float3 uv : TEXCOORD0;
                float4 tint : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varying {
                float4 pos : SV_POSITION;
                float3 uv : TEXCOORD0;
                float4 tint : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Varying vert(Input v)
            {
                Varying o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.tint = v.tint;
                return o;
            }
            half4 frag(Varying i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 uv = i.uv.xy / i.uv.z;
                half4 texel = tex2Dbias(_MainTex, float4(uv, 0, -.06));
                // 옆 유리의 바깥 끝으로 갈수록 반사광이 사라지게 한다.
                float2 p = float2(uv.x, 1 - uv.y) * 2048;
                if (p.x > 1050 && p.x < 1530 && p.y < 830)
                {
                    float fade = min(min(p.x - 1060, 1520 - p.x), min(p.y, 820 - p.y));
                    texel.a *= smoothstep(0, 54, fade);
                }
                #ifndef UNITY_COLORSPACE_GAMMA
                // 선형 합성에서 가는 흰 선의 낮은 알파가 넓은 흰 띠로 변하지 않도록 보상.
                half brightness = max(max(texel.r, texel.g), texel.b);
                texel.a *= lerp(1.26h, .36h + .64h * texel.a, brightness);
                #endif
                half3 light = texel.rgb * i.tint.rgb;
                #ifndef UNITY_COLORSPACE_GAMMA
                // 제철소의 노출·톤 매핑이 은색과 색 신호를 모두 흰색으로 밀어내는 현상을 보정한다.
                half peak = max(max(light.r, light.g), light.b);
                light = max(0, light * 1.14h - peak * .14h);
                light *= .55h + .26h * light;
                #endif
                return half4(light, saturate(texel.a * i.tint.a));
            }
            ENDCG
        }
    }
}
