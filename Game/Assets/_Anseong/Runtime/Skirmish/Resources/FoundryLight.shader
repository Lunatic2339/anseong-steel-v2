Shader "Anseong/FoundryLight"
{
    SubShader
    {
        Tags { "Queue"="Transparent+15" "RenderType"="Transparent" }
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
                float4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Output
            {
                float4 pos : SV_POSITION;
                half3 light : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Output vert(Input v)
            {
                Output o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos=UnityObjectToClipPos(v.vertex);
                o.light=v.color.rgb*v.color.a;
                return o;
            }
            half4 frag(Output i) : SV_Target { return half4(i.light,0); }
            ENDCG
        }
    }
}
