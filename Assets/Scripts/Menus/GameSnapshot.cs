using UnityEngine;
using UnityEngine.Rendering;

namespace Assets.Scripts.Menus
{
    /// <summary>
    /// Photo floue du jeu, en fond de la pause et de la fin de match. La caméra est rendue une fois en petit puis réduite et
    /// agrandie : pas de post-traitement à régler, et ça marche en perspective comme en orthographique.
    /// </summary>
    public static class GameSnapshot
    {
        private static RenderTexture _texture;

        public static Texture Take(Camera camera)
        {
            if (camera == null) return null;
            int width = 640, height = Mathf.Max(8, Mathf.RoundToInt(640f / Mathf.Max(camera.aspect, 0.1f)));
            if (_texture != null && _texture.height != height)
            {
                _texture.Release();
                Object.Destroy(_texture);
                _texture = null;
            }
            if (_texture == null) _texture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { name = "Photo du jeu", filterMode = FilterMode.Bilinear };

            var request = new RenderPipeline.StandardRequest { destination = _texture };
            if (!RenderPipeline.SupportsRenderRequest(camera, request)) return null;
            RenderPipeline.SubmitRenderRequest(camera, request);

            var half = Temporary(width / 2, height / 2);
            var quarter = Temporary(width / 4, height / 4);
            var eighth = Temporary(width / 8, height / 8);
            var quarterUp = Temporary(width / 4, height / 4);
            Graphics.Blit(_texture, half);
            Graphics.Blit(half, quarter);
            Graphics.Blit(quarter, eighth);
            Graphics.Blit(eighth, quarterUp);
            Graphics.Blit(quarterUp, half);
            Graphics.Blit(half, _texture);
            foreach (var rt in new[] { half, quarter, eighth, quarterUp }) RenderTexture.ReleaseTemporary(rt);
            return _texture;
        }

        private static RenderTexture Temporary(int width, int height)
        {
            var rt = RenderTexture.GetTemporary(Mathf.Max(1, width), Mathf.Max(1, height), 0, RenderTextureFormat.ARGB32);
            rt.filterMode = FilterMode.Bilinear;
            return rt;
        }
    }
}
