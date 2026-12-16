Shader "Anseong/FoundryExhaust"
{
    Properties
    {
        _Clock ("Seconds", Float) = 0
        _Power ("Power", Float) = 1
        _Mode ("Layer", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent+5" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend One OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float _Clock, _Power, _Mode;
            struct Output { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; };
            Output vert(appdata_base v)
            {
                Output o;
                float3 p=mul(unity_ObjectToWorld,v.vertex).xyz;
                if(_Mode<1.5 || _Mode==7)
                {
                    // Keep the plume axis in world space. Only the ribbon width faces the viewer.
                    float3 along=mul((float3x3)unity_ObjectToWorld,float3(0,1,0));
                    float3 across=mul((float3x3)unity_ObjectToWorld,float3(1,0,0));
                    float3 centre=p-across*v.vertex.x;
                    float3 normal=cross(along,_WorldSpaceCameraPos-centre);
                    p=centre+normal*rsqrt(max(.0001,dot(normal,normal)))*length(across)*v.vertex.x;
                }
                else if(_Mode>=4)
                {
                    // Face the active view, including the stage's exterior camera.
                    float3 centre=mul(unity_ObjectToWorld,float4(0,0,0,1)).xyz;
                    float w=length(mul((float3x3)unity_ObjectToWorld,float3(1,0,0)));
                    p=centre+w*(UNITY_MATRIX_V[0].xyz*v.vertex.x+UNITY_MATRIX_V[1].xyz*v.vertex.y);
                }
                o.pos=UnityWorldToClipPos(p);
                o.uv=v.vertex.xy+0.5;
                return o;
            }
            float hash(float2 p)
            {
                float3 a=frac(float3(p.xyx)*float3(.1031,.1030,.0973));
                a+=dot(a,a.yzx+33.33);
                return frac((a.x+a.y)*a.z);
            }
            float noise(float2 p)
            {
                float2 i=floor(p),f=frac(p);
                f=f*f*(3-2*f);
                return lerp(lerp(hash(i),hash(i+float2(1,0)),f.x),
                            lerp(hash(i+float2(0,1)),hash(i+1),f.x),f.y);
            }
            // Premultiplied energy with an additive halo. The replay clock runs
            // every layer so a paused frame also freezes all of the filaments.
            half4 pulse(float2 p)
            {
                float r=length(p);
                float a=atan2(p.y,p.x+.00001);
                float t=_Clock;
                float fade=(1-smoothstep(.74,.99,r))*_Power;
                float2 swirl=float2(cos(a+t*3.4),sin(a+t*3.4));
                float n=noise(swirl*5.8+r*7+t*2)*.7+noise(p*19-t*4)*.3;
                float3 blue=float3(.025,.31,1.36);
                float3 cyan=float3(.19,1.22,1.54);
                half4 result=0;
                if(_Mode==6 || _Mode==8)
                {
                    // A shock front overtakes the decaying hot centre on contact.
                    float phase=1-(1-t)*(1-t);
                    float radius=.16+.71*phase;
                    float d=(r-radius)+(.09*n-.045)*phase;
                    float edge=exp2(-2500*d*d);
                    float gas=exp2(-70*d*d)*(.26+n);
                    float rays=pow(saturate(noise(swirl*15)*1.45),7);
                    float streak=rays*exp2(-17*(r-radius*.6)*(r-radius*.6));
                    float lamp=exp2(-12*r*r-14*t);
                    float3 tint=_Mode==8?float3(1.6,.21,.02):blue;
                    float3 color=tint*(gas+streak*.83)+lerp(tint,1.4,.55)*edge;
                    color+=float3(2.8,1.95,1.24)*lamp;
                    result=half4(color*fade,fade*saturate(.35*gas+.64*lamp));
                }
                else
                {
                    float charging=_Mode==4?1:0;
                    float radius=.24+charging*(1-_Power)*.39+.036*sin(5*a+17*t);
                    float d=r-radius+(n-.5)*.125;
                    float rim=exp2(-1800*d*d);
                    float corona=exp2(-95*d*d)*(.12+n);
                    float hot=r+.04*(n-.5);
                    float fire=exp2(-70*hot*hot);
                    float lens=exp2(-2050*p.y*p.y-4.4*p.x*p.x);
                    float hue=exp2(-6*r*r);
                    float blade=pow(saturate(cos(a*3.0-t*14+r*5)),14);
                    float filament=exp2(-19*(r-.41)*(r-.41))*blade;
                    // Inward-moving charge particles and a luminous spinning shell.
                    float spokes=pow(saturate(cos(13*a+5*t+3*r)),22);
                    float dots=spokes*pow(saturate(cos(24*r+17*t+3*a)),5);
                    float3 color=blue*(.64*hue+corona+.53*filament);
                    color+=cyan*(rim*(.28+n)+.76*lens+.78*dots*charging);
                    color+=float3(2.8,2.85,2.95)*fire;
                    result=half4(color*fade,fade*saturate(fire+.27*corona+.15*hue));
                }
                return result;
            }
            half4 ionWake(float2 uv)
            {
                float v=uv.y, x=uv.x*2-1;
                float t=_Clock;
                float spark=noise(float2(x*5,v*11-t*14));
                float dx=x+(.12+.32*v)*(spark-.5);
                float strand=dx+.26*sin(v*11-t*21);
                float hot=exp2(-109*dx*dx)+.52*exp2(-324*strand*strand);
                float mist=exp2(-7*x*x)*(.35+spark);
                float fade=(1-v)*(1-v)*_Power*(1-smoothstep(.7,1,abs(x)));
                return half4((float3(.06,.36,1.3)*mist+float3(.37,1.25,1.85)*hot)*fade,
                             saturate(.26*mist+.36*hot)*fade);
            }
            half4 frag(Output i):SV_Target
            {
                float2 xy=i.uv*2-1;
                [branch] if(_Mode==7)return ionWake(i.uv);
                [branch] if(_Mode>=4)return pulse(xy);
                if(_Mode>1.5)
                {
                    float radius=length(xy);
                    if(_Mode>2.5)
                        return half4(0,0,0,_Power*.51*(1-smoothstep(.07,1,radius)));
                    float n=noise(xy*7.7)*.65+noise(xy*21)*.35;
                    float r=radius+.15*(n-.5)-lerp(.15,.84,_Clock);
                    float dust=exp2(-69*r*r)*saturate(1.8*n-.22)*(1-smoothstep(.75,1,radius));
                    float opacity=_Power*dust*.79;
                    return half4(float3(.44,.316,.214)*opacity,opacity);
                }
                float u=i.uv.y;
                float2 pos=float2(xy.x*5+_Mode*11,u*5-_Clock*9);
                float n=noise(pos)*.6+noise(pos*2.3)*.27+noise(pos*5.7)*.13;
                float x=abs(xy.x+(noise(pos.yx*.68)-.5)*(.08+.43*u));
                float radius=(.21+.29*saturate(u*4))*(1-.77*u);
                float d=x/max(.025,radius*(.53+n));
                float fade=(1-smoothstep(.47,1.0,u+.45*(.52-n)))*smoothstep(0,.08,u);
                float core=exp2(-3.3*d*d)*(1-smoothstep(.27,.86,u));
                float gas=exp2(-1.18*d*d);
                float halo=exp2(-6*xy.x*xy.x);
                float3 c=float3(1.38,.205,.019)*gas+float3(2.5,1.06,.35)*core;
                c+=float3(.41,.038,.005)*halo;
                c+=float3(.18,.63,1.6)*core*(1-smoothstep(.11,.44,u));
                return half4(c*(fade*_Power),gas*.62*fade*_Power);
            }
            ENDCG
        }
    }
}
