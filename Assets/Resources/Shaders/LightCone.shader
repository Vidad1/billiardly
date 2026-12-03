// A visible beam of light in dusty air under a lamp (RoomLighting.LightCone): a smooth open cone drawn additively from both sides.
// It glows most where the eye looks through the most "air" — the middle of the beam (the surface faces the eye) — and fades to its
// outline, downward from the lamp, at its very top (no seam at the shade), where it meets the table or the floor (soft, from the
// depth texture) and right in front of the camera.
Shader "PocketHex/LightCone"
{
    Properties
    {
        _Color ("Color (alpha — strength)", Color) = (1, 0.86, 0.64, 0.2)
        _EdgePower ("Outline softness", Float) = 1.6
        _FadePower ("Fade downward", Float) = 1.4
        _SoftDepth ("Soft meeting with surfaces, m", Float) = 0.3
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "LightCone"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _EdgePower;
                half _FadePower;
                half _SoftDepth;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0; // y: 0 at the lamp, 1 at the far end
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float along : TEXCOORD2;
                float4 screenPos : TEXCOORD3;
                float fogCoord : TEXCOORD4;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.along = v.uv.y;
                o.screenPos = ComputeScreenPos(p.positionCS);
                o.fogCoord = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 toEye = normalize(GetCameraPositionWS() - i.positionWS);
                half facing = abs(dot(normalize(i.normalWS), toEye));
                half outline = pow(facing, _EdgePower);
                half down = pow(saturate(1.0 - i.along), _FadePower) * smoothstep(0.0, 0.12, i.along);

                float eye = -TransformWorldToView(i.positionWS).z;
                float2 uv = i.screenPos.xy / i.screenPos.w;
                float scene = LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams);
                half soft = saturate((scene - eye) / max(_SoftDepth, 1e-3));
                half nearCam = saturate((eye - 0.25) / 0.6);

                half3 col = _Color.rgb * (_Color.a * outline * down * soft * nearCam);
                col = MixFogColor(col, half3(0, 0, 0), i.fogCoord);
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
}
