Shader "GameDevBox/PixelWater"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite", 2D) = "white" {}
        [HideInInspector] _CaptureTime ("Capture Time", Float) = -1
        _NoiseTex ("Noise", 2D) = "gray" {}
        _PixelsPerUnit ("Pixels Per Unit", Float) = 32
        _WaterColor ("Shallow Color", Color) = (0.12, 0.44, 0.58, 0.92)
        _DeepColor ("Deep Color", Color) = (0.06, 0.20, 0.34, 0.96)
        _ReflectionStrength ("Reflection Strength", Range(0, 1)) = 0.65
        _DistortionPixels ("Distortion (Pixels)", Range(0, 6)) = 2
        _WaveFreq ("Wave Frequency", Float) = 14
        _WaveSpeed ("Wave Speed", Float) = 0.8
        _NoiseScale ("Noise Scale", Float) = 0.25
        _FoamColor ("Foam Color", Color) = (0.92, 0.97, 1, 1)
        _FoamPixels ("Foam Width (Pixels)", Range(0, 4)) = 1
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            Tags { "LightMode"="Universal2D" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_CameraSortingLayerTexture);
            SAMPLER(sampler_CameraSortingLayerTexture);
            TEXTURE2D(_NoiseTex);
            SAMPLER(sampler_NoiseTex);

            CBUFFER_START(UnityPerMaterial)
                float  _CaptureTime;
                float  _PixelsPerUnit;
                float4 _WaterColor;
                float4 _DeepColor;
                float  _ReflectionStrength;
                float  _DistortionPixels;
                float  _WaveFreq;
                float  _WaveSpeed;
                float  _NoiseScale;
                float4 _FoamColor;
                float  _FoamPixels;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
                float4 color      : COLOR;
            };

            struct Varyings
            {
                float4 positionCS  : SV_POSITION;
                float2 uv          : TEXCOORD0;
                float4 color       : COLOR;
                float3 worldPos    : TEXCOORD1;
                float2 waterBounds : TEXCOORD2; // x = waterlineY, y = waterHeight
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                output.color = input.color;
                output.worldPos = TransformObjectToWorld(input.positionOS.xyz);

                float topY    = TransformObjectToWorld(float3(0,  0.5, 0)).y;
                float bottomY = TransformObjectToWorld(float3(0, -0.5, 0)).y;
                output.waterBounds = float2(topY, max(0.001, topY - bottomY));
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                // 1. Snap world position to the pixel-art grid so stretched water keeps square pixels.
                float2 pixelWorld = (floor(input.worldPos.xy * _PixelsPerUnit) + 0.5) / _PixelsPerUnit;

                float waterlineY  = input.waterBounds.x;
                float waterHeight = input.waterBounds.y;
                float depth = max(0.0, waterlineY - pixelWorld.y);

                // 2. Wobble with sine + scrolled noise, quantized to whole pixels.
                float time = _CaptureTime < 0.0 ? _Time.y : _CaptureTime;
                float wave = sin(pixelWorld.y * _WaveFreq + time * _WaveSpeed * 4.0);
                float2 noiseUV = pixelWorld * _NoiseScale + float2(time * _WaveSpeed * 0.35, time * _WaveSpeed * 0.15);
                half noise = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, noiseUV).r * 2.0 - 1.0;

                float waveAndNoise = (wave + noise) * 0.5;
                float wobblePixels = waveAndNoise * _DistortionPixels;
                float offsetPixels = round(wobblePixels);

                // 3. Mirror across the waterline and sample _CameraSortingLayerTexture.
                float2 reflectedWorld = float2(pixelWorld.x + offsetPixels / _PixelsPerUnit, waterlineY + depth);
                float4 reflClip   = TransformWorldToHClip(float3(reflectedWorld, input.worldPos.z));
                float4 reflScreen = ComputeScreenPos(reflClip);
                float2 reflUV     = reflScreen.xy / reflScreen.w;

                half4 reflection = SAMPLE_TEXTURE2D(_CameraSortingLayerTexture, sampler_CameraSortingLayerTexture, reflUV);

                // 4. Blend reflection into depth-graded water and add a pixel-snapped shoreline foam edge.
                float depth01 = saturate(depth / waterHeight);
                half3 waterRgb = lerp(_WaterColor.rgb, _DeepColor.rgb, depth01);
                float2 inBounds = step(0.0, reflUV) * step(reflUV, 1.0);
                half reflFade = _ReflectionStrength * (1.0 - depth01 * 0.55) * inBounds.x * inBounds.y;
                half3 color    = lerp(waterRgb, reflection.rgb, reflFade);

                float depthPixels = depth * _PixelsPerUnit;
                float foamEdge    = _FoamPixels + step(0.0, waveAndNoise);
                half isFoam       = step(depthPixels, foamEdge);
                color = lerp(color, _FoamColor.rgb, isFoam);

                half alpha = lerp(lerp(_WaterColor.a, _DeepColor.a, depth01), _FoamColor.a, isFoam) * input.color.a;
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }
}
