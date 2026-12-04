// Faceted low-poly water: vertices bob with a few cheap waves, each triangle gets its own normal and the
// first UV channel carries the water depth (x) and a per-vertex tint variation (y) for shallows and foam.
Shader "Dwarf Simulator/Journey Water"
{
    Properties
    {
        _Deep ("Eau profonde", Color) = (0.07,0.33,0.50,1)
        _Shallow ("Hauts-fonds", Color) = (0.24,0.70,0.72,1)
        _Foam ("Ecume", Color) = (0.86,0.96,0.95,1)
        _WaveHeight ("Hauteur des vagues", Range(0,1)) = 0.22
        _WaveSpeed ("Vitesse des vagues", Range(0,3)) = 1
        _Gloss ("Reflets", Range(0,1)) = 0.55
    }

    HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _Deep, _Shallow, _Foam;
            half _WaveHeight, _WaveSpeed, _Gloss;
        CBUFFER_END

        // Calm in the shallows so the waterline does not climb the beach.
        float3 WaveWorld(float3 positionOS, float depth)
        {
            float3 world = TransformObjectToWorld(positionOS);
            float time = _Time.y * _WaveSpeed;
            float wave = sin(world.x * 0.11 + time * 1.3) * 0.55 + sin(world.z * 0.17 - time * 1.1) * 0.35
                + sin((world.x + world.z) * 0.31 + time * 2.1) * 0.18;
            world.y += wave * _WaveHeight * saturate(depth / 1.5);
            return world;
        }
    ENDHLSL

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry+10" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes { float3 positionOS : POSITION; float2 variation : TEXCOORD0; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                // Depth is blended smoothly so the shallows and foam follow the bank, not the triangle grid;
                // only the tint stays per facet for the low-poly look.
                float depth : TEXCOORD1;
                nointerpolation float tint : TEXCOORD3;
                half fogFactor : TEXCOORD2;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 world = WaveWorld(input.positionOS, input.variation.x);
                output.positionWS = world;
                output.positionCS = TransformWorldToHClip(world);
                output.depth = input.variation.x;
                output.tint = input.variation.y;
                output.fogFactor = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 normal = normalize(cross(ddy(input.positionWS), ddx(input.positionWS)));
                normal = normal.y < 0 ? -normal : normal;
                Light light = GetMainLight();
                float3 view = normalize(GetWorldSpaceViewDir(input.positionWS));
                float depth = input.depth;
                half3 water = lerp(_Shallow.rgb, _Deep.rgb, smoothstep(0.2, 5.5, depth));
                water *= 0.95 + 0.1 * input.tint;
                half ndotl = saturate(dot(normal, light.direction) * 0.5 + 0.5);
                half3 color = water * (SampleSH(normal) * 0.55 + light.color * ndotl * 0.65);
                // Grazing angles pick up the sky; facets facing the sun sparkle.
                half fresnel = pow(1.0 - saturate(dot(normal, view)), 4.0);
                color = lerp(color, unity_FogColor.rgb, fresnel * 0.35);
                half3 halfway = normalize(light.direction + view);
                color += light.color * pow(saturate(dot(normal, halfway)), 90.0) * _Gloss;
                float pulse = 0.12 * sin(_Time.y * 1.6 + input.positionWS.x * 0.07 + input.positionWS.z * 0.05);
                half foam = 1.0 - smoothstep(0.15, 0.7 + pulse, depth);
                color = lerp(color, _Foam.rgb * (0.75 + 0.25 * ndotl), foam * 0.85);
                return half4(MixFog(color, input.fogFactor), 1.0h);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R
            ZWrite On

            HLSLPROGRAM
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            struct Attributes { float3 positionOS : POSITION; float2 variation : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; };
            Varyings DepthVert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformWorldToHClip(WaveWorld(input.positionOS, input.variation.x));
                return output;
            }
            half DepthFrag(Varyings input) : SV_Target { return input.positionCS.z; }
            ENDHLSL
        }
    }
}
