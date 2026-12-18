Shader "Anseong/FoundryRefraction"
{
    Properties
    {
        _Phase ("Phase", Range(0,1)) = 0
        _Strength ("Displacement", Float) = .05
    }
    SubShader
    {
        // Capture the opaque yard once for all active impacts, before the glass instruments.
        Tags { "Queue"="Transparent-6" "RenderType"="Transparent" "DisableBatching"="True" }
        GrabPass { "_FoundryImpactScene" }
        Pass
        {
            ZWrite Off ZTest LEqual Cull Off ColorMask RGB
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            UNITY_DECLARE_SCREENSPACE_TEXTURE(_FoundryImpactScene);
            float _Phase, _Strength;
            float3 _CutAxis;
            struct Vertex
            {
                float4 pos : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Screen
            {
                float4 pos : SV_POSITION;
                float4 grab : TEXCOORD0;
                float2 local : TEXCOORD1;
                float2 center : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Screen vert(Vertex v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Screen o;
                UNITY_INITIALIZE_OUTPUT(Screen,o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 origin=unity_ObjectToWorld._m03_m13_m23;
                float span=length(unity_ObjectToWorld._m00_m10_m20);
                float3 plane=origin+span*(UNITY_MATRIX_V[0].xyz*v.pos.x+UNITY_MATRIX_V[1].xyz*v.pos.y);
                // Keep the contact projection for each eye. A small depth bias clears raised armour.
                o.pos=UnityWorldToClipPos(lerp(_WorldSpaceCameraPos,plane,.79));
                o.grab=ComputeGrabScreenPos(o.pos);
                float4 center=ComputeGrabScreenPos(UnityWorldToClipPos(origin));
                o.center=center.xy/max(.001,center.w);
                o.local=v.pos.xy*2;
                if(dot(_CutAxis,_CutAxis)>.01)
                {
                    float2 along=mul((float3x3)UNITY_MATRIX_V,_CutAxis).xy;
                    along=dot(along,along)>.001 ? normalize(along) : float2(.8,.6);
                    o.local=float2(dot(o.local,along),4.6*dot(o.local,float2(-along.y,along.x)));
                }
                return o;
            }
            half4 frag(Screen i):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float r=length(i.local);
                float t=saturate(abs(_Phase));
                float2 dir=i.local/max(r,.001);
                float radius=.04+.845*t*(1.72-.72*t);
                float ripple=.014*sin(dot(dir,float2(5,3))+t*7)+.008*sin(dot(dir,float2(-8,12))-t*12);
                float d=r-radius+ripple*radius;
                // Compression followed by a weaker reverse displacement. No coloured ring.
                float q=d/(.062+.021*t);
                float crest=exp2(-1.28*q*q);
                float trough=exp2(-1.65*(q+1.53)*(q+1.53));
                float echo=exp2(-1.86*(q+2.94)*(q+2.94));
                float slope=crest-.73*trough+.31*echo;
                float envelope=smoothstep(.01,.15,r)*(1-smoothstep(.82,.99,r))*
                               (1-smoothstep(.48,1,t));
                float2 uv=i.grab.xy/i.grab.w;
                float2 shift=(uv-i.center)/max(.06,r)*(_Strength*slope*envelope);
                if(_Phase<0)shift*=-.46;
                float2 bounds=min(uv,1-uv);
                shift*=smoothstep(.003,.039,min(bounds.x,bounds.y));
                float length2=dot(shift,shift);
                clip(length2-.000000002);
                shift*=min(1,.019*rsqrt(max(.000000001,length2)));
                half3 scene=UNITY_SAMPLE_SCREENSPACE_TEXTURE(_FoundryImpactScene,saturate(uv+shift)).rgb;
                return half4(scene,smoothstep(0,.0000012,length2));
            }
            ENDCG
        }
    }
}
