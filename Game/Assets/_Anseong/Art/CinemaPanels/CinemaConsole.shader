Shader "Anseong/CinemaConsole"
{
    Properties { _MainTex("Source",2D)="white"{} _Color("Colour", Color)=(1,1,1,1) _Mode("Portal",Float)=0 _Signal("Gain", Float)=0
        _Feed("Live channel",2D)="black"{} _Channel("Channel",Float)=0 }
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
            sampler2D _MainTex, _Feed;
            float4 _Color;
            float _Mode,_Signal,_Channel;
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
                if(_Mode>.5)
                {
                    float2 uv=(i.uv-float2(.012,.245))/float2(.973,.685);
                    if(all(uv>=0) && all(uv<=1))
                    {
                        if(_Channel<.5)return float4(.01,.096,.19,.045);
                        float3 video=tex2D(_Feed,uv).rgb;
                        float2 d=min(uv,1-uv)*float2(2.526,1);
                        float marks=step(min(d.x,d.y),.026)*step(.019,min(d.x,d.y))*step(max(d.x,d.y),.094);
                        float lamp=1-smoothstep(.009,.014,length((uv-float2(.032,.927))*float2(2.526,1)));
                        video=video*float3(.87,.98,1.08)+float3(.004,.012,.017);
                        video=lerp(video,float3(.65,.94,1),marks);
                        video=lerp(video,float3(1,.04,.01),lamp);
                        return float4(video,lerp(.045,1,_Signal));
                    }
                    if(_Channel>.5 && i.uv.y>.224 && i.uv.y<.232 && abs(i.uv.x-(_Channel-.5)/3)<.15)
                        c.rgb=float3(1,.49,.10);
                }
                return c;
            }
            ENDCG
        }
    }
}
