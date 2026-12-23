using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Assets.Scripts.Rendering
{
    /// <summary>
    /// Encrage façon comics (Borderlands) : passe plein écran qui trace un trait d'encre là où la profondeur
    /// (silhouettes) ou les normales (plis, arêtes) changent brusquement. Le trait est plus épais de près,
    /// irrégulier (variations fixées dans le monde, elles ne glissent pas quand la caméra bouge), teinté par la
    /// couleur de la surface, et plus épais autour des personnages (masque des calques <see cref="characterLayers"/>).
    /// Réglages dans le Volume <see cref="InkOutline"/>. Posée sur les renderers URP (PC et Mobile) par
    /// <c>InkOutlineSetup</c> (menu Raccoon Strikers).
    /// </summary>
    [DisallowMultipleRendererFeature("Encrage (contour comics)")]
    public class InkOutlineFeature : ScriptableRendererFeature
    {
        public const string ShaderName = "Hidden/RaccoonStrikers/InkOutline";

        [Tooltip("Shader de l'encrage (Hidden/RaccoonStrikers/InkOutline)")]
        public Shader shader;
        [Tooltip("Calques dessinés plus épais (ratons, palet)")]
        public LayerMask characterLayers = (1 << 7) | (1 << 8);
        [Tooltip("Avant le post-traitement : le tonemapping, le bloom et le noir et blanc du tir ultra s'appliquent aussi à l'encre")]
        public RenderPassEvent passEvent = RenderPassEvent.BeforeRenderingPostProcessing;

        private Material _material;
        private InkOutlinePass _pass;

        public override void Create()
        {
            if (shader == null) shader = Shader.Find(ShaderName);
            if (shader == null)
            {
                Debug.LogWarning($"Encrage : shader {ShaderName} introuvable");
                return;
            }
            _material = CoreUtils.CreateEngineMaterial(shader);
            _pass = new InkOutlinePass(_material);
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (_pass == null || _material == null) return;
            var cameraType = renderingData.cameraData.cameraType;
            if (cameraType == CameraType.Preview || cameraType == CameraType.Reflection) return;

            var settings = VolumeManager.instance.stack?.GetComponent<InkOutline>();
            if (settings == null || !settings.IsActive()) return;

            _pass.renderPassEvent = passEvent;
            _pass.Setup(settings, characterLayers);
            _pass.ConfigureInput(ScriptableRenderPassInput.Depth | ScriptableRenderPassInput.Normal);
            _pass.requiresIntermediateTexture = true;
            renderer.EnqueuePass(_pass);
        }

        protected override void Dispose(bool disposing)
        {
            CoreUtils.Destroy(_material);
            _material = null;
            _pass = null;
        }

        private class InkOutlinePass : ScriptableRenderPass
        {
            private const int CompositePass = 0;
            private const int MaskPass = 1;

            private static readonly int BlitTextureId = Shader.PropertyToID("_BlitTexture");
            private static readonly int BlitScaleBiasId = Shader.PropertyToID("_BlitScaleBias");
            private static readonly int MaskId = Shader.PropertyToID("_InkMask");
            private static readonly int HasMaskId = Shader.PropertyToID("_InkHasMask");
            private static readonly int ThicknessId = Shader.PropertyToID("_InkThickness");
            private static readonly int DistancesId = Shader.PropertyToID("_InkDistances");
            private static readonly int ThresholdsId = Shader.PropertyToID("_InkThresholds");
            private static readonly int StyleId = Shader.PropertyToID("_InkStyle");
            private static readonly int ColorId = Shader.PropertyToID("_InkColor");
            private static readonly int TexelId = Shader.PropertyToID("_InkTexel");

            private static readonly List<ShaderTagId> ShaderTags = new List<ShaderTagId>
            {
                new ShaderTagId("UniversalForward"),
                new ShaderTagId("UniversalForwardOnly"),
                new ShaderTagId("SRPDefaultUnlit"),
            };

            private readonly Material _material;
            private readonly MaterialPropertyBlock _properties = new MaterialPropertyBlock();
            private LayerMask _characterLayers;

            public InkOutlinePass(Material material)
            {
                _material = material;
                profilingSampler = new ProfilingSampler("Encrage");
            }

            public void Setup(InkOutline s, LayerMask characterLayers)
            {
                _characterLayers = characterLayers;
                _material.SetVector(ThicknessId, new Vector4(s.thickness.value, s.farThickness.value, s.characterThickness.value, s.intensity.value));
                _material.SetVector(DistancesId, new Vector4(s.nearDistance.value, Mathf.Max(s.farDistance.value, s.nearDistance.value + 0.01f), s.fadeDistance.value, 0f));
                _material.SetVector(ThresholdsId, new Vector4(s.depthThreshold.value, s.grazingBoost.value, s.normalThreshold.value, 0f));
                _material.SetVector(StyleId, new Vector4(s.irregularity.value, s.irregularityScale.value, s.surfaceTint.value, 0f));
                _material.SetColor(ColorId, s.inkColor.value);
            }

            private class MaskData
            {
                internal RendererListHandle renderers;
            }

            private class CompositeData
            {
                internal Material material;
                internal MaterialPropertyBlock properties;
                internal TextureHandle source;
                internal TextureHandle mask;
                internal Vector4 texel;
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                var resources = frameData.Get<UniversalResourceData>();
                if (resources.isActiveTargetBackBuffer || !resources.cameraColor.IsValid()) return;
                var cameraData = frameData.Get<UniversalCameraData>();

                var colorDesc = renderGraph.GetTextureDesc(resources.cameraColor);

                // Masque des personnages : leurs silhouettes en blanc, pour épaissir leur trait
                var mask = TextureHandle.nullHandle;
                if (_characterLayers.value != 0)
                {
                    var renderingData = frameData.Get<UniversalRenderingData>();
                    var lightData = frameData.Get<UniversalLightData>();

                    var maskDesc = colorDesc;
                    maskDesc.name = "_InkMask";
                    maskDesc.format = GraphicsFormat.R8_UNorm;
                    maskDesc.msaaSamples = MSAASamples.None;
                    maskDesc.clearBuffer = true;
                    maskDesc.clearColor = Color.clear;
                    mask = renderGraph.CreateTexture(maskDesc);

                    var drawing = RenderingUtils.CreateDrawingSettings(ShaderTags, renderingData, cameraData, lightData, SortingCriteria.CommonOpaque);
                    drawing.overrideMaterial = _material;
                    drawing.overrideMaterialPassIndex = MaskPass;
                    var filtering = new FilteringSettings(RenderQueueRange.opaque, _characterLayers.value);
                    var renderers = renderGraph.CreateRendererList(new RendererListParams(renderingData.cullResults, drawing, filtering));

                    using (var builder = renderGraph.AddRasterRenderPass<MaskData>("Encrage : masque des personnages", out var data, profilingSampler))
                    {
                        data.renderers = renderers;
                        builder.UseRendererList(renderers);
                        builder.SetRenderAttachment(mask, 0, AccessFlags.Write);
                        builder.SetRenderFunc(static (MaskData d, RasterGraphContext context) => context.cmd.DrawRendererList(d.renderers));
                    }
                }

                var destDesc = colorDesc;
                destDesc.name = "_CameraColorEncrage";
                destDesc.clearBuffer = false;
                var destination = renderGraph.CreateTexture(destDesc);

                using (var builder = renderGraph.AddRasterRenderPass<CompositeData>("Encrage", out var data, profilingSampler))
                {
                    data.material = _material;
                    data.properties = _properties;
                    data.source = resources.cameraColor;
                    data.mask = mask;
                    data.texel = new Vector4(1f / colorDesc.width, 1f / colorDesc.height, colorDesc.width, colorDesc.height);

                    builder.UseTexture(data.source, AccessFlags.Read);
                    if (mask.IsValid()) builder.UseTexture(mask, AccessFlags.Read);
                    if (resources.cameraDepthTexture.IsValid()) builder.UseTexture(resources.cameraDepthTexture, AccessFlags.Read);
                    if (resources.cameraNormalsTexture.IsValid()) builder.UseTexture(resources.cameraNormalsTexture, AccessFlags.Read);
                    builder.SetRenderAttachment(destination, 0, AccessFlags.Write);

                    builder.SetRenderFunc(static (CompositeData d, RasterGraphContext context) =>
                    {
                        d.properties.Clear();
                        d.properties.SetTexture(BlitTextureId, d.source);
                        d.properties.SetVector(BlitScaleBiasId, new Vector4(1f, 1f, 0f, 0f));
                        d.properties.SetVector(TexelId, d.texel);
                        if (d.mask.IsValid())
                        {
                            d.properties.SetTexture(MaskId, d.mask);
                            d.properties.SetFloat(HasMaskId, 1f);
                        }
                        else
                        {
                            d.properties.SetTexture(MaskId, Texture2D.blackTexture);
                            d.properties.SetFloat(HasMaskId, 0f);
                        }
                        context.cmd.DrawProcedural(Matrix4x4.identity, d.material, CompositePass, MeshTopology.Triangles, 3, 1, d.properties);
                    });
                }

                // La suite du rendu (post-traitement) lit l'image encrée
                resources.cameraColor = destination;
            }
        }
    }
}
