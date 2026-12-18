Shader "Anseong/PilotSword"
{
    Properties
    {
        _MainTex ("Steel", 2D) = "white" {}
        _BumpMap ("Normals", 2D) = "bump" {}
        _MetallicGlossMap ("Metal", 2D) = "white" {}
        _EmissionMap ("Blade lights", 2D) = "black" {}
        _EmissionColor ("Emission", Color) = (1,1,1,1)
    }
    SubShader
    {
        Pass
        {
            ZWrite On Cull Back
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            sampler2D _MainTex, _BumpMap, _MetallicGlossMap, _EmissionMap;
            half4 _EmissionColor;
            struct Input
            {
                float4 vertex:POSITION;
                float3 normal:NORMAL;
                float4 tangent:TANGENT;
                float2 uv:TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Output
            {
                float4 pos:SV_POSITION;
                float2 uv:TEXCOORD0;
                float3 normal:TEXCOORD1;
                float4 tangent:TEXCOORD2;
                float3 view:TEXCOORD3;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Output vert(Input v)
            {
                Output o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos=UnityObjectToClipPos(v.vertex);
                o.uv=v.uv;
                o.normal=UnityObjectToWorldNormal(v.normal);
                o.tangent=float4(UnityObjectToWorldDir(v.tangent.xyz),v.tangent.w*unity_WorldTransformParams.w);
                o.view=WorldSpaceViewDir(v.vertex);
                return o;
            }
            // 격납고는 카메라의 마지막 패스에 그려져 맵의 조명을 받지 않는다.
            // 천장의 긴 조명과 옆의 파란 투사광을 실전 검의 표면에 반사한다.
            half4 frag(Output i):SV_Target
            {
                float3 v=normalize(i.view);
                float3 b=cross(i.normal,i.tangent.xyz)*i.tangent.w;
                float3 detail=UnpackNormal(tex2D(_BumpMap,i.uv));
                float3 n=normalize(detail.x*i.tangent.xyz+detail.y*b+detail.z*i.normal);
                float3 r=reflect(-v,n);
                half3 albedo=tex2D(_MainTex,i.uv).rgb;
                half metal=tex2D(_MetallicGlossMap,i.uv).r;
                half fresnel=pow(1-saturate(dot(n,v)),4);
                half3 surface=albedo*(.55+.47*n.y+.27*saturate(dot(n,v)));
                half lamp=exp2(-26*abs(r.y-.58))+.45*exp2(-55*abs(r.y-.19));
                half3 room=half3(1,.83,.65)*lamp+half3(.055,.09,.125)*(.7+.5*r.y);
                half3 specular=lerp(.055,albedo.xyz,metal);
                surface+=room*lerp(specular,1,fresnel);
                surface+=half3(.12,.29,.43)*fresnel;
                surface+=tex2D(_EmissionMap,i.uv).rgb*_EmissionColor.rgb;
                return half4(surface,1);
            }
            ENDCG
        }
    }
}
