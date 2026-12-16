// Real-feeling fog in a band (an annulus: inner radius to outer radius, standing on the ground).
//
// There is NO surface to see: one screen-covering pass looks along the line of sight of every pixel, works out where that line
// passes through the band, and adds up how much fog it meets (density * length), thicker in the middle of the band and softly
// thinning to nothing at its walls, thinning towards the top, with slow drifting wisps. Fog is only counted up to the first
// solid thing the line of sight hits (the scene depth), so trees, rocks and players in front of the band stay clear and things
// behind it are hazy. Opacity = 1 - exp(-total fog), like real fog.
// Needs the URP "Depth Texture" option (enabled in the project's render pipeline asset).
Shader "Piggy/ForestFogVolume"
{
    Properties
    {
        _FogColor ("Fog colour", Color) = (0.82, 0.87, 0.92, 1)
        _Density ("Density per metre", Float) = 0.7
        _Opacity ("Opacity (0 = no fog)", Range(0, 1)) = 1
        _Edge ("Soft edge (fraction of the half thickness)", Range(0.05, 1)) = 0.6
        _NoiseTex ("Noise (R)", 2D) = "white" {}
        _NoiseAmount ("Noise amount", Range(0, 1)) = 0.5
        _NoiseScale ("Noise scale", Float) = 0.07
        _NoiseSpeed ("Noise speed", Float) = 0.015
        _Center ("Centre (x, z)", Vector) = (0, 0, 0, 0)
        _Radii ("Inner radius, outer radius, height, full-density height", Vector) = (26.5, 29.5, 9, 4)
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-1" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "ForestFog"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest Always
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            struct Attributes { float3 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; };

            TEXTURE2D(_NoiseTex);
            SAMPLER(sampler_NoiseTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _FogColor;
                float _Density;
                float _Opacity;
                float _Edge;
                float4 _NoiseTex_ST;
                float _NoiseAmount;
                float _NoiseScale;
                float _NoiseSpeed;
                float4 _Center;
                float4 _Radii;
            CBUFFER_END

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionCS = float4(input.positionOS.xy, UNITY_NEAR_CLIP_VALUE, 1.0);   // covers the whole screen
                return output;
            }

            // fog met along the part [t0, t1] of the line of sight
            float Marched(float3 cam, float3 V, float t0, float t1, float2 C, float R1, float R2, float H)
            {
                float len = t1 - t0;
                if (len <= 1e-4) return 0.0;
                const int N = 12;
                float ds = len / N;
                float rm = 0.5 * (R1 + R2);
                float halfWidth = 0.5 * (R2 - R1);
                float tau = 0.0;
                for (int i = 0; i < N; i++)
                {
                    float s = t0 + (i + 0.5) * ds;
                    float3 pos = cam + V * s;
                    float r = length(pos.xz - C);
                    float profile = 1.0 - smoothstep(halfWidth * (1.0 - _Edge), halfWidth, abs(r - rm));   // 1 in the core, 0 at the walls
                    float heightFade = 1.0 - smoothstep(_Radii.w, H, pos.y);
                    float2 nuv = pos.xz * _NoiseScale + float2(_Time.y * _NoiseSpeed, _Time.y * _NoiseSpeed * 0.6) + pos.y * 0.013;
                    float n = SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_NoiseTex, nuv, 0).r;
                    tau += _Density * profile * heightFade * (1.0 + _NoiseAmount * (n * 2.0 - 1.0)) * ds;
                }
                return tau;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float2 uv = GetNormalizedScreenSpaceUV(input.positionCS);
                float rawDepth = SampleSceneDepth(uv);
                float3 cam = _WorldSpaceCameraPos;

                // direction of this pixel's line of sight, and how far away the first solid thing is (sky = very far)
                float nearRaw = UNITY_REVERSED_Z ? 1.0 : 0.0;
                float3 V = normalize(ComputeWorldSpacePosition(uv, nearRaw, UNITY_MATRIX_I_VP) - cam);
                bool sky = UNITY_REVERSED_Z ? (rawDepth <= 1e-6) : (rawDepth >= 1.0 - 1e-6);
                float sceneDist = sky ? 1e4 : length(ComputeWorldSpacePosition(uv, rawDepth, UNITY_MATRIX_I_VP) - cam);

                float2 C = _Center.xy;
                float R1 = _Radii.x, R2 = _Radii.y, H = _Radii.z;

                // part of the line of sight that is at the right height (between the ground and the top of the fog)
                float sLo = 0.0, sHi = sceneDist;
                if (abs(V.y) > 1e-5)
                {
                    float s0 = (0.0 - cam.y) / V.y, s1 = (H - cam.y) / V.y;
                    sLo = max(sLo, min(s0, s1));
                    sHi = min(sHi, max(s0, s1));
                }
                else if (cam.y < 0.0 || cam.y > H) return half4(0, 0, 0, 0);
                if (sHi <= sLo) return half4(0, 0, 0, 0);

                // part inside the outer cylinder
                float2 p = cam.xz - C;
                float2 d = V.xz;
                float a = dot(d, d);
                float b = dot(p, d);
                float c0 = dot(p, p);
                float outerLo, outerHi;
                if (a < 1e-8)
                {
                    if (c0 > R2 * R2) return half4(0, 0, 0, 0);
                    outerLo = -1e9; outerHi = 1e9;
                }
                else
                {
                    float disc = b * b - a * (c0 - R2 * R2);
                    if (disc <= 0.0) return half4(0, 0, 0, 0);
                    float q = sqrt(disc);
                    outerLo = (-b - q) / a; outerHi = (-b + q) / a;
                }
                float lo = max(sLo, outerLo), hi = min(sHi, outerHi);
                if (hi <= lo) return half4(0, 0, 0, 0);

                // take out the open arena in the middle (inside the inner cylinder): at most two pieces remain
                float tau;
                float innerLo = 1e9, innerHi = -1e9;
                if (a > 1e-8)
                {
                    float disc1 = b * b - a * (c0 - R1 * R1);
                    if (disc1 > 0.0) { float q1 = sqrt(disc1); innerLo = (-b - q1) / a; innerHi = (-b + q1) / a; }
                }
                if (innerHi > innerLo && innerHi > lo && innerLo < hi)
                    tau = Marched(cam, V, lo, min(hi, innerLo), C, R1, R2, H) + Marched(cam, V, max(lo, innerHi), hi, C, R1, R2, H);
                else
                    tau = Marched(cam, V, lo, hi, C, R1, R2, H);

                float alpha = (1.0 - exp(-tau)) * _Opacity;
                return half4(_FogColor.rgb, saturate(alpha));
            }
            ENDHLSL
        }
    }
}
