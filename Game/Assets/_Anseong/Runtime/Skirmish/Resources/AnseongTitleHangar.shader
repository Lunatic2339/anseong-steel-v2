Shader "Anseong/TitleHangar"
{
    Properties
    {
        _MainTex ("Yard", 2D) = "black" {}
        _Letters ("Lettering", 2D) = "black" {}
        _Returning ("Show exit notice", Float) = 0
        _Steel ("Workshop", 2D) = "gray" {}
        _Print ("Markings", 2D) = "black" {}
        _Mech ("Frame diagnostic", 2D) = "black" {}
        _Clock ("Standby seconds", Float) = 0
    }
    SubShader
    {
        Cull Off ZWrite On ZTest LEqual
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            sampler2D _MainTex, _Letters;
            float _Returning;
            struct Input
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float3 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Interpolated
            {
                float4 pos : SV_POSITION;
                float3 uv : TEXCOORD0;
                float3 local : TEXCOORD1;
                float3 normal : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Interpolated vert(Input v)
            {
                Interpolated o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.local = v.vertex.xyz;
                o.normal = v.normal;
                o.uv = v.uv;
                return o;
            }
            float hash(float2 p)
            {
                float3 a = frac(p.xyx * float3(.1031,.11369,.13787));
                a += dot(a,a.yzx+19.19);
                return frac((a.x+a.y)*a.z);
            }
            float noise(float2 p)
            {
                float2 q = floor(p), t = smoothstep(0,1,frac(p));
                return lerp(lerp(hash(q),hash(q+float2(1,0)),t.x),
                            lerp(hash(q+float2(0,1)),hash(q+1),t.x),t.y);
            }
            #include "HangarInterior.cginc"
            float4 frag(Interpolated i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 uv = i.uv.xy;
                float3 p = i.local;
                float layer = i.uv.z;
                if (layer < .5)
                {
                    // 원근 투영을 그대로 유지한다. 문 밖으로 드러나는 여분은 어둠에 묻는다.
                    float2 t = p.xy / float2(18.48,10.395);
                    float rim = 1-smoothstep(.82,1.0,max(abs(t.x),abs(t.y)));
                    float shade = smoothstep(.06,.56,length((t-float2(-.32,.04))*float2(.94,1)));
                    return float4(tex2D(_MainTex,saturate(.5+.5*t)).rgb * rim * lerp(.25,1,shade),1);
                }
                UNITY_BRANCH if (layer > 7.5)
                    return float4(hardware(uv,p,round(layer),i.normal),1);
                if (layer > 6.5)
                {
                    float2 at = uv * float2(1,.75)+float2(0,.25);
                    if (uv.y < .27) at.y -= .245*_Returning;
                    float4 letter = tex2D(_Letters,at);
                    float shadow = tex2D(_Letters,at+float2(-.002,.005)).a;
                    if (uv.y < .27)
                    {
                        float2 edge = abs(uv-float2(.5,.139)) - float2(lerp(.211,.325,_Returning),.091);
                        float box = max(edge.x,edge.y);
                        float outline = 1-smoothstep(.001,.005,abs(box));
                        float fill = .78*(1-smoothstep(0,.004,box));
                        float3 buttonColor = lerp(float3(.007,.011,.016),float3(.93,.43,.13),outline);
                        return float4(lerp(buttonColor,letter.rgb,letter.a),max(max(outline,fill),letter.a));
                    }
                    return float4(letter.rgb*letter.a,max(letter.a,shadow*.75));
                }
                if (layer > 5.5)
                    return float4(1,.38+.33*sin(uv.x*3.14159),.11+.22*sin(uv.x*3.14159),1);
                if (layer > 4.5)
                {
                    float damp = noise(p.xz*2.3) * .68 + noise(p.xz*10)*.32;
                    float ripple = noise(p.xz*float2(20,92))-.5;
                    float2 reflection = float2(p.x*.13+.5, .06+.08*(2.75-p.z)) + ripple*float2(.014,.047);
                    float3 wet = tex2D(_MainTex, saturate(reflection)).rgb;
                    float2 seam = abs(frac(p.xz*.72+.5)-.5);
                    float paint = 1-smoothstep(.029,.034,abs(abs(p.x)-2.52));
                    float3 concrete = lerp(float3(.016,.021,.029),float3(.28,.123,.021),paint);
                    concrete *= (.55+damp+ripple*.38)*(.34+.66*smoothstep(.002,.009,min(seam.x,seam.y)));
                    float light = (.08+.92*smoothstep(-2,2.8,p.z))*(1-.7*smoothstep(2.5,3.34,abs(p.x)));
                    float3 floorColor=(concrete+wet*(.05+.42*smoothstep(.32,.66,damp)))*light;
                    float x=abs(p.x)+ripple*.052;
                    float2 lane=float2(x-2.012,max(0,abs(frac((p.z+.58)/.9+.5)-.5)-.16));
                    float pool=.14*exp(-length(lane)*8.);
                    pool+=.142*exp(-length(float2((x-1.73)*1.62,(p.z+3.68)*.68))*2.15);
                    pool+=.063*exp(-length(float2((x-2.67)*1.2,frac((p.z-2.63)/2.14+.5)-.5))*3.35);
                    float rib=abs(frac((p.z+.58)/2.14+.5)-.5);
                    float wash=exp(-abs(x-1.58-ripple*.21)*6.)*(1-smoothstep(.22,.48,rib));
                    floorColor+=(float3(1,.36,.065)*pool+.079*wash*float3(.94,.98,1))*(.47+damp+ripple*.66);
                    floorColor*=1-.62*smoothstep(2.42,3.29,x);
                    return float4(floorColor,1);
                }
                float2 coord = layer > 3.5 || p.y > 1.98 ? p.xz : (layer > 2.5 || abs(p.x) > 3.37 ? p.zy : p.xy);
                float3 steel = float3(.009,.014,.021);
                float edge = min(min(uv.x,1-uv.x),min(uv.y,1-uv.y));
                float brushed = .55+.49*noise(coord*float2(21,7))+.22*noise(coord*95);
                if (layer < 1.5)
                {
                    float ribs = smoothstep(.28,.87,abs(frac(coord.x*6)-.5)*2);
                    steel *= .35+.52*ribs;
                }
                else steel *= (layer<2.5 ? .58 : 1.28) + 1.9*(1-smoothstep(0,.033,edge));
                float lamp = length(float2(abs(p.x)-2.86,max(abs(p.y-.35)-.31,0)));
                lamp += abs(frac((p.z-2.63)/2.14+.5)-.5)*1.85;
                float3 glow = float3(.32,.079,.013)*exp(-lamp*4.6);
                glow += float3(.12,.025,.006)*exp(-4*length(float2(max(abs(abs(p.x)-1.36)-.62,0),p.y-1.16)))*step(p.z,-3.75);
                float accent = exp(-length(float2(abs(p.x)-1.68,p.y-1.756))*3.4);
                glow+=float3(.114,.10,.082)*accent;
                glow+=float3(.15,.052,.011)*exp(-length(float2(abs(p.x)-1.73,p.z+3.65))*3.9);
                return float4((steel*(.3+.95*smoothstep(-3,3,p.z))+glow)*brushed,1);
            }
            ENDCG
        }
    }
}
