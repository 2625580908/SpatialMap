Shader "GeoSandbox/Photorealistic Clipped Tiles"
{
    Properties
    {
        _baseColorTexture ("Cesium Base Color", 2D) = "white" {}
        _baseColorTexture_ST ("Texture Scale Offset", Vector) = (1,1,0,0)
        _baseColorFactor ("Cesium Base Color Factor", Color) = (1,1,1,1)
        _baseColorTextureCoordinateIndex ("Texture Coordinate Index", Float) = 0
        _baseColorTextureRotation ("Texture Rotation Sin Cos", Vector) = (0,1,0,0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        Pass
        {
            Name "Photogrammetry"
            Tags { "LightMode"="UniversalForward" }
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_baseColorTexture); SAMPLER(sampler_baseColorTexture);
            CBUFFER_START(UnityPerMaterial)
                float4 _baseColorFactor;
                float4 _baseColorTexture_ST;
                float _baseColorTextureCoordinateIndex;
                float2 _baseColorTextureRotation;
            CBUFFER_END
            float4x4 _GeoSandboxWorldToLocal;
            float _GeoSandboxHalfWidth;
            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv0 : TEXCOORD0;
                float2 uv1 : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float2 uv : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                float2 uv = _baseColorTextureCoordinateIndex == 1 ? input.uv1 : input.uv0;
                float s = _baseColorTextureRotation.x, c = _baseColorTextureRotation.y;
                uv *= _baseColorTexture_ST.xy;
                output.uv = float2(c * uv.x - s * uv.y, s * uv.x + c * uv.y) + _baseColorTexture_ST.zw;
                return output;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float3 local = mul(_GeoSandboxWorldToLocal, float4(input.positionWS, 1)).xyz;
                clip(_GeoSandboxHalfWidth - max(abs(local.x), abs(local.z)));
                return SAMPLE_TEXTURE2D(_baseColorTexture, sampler_baseColorTexture, input.uv) * _baseColorFactor;
            }
            ENDHLSL
        }
    }
}
