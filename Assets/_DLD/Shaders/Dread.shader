// 黑影逼近时视野四周慢慢暗下来：相机上一个向内的球，按“这个方向离正前方多远”算暗度，中间始终是清楚的。
// 边缘的暗是不规则、缓慢涌动的（像烟从四周围过来），不是一圈死板的黑框；不闪、不红。
// 只写黑色 + 透明度：透视模式下同样把真实画面的四周压暗
Shader "DLD/Dread"
{
    Properties { _K ("强度", Range(0,1)) = 0 }
    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+8" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            ZWrite Off ZTest Always Cull Front
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_DLDNoise); SAMPLER(sampler_DLDNoise);
            CBUFFER_START(UnityPerMaterial) half _K; CBUFFER_END
            struct A { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A v) { V o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o); o.positionWS = TransformObjectToWorld(v.positionOS.xyz); o.positionCS = TransformWorldToHClip(o.positionWS); return o; }

            half4 frag(V i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 d = normalize(i.positionWS - GetCameraPositionWS());
                float3 fwd = -UNITY_MATRIX_V[2].xyz;
                float c = dot(d, fwd);
                // 边缘位置随方向和时间慢慢涌动
                float3 rt = UNITY_MATRIX_V[0].xyz, up = UNITY_MATRIX_V[1].xyz;
                float ang = atan2(dot(d, up), dot(d, rt));
                float t = _Time.y;
                half n = SAMPLE_TEXTURE2D_LOD(_DLDNoise, sampler_DLDNoise, float2(ang * .5 + t * .015, t * .02), 0).r;
                half n2 = SAMPLE_TEXTURE2D_LOD(_DLDNoise, sampler_DLDNoise, float2(ang * 1.4 - t * .01, .5 + t * .03), 0).r;
                float inner = lerp(.93, .64, _K) + (n - .5) * .09 + (n2 - .5) * .05;      // 越近，暗边越往中间收（cos 值越小离中心越远）
                half a = smoothstep(inner, inner - .3, c) * saturate(_K * 1.15) * .9;
                return half4(0, 0, 0, a);
            }
            ENDHLSL
        }
    }
}
