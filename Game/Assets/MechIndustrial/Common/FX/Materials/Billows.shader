Shader "MechIndustrial/FX/Billows"
{
    Properties
    {
        [NoScaleOffset] _MainTex ("Density field", 2D) = "white" {}
        [HideInInspector] _SunVector ("Sun", Vector) = (0.5,0.8,0.3,1)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _SunVector;
            struct Input {
                float4 vertex : POSITION;
                fixed4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings {
                float4 pos : SV_POSITION;
                fixed4 color : COLOR;
                float2 uv : TEXCOORD0;
                half3 light : TEXCOORD1;
                UNITY_FOG_COORDS(2)
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Varyings vert(Input v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.color = v.color;
                o.color.a *= saturate((-UnityObjectToViewPos(v.vertex).z - 0.25) * 0.3);
                o.light = mul((float3x3)UNITY_MATRIX_V, _SunVector.xyz);
                UNITY_TRANSFER_FOG(o,o.pos);
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                // Decode from linear data. Rotate the density slopes into view
                // space with the local UV gradient so every puff shares one sun.
                half4 field = tex2D(_MainTex,i.uv);
                float2 g = ddx(i.uv);
                g *= rsqrt(max(dot(g,g), 1.e-12));
                half2 n = field.rg * 2 - 1;
                half3 normalVS = half3(dot(n,g), dot(n,float2(-g.y,g.x)), sqrt(saturate(1-dot(n,n))));
                half direct = saturate(0.5 + 0.5 * dot(normalVS,i.light));
                half rim = saturate(-i.light.z) * (1 - field.a);
                half brightness = (0.42h + 0.53h*field.b + 0.58h*direct + 0.68h*rim) * _SunVector.w;
                #if defined(UNITY_COLORSPACE_GAMMA)
                    brightness = sqrt(brightness);
                #endif
                half4 result = half4(i.color.rgb*brightness,i.color.a*field.a);
                UNITY_APPLY_FOG(i.fogCoord,result);
                return result;
            }
            ENDCG
        }
    }
}
