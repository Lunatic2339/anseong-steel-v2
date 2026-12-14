// 모니터에서 전환을 확인하기 위한 양안 미리보기 전용. XR 출력에는 적용하지 않는다.
Shader "Hidden/Anseong/IntroLensPreview"
{
    Properties { _MainTex ("Eye", 2D) = "black" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;

            float4 frag(v2f_img i) : SV_Target
            {
                // 중심은 크게, 가장자리는 압축한다. 원 둘레에서 원본 화각에 도달한다.
                float2 p = (i.uv * 2 - 1) / 0.974;
                float r2 = dot(p, p);
                float2 uv = 0.5 + 0.5 * p * (0.58 + r2 * (0.30 + 0.12 * r2));
                float3 rgb = tex2D(_MainTex, saturate(uv)).rgb;
                // 처음에 안쪽이 완전히 검어도 렌즈의 범위를 가늠할 수 있는 테두리.
                float3 outside = float3(0.003, 0.004, 0.006);
                float rim = 1 - smoothstep(0.001, 0.010, abs(r2 - 1.004));
                return float4(lerp(rgb, outside, smoothstep(0.989, 1.001, r2)) + rim * 0.043, 1);
            }
            ENDCG
        }
    }
}
