// 등장 영상 화면(IntroScreen). 머리를 둘러싼 공의 안쪽 면에, 보는 방향만으로 세 가지를 그린다:
// 영상 화면(사각형), 실제 세상이 보이는 창(사각형, 가장자리를 녹일 수 있다), 그 밖의 어둠.
// 방향은 화면의 정면·오른쪽·위로 잰 탄젠트(평평한 화면 위의 자리)라서, 창이 화면 크기와 같으면 화면과 창의 틀이 정확히 겹친다.
// 깊이를 보지 않고 모든 것 위에 그린다. 기본 렌더링, 헤드셋(두 눈을 한 번에 그리는 방식)에서 돈다.
Shader "Anseong/IntroScreen"
{
    Properties
    {
        _MainTex ("Video", 2D) = "black" {}
        _WindowLeft ("Wide view L", 2D) = "black" {}
        _WindowRight ("Wide view R", 2D) = "black" {}
        _WindowBounds ("Window", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "Queue"="Overlay+100" "RenderType"="Transparent" "IgnoreProjector"="True" "PreviewType"="Sphere" }
        Cull Front ZWrite Off ZTest Always Lighting Off
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            sampler2D _WindowLeft, _WindowRight;
            float4 _WindowBounds, _EyeSplit;
            float4 _Fwd, _Right, _Up;   // 화면의 정면·오른쪽·위(월드, 길이 1)
            float4 _Screen;             // xy 영상의 반폭·반높이(탄젠트), z 불투명도
            float4 _Hole;               // xy 창의 반폭·반높이(탄젠트, 닫히면 음수), z 창 가장자리를 녹이는 폭(탄젠트), w 둘레의 어둠(0~1)
            struct appdata { float4 vertex : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };

            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                // 머리 중심과 양 눈의 위치가 달라도 같은 월드 방향으로 창을 연다.
                o.dir = mul(unity_ObjectToWorld, v.vertex).xyz - _WorldSpaceCameraPos;
                return o;
            }

            // 사각형 안이면 1, 밖이면 0. edge는 가장자리에서 0과 1 사이로 녹는 폭(탄젠트).
            float Inside(float2 t, float2 extent, float2 edge)
            {
                float2 d = (extent - abs(t)) / max(edge, 1e-5);
                return saturate(min(d.x, d.y) + 0.5);
            }

            fixed4 frag (v2f i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 d = normalize(i.dir);
                float f = dot(d, _Fwd.xyz);
                float2 t = float2(dot(d, _Right.xyz), dot(d, _Up.xyz)) / max(f, 1e-4);
                // 등 뒤 반구에는 화면도 창도 없다.
                if (f <= 1e-4) t = float2(1e4, 1e4);
                float2 px = fwidth(t);
                // 컷 전후에 같은 배율로 움직이는 영상과 양안 창을 합성한다.
                float hole = Inside(t, _Hole.xy, max(px, _Hole.zz));
                float dark = _Hole.w * (1 - hole);
                float screen = Inside(t, _Screen.xy, px) * _Screen.z;
                float2 uv = t / max(_Screen.xy, 1e-5) * 0.5 + 0.5;
                float3 color = 0;
                if (screen > 0) color = tex2D(_MainTex, saturate(uv)).rgb * screen;
                float a = screen + dark * (_Hole.x < 0 ? 1 - screen : 1);
                if (_WindowBounds.z > 0 && _Hole.x > 0 && a < 1)
                {
                    float2 wide = t / _WindowBounds.xy;
                    float weight = (1-a) * _WindowBounds.z * saturate((1-max(abs(wide.x),abs(wide.y))) * 32);
                    float2 sampleUV = saturate(wide * .5 + .5);
                    // 멀티패스에서도 매 눈의 실제 월드 좌표로 해당 영상을 선택한다.
                    float3 scene = dot(float4(_WorldSpaceCameraPos,1),_EyeSplit) > 0
                        ? tex2D(_WindowRight,sampleUV).rgb : tex2D(_WindowLeft,sampleUV).rgb;
                    // 58초 원본의 구름, 야드, 실내 암부 기준. 밝은 하늘과 어두운 장갑을 따로 맞춘다.
                    float luma = dot(scene, float3(.2126,.7152,.0722));
                    float gain = lerp(.28, 1.99, smoothstep(.004, .158, luma));
                    gain += .21 * smoothstep(.025,.061,luma) * (1 - smoothstep(.074,.124,luma));
                    // 녹색 장갑의 하늘 반사는 지면과 같은 양으로 올리면 희게 뜬다.
                    float green = (scene.g - max(scene.r,scene.b)) / max(.012,luma);
                    float armor = smoothstep(.025,.17,green) * smoothstep(.037,.090,luma);
                    gain *= 1 - .54 * armor;
                    scene *= lerp(1.0, gain * float3(1.015,1.0,1.016), _WindowBounds.w);
                    color += scene * weight;
                    a += weight;
                }
                return float4(color / max(a,1e-4), a);
            }
            ENDCG
        }
    }
}
