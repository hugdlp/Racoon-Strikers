using Assets.Scripts.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace Assets.Scripts.Player
{
    /// <summary>
    /// Affichage de la trajectoire prévue pendant la charge : lissée (rejoint la nouvelle trajectoire au lieu de sauter),
    /// aux couleurs de l'équipe, fine et estompée vers le bout, pointillés qui défilent vers l'avant, fondu à l'apparition.
    /// N'influence pas le calcul : PlayerController lui donne les points, elle ne fait que les dessiner.
    /// </summary>
    [RequireComponent(typeof(LineRenderer))]
    public class AimLineView : MonoBehaviour
    {
        [Tooltip("Rapidité avec laquelle la ligne rejoint la trajectoire prévue : plus haut = plus réactif, plus bas = plus doux")]
        [SerializeField] private float smoothing = 12f;
        [Tooltip("Nombre de points de la ligne (régulièrement espacés)")]
        [SerializeField] private int resolution = 40;
        [SerializeField] private float startWidth = 0.14f;
        [SerializeField] private float endWidth = 0.04f;
        [Range(0, 1)] [SerializeField] private float startAlpha = 0.95f;
        [Range(0, 1)] [SerializeField] private float endAlpha = 0f;
        [Tooltip("Durée du fondu à l'apparition et à la disparition (s)")]
        [SerializeField] private float fadeTime = 0.12f;
        [Tooltip("Hauteur au-dessus du sol (y = 0) : au ras du sol, la ligne se mélange au terrain")]
        [SerializeField] private float heightAboveGround = 0.08f;
        [Tooltip("Longueur d'un motif de la texture de pointillés (unités monde)")]
        [SerializeField] private float dashPatternLength = 2f;
        [Tooltip("Défilement des pointillés vers l'avant (unités monde par seconde)")]
        [SerializeField] private float dashScrollSpeed = 1.5f;
        [SerializeField] private Color color = new(0.9f, 1f, 0.6f);

        private LineRenderer _line;
        private Material _material;
        private Vector3[] _target;
        private Vector3[] _shown;
        private bool _visible;
        private bool _hasShape;
        private float _alpha;
        private float _appliedAlpha = -1f;

        private void Awake()
        {
            _line = GetComponent<LineRenderer>();
            _target = new Vector3[resolution];
            _shown = new Vector3[resolution];
            SetupLook();
            _line.enabled = false;
        }

        private void SetupLook()
        {
            _line.useWorldSpace = true;
            _line.shadowCastingMode = ShadowCastingMode.Off;
            _line.receiveShadows = false;
            _line.alignment = LineAlignment.View;
            _line.textureMode = LineTextureMode.Tile;
            _line.numCapVertices = 4;
            _line.numCornerVertices = 3;
            _line.widthMultiplier = 1f;
            _line.widthCurve = AnimationCurve.Linear(0f, startWidth, 1f, endWidth);

            // Sprites/Default : couleurs de sommets (dégradé, fondu) et texture, toujours présent dans les builds
            var shader = Shader.Find("Sprites/Default");
            var original = _line.sharedMaterial;
            if (shader == null) return;
            _material = new Material(shader) { name = "Ligne de visée" };
            if (original != null && original.mainTexture != null)
            {
                _material.mainTexture = TextureTint.Colorize(original.mainTexture, Color.white);
                _material.mainTextureScale = new Vector2(1f / Mathf.Max(dashPatternLength, 0.01f), 1f);
            }
            _line.material = _material;
        }

        public void SetColor(Color teamColor)
        {
            color = teamColor;
            _appliedAlpha = -1f;
        }

        /// <summary>Nouvelle trajectoire visée (points dans l'ordre, en coordonnées monde)</summary>
        public void Show(Vector3[] path)
        {
            if (path == null || path.Length < 2) return;
            if (_target.Length != resolution)
            {
                _target = new Vector3[resolution];
                _shown = new Vector3[resolution];
                _hasShape = false;
            }
            Resample(path, _target);
            if (!_hasShape)
            {
                // Première apparition : pas de lissage depuis une ancienne trajectoire
                System.Array.Copy(_target, _shown, resolution);
                _hasShape = true;
            }
            _visible = true;
        }

        public void Hide() => _visible = false;

        public void HideImmediate()
        {
            _visible = false;
            _hasShape = false;
            _alpha = 0f;
            if (_line != null) _line.enabled = false;
        }

        private void LateUpdate()
        {
            float dt = Time.unscaledDeltaTime;
            _alpha = Mathf.MoveTowards(_alpha, _visible ? 1f : 0f, dt / Mathf.Max(fadeTime, 0.01f));
            if (_alpha <= 0f)
            {
                if (_line.enabled) _line.enabled = false;
                if (!_visible) _hasShape = false;
                return;
            }

            float k = 1f - Mathf.Exp(-smoothing * dt);
            for (int i = 0; i < resolution; i++) _shown[i] = Vector3.Lerp(_shown[i], _target[i], k);

            _line.positionCount = resolution;
            _line.SetPositions(_shown);
            _line.enabled = true;

            if (!Mathf.Approximately(_appliedAlpha, _alpha)) ApplyGradient();
            if (_material != null) _material.mainTextureOffset = new Vector2(-Time.unscaledTime * dashScrollSpeed / Mathf.Max(dashPatternLength, 0.01f), 0f);
        }

        private void ApplyGradient()
        {
            _appliedAlpha = _alpha;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(color, 0f), new GradientColorKey(color, 1f) },
                new[] { new GradientAlphaKey(startAlpha * _alpha, 0f), new GradientAlphaKey(endAlpha * _alpha, 1f) });
            _line.colorGradient = gradient;
        }

        /// <summary>Points régulièrement espacés le long du chemin (même nombre quelle que soit la longueur visée)</summary>
        private void Resample(Vector3[] path, Vector3[] result)
        {
            float total = 0f;
            for (int i = 1; i < path.Length; i++) total += Vector3.Distance(path[i - 1], path[i]);

            int segment = 1;
            float walked = 0f;
            for (int i = 0; i < result.Length; i++)
            {
                float targetDistance = total * i / (result.Length - 1);
                while (segment < path.Length - 1 && walked + Vector3.Distance(path[segment - 1], path[segment]) < targetDistance)
                {
                    walked += Vector3.Distance(path[segment - 1], path[segment]);
                    segment++;
                }
                float length = Vector3.Distance(path[segment - 1], path[segment]);
                float t = length > 0.0001f ? Mathf.Clamp01((targetDistance - walked) / length) : 0f;
                Vector3 point = Vector3.Lerp(path[segment - 1], path[segment], t);
                point.y = heightAboveGround;
                result[i] = point;
            }
        }
    }
}
