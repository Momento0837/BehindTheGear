Shader "BehindTheGear/Forest Background Cross Bloom"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        ZWrite Off ZTest Always Cull Off
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
        TEXTURE2D_X(_CameraSortingLayerTexture);
        TEXTURE2D_X(_ForegroundCoverage);
        float _ForegroundOpacity;
        float4 _SourceTexelSize;
        float4 _CrossParameters; // linear threshold, knee, intensity, radius in output pixels

        half3 Extract(float2 uv)
        {
            half3 color = max(0, SAMPLE_TEXTURE2D_X(_CameraSortingLayerTexture, sampler_LinearClamp, uv).rgb);
            float brightness = max(color.r, max(color.g, color.b));
            float knee = max(_CrossParameters.y, .00001);
            float soft = clamp(brightness - _CrossParameters.x + knee, 0, 2 * knee);
            soft = soft * soft / (4 * knee);
            float contribution = max(brightness - _CrossParameters.x, soft) / max(brightness, .00001);
            return color * contribution;
        }

        half4 FragExtract(Varyings input) : SV_Target
        {
            UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
            float2 uv = input.texcoord;
            float2 d = _SourceTexelSize.xy * .5;
            // Threshold BEFORE averaging: small bright pixels survive downsampling.
            half3 color = Extract(uv + d) + Extract(uv - d)
                + Extract(uv + float2(d.x, -d.y)) + Extract(uv + float2(-d.x, d.y));
            return half4(color * .25, 0);
        }

        half3 ReadHighlight(float2 uv)
        {
            // Do not repeat a bright edge pixel into a long screen-border stripe.
            if (any(uv < 0) || any(uv > 1)) return 0;
            return SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv).rgb;
        }

        half4 FragCross(Varyings input) : SV_Target
        {
            UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
            float2 uv = input.texcoord;
            float2 radius = _SourceTexelSize.xy * _CrossParameters.w;
            half3 sum = ReadHighlight(uv);
            float weights = 1;
            // Even spacing keeps the longer rays continuous; slower falloff reveals their tips.
            [unroll] for (int i = 1; i <= 32; ++i)
            {
                float distance = i / 32.0;
                float weight = exp2(-2 * distance) * sqrt(1 - distance);
                float2 d = radius * distance;
                sum += weight * (ReadHighlight(uv + float2(d.x, 0)) + ReadHighlight(uv - float2(d.x, 0))
                    + ReadHighlight(uv + float2(0, d.y)) + ReadHighlight(uv - float2(0, d.y)));
                weights += 4 * weight;
            }
            return half4(sum * (_CrossParameters.z / weights), 0);
        }

        half4 FragComposite(Varyings input) : SV_Target
        {
            UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
            half coverage = saturate(SAMPLE_TEXTURE2D_X(_ForegroundCoverage, sampler_PointClamp, input.texcoord).r);
            half transmission = lerp(1, _ForegroundOpacity, coverage);
            return half4(SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, input.texcoord).rgb * transmission, 0);
        }
        ENDHLSL

        Pass
        {
            Name "BackGround Highlights"
            Blend Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment FragExtract
            ENDHLSL
        }
        Pass
        {
            Name "Cross Rays"
            Blend Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment FragCross
            ENDHLSL
        }
        Pass
        {
            Name "Add Cross Light"
            Blend One One
            ColorMask RGB
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment FragComposite
            ENDHLSL
        }
    }
    Fallback Off
}
