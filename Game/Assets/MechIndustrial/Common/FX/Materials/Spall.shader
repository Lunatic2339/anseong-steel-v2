Shader "MechIndustrial/FX/Spall"
{
    Properties
    {
        [HideInInspector] _SunVector ("Sun", Vector) = (0.5,0.8,0.3,1)
    }
    SubShader
    {
        Tags { "Queue"="Geometry" "RenderType"="Opaque" }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            float4 _SunVector;
            struct Input {
                float4 vertex: POSITION;
                float3 normal: NORMAL;
                fixed4 color: COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings {
                float4 pos: SV_POSITION;
                half3 tint: COLOR;
                UNITY_FOG_COORDS(0)
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Varyings vert(Input v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                float3 n = UnityObjectToWorldNormal(v.normal);
                float3 h = normalize(normalize(WorldSpaceViewDir(v.vertex)) + _SunVector.xyz);
                half light = saturate(dot(n, _SunVector.xyz));
                half glint = pow(saturate(dot(n,h)), 30) * light;
                o.tint = (v.color.rgb * (0.39h + 0.16h*n.y + 1.04h*light) + 0.31h*glint) * _SunVector.w;
                UNITY_TRANSFER_FOG(o,o.pos);
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                half4 result = half4(i.tint,1);
                UNITY_APPLY_FOG(i.fogCoord,result);
                return result;
            }
            ENDCG
        }
    }
}
