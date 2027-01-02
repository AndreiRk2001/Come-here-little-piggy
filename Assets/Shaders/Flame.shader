// A stylised flame on a drop-shaped mesh (foot at y = 0, tip at y = 1): it licks upwards, yellow inside, red at the rim and the tip, torn at the top.
Shader "Piggy/Flame"
{
    Properties
    {
        _Core ("Core", Color) = (1.0, 0.88, 0.35, 1)
        _Mid ("Middle", Color) = (1.0, 0.48, 0.08, 1)
        _Rim ("Rim", Color) = (0.85, 0.13, 0.03, 1)
        _Wobble ("Wobble", Range(0, 0.6)) = 0.22
        _Speed ("Speed", Float) = 2.2
        _Tear ("Torn tip", Range(0, 1)) = 0.55
        _Lean ("Lean (xz, world)", Vector) = (0, 0, 0, 0)
        _Hit ("Hurt: how pale (0..1)", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "RenderType"="TransparentCutout" "Queue"="AlphaTest" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _Core, _Mid, _Rim, _Lean; float _Wobble, _Speed, _Tear, _Hit;
            CBUFFER_END
            struct A { float4 v : POSITION; float3 n : NORMAL; };
            struct V { float4 p : SV_POSITION; float3 n : TEXCOORD0; float3 w : TEXCOORD1; float3 l : TEXCOORD2; float fog : TEXCOORD3; };
            V vert(A i)
            {
                V o; float h = saturate(i.v.y), t = _Time.y * _Speed;
                float seed = dot(float3(unity_ObjectToWorld._m03, unity_ObjectToWorld._m13, unity_ObjectToWorld._m23), float3(1.7, 0.3, 2.9));
                float3 v = i.v.xyz;
                v.x += (sin(h * 5 - t * 2.1 + seed) * 0.6 + sin(h * 9 - t * 3.7 + seed * 2) * 0.4) * _Wobble * h;
                v.z += (cos(h * 4.3 - t * 1.9 + seed * 1.3) * 0.6 + sin(h * 8 - t * 3.1 + seed) * 0.4) * _Wobble * h;
                v.y *= 1 + 0.10 * sin(t * 2.7 + seed * 3);
                float3 w = TransformObjectToWorld(v); w.xz += _Lean.xz * h * h;
                o.w = w; o.p = TransformWorldToHClip(w); o.n = TransformObjectToWorldNormal(i.n); o.l = i.v.xyz; o.fog = ComputeFogFactor(o.p.z); return o;
            }
            half4 frag(V i) : SV_Target
            {
                float t = _Time.y * _Speed, h = saturate(i.l.y); float a = atan2(i.l.z, i.l.x);
                float tongues = 0.5 + 0.25 * sin(a * 3 + i.l.y * 9 - t * 5) + 0.25 * sin(a * 5 - i.l.y * 7 - t * 3.3);
                clip(tongues - (h - (1 - _Tear)) / max(0.001, _Tear) * 1.05);
                float facing = saturate(abs(dot(normalize(i.n), normalize(_WorldSpaceCameraPos - i.w))));
                float heat = saturate(facing * 1.05 - h * 0.75 + (tongues - 0.5) * 0.6);
                float3 c = lerp(_Rim.rgb, _Mid.rgb, smoothstep(0.08, 0.38, heat)); c = lerp(c, _Core.rgb, smoothstep(0.55, 0.88, heat));
                c = lerp(c, float3(1.0, 0.86, 0.42), _Hit);
                return half4(MixFog(c * 1.15, i.fog), 1);
            }
            ENDHLSL
        }
    }
}
