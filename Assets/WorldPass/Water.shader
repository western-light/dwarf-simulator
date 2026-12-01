Shader "Dwarf Simulator/Coastal Water"
{
    Properties
    {
        _Deep ("Deep water", Color) = (0.055,0.29,0.45,1)
        _Shallow ("Shallows", Color) = (0.20,0.66,0.69,1)
        _Foam ("Foam", Color) = (0.70,0.90,0.85,1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry+10" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Deep, _Shallow, _Foam;
            CBUFFER_END
            struct Attributes { float3 positionOS : POSITION; float2 variation : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 variation : TEXCOORD0; float2 world : TEXCOORD1; half fog : TEXCOORD2; };
            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 world = TransformObjectToWorld(input.positionOS);
                output.positionCS = TransformWorldToHClip(world);
                output.variation = input.variation;
                output.world = world.xz;
                output.fog = ComputeFogFactor(output.positionCS.z);
                return output;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                float depth = input.variation.x;
                float wave = sin(dot(input.world, float2(0.13, 0.21)) + _Time.y * 1.15);
                half3 water = lerp(_Shallow.rgb, _Deep.rgb, smoothstep(0.25, 6.5, depth));
                water *= 0.93 + 0.14 * input.variation.y + 0.035 * wave;
                float foam = 1.0 - smoothstep(0.08, 0.65, abs(depth - 0.27 - 0.16 * wave));
                return half4(MixFog(lerp(water, _Foam.rgb, foam * 0.75), input.fog), 1);
            }
            ENDHLSL
        }
    }
}
