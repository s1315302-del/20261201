Shader "Lake/Water"
{
    Properties
    {
        [HideInInspector] _LakeReflection ("Lake reflection", 2D) = "black" {}
        [HideInInspector] _LakeReflectionReady ("Reflection ready", Float) = 0
        [HideInInspector] _Night ("Night", Float) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_LakeReflection);
            SAMPLER(sampler_LakeReflection);
            float4x4 _LakeReflectionVP;
            float _LakeReflectionReady;
            float _Night;

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 world : TEXCOORD0; };

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.world = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.world);
                return output;
            }

            float2 waveSlope(float2 p, float2 direction, float frequency, float rate, float amplitude, float time)
            {
                float phase = dot(p, direction) * frequency + time * rate;
                float fade = 1 - smoothstep(.42, 1.9, fwidth(phase));
                return direction * (cos(phase) + .17 * cos(phase * 2 + .85)) * amplitude * fade;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float2 p = input.world.xz;
                float t = _Time.y;
                float2 drift = float2(sin(p.y * .31 + t * .28), sin(p.x * .24 - t * .21));
                float2 waves = p + drift * .41;
                float2 slope =
                    waveSlope(waves, float2(.34,.94), 1.7, -1.5, .016, t) +
                    waveSlope(waves, float2(-.67,.74), 2.85, -2.2, .013, t) +
                    waveSlope(waves, float2(.91,.41), 4.6, -2.7, .012, t) +
                    waveSlope(waves, float2(-.24,.97), 7.9, -3.3, .011, t) +
                    waveSlope(waves, float2(.69,-.72), 12.4, -4.2, .007, t) +
                    waveSlope(waves, float2(.95,.31), 18.3, -5.2, .005, t);
                float3 normal = normalize(float3(-slope.x, 1, -slope.y));
                float3 toEye = _WorldSpaceCameraPos - input.world;
                float distanceToEye = length(toEye);
                float3 view = toEye / max(distanceToEye, .001);
                float facing = saturate(dot(view, normal));
                float fresnel = .025 + .975 * Pow4(1 - facing);

                float shoreDistance = min(length(p - float2(25,41)) - 11.5,
                    length(p - float2(-72,34)) - 9.5);
                float shore = (1 - smoothstep(0, 11, shoreDistance)) * .73;
                float variation = sin(p.x * .07 + p.y * .09) * sin(p.y * .16 - p.x * .12);
                float3 deepWater = float3(.025,.14,.165) + variation * float3(.005,.014,.014);
                float3 water = lerp(deepWater, float3(.086,.29,.237), shore);
                water = lerp(water, water * float3(.23,.35,.58), _Night);
                water *= 1 + slope.x * 1.7 + slope.y * 2.9;

                float3 sky = lerp(float3(.31,.55,.59), float3(.22,.43,.58), facing);
                sky = lerp(sky, float3(.059,.093,.16), _Night);
                float4 reflected = mul(_LakeReflectionVP, float4(input.world, 1));
                float2 uv = reflected.xy / max(reflected.w, .001) * .5 + .5;
                #if UNITY_UV_STARTS_AT_TOP
                    uv.y = 1 - uv.y;
                #endif
                float2 reflectionOffset = float2(slope.x, slope.y) * (.7 - .38 * facing);
                float2 edge = smoothstep(0, .045, min(uv, 1 - uv));
                float3 scenery = SAMPLE_TEXTURE2D(_LakeReflection, sampler_LakeReflection,
                    saturate(uv + reflectionOffset)).rgb;
                float3 reflection = lerp(sky, scenery, edge.x * edge.y * _LakeReflectionReady);

                float3 sun = normalize(float3(-.55,.64,.53));
                float3 halfDirection = normalize(view + sun);
                float glint = pow(saturate(dot(normal, halfDirection)), 150);
                float sheen = pow(saturate(dot(normal, halfDirection)), 24) * .12;
                water = lerp(water, reflection, fresnel * .92);
                water += (glint * .8 + sheen) * lerp(float3(1,.91,.73), float3(.15,.24,.42), _Night);
                float3 haze = lerp(float3(.30,.50,.53), float3(.038,.065,.105), _Night);
                water = lerp(water, haze, smoothstep(87, 245, distanceToEye) * .45);
                return half4(water, 1);
            }
            ENDHLSL
        }
    }
}
