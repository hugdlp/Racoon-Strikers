using System.Collections.Generic;
using UnityEngine;

namespace Assets.Scripts.Core
{
    /// <summary>
    /// Recolore une texture dans une couleur donnée en gardant ses nuances (contours plus foncés) et sa transparence.
    /// Sert à décliner par équipe des visuels dessinés dans une seule couleur (cercles au sol, pointillés de visée).
    /// Les textures n'ont pas besoin d'être "Read/Write" : la copie passe par le GPU. Résultats mis en cache.
    /// </summary>
    public static class TextureTint
    {
        private static readonly Dictionary<(Texture source, Color color), Texture2D> Cache = new();

        public static Texture2D Colorize(Texture source, Color color)
        {
            if (source == null) return null;
            var key = (source, color);
            if (Cache.TryGetValue(key, out var cached) && cached != null) return cached;

            int width = source.width, height = source.height;
            var renderTexture = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var previous = RenderTexture.active;
            Graphics.Blit(source, renderTexture);
            RenderTexture.active = renderTexture;
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false, false)
            {
                name = $"{source.name} ({ColorUtility.ToHtmlStringRGB(color)})",
                wrapMode = source.wrapMode,
                filterMode = source.filterMode,
            };
            texture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(renderTexture);

            // Intensité = canal le plus fort, normalisée sur le pixel le plus clair : le plus clair prend exactement la couleur
            var pixels = texture.GetPixels32();
            byte brightest = 1;
            foreach (var p in pixels)
                if (p.a > 0) brightest = (byte)Mathf.Max(brightest, p.r, p.g, p.b);

            for (int i = 0; i < pixels.Length; i++)
            {
                var p = pixels[i];
                float intensity = Mathf.Max(p.r, p.g, p.b) / (float)brightest;
                pixels[i] = new Color32(
                    (byte)Mathf.Clamp(color.r * intensity * 255f, 0f, 255f),
                    (byte)Mathf.Clamp(color.g * intensity * 255f, 0f, 255f),
                    (byte)Mathf.Clamp(color.b * intensity * 255f, 0f, 255f),
                    (byte)(p.a * color.a));
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);

            Cache[key] = texture;
            return texture;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCache() => Cache.Clear();
    }
}
