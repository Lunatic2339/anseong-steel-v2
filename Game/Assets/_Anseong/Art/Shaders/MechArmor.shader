// 기본 렌더링 전용. 흐린 하늘의 차가운 반사광을 장갑에만 더한다.
// 상향 면과 비스듬히 보이는 모서리를 분리하며, 조종석과 방패의 비침에는 관여하지 않는다.
Shader "Anseong/MechArmor"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _MainTex ("Albedo", 2D) = "white" {}
        _BumpMap ("Normal", 2D) = "bump" {}
        _BumpScale ("Normal scale", Range(0,2)) = 1
        _Metallic ("Metallic", Range(0,1)) = 0.1
        _Glossiness ("Smoothness", Range(0,1)) = 0.35
        [HideInInspector] _MetallicGlossMap ("Legacy Standard map", 2D) = "black" {}
        [Toggle(_GAUNTLET_FINISH)] _UseGauntlet ("Use gauntlet finish", Float) = 0
        [NoScaleOffset] _GauntletMask ("Forearm and glove finish", 2D) = "black" {}
        [NoScaleOffset] _DetailAlbedoMap ("Plate wear (linear)", 2D) = "gray" {}
        [NoScaleOffset] _PanelDetail ("Rolled steel (normal XY, wear, gloss)", 2D) = "gray" {}
        [NoScaleOffset] _ArmorPrint ("Face and breastplate (linear)", 2D) = "black" {}
        _PanelStrength ("Plate surface", Range(0,1.5)) = 0
        _EmissionMap ("Emission", 2D) = "black" {}
        [HDR] _EmissionColor ("Emission color", Color) = (0,0,0,1)
        _SkyFill ("Cool skylight", Range(0,1)) = 0.32
        _EdgeFill ("Grazing reflection", Range(0,0.1)) = 0.018
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 300
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.0
        #pragma shader_feature_local _NORMALMAP
        #pragma shader_feature_local _EMISSION
        #pragma shader_feature_local _GAUNTLET_FINISH
        #include "UnityStandardUtils.cginc"

        sampler2D _MainTex, _BumpMap, _EmissionMap;
        #if defined(_GAUNTLET_FINISH)
            sampler2D _GauntletMask, _DetailAlbedoMap, _PanelDetail, _ArmorPrint;
            float4 _MainTex_TexelSize;
            half _PanelStrength;
        #endif
        half4 _Color, _EmissionColor;
        half _BumpScale, _Metallic, _Glossiness, _SkyFill, _EdgeFill;
        struct Input
        {
            float2 uv_MainTex;
            float3 worldPos;
            float3 worldNormal;
            #if defined(_GAUNTLET_FINISH)
                fixed4 color : COLOR;
                float2 uv2_ArmorPrint;
            #endif
            INTERNAL_DATA
        };

        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            half3 baseColor = tex2D(_MainTex, IN.uv_MainTex).rgb;
            half3 paint = baseColor * _Color.rgb;
            o.Metallic = _Metallic;
            o.Smoothness = _Glossiness;
            #if defined(_GAUNTLET_FINISH)
                // 같은 도색을 쓰는 장갑판 안에서도 손과 전완의 마감만 바꾼다.
                half mask = tex2D(_GauntletMask, IN.uv_MainTex).r;
                half glove = smoothstep(0.50h, 1.0h, mask);
                half panel = smoothstep(0.025h, 0.32h, max(max(paint.r, paint.g), paint.b));
                paint *= lerp(half3(1,1,1), half3(0.67h,0.735h,0.81h), glove);
                o.Metallic = lerp(_Metallic, 0.27h + 0.16h * panel, mask);
                o.Smoothness = lerp(_Glossiness, 0.42h + 0.135h * panel, mask);
                // 정점 알파는 0이 얼굴과 흉갑, 13/255와 18/255가 팔 도장, 0.1~0.95가 덧판, 1이 원본이다.
                half finish = IN.color.a;
                bool trim = finish > 0.1h && finish < 0.95h;
                if (trim)
                {
                    half wear = tex2D(_DetailAlbedoMap, IN.uv_MainTex).r - 0.5h;
                    paint = IN.color.rgb * IN.color.rgb * (1.0h + wear * 1.45h);
                    o.Metallic = (finish < 0.35h ? 0.17h : 0.5h) + saturate(wear) * 0.3h;
                    o.Smoothness = (finish < 0.35h ? 0.31h : 0.43h) + wear * 0.24h;
                }
            #endif
            #if defined(_NORMALMAP)
                o.Normal = UnpackScaleNormal(tex2D(_BumpMap, IN.uv_MainTex), _BumpScale);
            #else
                o.Normal = half3(0,0,1);
            #endif
            #if defined(_GAUNTLET_FINISH)
                // 원본 도색은 UV 한 칸당 4096픽셀이다. 확대되는 범위 안에서만 이웃 명암을 복원한다.
                float2 footprint = fwidth(IN.uv_MainTex) * _MainTex_TexelSize.zw;
                half closeUp = saturate(1.35h - max(footprint.x,footprint.y));
                half3 coarse = tex2Dlod(_MainTex,float4(IN.uv_MainTex,0,1.25)).rgb;
                half3 contrast = clamp((baseColor-coarse) / (baseColor+coarse+0.04h),-0.35h,0.35h);
                if (!trim) paint *= 1.0h + contrast * (closeUp * _PanelStrength * 0.72h);

                // 얼굴과 흉갑은 UV2로 전용 도색을 읽는다. 빨강은 측면과 뒷면으로 갈수록 낮아지는 도색 비율이다.
                half2 lens = 0;
                UNITY_BRANCH if (finish < 0.02h && IN.color.r > 0)
                {
                    half4 ink = tex2D(_ArmorPrint,IN.uv2_ArmorPrint);
                    half opacity = ink.a * IN.color.r;
                    half shade = 0.69h + 0.5h * sqrt(saturate(paint.g));
                    half3 coat = lerp(half3(.94h,.97h,1), half3(.76h,.87h,1), ink.g);
                    paint = lerp(paint, coat * (ink.r*ink.r*shade), opacity);
                    o.Metallic = lerp(o.Metallic, 0.10h + ink.g*.55h, opacity);
                    o.Smoothness = lerp(o.Smoothness, 0.32h + ink.g*.21h, opacity);
                    lens = half2(ink.b, opacity);
                }

                // UV2는 기존 금속판의 경계까지의 거리다. 화면에서 멀어지면 픽셀 폭에 맞춰 이음새를 거른다.
                if (finish > 0.03h && finish < 0.08h)
                {
                    float2 d = IN.uv2_ArmorPrint;
                    float2 aa = max(fwidth(d), 0.006);
                    half2 over = saturate(d / aa + 0.5);
                    half level = lerp(IN.color.r, IN.color.g, over.x);
                    // 전완 뒷면은 RG에 저장한 로컬 좌표로 기존 표시등의 번지는 가장자리를 다시 그린다.
                    if (finish > .06h)
                    {
                        float2 side = (IN.color.rg - .5) * 20;
                        float2 at = float2(d.y - 3.49, side.x);
                        float2 pixel = max(fwidth(at), .008);
                        half rear = saturate(-side.y - 3.4);
                        half dark = saturate((.52 - at.y) / pixel.y + .5) * rear;
                        half under = saturate((-1.20 - at.y) / pixel.y + .5) * saturate(side.y + 3.75);
                        level = lerp(lerp(.70h,.62h,over.x),.26h,max(dark,under));
                        float2 lightEdge = float2(.66,.175) - abs(at);
                        half2 lit = saturate(lightEdge / pixel + .5) * saturate(float2(1.32,.35)/pixel);
                        half2 socket = saturate((lightEdge + .17) / pixel + .5);
                        level = lerp(level,.12h,socket.x*socket.y*rear);
                        half2 fade = saturate((lightEdge + .70) / pixel + .5);
                        lens = half2(lit.x*lit.y*.78h, rear*fade.x*fade.y);
                    }
                    level = lerp(0.205h, level, over.y);
                    float2 w = float2(.027, .042);
                    float2 gap = saturate((w - abs(d)) / aa + .5) * saturate(2*w / aa);
                    float2 lip = saturate((w*.62 - abs(d-w*1.85)) / aa + .5) * saturate(1.24*w / aa);
                    half recess = max(gap.x*over.y, gap.y);
                    half rim = max(lip.x*over.y, lip.y);
                    half shade = .155h + 1.38h * sqrt(saturate(coarse.g));
                    half occlusion = 1 - saturate(min(abs(d.x)*3.7, abs(d.y)*2.8));
                    shade *= 1.0h - .24h*occlusion*occlusion;
                    half bare = saturate(.75h - level + rim);
                    half3 lacquer = half3(.86h,.925h,1) * (level * level * shade + rim*.27h);
                    paint = lerp(paint, lerp(lacquer,half3(.009h,.013h,.017h),recess),IN.color.b);
                    o.Metallic = lerp(o.Metallic, .19h + .48h*bare, IN.color.b);
                    o.Smoothness = lerp(o.Smoothness, .45h + .23h*bare - .3h*recess, IN.color.b);
                }

                // 원본과 덧판은 UV 밀도가 다르다. 뼈가 움직여도 같은 금속 결이 따라가도록 각 UV를 쓴다.
                float2 scale = trim ? float2(3.7,1.85) : float2(64,64);
                half4 steel = tex2D(_PanelDetail, IN.uv_MainTex * scale) - 0.5h;
                half gain = _PanelStrength * (trim ? (finish > 0.75h ? 0.0h : 0.68h) : 1.0h);
                paint *= 1.0h + steel.b * (1.08h * gain);
                o.Smoothness = saturate(o.Smoothness + steel.a * (0.49h * gain));
                o.Normal = normalize(o.Normal + half3(steel.rg * (0.26h * gain),0));
            #endif
            o.Albedo = paint;
            #if !defined(UNITY_PASS_FORWARDADD) && !defined(UNITY_PASS_META)
            half3 n = WorldNormalVector(IN, o.Normal);
            n *= rsqrt(max(0.0001h, dot(n,n)));
            float3 view = UnityWorldSpaceViewDir(IN.worldPos);
            half3 v = view * rsqrt(max(0.0001, dot(view,view)));
            // 장면의 하늘 쪽으로 고정한다. 고개를 돌려도 광원의 방향은 변하지 않는다.
            half sky = saturate(dot(n, half3(-0.18h, 0.77h, -0.61h)) * 0.82h + 0.18h);
            half edge = 1.0h - saturate(dot(n,v));
            half glint = sky * (0.25h + edge * edge * 1.75h);
            o.Emission = half3(0.54h,0.76h,1.0h) * (paint * (_SkyFill * sky) + _EdgeFill * glint);
            #endif
            #if defined(_EMISSION)
                half3 glow = tex2D(_EmissionMap, IN.uv_MainTex).rgb * _EmissionColor.rgb;
                #if defined(_GAUNTLET_FINISH)
                    glow = lerp(glow, half3(.025h,.90h,.92h)*lens.x, lens.y);
                    if (trim) glow = finish > 0.75h ? half3(0.04h,0.42h,0.42h) : 0;
                #endif
                o.Emission += glow;
            #endif
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Standard"
}
