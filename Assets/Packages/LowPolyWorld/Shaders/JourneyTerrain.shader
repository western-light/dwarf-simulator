// Faceted terrain for the procedural journey: one normal and (optionally) one colour per triangle,
// computed in the fragment shader so the mesh keeps shared vertices and stays light in memory.
Shader "Dwarf Simulator/Journey Terrain"
{
    Properties
    {
        _Tint ("Tint", Color) = (1,1,1,1)
        _AmbientStrength ("Lumiere ambiante", Range(0,1)) = 0.5
        _LightStrength ("Lumiere directe", Range(0,2)) = 0.9
        _Wrap ("Lumiere enveloppante", Range(0,1)) = 0.25
        _FacetContrast ("Contraste des facettes", Range(0,1)) = 0.12
        [Toggle(_FLAT_COLOR)] _FlatColor ("Couleur par facette", Float) = 1
        [Toggle(_RECEIVE_SHADOWS)] _ReceiveShadows ("Recevoir les ombres URP", Float) = 1
    }

    HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _Tint;
            half _AmbientStrength;
            half _LightStrength;
            half _Wrap;
            half _FacetContrast;
        CBUFFER_END

        // Faces of a height field always look up; the interpolated normal settles the rare overhang.
        float3 FacetNormal(float3 positionWS, float3 hint)
        {
            float3 normal = normalize(cross(ddy(positionWS), ddx(positionWS)));
            return dot(normal, hint) < 0 ? -normal : normal;
        }
    ENDHLSL

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma shader_feature_local _RECEIVE_SHADOWS
            #pragma shader_feature_local _FLAT_COLOR
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                half fogFactor : TEXCOORD2;
                #if defined(_FLAT_COLOR)
                    nointerpolation half4 color : COLOR;
                #else
                    half4 color : COLOR;
                #endif
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs positions = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = positions.positionCS;
                output.positionWS = positions.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.fogFactor = ComputeFogFactor(positions.positionCS.z);
                // Mesh colours are authored in sRGB; in a linear project they must be converted or every
                // field and forest comes out pale and washed out.
                half4 color = input.color;
                #if !defined(UNITY_COLORSPACE_GAMMA)
                    color.rgb = SRGBToLinear(color.rgb);
                #endif
                output.color = color * _Tint;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 normal = FacetNormal(input.positionWS, input.normalWS);
                #if defined(_RECEIVE_SHADOWS)
                    Light mainLight = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                #else
                    Light mainLight = GetMainLight();
                #endif
                half ndotl = saturate((dot(normal, mainLight.direction) + _Wrap) / (1.0h + _Wrap));
                half3 ambient = SampleSH(normal) * _AmbientStrength;
                #if defined(_SCREEN_SPACE_OCCLUSION)
                    AmbientOcclusionFactor occlusion = GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(input.positionCS));
                    ambient *= occlusion.indirectAmbientOcclusion;
                #endif
                half3 direct = mainLight.color * ndotl * mainLight.shadowAttenuation * _LightStrength;
                // Steep facets get a touch darker so slopes read clearly from the road.
                half facet = 1.0h - _FacetContrast * (1.0h - saturate(normal.y));
                half3 color = input.color.rgb * facet * (ambient + direct);
                return half4(MixFog(color, input.fogFactor), 1.0h);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ColorMask 0
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; };

            Varyings ShadowVert(Attributes input)
            {
                Varyings output;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                float3 lightDirection = _LightDirection;
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    lightDirection = normalize(_LightPosition - positionWS);
                #endif
                output.positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirection));
                #if UNITY_REVERSED_Z
                    output.positionCS.z = min(output.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    output.positionCS.z = max(output.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return output;
            }

            half4 ShadowFrag(Varyings input) : SV_Target { return 0; }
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

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; };

            Varyings DepthVert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return output;
            }

            half DepthFrag(Varyings input) : SV_Target { return input.positionCS.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On

            HLSLPROGRAM
            #pragma vertex NormalsVert
            #pragma fragment NormalsFrag

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; };

            Varyings NormalsVert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 NormalsFrag(Varyings input) : SV_Target
            {
                return half4(FacetNormal(input.positionWS, input.normalWS), 0.0h);
            }
            ENDHLSL
        }
    }
}
