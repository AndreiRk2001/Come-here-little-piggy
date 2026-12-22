// A small four-pointed star that twinkles now and then, always facing the camera. Used on the things a Pig can collect, so they
// stand out from decoration of the same shape. Additive, unlit, no shadows. The size is the object's scale (in metres).
Shader "Come Here Little Piggy/CollectSparkle"
{
    Properties
    {
        _Color ("Colour", Color) = (0.75, 0.93, 1, 1)
        _Period ("Seconds between twinkles", Float) = 2.8
        _Glow ("Constant faint glow", Range(0, 1)) = 0.22
        _FadeStart ("Starts to fade at (m)", Float) = 35
        _FadeEnd ("Gone at (m)", Float) = 65
        _NightVisibility ("Share still visible at night", Range(0, 1)) = 0.08
        _Intensity ("Overall brightness (a help, not a beacon)", Range(0, 1)) = 0.4
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "Sparkle"
            Blend One One
            ZWrite Off
            Cull Off
            ZTest LEqual

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float _CollectSparkleDay;    // set globally by DayNightCycle: 1 = day, 0 = night
            float _CollectSparkleHide;   // set globally by the Wolf's controller: 1 = this screen is the Wolf's (it does not see what the Pigs can collect)

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float _Period;
                float _Glow;
                float _FadeStart;
                float _FadeEnd;
                float _NightVisibility;
                float _Intensity;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 p : TEXCOORD0; float strength : TEXCOORD1; };

            Varyings vert(Attributes input)
            {
                Varyings output;
                float3 centre = float3(UNITY_MATRIX_M._m03, UNITY_MATRIX_M._m13, UNITY_MATRIX_M._m23);
                float size = length(float3(UNITY_MATRIX_M._m00, UNITY_MATRIX_M._m10, UNITY_MATRIX_M._m20));
                float3 right = UNITY_MATRIX_V[0].xyz;
                float3 up = UNITY_MATRIX_V[1].xyz;
                float3 world = centre + (right * input.positionOS.x + up * input.positionOS.y) * size;
                output.positionCS = TransformWorldToHClip(world);
                output.p = input.positionOS.xy * 2.0;                      // -1 .. 1 across the quad

                float phase = frac(sin(dot(centre.xz, float2(12.9898, 78.233))) * 43758.5453);   // every sparkle twinkles at its own moment
                float wave = saturate(sin((_Time.y / max(0.1, _Period) + phase) * 6.2831853));
                float twinkle = pow(wave, 10.0);
                float dist = distance(_WorldSpaceCameraPos, centre);
                float fade = saturate((_FadeEnd - dist) / max(1.0, _FadeEnd - _FadeStart));
                output.strength = (_Glow + twinkle) * fade * lerp(_NightVisibility, 1.0, saturate(_CollectSparkleDay)) * _Intensity * (1.0 - saturate(_CollectSparkleHide));   // at night the Pigs hide instead of gathering: the stars almost disappear
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float2 p = input.p;
                float d = length(p);
                float armX = saturate(1.0 - 7.0 * abs(p.y)) * saturate(1.0 - abs(p.x));   // horizontal ray
                float armY = saturate(1.0 - 7.0 * abs(p.x)) * saturate(1.0 - abs(p.y));   // vertical ray
                float core = pow(saturate(1.0 - d * 1.8), 2.0);
                float star = (armX + armY) * 0.9 + core * 1.2;
                return half4(_Color.rgb * star * input.strength, 1);
            }
            ENDHLSL
        }
    }
}
