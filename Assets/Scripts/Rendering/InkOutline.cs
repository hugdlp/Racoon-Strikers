using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Assets.Scripts.Rendering
{
    /// <summary>
    /// Réglages de l'encrage (contour façon comics, cf. <see cref="InkOutlineFeature"/>), dans un Volume :
    /// le profil de la scène de jeu (SampleSceneProfile) les surcharge, le panneau F7 les règle en jeu.
    /// Sans Volume, ce sont les valeurs par défaut ci-dessous qui s'appliquent (encrage actif).
    /// </summary>
    [Serializable, VolumeComponentMenu("Raccoon Strikers/Encrage")]
    [SupportedOnRenderPipeline(typeof(UniversalRenderPipelineAsset))]
    public sealed class InkOutline : VolumeComponent, IPostProcessComponent
    {
        [Tooltip("Opacité de l'encrage (0 = coupé)")]
        public ClampedFloatParameter intensity = new ClampedFloatParameter(1f, 0f, 1f);

        [Header("Épaisseur (pixels, en 1080p)")]
        [Tooltip("Épaisseur du trait au premier plan")]
        public ClampedFloatParameter thickness = new ClampedFloatParameter(1.3f, 0.3f, 8f);
        [Tooltip("Épaisseur du trait au loin")]
        public ClampedFloatParameter farThickness = new ClampedFloatParameter(0.65f, 0.3f, 8f);
        [Tooltip("Distance (m) où le trait a son épaisseur de premier plan")]
        public MinFloatParameter nearDistance = new MinFloatParameter(10f, 0f);
        [Tooltip("Distance (m) où le trait a son épaisseur lointaine")]
        public MinFloatParameter farDistance = new MinFloatParameter(40f, 0f);
        [Tooltip("Multiplicateur d'épaisseur autour des ratons et du palet (calques de la Renderer Feature)")]
        public ClampedFloatParameter characterThickness = new ClampedFloatParameter(1.6f, 1f, 4f);

        [Header("Détection")]
        [Tooltip("Écart de profondeur relatif qui fait un trait (silhouettes). Plus bas = plus de traits")]
        public ClampedFloatParameter depthThreshold = new ClampedFloatParameter(0.012f, 0.001f, 0.2f);
        [Tooltip("Durcit le seuil de profondeur sur les surfaces vues de biais (évite les traits parasites au loin)")]
        public ClampedFloatParameter grazingBoost = new ClampedFloatParameter(4f, 0f, 20f);
        [Tooltip("Écart de normales qui fait un trait (plis, arêtes). Plus bas = plus de traits")]
        public ClampedFloatParameter normalThreshold = new ClampedFloatParameter(0.55f, 0.05f, 2f);

        [Tooltip("Longueur minimale d'un trait (pixels, en 1080p) : les contours plus courts sont effacés (miettes, pointillés). 1 = tout garder")]
        public ClampedFloatParameter minLength = new ClampedFloatParameter(16f, 1f, 32f);

        [Header("Style")]
        [Tooltip("Irrégularité du trait (épaisseur qui varie le long du trait, fixée dans le monde)")]
        public ClampedFloatParameter irregularity = new ClampedFloatParameter(0.4f, 0f, 1f);
        [Tooltip("Taille des variations du trait (variations par mètre)")]
        public ClampedFloatParameter irregularityScale = new ClampedFloatParameter(1.5f, 0.1f, 10f);
        [Tooltip("Couleur de l'encre")]
        public ColorParameter inkColor = new ColorParameter(new Color(0.05f, 0.035f, 0.04f), false, false, true);
        [Tooltip("Part de la couleur de la surface dans l'encre (0 = encre pure, 1 = surface assombrie)")]
        public ClampedFloatParameter surfaceTint = new ClampedFloatParameter(0.3f, 0f, 1f);
        [Tooltip("Distance (m) au-delà de laquelle le trait s'efface")]
        public MinFloatParameter fadeDistance = new MinFloatParameter(80f, 1f);

        public bool IsActive() => intensity.value > 0f;
    }
}
