Shader "Anseong/TitleHangar"
{
    Properties
    {
        _MainTex ("Yard", 2D) = "black" {}
        _Letters ("Lettering", 2D) = "black" {}
        _Returning ("Show exit notice", Float) = 0
        _ControllerStart ("Controller start button", Float) = 0
        _Steel ("Workshop", 2D) = "gray" {}
        _Brick ("Sortie walls", 2D) = "gray" {}
        _Trim ("Roof and beam steel", 2D) = "gray" {}
        _Shutter ("Sortie shutter", 2D) = "gray" {}
        _Concrete ("Concrete yard", 2D) = "gray" {}
        _Window ("Factory glazing", 2D) = "gray" {}
        _Door ("Personnel door", 2D) = "gray" {}
        _Stencil ("Paint and paper", 2D) = "black" {}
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
            float _Returning, _ControllerStart;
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
                if (abs(layer - 7) < .5)
                {
                    float2 at = uv * float2(1,.75)+float2(0,.25);
                    if (uv.y < .27) at.y -= .245*_Returning;
                    float4 letter = tex2D(_Letters,at);
                    float shadow = tex2D(_Letters,at+float2(-.002,.005)).a;
                    if (uv.y < .27)
                    {
                        if (_ControllerStart > .5)
                        {
                            // HangarLettering의 ANSEONG 첫 글자를 A 버튼 안에 놓고 '시작'을 옆으로 당긴다.
                            float2 key = (uv-float2(.415,.139))*float2(2,1);
                            float glyph = tex2D(_Letters,float2(.2245,.5542)+key*float2(.42,.63)).a;
                            float disc = 1-smoothstep(.058,.063,length(key));
                            letter = uv.x < .475 ? float4(lerp(float3(1,.46,.11),float3(.01,.01,.01),glyph),disc)
                                                  : tex2D(_Letters,at+float2(.089,0));
                        }
                        float2 edge = abs(uv-float2(.5,.139)) - float2(lerp(.211,.325,_Returning),.091);
                        float box = max(edge.x,edge.y);
                        float outline = 1-smoothstep(.001,.005,abs(box));
                        float fill = .78*(1-smoothstep(0,.004,box));
                        float3 buttonColor = lerp(float3(.007,.011,.016),float3(.93,.43,.13),outline);
                        return float4(lerp(buttonColor,letter.rgb,letter.a),max(max(outline,fill),letter.a));
                    }
                    return float4(letter.rgb*letter.a,max(letter.a,shadow*.75));
                }
                return float4(millSurface(uv,p,round(layer),i.normal),1);
            }
            ENDCG
        }
    }
}
