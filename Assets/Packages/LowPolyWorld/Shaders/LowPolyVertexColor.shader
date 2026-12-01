Shader "Dwarf Simulator/Low Poly Vertex Color"
{
    Properties
    {
        _Tint ("Tint", Color) = (1,1,1,1)
        _AmbientStrength ("Lumiere ambiante", Range(0,1)) = 0.42
        _LightStrength ("Lumiere directe", Range(0,2)) = 0.85
        [Toggle(_RECEIVE_SHADOWS)] _ReceiveShadows ("Recevoir les ombres URP", Float) = 0
        [HideInInspector] _SrcBlend ("Source blend", Float) = 1
        [HideInInspector] _DstBlend ("Destination blend", Float) = 0
        [HideInInspector] _ZWrite ("Depth write", Float) = 1
        [HideInInspector] _DepthBias ("Depth bias", Float) = 0
        [HideInInspector] _DepthSlopeBias ("Slope bias", Float) = 0
        [HideInInspector] _FieldRowSpacing ("Row spacing", Float) = 1.1
        [HideInInspector] _FieldFurrowWidth ("Furrow width", Float) = 0.16
        [HideInInspector] _FieldShowFurrows ("Furrows", Float) = 1
        [HideInInspector] _FieldFurrowColor ("Furrow color", Color) = (0.23,0.14,0.075,1)
        [HideInInspector] _FieldCropCover ("Crop cover", Float) = 0
        [HideInInspector] _FieldCropColor ("Crop color", Color) = (0.42,0.58,0.14,1)
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
        }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend [_SrcBlend] [_DstBlend]
            ZWrite [_ZWrite]
            Offset [_DepthSlopeBias], [_DepthBias]

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _SHADOWS_SOFT
            #pragma shader_feature_local _RECEIVE_SHADOWS
            #pragma shader_feature_local _FIELD_FADE
            #pragma shader_feature_local _FIELD_SOIL
            #pragma multi_compile_instancing
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
                half _AmbientStrength;
                half _LightStrength;
                float _FieldRowSpacing, _FieldFurrowWidth, _FieldShowFurrows, _FieldCropCover;
                half4 _FieldFurrowColor, _FieldCropColor;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                float4 shadowCoord : TEXCOORD1;
                half fogFactor : TEXCOORD2;
                half4 color : COLOR;
                float2 fieldUV : TEXCOORD3;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                VertexPositionInputs positionInputs = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = positionInputs.positionCS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.shadowCoord = GetShadowCoord(positionInputs);
                output.fogFactor = ComputeFogFactor(positionInputs.positionCS.z);
                output.color = input.color * _Tint;
                output.fieldUV = float2(input.uv.x, distance(positionInputs.positionWS, GetCameraPositionWS()));
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                #if defined(_RECEIVE_SHADOWS)
                    Light mainLight = GetMainLight(input.shadowCoord);
                #else
                    Light mainLight = GetMainLight();
                #endif
                half ndotl = saturate(dot(normalize(input.normalWS), mainLight.direction));
                half3 ambient = SampleSH(normalize(input.normalWS)) * _AmbientStrength;
                half3 direct = mainLight.color * ndotl * mainLight.shadowAttenuation * _LightStrength;
                half3 albedo = input.color.rgb;
                #if defined(_FIELD_SOIL)
                    float spacing = max(_FieldRowSpacing, 0.3);
                    float row = input.fieldUV.x / spacing;
                    float footprint = max(fwidth(row), 0.0001);
                    float width = clamp(_FieldFurrowWidth / spacing, 0.01, 0.8);
                    float edge = abs(frac(row + 0.5) - 0.5);
                    float stripe = 1.0 - smoothstep(width * 0.5 - footprint, width * 0.5 + footprint, edge);
                    // Integrate unresolved rows rather than allowing thin stripes to shimmer.
                    stripe = lerp(stripe, width, smoothstep(0.12, 0.65, footprint)) * _FieldShowFurrows;
                    albedo = lerp(albedo, _FieldFurrowColor.rgb * _Tint.rgb, stripe);
                    albedo = lerp(albedo, _FieldCropColor.rgb * _Tint.rgb,
                        _FieldCropCover * smoothstep(65.0, 170.0, input.fieldUV.y) * 0.8);
                #endif
                half3 color = albedo * (ambient + direct);
                color = MixFog(color, input.fogFactor);
                #if defined(_FIELD_FADE)
                    return half4(color, saturate(input.color.a));
                #else
                    return half4(color, 1.0h);
                #endif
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
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings ShadowVert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                float3 lightDirectionWS = _LightDirection;

                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    lightDirectionWS = normalize(_LightPosition - positionWS);
                #endif

                positionWS = ApplyShadowBias(positionWS, normalWS, lightDirectionWS);
                output.positionCS = TransformWorldToHClip(positionWS);

                #if UNITY_REVERSED_Z
                    output.positionCS.z = min(output.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    output.positionCS.z = max(output.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return output;
            }

            half4 ShadowFrag(Varyings input) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }
    }
}
