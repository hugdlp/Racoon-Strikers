// Encrage façon comics (Borderlands), utilisé par Assets/Scripts/Rendering/InkOutlineFeature.cs.
// Passe 0 : plein écran, trait d'encre sur les ruptures de profondeur (silhouettes) et de normales (plis).
// Passe 1 : masque des personnages (silhouettes en blanc) pour épaissir leur trait.
Shader "Hidden/RaccoonStrikers/InkOutline"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "Encrage"
            ZWrite Off ZTest Always Cull Off Blend Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareNormalsTexture.hlsl"

            TEXTURE2D_X(_InkMask);
            float _InkHasMask;
            float4 _InkThickness;   // x : premier plan, y : au loin, z : multiplicateur personnages, w : opacité
            float4 _InkDistances;   // x : distance proche, y : distance lointaine, z : effacement
            float4 _InkThresholds;  // x : seuil de profondeur, y : durcissement de biais, z : seuil de normales
            float4 _InkStyle;       // x : irrégularité, y : échelle des variations, z : teinte de la surface
            float4 _InkColor;
            float4 _InkTexel;       // 1/largeur, 1/hauteur, largeur, hauteur

            // Profondeur en mètres devant la caméra (perspective ou orthographique)
            float EyeDepth(float raw)
            {
                if (unity_OrthoParams.w == 0.0)
                    return LinearEyeDepth(raw, _ZBufferParams);
                #if UNITY_REVERSED_Z
                    raw = 1.0 - raw;
                #endif
                return lerp(_ProjectionParams.y, _ProjectionParams.z, raw);
            }

            float Hash(float3 p)
            {
                p = frac(p * 0.3183099 + 0.1);
                p *= 17.0;
                return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
            }

            // Bruit de valeur 3D, lu à la position monde : les variations du trait restent collées au décor
            float Noise(float3 x)
            {
                float3 i = floor(x);
                float3 f = frac(x);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(
                    lerp(lerp(Hash(i + float3(0, 0, 0)), Hash(i + float3(1, 0, 0)), f.x),
                         lerp(Hash(i + float3(0, 1, 0)), Hash(i + float3(1, 1, 0)), f.x), f.y),
                    lerp(lerp(Hash(i + float3(0, 0, 1)), Hash(i + float3(1, 0, 1)), f.x),
                         lerp(Hash(i + float3(0, 1, 1)), Hash(i + float3(1, 1, 1)), f.x), f.y), f.z);
            }

            float MaskAt(float2 uv)
            {
                return SAMPLE_TEXTURE2D_X(_InkMask, sampler_PointClamp, uv).r;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                half4 scene = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_PointClamp, uv);

                float rawC = SampleSceneDepth(uv);
                float dCenter = EyeDepth(rawC);
                float3 posWS = ComputeWorldSpacePosition(uv, rawC, UNITY_MATRIX_I_VP);

                // Épaisseur : plus épais de près, en pixels d'une image 1080p
                float t = saturate((dCenter - _InkDistances.x) / (_InkDistances.y - _InkDistances.x));
                float px = lerp(_InkThickness.x, _InkThickness.y, t) * (_InkTexel.w / 1080.0);

                // Trait irrégulier
                float n1 = Noise(posWS * _InkStyle.y);
                float n2 = Noise(posWS * (_InkStyle.y * 2.7) + 13.1);
                px *= 1.0 + _InkStyle.x * (n1 * 2.0 - 1.0) * 0.6;

                // Plus épais autour des personnages (le masque est cherché à la portée du trait épaissi)
                if (_InkHasMask > 0.5)
                {
                    float2 oc = (px * _InkThickness.z * 0.5) * _InkTexel.xy;
                    float m = MaskAt(uv);
                    m = max(m, MaskAt(uv + float2(oc.x, oc.y)));
                    m = max(m, MaskAt(uv + float2(-oc.x, -oc.y)));
                    m = max(m, MaskAt(uv + float2(oc.x, -oc.y)));
                    m = max(m, MaskAt(uv + float2(-oc.x, oc.y)));
                    m = max(m, MaskAt(uv + float2(oc.x * 1.41, 0)));
                    m = max(m, MaskAt(uv + float2(-oc.x * 1.41, 0)));
                    m = max(m, MaskAt(uv + float2(0, oc.y * 1.41)));
                    m = max(m, MaskAt(uv + float2(0, -oc.y * 1.41)));
                    px = lerp(px, px * _InkThickness.z, m);
                }

                // Croix de Roberts à la demi-épaisseur du trait
                float r = max(px * 0.5, 0.5);
                float2 o = r * _InkTexel.xy;
                float2 uvA = uv + float2(-o.x, -o.y);
                float2 uvB = uv + float2(o.x, o.y);
                float2 uvC = uv + float2(o.x, -o.y);
                float2 uvD = uv + float2(-o.x, o.y);

                float dA = EyeDepth(SampleSceneDepth(uvA));
                float dB = EyeDepth(SampleSceneDepth(uvB));
                float dC = EyeDepth(SampleSceneDepth(uvC));
                float dD = EyeDepth(SampleSceneDepth(uvD));
                float3 nA = SampleSceneNormals(uvA);
                float3 nB = SampleSceneNormals(uvB);
                float3 nC = SampleSceneNormals(uvC);
                float3 nD = SampleSceneNormals(uvD);
                float3 nCenter = SampleSceneNormals(uv);

                float dMin = min(min(min(dA, dB), min(dC, dD)), dCenter);
                float depthDiff = (abs(dA - dB) + abs(dC - dD)) / max(dMin, 1e-3);

                // Les surfaces vues de biais changent vite de profondeur sans être des bords : seuil durci
                float3 viewDir = normalize(GetWorldSpaceViewDir(posWS));
                float ndv = saturate(dot(nCenter, viewDir));
                float thrD = _InkThresholds.x * (1.0 + _InkThresholds.y * (1.0 - ndv)) * max(1.0, r * 0.5);
                float edgeDepth = smoothstep(thrD * 0.7, thrD * 1.5, depthDiff);

                float normalDiff = length(nA - nB) + length(nC - nD);
                float thrN = _InkThresholds.z;
                float edgeNormal = smoothstep(thrN * 0.6, thrN * 1.4, normalDiff);

                float edge = max(edgeDepth, edgeNormal);
                edge *= 1.0 - smoothstep(_InkDistances.z * 0.7, _InkDistances.z, dMin);
                edge *= 1.0 - _InkStyle.x * 0.45 * smoothstep(0.55, 0.85, n2); // encre qui accroche moins par endroits
                edge *= _InkThickness.w;

                // L'encre prend la teinte de l'objet de premier plan (le tap le plus proche)
                float2 uvNear = uv;
                float dNear = dCenter;
                if (dA < dNear) { dNear = dA; uvNear = uvA; }
                if (dB < dNear) { dNear = dB; uvNear = uvB; }
                if (dC < dNear) { dNear = dC; uvNear = uvC; }
                if (dD < dNear) { dNear = dD; uvNear = uvD; }
                half3 surface = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_PointClamp, uvNear).rgb;
                half3 ink = lerp(_InkColor.rgb, surface * 0.22, _InkStyle.z);

                return half4(lerp(scene.rgb, ink, edge), scene.a);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Masque"
            ZWrite Off ZTest Always Cull Off Blend Off

            HLSLPROGRAM
            #pragma vertex MaskVert
            #pragma fragment MaskFrag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct MaskAttributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            float4 MaskVert(MaskAttributes input) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(input);
                return TransformObjectToHClip(input.positionOS.xyz);
            }

            half4 MaskFrag() : SV_Target
            {
                return 1;
            }
            ENDHLSL
        }
    }
    Fallback Off
}
