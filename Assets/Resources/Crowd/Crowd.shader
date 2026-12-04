// 관중석. 정점 색만 쓰고, 흔들림·일어서기·팔 들기·깃발·카메라 플래시를 정점 단계에서 처리한다.
Shader "RefereeGame/Crowd"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

            // Stadium이 매 프레임 넣는다. 1 환호, -1 좌절.
            float _CheerRed, _CheerBlue;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 color : COLOR;
                float2 info : TEXCOORD0;     // x 위상, y 종류(0 몸, 1 손끝, 2 깃발, 3 머리, 4 구조물)
                float2 move : TEXCOORD1;     // x 움직임 비율, y 응원 팀(0 홍룡, 1 청해)
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half3 color : TEXCOORD0;
                float fog : TEXCOORD1;
            };

            Varyings Vertex(Attributes input)
            {
                float phase = input.info.x, kind = input.info.y;
                float level = input.move.y < 0.5 ? _CheerRed : _CheerBlue;
                float up = saturate(level), down = saturate(-level);
                float time = _Time.y, angle = phase * 6.2831;
                float3 position = input.positionOS.xyz;

                if (kind < 3.5)
                {
                    float idle = sin(time * 1.7 + angle) * 0.018;
                    // 사람마다 일어서는 높이가 다르다.
                    float jump = up * (0.2 + 0.35 * frac(phase * 7.3) + abs(sin(time * 7 + angle)) * 0.16);
                    position.y += input.move.x * (idle + jump - down * 0.14);
                    position.x += input.move.x * sin(time * 0.9 + angle * 3) * 0.015;
                }
                if (kind > 0.5 && kind < 1.5) position.y += up * 1.05 * step(0.15, frac(phase * 3.7));
                if (kind > 1.5 && kind < 2.5) position.x += sin(time * (3 + up * 4) + angle + position.y * 2) * (0.25 + up * 0.35);

                float3 normal = TransformObjectToWorldNormal(input.normalOS);
                float3 toPitch = TransformObjectToWorldDir(float3(0, 0.75, -0.66));
                float shade = 0.45 + 0.55 * saturate(dot(normalize(normal), toPitch));
                half3 color = SRGBToLinear(input.color.rgb) * shade * (1 - down * 0.35) * (1 + up * 0.25);

                // 드문 카메라 플래시. 1보다 밝아 블룸이 번진다.
                float flash = frac(sin(phase * 913.7 + floor(time * 9) * 77.1) * 43758.5453);
                if (kind > 2.5 && kind < 3.5 && flash > 0.99955) color = half3(5, 5, 5.5);

                Varyings output;
                output.positionCS = TransformObjectToHClip(position);
                output.color = color;
                output.fog = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                return half4(MixFog(input.color, input.fog), 1);
            }
            ENDHLSL
        }
    }
}
