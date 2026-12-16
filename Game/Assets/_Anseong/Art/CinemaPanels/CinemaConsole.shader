Shader "Anseong/CinemaConsole"
{
    Properties { _MainTex("Source",2D)="white"{} _Color("Colour", Color)=(1,1,1,1) _Mode("Portal",Float)=0 _Signal("Gain", Float)=0 }
    SubShader
    {
        Tags { "Queue"="Transparent+2" "RenderType"="Transparent" }
        Pass
        {
            Cull Off ZWrite Off Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            struct app {float4 v:POSITION;float2 uv:TEXCOORD0;float4 c:COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct pack {float4 p:SV_POSITION;float2 uv:TEXCOORD0;float4 c:COLOR; UNITY_VERTEX_OUTPUT_STEREO };
            sampler2D _MainTex;
            float4 _Color;
            float _Mode,_Signal;
            pack vert(app i){
                pack o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_OUTPUT(pack,o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.p=UnityObjectToClipPos(i.v);o.uv=i.uv;o.c=i.c;return o;
            }
            float4 frag(pack i):SV_Target
            {
                float4 c=tex2D(_MainTex,i.uv)*_Color;
                if(_Mode>.5 && i.uv.y>.245 && i.uv.y<.93 && i.uv.x>.012 && i.uv.x<.985)
                    return float4(.01,.096,.19,_Signal*(.13+.04*sin(i.uv.y*880)));
                return c;
            }
            ENDCG
        }
    }
}
