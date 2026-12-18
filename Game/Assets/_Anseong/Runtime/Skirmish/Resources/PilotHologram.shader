Shader "Anseong/PilotHologram"
{
    SubShader
    {
        CGINCLUDE
        #include "UnityCG.cginc"
        float4x4 _Joints[256];
        float _Clock, _Impact, _Kick, _Sweep;
        struct Input
        {
            float4 vertex:POSITION;
            float3 normal:NORMAL;
            float3 edge:TEXCOORD0;
            float4 joints:TEXCOORD1;
            float4 weights:TEXCOORD2;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };
        struct Output
        {
            float4 pos:SV_POSITION;
            float3 norm:TEXCOORD0;
            float3 view:TEXCOORD1;
            float3 local:TEXCOORD2;
            float3 edge:TEXCOORD3;
            UNITY_VERTEX_OUTPUT_STEREO
        };
        Output vert(Input v)
        {
            Output o;
            UNITY_SETUP_INSTANCE_ID(v);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
            int4 bones=(int4)v.joints;
            float4x4 m=_Joints[bones.x]*v.weights.x+_Joints[bones.y]*v.weights.y
                      +_Joints[bones.z]*v.weights.z+_Joints[bones.w]*v.weights.w;
            float3 p=mul(m,v.vertex).xyz;
            float torso=smoothstep(.25,.8,p.y);
            p.z+=torso*(_Kick*.105-.006*sin(3*_Clock));
            p.y+=torso*(.004*sin(3*_Clock)-_Kick*.018);
            bool held=v.edge.z>1.5;
            if(held)p=v.vertex.xyz;
            o.edge=v.edge;
            o.local=p;
            o.view=ObjSpaceViewDir(float4(p,1));
            o.norm=held ? v.normal : mul((float3x3)m,v.normal);
            o.pos=UnityObjectToClipPos(float4(p,1));
            if(_Sweep<0 && v.edge.z>.5 && !held)o.pos=float4(0,0,-1,1);
            return o;
        }
        static const float3 cyan=float3(.075,.78,1);
        static const float3 blue=float3(.005,.22,.83);
        half4 frag(Output i):SV_Target
        {
            float3 normal=normalize(i.norm);
            float rim=pow(1-saturate(dot(normal,normalize(i.view))),2.6);
            float key=saturate(dot(normal,normalize(float3(.42,.75,-.56))));
            float stripe=.5+.5*cos(i.local.y*520-_Clock*4);
            float band=abs(frac(i.local.y*.78-.33*_Clock)-.5);
            float scan=exp2(-42*band)+exp2(-360*band);
            float3 bary=float3(i.edge.xy,1-i.edge.x-i.edge.y);
            float3 px=bary/max(fwidth(bary),.0001);
            float wire=1-smoothstep(.04,.86,min(min(px.x,px.y),px.z));
            float thin=saturate(1.15-dot(fwidth(bary),float3(.26,.26,.26)));
            float edge=wire*thin;
            float3 rgb=blue*(.09+.33*key+stripe*.11+scan*.19)
                       +cyan*(rim*1.3+scan*.46+edge*(.51+scan*.59))
                       +float3(.4,.6,.62)*pow(rim,4);
            float blade=saturate(i.edge.z);
            float warn=smoothstep(.65,.9,_Sweep)*(1-smoothstep(1,1.25,_Sweep));
            // 양쪽 모두 같은 청색 와이어. 공격 예고는 날의 밝기만 올린다.
            float3 wireColor=cyan*(.85+warn*.55)+float3(.08,.14,.16);
            float3 steel=blue*(.28+.22*key+.12*stripe)+wireColor*(edge*.87+rim*.68+scan*.28);
            rgb=lerp(rgb,steel,blade);
            rgb+=_Impact*float3(.75,1,1);
            float project=1-smoothstep(1.67,1.99,_Sweep);
            return half4(rgb,saturate(.56+.45*rim+.37*edge+.1*blade)*project);
        }

        struct Lamp
        {
            float4 pos:SV_POSITION;
            float2 uv:TEXCOORD0;
            UNITY_VERTEX_OUTPUT_STEREO
        };
        Lamp lamp(Input v)
        {
            Lamp o;
            UNITY_SETUP_INSTANCE_ID(v);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
            o.pos=UnityObjectToClipPos(v.vertex);
            o.uv=v.vertex.xy;
            return o;
        }
        float hash(float v) { return frac(sin(v*73.41)*4375.71); }
        half4 column(Lamp i):SV_Target
        {
            float2 p=i.uv;
            float h=p.y+.5;
            float x=p.x/(.76+.28*h);
            float fade=(1-smoothstep(.17,.45,abs(x)))*(1-smoothstep(.45,1,h));
            float ray=pow(.5+.5*sin(84*x+_Clock*.44+sin(123*x-_Clock*.15)),6);
            float sliver=pow(.5+.5*sin(x*247+_Clock),14);
            float3 light=blue*(.11+ray*.11+sliver*.21)*fade;
            light+=cyan*pow(1-h,5)*fade*(.22+.35*ray);
            float seed=floor(p.x*85);
            float u=frac(p.x*85)-.5;
            float v=frac(h*2.2-_Clock*(.05+.18*hash(seed))+hash(seed+21))-.5;
            float flake=exp2(-48*u*u-4500*v*v);
            light+=cyan*flake*(.16+hash(seed+7))*fade;
            return half4(light,0);
        }
        half4 platform(Lamp i):SV_Target
        {
            float r=length(i.uv);
            float a=atan2(i.uv.y,i.uv.x);
            float ticks=smoothstep(.6,.75,cos(84*a+_Clock*2));
            float outer=exp2(-440*abs(r-.398))+exp2(-380*abs(r-.424));
            float arc=smoothstep(-.5,-.47,sin(4*a-_Clock))*exp2(-145*abs(r-.355));
            float3 light=cyan*(outer+.82*arc+ticks*exp2(-125*abs(r-.39)));
            light+=blue*(.29*exp2(-10*abs(r-.27))+.53*exp2(-42*abs(r-.395)));
            return half4(light*(1-smoothstep(.47,.50,r)),0);
        }
        ENDCG
        Pass
        {
            ColorMask 0 ZWrite On
            CGPROGRAM
            #pragma target 4.0
            #pragma vertex vert
            #pragma fragment depth
            #pragma multi_compile_instancing
            half4 depth(Output i):SV_Target { return 0; }
            ENDCG
        }
        Pass
        {
            ZWrite Off ZTest Equal Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma target 4.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            ENDCG
        }
        Pass
        {
            Cull Off ZWrite Off Blend One One ColorMask RGB
            CGPROGRAM
            #pragma target 4.0
            #pragma vertex lamp
            #pragma fragment platform
            #pragma multi_compile_instancing
            ENDCG
        }
        Pass
        {
            Cull Off ZWrite Off Blend One One ColorMask RGB
            CGPROGRAM
            #pragma target 4.0
            #pragma vertex lamp
            #pragma fragment column
            #pragma multi_compile_instancing
            ENDCG
        }
    }
}
