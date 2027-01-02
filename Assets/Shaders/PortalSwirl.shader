// The disc inside a portal: a turning spiral that fades out at its rim. Unlit, two-sided and SOLID (it writes depth, its rim is cut out): a see-through disc would be drawn after the forest fog and show through it.
Shader "Piggy/PortalSwirl"
{
    Properties
    {
        _ColorA ("Dark", Color) = (0.10, 0.04, 0.25, 1)
        _ColorB ("Bright", Color) = (0.55, 0.85, 1.0, 1)
        _Arms ("Spiral arms", Float) = 3
        _Twist ("Twist", Float) = 7
        _Speed ("Speed", Float) = 1.6
    }
    SubShader
    {
        Tags { "RenderType"="TransparentCutout" "Queue"="AlphaTest" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            ZWrite On
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _ColorA, _ColorB; float _Arms, _Twist, _Speed;
            CBUFFER_END
            struct A { float4 v : POSITION; float2 uv : TEXCOORD0; };
            struct V { float4 p : SV_POSITION; float2 uv : TEXCOORD0; float fog : TEXCOORD1; };
            V vert(A i) { V o; o.p = TransformObjectToHClip(i.v.xyz); o.uv = i.uv * 2 - 1; o.fog = ComputeFogFactor(o.p.z); return o; }
            half4 frag(V i) : SV_Target
            {
                float r = length(i.uv), a = atan2(i.uv.y, i.uv.x);
                clip(0.95 + 0.035 * sin(a * 7 + _Time.y * 3) - r);   // a living rim
                float wave = 0.5 + 0.5 * sin(a * _Arms + r * _Twist - _Time.y * _Speed * 2);
                float fine = 0.5 + 0.5 * sin(a * (_Arms + 2) - r * _Twist * 1.7 - _Time.y * _Speed * 3);
                float glow = saturate(1 - r);
                float3 c = lerp(_ColorA.rgb, _ColorB.rgb, saturate(wave * wave * 0.8 + fine * 0.25 + glow * glow * 0.7));
                c = lerp(c, _ColorB.rgb, smoothstep(0.82, 0.97, r) * 0.8);
                return half4(MixFog(c, i.fog), 1);
            }
            ENDHLSL
        }
    }
}
