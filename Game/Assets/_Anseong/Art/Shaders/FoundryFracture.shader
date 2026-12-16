Shader "Anseong/FoundryFracture"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _MainTex ("Albedo", 2D) = "white" {}
        _BumpMap ("Normal", 2D) = "bump" {}
        _BumpScale ("Normal scale", Float) = 1
        _MetallicGlossMap ("Metallic", 2D) = "black" {}
        _GlossMapScale ("Smoothness", Float) = .5
        _EmissionMap ("Emission", 2D) = "black" {}
        [HDR] _EmissionColor ("Emission tint", Color) = (0,0,0,0)
        [HideInInspector] _Along ("Cut", Vector) = (1,0,0,0)
        [HideInInspector] _Across ("Shear", Vector) = (0,1,0,0)
        [HideInInspector] _Keep ("Piece", Float) = 1
        [HideInInspector] _Heat ("Heat", Float) = 0
        [HideInInspector] _Loss ("Loss", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "DisableBatching"="True" }
        Cull Off
        CGPROGRAM
        #pragma surface surf Standard vertex:vert fullforwardshadows addshadow
        #pragma target 3.0
        #include "UnityStandardUtils.cginc"
        sampler2D _MainTex, _BumpMap, _MetallicGlossMap, _EmissionMap;
        half4 _Color, _EmissionColor;
        half _GlossMapScale, _BumpScale, _Heat, _Loss, _Keep;
        float4 _Along, _Across;

        struct Input
        {
            float2 uv_MainTex;
            float2 station;
        };

        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            o.station = float2(dot(_Along, v.vertex), dot(_Across, v.vertex));
        }

        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            // Both pieces use the same jagged edge, in metres at the instant of separation.
            float x = IN.station.y;
            float ridge = .32*x + .33*abs(frac(2.3*x)-.5) + .12*abs(frac(6.7*x)-.5);
            float d = (IN.station.x - ridge)*_Keep;
            clip(d);
            if (_Loss > 0)
            {
                float2 cell = floor(IN.uv_MainTex*520);
                clip(frac(52.982*frac(dot(cell,float2(.06711056,.00583715)))) - _Loss);
            }
            half4 metal = tex2D(_MetallicGlossMap, IN.uv_MainTex);
            o.Albedo = tex2D(_MainTex,IN.uv_MainTex).rgb * _Color.rgb;
            o.Normal = UnpackScaleNormal(tex2D(_BumpMap, IN.uv_MainTex), _BumpScale);
            o.Metallic = metal.r;
            o.Smoothness = metal.a * _GlossMapScale;
            half hot = 1 - smoothstep(.015,.13+.34*_Heat,d);
            o.Emission = tex2D(_EmissionMap, IN.uv_MainTex).rgb * _EmissionColor.rgb
                       + hot * _Heat * half3(8, 1.55 + 2.5*_Heat, .28);
        }
        ENDCG
    }
}
