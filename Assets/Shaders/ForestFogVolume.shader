// A band of fog between two vertical cylinders (inner and outer radius, standing on the ground).
// The mesh only provides the SURFACE of the band; every pixel works out how much fog the line of sight really passes
// through (path length inside the band) and turns that into opacity like real fog: alpha = 1 - exp(-density * length).
//  - Seen from outside the band, each ray is drawn once where it ENTERS the band, and its length to the way out is computed.
//  - Seen from inside the band, each ray is drawn once where it LEAVES the band, from the camera to that point.
// So looking straight through the band is thinner than looking along it, the edges are soft, and walking in feels like walking in fog.
Shader "Piggy/ForestFogVolume"
{
    Properties
    {
        _FogColor ("Fog colour", Color) = (0.82, 0.87, 0.92, 1)
        _Density ("Density per metre", Float) = 1.1
        _Opacity ("Opacity (0 = no fog)", Range(0, 1)) = 1
        _NoiseTex ("Noise (R)", 2D) = "white" {}
        _NoiseAmount ("Noise amount", Range(0, 1)) = 0.3
        _NoiseScale ("Noise scale", Float) = 0.07
        _NoiseSpeed ("Noise speed", Float) = 0.015
        _Center ("Centre (x, z)", Vector) = (0, 0, 0, 0)
        _Radii ("Inner radius, outer radius, height, full-density height", Vector) = (27, 29, 9, 4)
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "ForestFog"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes { float3 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; };

            TEXTURE2D(_NoiseTex);
            SAMPLER(sampler_NoiseTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _FogColor;
                float _Density;
                float _Opacity;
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
                output.positionWS = TransformObjectToWorld(input.positionOS);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float3 cam = _WorldSpaceCameraPos;
                float3 P = input.positionWS;
                float3 toFragment = P - cam;
                float dist = length(toFragment);
                if (dist < 1e-4) discard;
                float3 V = toFragment / dist;                       // direction of the line of sight

                float2 C = _Center.xy;
                float R1 = _Radii.x, R2 = _Radii.y, H = _Radii.z;

                // Which boundary is this pixel on, and does the line of sight go INTO the band here or OUT of it?
                float2 pr = P.xz - C;
                float rad = length(pr);
                bool onOuter = abs(rad - R2) < abs(rad - R1);
                float2 radial = pr / max(rad, 1e-4);
                float2 normalOut = onOuter ? radial : -radial;       // points away from the fog
                bool entering = dot(V.xz, normalOut) < 0.0;

                float camRad = length(cam.xz - C);
                bool camInside = camRad > R1 && camRad < R2 && cam.y < H;
                if (camInside == entering) discard;                  // outside: keep "entering" pixels; inside: keep "leaving" pixels

                float3 S;       // where the fog starts along this line of sight
                float path;     // how far the line of sight travels inside the fog
                if (camInside)
                {
                    S = cam;
                    path = dist;
                }
                else
                {
                    S = P;
                    float2 p = S.xz - C;
                    float2 d = V.xz;
                    float a = dot(d, d);
                    float s = 1e5;
                    if (a > 1e-6)
                    {
                        float b = dot(p, d);
                        float disc2 = b * b - a * (dot(p, p) - R2 * R2);
                        s = (-b + sqrt(max(disc2, 0.0))) / a;                    // way out through the outer wall
                        float disc1 = b * b - a * (dot(p, p) - R1 * R1);
                        if (disc1 > 0.0)
                        {
                            float t1 = (-b - sqrt(disc1)) / a;                   // or into the open arena through the inner wall
                            if (t1 > 1e-3) s = min(s, t1);
                        }
                    }
                    if (V.y > 1e-4) s = min(s, (H - S.y) / V.y);                 // through the top
                    else if (V.y < -1e-4) s = min(s, max(0.0, -S.y / V.y));      // into the ground
                    path = max(s, 0.0);
                }

                // a slow, soft variation of the thickness (wisps), then thinning towards the top
                float3 M = S + V * (path * 0.5);
                float2 nuv = M.xz * _NoiseScale + float2(_Time.y * _NoiseSpeed, _Time.y * _NoiseSpeed * 0.6);
                float n = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, nuv).r;
                float density = _Density * (1.0 + _NoiseAmount * (n * 2.0 - 1.0));
                float heightFade = 1.0 - smoothstep(_Radii.w, H, M.y);

                float alpha = (1.0 - exp(-density * path * heightFade)) * _Opacity;
                return half4(_FogColor.rgb, saturate(alpha));
            }
            ENDHLSL
        }
    }
}
