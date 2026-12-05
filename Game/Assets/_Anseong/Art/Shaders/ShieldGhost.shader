// 조종사가 방패를 든 동안 자기 화면에서만 쓰는 비치는 방패. 기본 렌더링(Built-in) 전용.
// 방패 너머의 보스와 날아오는 포탄이 보여야 하므로 면은 거의 비우고 가장자리(비스듬히 보이는 면)만 빛낸다.
// 겹친 면이 색을 쌓지 않게 깊이를 먼저 적고 맨 앞의 한 겹만 그린다. 연기·불꽃 같은 다른 비치는 것들 뒤에 그려야
// 방패 너머의 것이 깊이에 걸려 지워지지 않는다(그리는 차례를 뒤로 미뤘다).
Shader "Anseong/ShieldGhost"
{
    Properties
    {
        [HDR] _Color ("Rim color", Color) = (0.55, 0.9, 1, 0.55)
        _Fill ("Face alpha", Range(0, 0.3)) = 0.025
        _RimPower ("Rim sharpness", Range(0.5, 8)) = 2.6
    }
    SubShader
    {
        Tags { "Queue"="Transparent+600" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Back
        Pass
        {
            ZWrite On
            ColorMask 0
        }
        Pass
        {
            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            fixed4 _Color;
            half _Fill, _RimPower;
            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float3 normal : TEXCOORD0; float3 view : TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };
            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.normal = UnityObjectToWorldNormal(v.normal);
                o.view = WorldSpaceViewDir(v.vertex);
                return o;
            }
            fixed4 frag (v2f i) : SV_Target
            {
                half rim = 1.0 - saturate(dot(normalize(i.view), normalize(i.normal)));
                return fixed4(_Color.rgb, _Fill + _Color.a * pow(rim, _RimPower));
            }
            ENDCG
        }
    }
    FallBack Off
}
