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
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float _Clock, _Power, _Mode;
            struct Output { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; };
            Output vert(appdata_base v)
            {
                Output o;
                float3 p=mul(unity_ObjectToWorld,v.vertex).xyz;
                if(_Mode<1.5)
                {
                    // Keep the plume axis in world space. Only the ribbon width faces the viewer.
                    float3 along=mul((float3x3)unity_ObjectToWorld,float3(0,1,0));
                    float3 across=mul((float3x3)unity_ObjectToWorld,float3(1,0,0));
                    float3 centre=p-across*v.vertex.x;
                    float3 normal=cross(along,_WorldSpaceCameraPos-centre);
                    p=centre+normal*rsqrt(max(.0001,dot(normal,normal)))*length(across)*v.vertex.x;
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
            half4 frag(Output i):SV_Target
            {
                float2 xy=i.uv*2-1;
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
