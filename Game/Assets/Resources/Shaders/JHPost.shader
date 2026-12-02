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
                col *= _Exposure;
                col = ACES(col);
                // grade: cool, slightly green shadows; warm highlights
                float l = dot(col, float3(0.2126, 0.7152, 0.0722));
                float3 shadows = float3(0.92, 1.0, 1.06);
                float3 highs = float3(1.06, 1.0, 0.9);
                col *= lerp(shadows, highs, smoothstep(0.05, 0.6, l));
                // pain drains colour
                float desat = saturate(_Pain * 0.6 + _Fear * 0.1);
                col = lerp(col, l.xxx, desat);
                // vignette (tighter when afraid or hurt)
                float vig = smoothstep(0.85, 0.15 - _Fear * 0.08, length(c * float2(1.0, 0.82)) * (1.0 + _Vignette));
                col *= lerp(1.0, vig, 0.85);
                // pain: dark red at the edges, pulsing with the heartbeat
                float edge = smoothstep(0.25, 0.75, length(c));
                float pulse = 0.65 + 0.35 * sin(_T * (6.0 + _Fear * 4.0));
                float red = saturate(_Pain * 0.8 * pulse + _Hurt) * edge;
                col = lerp(col, float3(0.25, 0.0, 0.0) * (0.5 + l), red * 0.85);
                // film grain
                float g = Hash(i.uv * _MainTex_TexelSize.zw + frac(_T * 61.0) * 117.0) - 0.5;
                col += g * _Grain * (0.35 + (1.0 - l) * 0.65);
                col *= 1.0 - _Fade;
                // back to gamma space is handled by the camera target (linear workflow)
                return float4(max(col, 0.0), 1.0);
            }
            ENDCG
        }
    }
}
