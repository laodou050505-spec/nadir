// 传送门：空间被撕开的一道竖直裂隙（12-08 按 PICO 评审“裂隙的贴图和画面可以再打磨”重做）。
//  - 往里看是一条向深处收窄的通道：沿真实视线一层一层往里找，撞到哪一层的内壁就画那一层（越深越暗），
//    内壁上有暗红的余烬纹；一直没撞到就看到最深处一点暖光（出口）。所以换角度、两只眼看到的透视都不一样，是真的洞
//  - 裂口边：一条细亮线，余烬沿着边慢慢游走；外面一圈烧焦的暗边，让裂口有厚度
//  - 四周的空气里伸出细细的发光裂纹，像玻璃被撕开，越撕开越多
// 稳稳地定在空中，不摇不晃；里面不刺眼（最亮的出口光也只到 0.5 左右）
Shader "DLD/Portal"
{
    Properties
    {
        _Open ("张开", Range(0,1)) = 1
        _Pano ("另一边的全景（不再使用）", 2D) = "black" {}
        _Yaw ("全景朝向（不再使用）", Range(0,1)) = 0
        [HDR] _Rim ("边缘", Color) = (1.0,0.72,0.42,1)
        [HDR] _Bleed ("裂口溢光", Color) = (1.0,0.6,0.26,1)
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+5" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend One OneMinusSrcAlpha, One OneMinusSrcAlpha
            ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_DLDNoise); SAMPLER(sampler_DLDNoise);
            TEXTURE2D(_Pano); SAMPLER(sampler_Pano);
            CBUFFER_START(UnityPerMaterial) half _Open; half _Yaw; half4 _Rim, _Bleed; CBUFFER_END
            struct A { float4 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 positionOS : TEXCOORD1; float3 camOS : TEXCOORD2; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A v)
            {
                V o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz); o.uv = v.uv; o.positionOS = v.positionOS.xyz;
                o.camOS = TransformWorldToObject(GetCameraPositionWS());
                return o;
            }
            half N(float2 p) { return SAMPLE_TEXTURE2D_LOD(_DLDNoise, sampler_DLDNoise, p, 0).r; }
            // 裂口外形：<0 在里面。一条锯齿状的折线，像玻璃被撕开：中线是折的，两边各自一段一段地崩缺。
            // k 是这一层的收窄比例（越往里越窄），open 是张开程度
            float Dist(float2 q, float k, float open)
            {
                float y = q.y / (0.98 * lerp(.82, 1, k)), yy = saturate(1.0 - y * y);
                float seg = q.y * 5.2, fi = floor(seg), ff = frac(seg);
                float c0 = (N(float2(fi * .137, .21)) - .5) * .34, c1 = (N(float2((fi + 1) * .137, .21)) - .5) * .34;
                float bend = lerp(c0, c1, ff) * yy;
                float width = open * .42 * pow(yy, .55) * k;
                float l = (N(float2(fi * .173, .52)) - .5) * .55 + (N(float2(q.y * 9.0, .35)) - .5) * .1;
                float r = (N(float2(fi * .191 + .3, .74)) - .5) * .55 + (N(float2(q.y * 9.3 + .5, .65)) - .5) * .1;
                return max(bend - width * (1.0 + l) - q.x, q.x - bend - width * (1.0 + r));
            }
            half4 frag(V i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 q = (i.uv - 0.5) * 2.0;
                float t = _Time.y;
                float open = _Open;
                float dist = Dist(q, 1, open);
                half inside = 1.0 - smoothstep(-0.008, 0.004, dist);
                half3 col = 0; half alpha = 0;

                // ── 往里看：沿视线逐层往里找内壁 ──
                float3 rd = i.positionOS - i.camOS;
                float2 slope = rd.xy / max(abs(rd.z), 0.05) * 2.0;      // 每往里一米，在裂口坐标里横移多少（裂口坐标 = 物体坐标 ×2）
                float2 hitP = q; float hitK = 0;
                if (inside > 0.001)
                {
                    [unroll] for (int k = 1; k <= 7; k++)
                    {
                        float2 pk = q + slope * (k * 0.16);
                        if (hitK == 0 && Dist(pk, 1.0 - k * 0.11, open) > 0) { hitK = k; hitP = pk; }
                    }
                }
                // 内壁上的余烬纹：按屏幕像素宽度画的细线（fwidth），远近都只有一两个像素宽，不会糊成一块块斑
                half nv = N(hitP * float2(2.3, .95) + hitK * .37);
                half vein = 1.0 - smoothstep(0.0, fwidth(nv) * 1.3 + 1e-4, abs(nv - .5));
                half nv2 = N(hitP * float2(4.9, 2.1) + hitK * .71 + .5);
                vein = max(vein, (1.0 - smoothstep(0.0, fwidth(nv2) * 1.1 + 1e-4, abs(nv2 - .5))) * .6);
                if (inside > 0.001)
                {
                    half3 deep;
                    if (hitK > 0)
                    {
                        float f = hitK / 7.0;
                        half flick = .55 + .45 * N(float2(hitP.y * .8 + t * .02, hitK * .21));
                        half sparse = smoothstep(.42, .62, N(hitP * float2(1.1, .45) + hitK * .19));      // 纹路一段有一段没有，越深越稀
                        // 每一层内壁的口沿：撞到的点离这一层的边越近越亮，看得出一圈一圈往里收
                        half lip = exp(-Dist(hitP, 1.0 - hitK * 0.11, open) * 110.0);
                        deep = half3(.012, .005, .003) * (1.0 - f * .85)
                             + half3(.75, .26, .07) * vein * sparse * flick * pow(1.0 - f, 1.8) * .3
                             + half3(.5, .19, .05) * lip * pow(1.0 - f, 1.4) * .13;
                    }
                    else
                    {
                        // 没撞到内壁：最深处的出口，一点柔和的暖光
                        float2 pe = q + slope * 1.2;
                        half g = exp(-dot(pe * float2(2.4, .75), pe * float2(2.4, .75)) * 1.6);
                        half ray = .8 + .2 * N(float2(pe.x * 6.0, t * .05));      // 一点竖直的光丝，慢慢变化
                        deep = half3(.012, .005, .003) + half3(.3, .12, .035) * g * ray * (.88 + .12 * sin(t * .7));
                    }
                    // 洞里的零星火星：不同深度横移不同，看得出远近
                    half sparks = 0;
                    [unroll] for (int s = 0; s < 2; s++)
                    {
                        float2 ps = (q + slope * (0.25 + s * 0.45)) * float2(9, 5) + float2(0, -t * (.25 + s * .15));
                        float2 c = floor(ps), fpos = frac(ps) - .5;
                        half h = N(c * .113 + s * .4);
                        sparks += step(.78, h) * smoothstep(.16, 0, length(fpos - (N(c * .29) - .5) * .5)) * (.6 - s * .25);
                    }
                    deep += half3(1, .55, .2) * sparks * .5;
                    col += deep * inside; alpha = inside;
                }

                // ── 裂口边：细亮线 + 沿边游走的余烬 ──
                half core = exp(-abs(dist) * 110.0);
                half crawl = smoothstep(.35, .8, N(float2(q.y * 2.4 - t * .05 + q.x * .5, t * .01))) * .85 + .15;
                half openK = saturate(open * 6.0 + 0.25);
                col += _Rim.rgb * core * crawl * .9 * openK;
                alpha = max(alpha, core * .6 * crawl);

                // ── 烧焦的暗边：裂口外面一圈，让裂口有厚度 ──
                half soot = (1.0 - smoothstep(0.0, 0.085 + open * .05, dist)) * step(0.0, dist) * (.55 + .25 * N(q * 3.1));
                alpha = max(alpha, soot * .7 * openK);

                // ── 空气里的裂纹：裂口四周伸出去的细线，越撕开越多、越远 ──
                float reach = 0.08 + 0.55 * open;
                half fall = saturate(1.0 - dist / reach) * step(0.0, dist);
                half n1 = N(q * float2(1.3, .6) + .17), n2 = N(q * float2(2.7, 1.3) + .63);
                half ridge = max(1.0 - smoothstep(0.0, fwidth(n1) * 1.2 + 1e-4, abs(n1 - .5)), (1.0 - smoothstep(0.0, fwidth(n2) * 1.0 + 1e-4, abs(n2 - .5))) * .7);      // 细裂纹：一两个像素宽
                half breakup = smoothstep(.35, .65, N(q * 1.7 + 4.1));
                half fissure = ridge * fall * fall * breakup * openK;
                col += _Bleed.rgb * fissure * (.5 + .35 * N(float2(q.y + t * .03, q.x)));
                alpha = max(alpha, fissure * .45);
                return half4(col, saturate(alpha));
            }
            ENDHLSL
        }
    }
}
