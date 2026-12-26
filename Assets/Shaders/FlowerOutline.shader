// A thin coloured outline around a mesh, also for FLAT shapes (petals): the mesh is drawn a second time, slightly bigger around its own
// centre and pushed a little back in depth, so the normal mesh covers it and only the rim that sticks out shows.
Shader "Piggy/FlowerOutline"
{
    Properties
    {
        _Color ("Colour", Color) = (1, 0.85, 0.25, 1)
        _Grow ("Grow", Float) = 0.06
        _Center ("Centre (object space)", Vector) = (0, 0, 0, 0)
        _Bias ("Depth bias", Float) = 0.0008
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry+1" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "Outline"
            Cull Off
            ZWrite Off
            ZTest LEqual
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float _Grow;
                float4 _Center;
                float _Bias;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; };
            Varyings vert(Attributes input)
            {
                Varyings o;
                float3 p = _Center.xyz + (input.positionOS.xyz - _Center.xyz) * (1.0 + _Grow);
                o.positionCS = TransformObjectToHClip(p);
                #if UNITY_REVERSED_Z
                    o.positionCS.z -= _Bias * o.positionCS.w;
                #else
                    o.positionCS.z += _Bias * o.positionCS.w;
                #endif
                return o;
            }
            half4 frag(Varyings i) : SV_Target { return _Color; }
            ENDHLSL
        }
    }
}
