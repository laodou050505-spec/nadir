// 黑影脚下的暗影：一片边缘不规则的哑光暗斑，外面伸出几缕细细的暗纹，慢慢往外爬（_T 只在没被盯着时增长，盯住它就停）。
// 也用来画它走过留下的脚印（_Foot = 1：前掌 + 脚跟两块软斑）。只有颜色变暗，没有反光、没有湿的感觉，像烟熏过的影子，不像液体。
// 平放在地面上的方片，uv 0..1；_K 整体强度，_R 暗斑半径（方片半宽的比例）
Shader "DLD/Stain"
{
    Properties
    {
        _K ("强度", Range(0,1)) = 0
        _R ("半径", Range(0,1)) = .5
        _T ("爬动时间", Float) = 0
        _Seed ("种子", Float) = 0
        _Foot ("脚印", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-20" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            ZWrite Off ZTest LEqual Cull Off Offset -1, -1
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_DLDNoise); SAMPLER(sampler_DLDNoise);
            CBUFFER_START(UnityPerMaterial) half _K, _R, _Foot; float _T, _Seed; CBUFFER_END
            struct A { float4 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A v) { V o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o); o.positionCS = TransformObjectToHClip(v.positionOS.xyz); o.uv = v.uv; return o; }
            half N(float2 p) { return SAMPLE_TEXTURE2D_LOD(_DLDNoise, sampler_DLDNoise, p, 0).r; }

            half4 frag(V i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 p = (i.uv - .5) * 2;
                if (_Foot > .5)
                {
                    // 脚印：细长的前掌 + 圆一点的脚跟，边缘被噪声啃过
                    float2 q = p * float2(2.6, 1.15);
                    half fore = smoothstep(.55, .15, length((q - float2(0, .28)) * float2(1, 1.15)));
                    half heel = smoothstep(.42, .1, length(q - float2(0, -.55)));
                    half n = N(i.uv * .7 + _Seed);
                    half a = saturate(max(fore, heel) * (.55 + n * .75)) * _K * .7;
                    return half4(0, 0, 0, a);
                }
                float r = length(p), ang = atan2(p.y, p.x);
                float2 dir = float2(cos(ang), sin(ang));
                // 边缘：沿角度取两层噪声，随 _T 慢慢起伏
                half e1 = N(dir * .35 + float2(_Seed, _T * .013)), e2 = N(dir * 1.1 + float2(_Seed * 1.7, -_T * .021));
                float edge = _R * (.72 + e1 * .38 + (e2 - .5) * .22);
                half body = smoothstep(edge, edge * .45, r);
                // 暗纹：几缕细长的纹路从暗斑往外伸，伸到哪里随时间慢慢推进
                half lane = pow(saturate(N(float2(ang * .55 + _Seed, .37)) * 1.4 - .2), 5.0);
                half reach = edge * (1.35 + .6 * N(float2(ang * .9, _T * .009 + _Seed)));
                half vein = lane * smoothstep(reach, edge * .9, r) * smoothstep(edge * .6, edge, r);
                half grain = .8 + .35 * N(i.uv * 2.3 + _Seed);
                half a = saturate(body * .9 + vein * .75) * grain * _K;
                return half4(0.006, 0.006, 0.008, a);
            }
            ENDHLSL
        }
    }
}
