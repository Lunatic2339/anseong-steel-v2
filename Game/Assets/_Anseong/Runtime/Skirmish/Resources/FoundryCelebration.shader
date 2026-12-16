Shader "Anseong/FoundryCelebration"
{
    SubShader
    {
        Tags { "Queue"="Transparent+8" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Cull Off ZWrite Off ZTest LEqual
            Blend One OneMinusSrcAlpha
            ColorMask RGB
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            struct Vertex
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                float4 tint : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Screen
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float4 tint : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Screen vert(Vertex v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Screen o;
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos=UnityObjectToClipPos(v.vertex);
                o.uv=v.uv;
                o.tint=v.tint;
                return o;
            }
            half4 frag(Screen i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float r=dot(i.uv,i.uv);
                float glow=saturate(1-r);
                float core=exp2(-18*r);
                float a=i.tint.a*(core+glow*glow*.38);
                return half4((i.tint.rgb*2.1+core*.12)*a,saturate(a));
            }
            ENDCG
        }
    }
}
