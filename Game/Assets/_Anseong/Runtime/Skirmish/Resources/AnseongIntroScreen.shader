// 등장 영상 화면(IntroScreen). 머리를 둘러싼 공의 안쪽 면에, 보는 방향만으로 세 가지를 그린다:
// 영상 화면(사각형), 실제 세상이 보이는 창(사각형, 가장자리를 녹일 수 있다), 그 밖의 어둠.
// 방향은 화면의 정면·오른쪽·위로 잰 탄젠트(평평한 화면 위의 자리)라서, 창이 화면 크기와 같으면 화면과 창의 틀이 정확히 겹친다.
// 깊이를 보지 않고 모든 것 위에 그린다. 기본 렌더링, 헤드셋(두 눈을 한 번에 그리는 방식)에서 돈다.
Shader "Anseong/IntroScreen"
{
    Properties
    {
        _MainTex ("Video", 2D) = "black" {}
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
            float4 _Fwd, _Right, _Up;   // 화면의 정면·오른쪽·위(월드, 길이 1)
            float4 _Screen;             // xy 화면의 반폭·반높이(탄젠트), z 불투명도, w 가장자리부터 걷는 비율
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
                // 중앙의 보스는 잠시 고정한 채 가장자리부터 실제 시야로 잇는다.
                // 오른쪽 기둥 등 원본과 다른 물체에 사각 경계나 긴 이중상이 생기지 않게 한다.
                float2 at = abs(t / max(_Screen.xy, 1e-5));
                float rim = saturate(max(at.x, at.y));
                float release = smoothstep(0, 0.34, _Screen.w - 0.66 * (1 - rim));
                float screen = Inside(t, _Screen.xy, px) * _Screen.z * (1 - release);
                float2 uv = t / max(_Screen.xy, 1e-5) * 0.5 + 0.5;
                float3 video = tex2D(_MainTex, saturate(uv)).rgb;
                float hole = Inside(t, _Hole.xy, max(px, _Hole.zz));
                float dark = _Hole.w * (1 - hole);
                // 화면을 어둠(검정) 위에 얹는다.
                float a = screen + dark * (1 - screen);
                float3 c = video * screen / max(a, 1e-4);
                return fixed4(c, a);
            }
            ENDCG
        }
    }
}
