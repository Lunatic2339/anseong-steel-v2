Shader "Anseong/PowerSleeve"
{
    Properties { _Lift ("Open", Float) = 0   _Heat ("Heat", Float) = 0 }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            float _Lift, _Heat;
            struct app { float4 vertex:POSITION; float3 normal:NORMAL; float2 tag:TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos:SV_POSITION; float3 n:TEXCOORD0; float3 eye:TEXCOORD1; float tint:TEXCOORD2; UNITY_VERTEX_OUTPUT_STEREO };
            v2f vert(app v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                v.vertex.xy *= .52 + .48 * _Lift + v.tag.x * _Heat * .24;
                v.vertex.z += sign(v.vertex.z) * v.tag.x * _Heat * .24;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.n = UnityObjectToWorldNormal(v.normal);
                o.eye = WorldSpaceViewDir(v.vertex);
                o.tint = v.tag.y;
                return o;
            }
            half4 frag(v2f i):SV_Target
            {
                float3 n = normalize(i.n), eye = normalize(i.eye);
                float spec = pow(saturate(dot(normalize(eye + float3(.3,.85,-.3)),n)),22);
                float rim = pow(1-saturate(dot(eye,n)),3);
                float3 shell = float3(.38,.42,.44) * i.tint * (.47 + .4 * n.y) + spec * .43 + rim * .074;
                float3 coil = lerp(float3(.26,.045,.006),float3(2.2,.26,.018),_Heat);
                return half4(i.tint < 0 ? coil : shell + float3(.019,.006,.001)*_Heat,1);
            }
            ENDCG
        }
    }
}
