// Final image: ACES tone mapping, a cold/warm grade, vignette, film grain, a little chromatic aberration,
// and the pain / dizziness effects. One pass, built-in render pipeline (OnRenderImage).
Shader "Hidden/JeongHouse/Post"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
    }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            float _Exposure;
            float _Grain;
            float _Vignette;
            float _Aberration;
            float _Pain;
            float _Hurt;
            float _Dizzy;
            float _Fear;
            float _Fade;
            float _Death;
            float _Pulse;
            float _T;

            float3 ACES(float3 x)
            {
                const float a = 2.51; const float b = 0.03; const float c = 2.43; const float d = 0.59; const float e = 0.14;
                return saturate((x * (a * x + b)) / (x * (c * x + d) + e));
            }

            float Hash(float2 p)
            {
                p = frac(p * float2(443.897, 441.423));
                p += dot(p, p.yx + 19.19);
                return frac((p.x + p.y) * p.x);
            }

            float4 frag(v2f_img i) : SV_Target
            {
                float2 uv = i.uv;
                float2 c = uv - 0.5;
                // dizziness: slow swirl of the picture
                if (_Dizzy > 0.001)
                {
                    float r = length(c);
                    float a = _Dizzy * 0.18 * sin(_T * 1.7) * (1.0 - r);
                    float s = sin(a), co = cos(a);
                    c = float2(c.x * co - c.y * s, c.x * s + c.y * co);
                    c += float2(sin(_T * 2.3 + uv.y * 9.0), cos(_T * 1.9 + uv.x * 7.0)) * 0.006 * _Dizzy;
                    uv = c + 0.5;
                }
                float ab = (_Aberration + _Dizzy * 0.006 + _Hurt * 0.004) * dot(c, c) * 4.0;
                float2 dir = normalize(c + 1e-5) * ab;
                float3 col;
                col.r = tex2D(_MainTex, uv + dir).r;
                col.g = tex2D(_MainTex, uv).g;
                col.b = tex2D(_MainTex, uv - dir).b;
                if (_Dizzy > 0.001)
                {
                    float3 ghost = tex2D(_MainTex, uv + float2(sin(_T * 3.1), cos(_T * 2.7)) * 0.012 * _Dizzy).rgb;
                    col = lerp(col, ghost, 0.35 * _Dizzy);
                }
#ifdef UNITY_COLORSPACE_GAMMA
                col = GammaToLinearSpace(col);
#endif
                col *= _Exposure;
                col = ACES(col);
                // grade: cool, slightly green shadows; warm highlights
                float l = dot(col, float3(0.2126, 0.7152, 0.0722));
                float3 shadows = float3(0.92, 1.0, 1.06);
                float3 highs = float3(1.06, 1.0, 0.9);
                col *= lerp(shadows, highs, smoothstep(0.05, 0.6, l));
                // pain drains colour; dying drains it all and the light with it
                float desat = saturate(_Pain * 0.6 + _Fear * 0.1 + _Death * 0.85);
                col = lerp(col, l.xxx, desat);
                col *= 1.0 - _Death * 0.3;
                // vignette (tighter when afraid, closing in when dying)
                float vig = smoothstep(0.85 - _Death * 0.3, 0.15 - _Fear * 0.08 - _Death * 0.12, length(c * float2(1.0, 0.82)) * (1.0 + _Vignette + _Death * 0.5));
                col *= lerp(1.0, vig, 0.85);

                // everything below works on what the eye sees (display gamma)
                float3 d = LinearToGammaSpace(max(col, 0.0));
                // a hair of lift so the blacks are not completely crushed
                d = d * 0.985 + 0.012;
                // pain: dark red at the edges, pulsing with the heartbeat
                float edge = smoothstep(0.3, 0.8, length(c));
                float pulse = 0.65 + 0.35 * sin(_Pulse);
                float red = saturate(_Pain * 0.8 * pulse + _Hurt) * edge;
                d = lerp(d, float3(0.35, 0.02, 0.02) * (0.4 + dot(d, float3(0.3, 0.6, 0.1))), red * 0.8);
                // fine film grain, strongest in the mid tones
                float g = Hash(i.uv * _MainTex_TexelSize.zw + frac(_T * 61.0) * 117.0) - 0.5;
                float gl = dot(d, float3(0.3, 0.6, 0.1));
                d += g * _Grain * (0.4 + 0.6 * saturate(gl * 2.5)) * (1.0 - gl * 0.5);
                d *= 1.0 - _Fade;
                d = max(d, 0.0);
#ifdef UNITY_COLORSPACE_GAMMA
                return float4(d, 1.0);
#else
                return float4(GammaToLinearSpace(d), 1.0);
#endif
            }
            ENDCG
        }
    }
}
