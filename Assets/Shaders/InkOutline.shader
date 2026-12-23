// Encrage façon comics (Borderlands), utilisé par Assets/Scripts/Rendering/InkOutlineFeature.cs.
// Passe 2 (« Contours », jouée en premier) : contours exacts, entre un pixel et son voisin de droite (R) et du dessus (G),
//   sur les ruptures de profondeur (silhouettes) et de normales (plis).
// Passe 3 (« Tri ») : ne garde que les contours assez longs. Un relief plus fin qu'un pixel (joint, chant de quelques
//   millimètres) n'apparaît que par miettes : sans ce tri il ferait des pointillés.
// Passe 1 : masque des personnages (silhouettes en blanc) pour épaissir leur trait.
// Passe 0 : trait d'encre plein, à la distance voulue du contour le plus proche, bord lissé sur un pixel.
// Détecter puis épaissir (au lieu de comparer des points écartés de l'épaisseur du trait) : les détails plus fins que
// le trait ne donnent plus de lignes doubles ni de pointillés.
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

            TEXTURE2D_X(_InkEdges);         // contours : R = avec le pixel de droite, G = avec celui du dessus
            float _InkMaxRadius;            // demi-épaisseur maximale du trait, en pixels
            TEXTURE2D_X(_InkMask);
            float _InkHasMask;
            float4 _InkThickness;   // x : premier plan, y : au loin, z : multiplicateur personnages, w : opacité
            float4 _InkDistances;   // x : distance proche, y : distance lointaine, z : effacement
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

            float MaskAt(int2 p)
            {
                return LOAD_TEXTURE2D_X(_InkMask, p).r;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                int2 size = int2(_InkTexel.zw);
                int2 pix = clamp(int2(input.texcoord * _InkTexel.zw), 0, size - 1);
                half4 scene = LOAD_TEXTURE2D_X(_BlitTexture, pix);

                // Contour le plus proche du pixel (segment entre deux pixels voisins), dans la portée du trait
                int n = clamp((int)ceil(_InkMaxRadius), 1, 7);
                float best = 1e3;
                float strength = 0.0;
                int2 pA = pix;
                int2 pB = pix;
                [loop] for (int j = -n; j <= n; j++)
                {
                    [loop] for (int i = -n; i <= n; i++)
                    {
                        int2 q = pix + int2(i, j);
                        if (any(q < 0) || any(q >= size)) continue;
                        float2 e = LOAD_TEXTURE2D_X(_InkEdges, q).rg;
                        float dR = length(float2(i + 0.5, max(abs(j) - 0.5, 0.0)));
                        float dU = length(float2(max(abs(i) - 0.5, 0.0), j + 0.5));
                        if (e.r > 0.05 && dR < best) { best = dR; strength = e.r; pA = q; pB = q + int2(1, 0); }
                        if (e.g > 0.05 && dU < best) { best = dU; strength = e.g; pA = q; pB = q + int2(0, 1); }
                    }
                }
                if (strength <= 0.0) return scene;

                // Le trait appartient à la surface la plus proche des deux : distance, position, teinte
                float rawA = LoadSceneDepth(pA);
                float rawB = LoadSceneDepth(pB);
                float dA = EyeDepth(rawA);
                float dB = EyeDepth(rawB);
                int2 pNear = dA <= dB ? pA : pB;
                float dNear = min(dA, dB);
                float3 posWS = ComputeWorldSpacePosition((pNear + 0.5) * _InkTexel.xy, dA <= dB ? rawA : rawB, UNITY_MATRIX_I_VP);

                // Épaisseur : plus épais de près, en pixels d'une image 1080p
                float t = saturate((dNear - _InkDistances.x) / (_InkDistances.y - _InkDistances.x));
                float px = lerp(_InkThickness.x, _InkThickness.y, t) * (_InkTexel.w / 1080.0);
                // Trait vivant : l'épaisseur varie doucement le long du trait, l'encre reste pleine
                px *= 1.0 + _InkStyle.x * (Noise(posWS * _InkStyle.y) * 2.0 - 1.0) * 0.6;
                if (_InkHasMask > 0.5)
                    px *= lerp(1.0, _InkThickness.z, max(MaskAt(pA), MaskAt(pB)));

                // Demi-épaisseur en pixels, bord lissé sur un pixel ; un trait trop fin pâlit au lieu de clignoter
                float radius = px * 0.5;
                float edge = saturate(radius - best + 0.5) * saturate(px) * strength;
                edge *= 1.0 - smoothstep(_InkDistances.z * 0.7, _InkDistances.z, dNear);
                edge *= _InkThickness.w;

                // L'encre prend un peu la teinte de l'objet de premier plan
                half3 surface = LOAD_TEXTURE2D_X(_BlitTexture, pNear).rgb;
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

        Pass
        {
            Name "Contours"
            ZWrite Off ZTest Always Cull Off Blend Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment EdgeFrag
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareNormalsTexture.hlsl"

            float4 _InkThresholds;  // x : seuil de profondeur, y : durcissement de biais, z : seuil de normales
            float4 _InkTexel;       // 1/largeur, 1/hauteur, largeur, hauteur

            // Valeur affine à l'écran sur un plan : 1 / profondeur en perspective, profondeur en orthographique
            float PlaneDepth(int2 p)
            {
                float raw = LoadSceneDepth(clamp(p, 0, int2(_InkTexel.zw) - 1));
                if (unity_OrthoParams.w == 0.0)
                    return 1.0 / LinearEyeDepth(raw, _ZBufferParams);
                #if UNITY_REVERSED_Z
                    raw = 1.0 - raw;
                #endif
                return lerp(_ProjectionParams.y, _ProjectionParams.z, raw);
            }

            // Contour entre p et p + d. La profondeur est comparée à celle que donnerait le prolongement de chaque
            // surface : un plan vu de biais (sol, mur fuyant) ne fait donc pas de trait
            float Edge(int2 p, int2 d, float a, float3 nA)
            {
                int2 q = p + d;
                if (any(q >= int2(_InkTexel.zw))) return 0.0;
                float b = PlaneDepth(q);
                float fromA = abs(b - (2.0 * a - PlaneDepth(p - d)));
                float fromB = abs(a - (2.0 * b - PlaneDepth(q + d)));
                float jump = min(min(fromA, fromB), abs(a - b)) / max(min(a, b), 1e-5);

                float3 nB = LoadSceneNormals(q);
                float3 viewDir = normalize(UNITY_MATRIX_V[2].xyz);
                float facing = saturate(max(dot(nA, viewDir), dot(nB, viewDir)));
                float thrD = _InkThresholds.x * 0.5 * (1.0 + _InkThresholds.y * 0.25 * (1.0 - facing));

                float thrN = _InkThresholds.z * 0.5;
                return max(smoothstep(thrD * 0.85, thrD * 1.15, jump),
                           smoothstep(thrN * 0.85, thrN * 1.15, length(nA - nB)));
            }

            float2 EdgeFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                int2 pix = clamp(int2(input.texcoord * _InkTexel.zw), 0, int2(_InkTexel.zw) - 1);
                float a = PlaneDepth(pix);
                float3 nA = LoadSceneNormals(pix);
                return float2(Edge(pix, int2(1, 0), a, nA), Edge(pix, int2(0, 1), a, nA));
            }
            ENDHLSL
        }

        Pass
        {
            Name "Tri"
            ZWrite Off ZTest Always Cull Off Blend Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment SortFrag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            TEXTURE2D_X(_InkEdges);
            float _InkMinLength;    // longueur minimale d'un trait, en pixels
            float4 _InkTexel;       // 1/largeur, 1/hauteur, largeur, hauteur

            float2 EdgesAt(int2 p)
            {
                bool inside = all(p >= 0) && all(p < int2(_InkTexel.zw));
                float2 e = LOAD_TEXTURE2D_X(_InkEdges, clamp(p, 0, int2(_InkTexel.zw) - 1)).rg;
                return inside ? e : float2(0.0, 0.0);
            }

            // Y a-t-il un contour qui part du coin c (coin bas gauche du pixel c) dans la direction d ?
            bool Leaves(int2 c, int2 d)
            {
                int2 p = d.y != 0 ? int2(c.x - 1, d.y > 0 ? c.y : c.y - 1) : int2(d.x > 0 ? c.x : c.x - 1, c.y - 1);
                float2 e = EdgesAt(p);
                return (d.y != 0 ? e.r : e.g) > 0.3;
            }

            // Suit le contour depuis le coin c : nombre de pixels parcourus avant qu'il s'arrête ou revienne à son départ
            int Follow(int2 c, int2 d, int2 start, int steps, out bool loops)
            {
                loops = false;
                int n = 0;
                [loop] for (; n < steps; n++)
                {
                    if (all(c == start)) { loops = true; break; }
                    int2 right = int2(d.y, -d.x);
                    if (Leaves(c, right)) d = right;
                    else if (!Leaves(c, d))
                    {
                        if (!Leaves(c, -right)) break;
                        d = -right;
                    }
                    c += d;
                }
                return n;
            }

            float Keep(int2 a, int2 b)
            {
                int wanted = clamp((int)_InkMinLength, 1, 32);
                bool loops;
                int n = 1 + Follow(b, b - a, a, wanted, loops);
                if (!loops && n < wanted) n += Follow(a, a - b, b, wanted, loops);
                return n >= wanted ? 1.0 : 0.0;
            }

            float2 SortFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                int2 p = clamp(int2(input.texcoord * _InkTexel.zw), 0, int2(_InkTexel.zw) - 1);
                float2 e = EdgesAt(p);
                if (_InkMinLength <= 1.0) return e;
                if (e.r > 0.05) e.r *= Keep(p + int2(1, 0), p + int2(1, 1));
                if (e.g > 0.05) e.g *= Keep(p + int2(0, 1), p + int2(1, 1));
                return e;
            }
            ENDHLSL
        }
    }
    Fallback Off
}
