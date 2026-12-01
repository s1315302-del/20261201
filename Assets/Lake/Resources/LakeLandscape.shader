Shader "Lake/Landscape"
{
    Properties { _BaseColor ("Surface", Color) = (1,1,1,1) }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 world : TEXCOORD0;
                half3 normal : TEXCOORD1;
                half fog : TEXCOORD2;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.world = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.world);
                output.normal = TransformObjectToWorldNormal(input.normalOS);
                output.fog = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            float noise(float3 p)
            {
                float3 cell = floor(p);
                float3 u = frac(p);
                u = u * u * (3.0 - 2.0 * u);
                float4 phase = dot(cell, float3(17.23,79.41,31.73)) + float4(0,17.23,79.41,96.64);
                float4 low = frac(sin(phase) * 17468.37);
                float4 high = frac(sin(phase + 31.73) * 17468.37);
                float4 v = lerp(low, high, u.z);
                return lerp(lerp(v.x,v.y,u.x), lerp(v.z,v.w,u.x), u.y);
            }

            half4 frag(Varyings input) : SV_Target
            {
                half3 n = normalize(input.normal);
                Light sun = GetMainLight();
                float broad = noise(input.world * .22);
                float fine = noise(input.world * 1.15) - .5;
                float rock = saturate((.57 - n.y) * 1.2 + (.4 - broad) * .65);
                float bank = 1 - smoothstep(.22, 2.5, input.world.y);
                float3 albedo = lerp(_BaseColor.rgb, _BaseColor.rgb * float3(1.23,1.12,.82), broad);
                albedo = lerp(albedo, float3(.20,.18,.13), rock * .75);
                albedo = lerp(albedo, float3(.28,.24,.17), bank * .49);
                albedo *= .83 + broad * .27 + fine * .21;
                half3 light = SampleSH(n) + sun.color * (.12 + .62 * saturate(dot(n, sun.direction)));
                return half4(MixFog(albedo * light, input.fog), 1);
            }
            ENDHLSL
        }
    }
}
