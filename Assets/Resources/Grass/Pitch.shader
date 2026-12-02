// 경기장 잔디. UV 대신 월드 좌표를 써서 바닥 크기와 무관하게 같은 크기로 깔린다.
Shader "RefereeGame/Pitch"
{
    Properties
    {
        _BaseMap ("잔디 색", 2D) = "white" {}
        _NormalMap ("잔디 요철", 2D) = "bump" {}
        _Tint ("색 보정", Color) = (0.7, 0.8, 0.9, 1)
        _TileSize ("타일 한 변(m)", Float) = 1.6
        _StripeWidth ("깎은 줄무늬 폭(m)", Float) = 6
        _StripeStrength ("줄무늬 세기", Range(0, 0.5)) = 0.16
        _NormalStrength ("요철 세기", Range(0, 2)) = 0.8
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_NormalMap); SAMPLER(sampler_NormalMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _Tint;
                float _TileSize, _StripeWidth, _StripeStrength, _NormalStrength;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float fog : TEXCOORD2;
            };

            Varyings Vertex(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.fog = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            float Hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }

            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3 - 2 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x),
                            lerp(Hash(i + float2(0, 1)), Hash(i + 1), f.x), f.y);
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                float2 world = input.positionWS.xz;
                float2 uv = world / _TileSize;
                // 크기와 방향이 다른 두 번째 겹을 섞어 타일이 반복되는 티를 줄인다.
                float2 uv2 = float2(uv.x * 0.8 - uv.y * 0.6, uv.x * 0.6 + uv.y * 0.8) * 0.27;

                float3 fine = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).rgb;
                float3 broad = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv2).rgb;
                float3 albedo = lerp(fine, broad, 0.35) * _Tint.rgb;

                // 깎은 방향에 따른 밝고 어두운 줄무늬. 경계는 살짝 흐리게 한다.
                float wave = sin(world.y / _StripeWidth * PI);
                float stripe = clamp(wave * 8, -1, 1);
                albedo *= 1 + stripe * _StripeStrength;

                // 밟혀서 생기는 넓은 얼룩
                float patch = Noise(world * 0.23) * 0.6 + Noise(world * 0.9) * 0.4;
                albedo *= lerp(0.84, 1.14, patch);

                float3 normal = normalize(input.normalWS);
                if (normal.y > 0.5)
                {
                    float3 bump = UnpackNormalScale(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, uv), _NormalStrength);
                    normal = normalize(float3(bump.x, bump.z, bump.y));
                }

                float4 shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                Light main = GetMainLight(shadowCoord);
                float3 light = SampleSH(normal) + main.color * (main.shadowAttenuation * saturate(dot(normal, main.direction)));

                #if defined(_ADDITIONAL_LIGHTS)
                    InputData inputData = (InputData)0;
                    inputData.positionWS = input.positionWS;
                    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                    #if USE_CLUSTER_LIGHT_LOOP
                    UNITY_LOOP for (uint i = 0; i < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); i++)
                    {
                        Light fill = GetAdditionalLight(i, input.positionWS);
                        light += fill.color * (fill.distanceAttenuation * saturate(dot(normal, fill.direction)));
                    }
                    #endif
                    uint count = GetAdditionalLightsCount();
                    LIGHT_LOOP_BEGIN(count)
                        Light extra = GetAdditionalLight(lightIndex, input.positionWS);
                        light += extra.color * (extra.distanceAttenuation * saturate(dot(normal, extra.direction)));
                    LIGHT_LOOP_END
                #endif

                float3 color = MixFog(albedo * light, input.fog);
                return half4(color, 1);
            }
            ENDHLSL
        }
    }
}
