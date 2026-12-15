Shader "Anseong/PilotDisplay"
{
    Properties { _MainTex ("Pilot guide", 2D) = "white" {} }
    SubShader
    {
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            struct Input
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                float4 dial : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Output
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float4 dial : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Output vert(Input i)
            {
                Output o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_OUTPUT(Output,o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(i.vertex);
                o.uv = i.uv;
                o.dial = i.dial;
                return o;
            }
            // The dial is evaluated in angular design units. Moving a hand closer enlarges the
            // aperture without scaling the weight of the writing, divisions or moving highlights.
            float stroke(float dist, float width, float aa)
            {
                return 1-smoothstep(max(0,width-aa),width+aa,abs(dist));
            }
            float4 ring(float2 p, float4 dial)
            {
                float r=dial.x, rad=length(p), edge=rad-r;
                float angle=atan2(p.x,p.y+.0001);
                float deg=degrees(angle);
                float aa=max(.54,fwidth(rad)*.59);
                float q=abs(frac((deg+45)/90)*90-45);
                float ready=step(0,dial.z);
                float divisions=lerp(64,88,ready);
                float tick=angle*divisions/6.2831853;
                float ticks=stroke((frac(tick+.5)-.5)*6.2831853*r/divisions,.61,aa);
                float major=1-step(.5,abs(round(tick)-round(tick/(8-3*ready))*(8-3*ready)));
                float start=ready*6;
                ticks*=step(start,edge)*step(edge,start+4+(8-ready*4)*major);
                float white=ticks*.68;
                white=max(white,stroke(edge+5*(1-ready),ready>.5? .91 : .5,aa)*(ready>.5? .9*step(4,q):.36));
                float spoke=stroke(q*.0174533*r,.97,aa)*step(-13,edge)*step(edge,1);
                if (ready<.5) white=max(white,max(spoke,stroke(edge-3,1.14,aa)*step(q,15))*.8);
                float spin=frac((deg-degrees(dial.y)-5)/180+.5)*180-90;
                float sweep=stroke(edge+10-ready*4,ready>.5?1.29:.91,aa)*step(-65,spin)*step(spin,0);
                float flicker=exp(-abs(edge+10-ready*4)*.19-abs(r*radians(spin))*.067);
                float gold=ready>.5?spoke:1-smoothstep(2,4,rad);
                if(ready>.5){
                    float sector=abs(frac(deg/180+.5)*180-90);
                    gold=max(gold,stroke(edge-16,1.02+dial.w*.53,aa)*step(sector,85*dial.z)*.9);
                    white=max(white,sweep);
                }else gold=max(gold,sweep*.93);
                gold=max(gold,flicker*.85);
                float haze=ready*(1.-smoothstep(0.,r*1.36,rad))*(.035+.065*(1.-saturate(dial.z)));
                gold=max(gold,haze);
                float3 color=lerp(float3(1,.973,.919),float3(1,.60,.235),saturate(gold/max(.001,max(white,gold))));
                return float4(color,max(gold,white));
            }
            float4 frag(Output i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                UNITY_BRANCH if(i.dial.x>0) return ring((i.uv-.5)*(2*(i.dial.x+46)),i.dial);
                return tex2D(_MainTex,i.uv);
            }
            ENDCG
        }
    }
}
