Shader "Anseong/FoundryBlade"
{
    SubShader
    {
        Tags { "Queue"="Transparent+10" "RenderType"="Transparent" }
        Pass
        {
            Cull Off ZWrite Off Blend One One ColorMask RGB
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            struct Input
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Output
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Output vert(Input v)
            {
                Output o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos=UnityObjectToClipPos(v.vertex);
                o.uv=v.uv;
                return o;
            }
            half4 frag(Output i) : SV_Target
            {
                float x=i.uv.x;
                float rim=1.3*exp2(-58*abs(x-.965))+.62*exp2(-98*abs(x-.802))
                         +.28*exp2(-102*abs(x-.57));
                float glow=x*(.22+.94*exp2(-7*abs(x-.94)));
                float3 cyan=float3(.04,.54,1)*glow+float3(.82,1,1)*rim;
                return half4(cyan*i.uv.y*saturate((1-x)*55),0);
            }
            ENDCG
        }
    }
}
