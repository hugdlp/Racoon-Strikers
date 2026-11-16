using UnityEngine;

namespace Assets.Scripts.Items
{
    /// <summary>
    /// Objet posé au sol, à ramasser en passant dessus (détection par distance dans l'<see cref="ItemSpawner"/>).
    /// Visuel provisoire : la canette flotte et tourne au-dessus d'un cercle qui pulse, avec une onde qui s'élargit de temps en temps.
    /// </summary>
    public class ItemPickup : MonoBehaviour
    {
        private const float FloatHeight = 0.38f;
        private const float BobAmplitude = 0.05f;
        private const float SpinSpeed = 90f;
        private const float PopDuration = 0.3f;
        private const float PingPeriod = 1.4f;

        private Transform _pivot;
        private LineRenderer _ring;
        private LineRenderer _ping;
        private Color _color;
        private float _scale;
        private float _ringRadius;
        private float _spawnTime;

        public ItemKind Kind { get; private set; }
        /// <summary>Équipe dans le camp de laquelle l'objet est apparu</summary>
        public int TeamIndex { get; private set; }
        public Vector3 Position => transform.position;

        public void Initialize(ItemKind kind, int teamIndex, ItemsConfig config)
        {
            Kind = kind;
            TeamIndex = teamIndex;
            _color = config.RingColorOf(kind);
            _scale = config.visualScale;
            _ringRadius = config.ringRadius * _scale;
            _spawnTime = Time.time;

            _pivot = new GameObject("Pivot").transform;
            _pivot.SetParent(transform, false);
            var model = ItemVisuals.CreateModel(kind, _pivot, config, _scale);
            // Bien penché : la caméra regarde presque de dessus, une canette droite ne montrerait que son couvercle
            model.transform.localRotation = Quaternion.Euler(0f, 0f, 38f);

            _ring = ItemVisuals.CreateRing(transform, "Cercle", _ringRadius, 0.035f * _scale, _color);
            _ring.transform.localPosition = Vector3.up * 0.02f;
            _ping = ItemVisuals.CreateRing(transform, "Onde", _ringRadius, 0.02f * _scale, ItemVisuals.WithAlpha(_color, 0f));
            _ping.transform.localPosition = Vector3.up * 0.021f;

            UpdateVisual();
        }

        void Update() => UpdateVisual();

        private void UpdateVisual()
        {
            if (_pivot == null) return;
            float age = Time.time - _spawnTime;

            // Apparition : petit rebond d'échelle
            float pop = Mathf.Clamp01(age / PopDuration);
            float popScale = 1f + 2.2f * Mathf.Pow(pop - 1f, 3f) + 1.2f * Mathf.Pow(pop - 1f, 2f);
            _pivot.localScale = Vector3.one * Mathf.Max(0f, popScale);

            _pivot.localPosition = Vector3.up * (FloatHeight * _scale + Mathf.Sin(age * 2.2f) * BobAmplitude * _scale);
            _pivot.localRotation = Quaternion.Euler(0f, age * SpinSpeed, 0f);

            // Cercle : respiration lente ; onde : s'élargit et s'efface
            float breath = 0.5f + 0.5f * Mathf.Sin(age * 3f);
            _ring.startColor = _ring.endColor = ItemVisuals.WithAlpha(_color, 0.55f + 0.35f * breath);

            float ping = (age % PingPeriod) / PingPeriod;
            ItemVisuals.SetArc(_ping, _ringRadius * (1f + 0.8f * ping), 1f);
            _ping.startColor = _ping.endColor = ItemVisuals.WithAlpha(_color, 0.6f * (1f - ping) * pop);
        }
    }
}
