// 기본 렌더링 전용. 흐린 하늘의 차가운 반사광을 장갑에만 더한다.
// 상향 면과 비스듬히 보이는 모서리를 분리하며, 조종석과 방패의 비침에는 관여하지 않는다.
Shader "Anseong/MechArmor"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _MainTex ("Albedo", 2D) = "white" {}
        _BumpMap ("Normal", 2D) = "bump" {}
        _BumpScale ("Normal scale", Range(0,2)) = 1
        _Metallic ("Metallic", Range(0,1)) = 0.1
        _Glossiness ("Smoothness", Range(0,1)) = 0.35
        _EmissionMap ("Emission", 2D) = "black" {}
        [HDR] _EmissionColor ("Emission color", Color) = (0,0,0,1)
        _SkyFill ("Cool skylight", Range(0,1)) = 0.32
        _EdgeFill ("Grazing reflection", Range(0,0.1)) = 0.018
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 300
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.0
        #pragma shader_feature_local _NORMALMAP
        #pragma shader_feature_local _EMISSION
        #include "UnityStandardUtils.cginc"

        sampler2D _MainTex, _BumpMap, _EmissionMap;
        half4 _Color, _EmissionColor;
        half _BumpScale, _Metallic, _Glossiness, _SkyFill, _EdgeFill;
        struct Input { float2 uv_MainTex; float3 worldPos; float3 worldNormal; INTERNAL_DATA };

        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            half3 paint = tex2D(_MainTex, IN.uv_MainTex).rgb * _Color.rgb;
            o.Albedo = paint;
            o.Metallic = _Metallic;
            o.Smoothness = _Glossiness;
            #if defined(_NORMALMAP)
                o.Normal = UnpackScaleNormal(tex2D(_BumpMap, IN.uv_MainTex), _BumpScale);
            #else
                o.Normal = half3(0,0,1);
            #endif
            #if !defined(UNITY_PASS_FORWARDADD) && !defined(UNITY_PASS_META)
            half3 n = WorldNormalVector(IN, o.Normal);
            n *= rsqrt(max(0.0001h, dot(n,n)));
            float3 view = UnityWorldSpaceViewDir(IN.worldPos);
            half3 v = view * rsqrt(max(0.0001, dot(view,view)));
            // 장면의 하늘 쪽으로 고정한다. 고개를 돌려도 광원의 방향은 변하지 않는다.
            half sky = saturate(dot(n, half3(-0.18h, 0.77h, -0.61h)) * 0.82h + 0.18h);
            half edge = 1.0h - saturate(dot(n,v));
            half glint = sky * (0.25h + edge * edge * 1.75h);
            o.Emission = half3(0.54h,0.76h,1.0h) * (paint * (_SkyFill * sky) + _EdgeFill * glint);
            #endif
            #if defined(_EMISSION)
                o.Emission += tex2D(_EmissionMap, IN.uv_MainTex).rgb * _EmissionColor.rgb;
            #endif
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Standard"
}
