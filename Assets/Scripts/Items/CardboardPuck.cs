using System.Collections.Generic;
using Assets.Scripts.Core;
using Assets.Scripts.Match;
using Assets.Scripts.Player;
using Assets.Scripts.Puck;
using UnityEngine;

namespace Assets.Scripts.Items
{
    /// <summary>
    /// Palet en carton (objet leurre) : copie du vrai palet (mêmes réglages, même physique, on peut le tirer, le stopper,
    /// il rebondit) mais en version low poly (octogone). Il ne marque pas, ne met pas KO, et se casse au bout de quelques coups de queue
    /// (il tremble à chaque coup). Au premier coup d'œil on peut le prendre pour le vrai.
    /// </summary>
    [RequireComponent(typeof(PuckController))]
    public class CardboardPuck : MonoBehaviour
    {
        private const float ShakeDuration = 0.3f;

        public static readonly List<CardboardPuck> All = new();

        private PuckController _puck;
        private PlayerController _owner;
        private DecoySettings _settings;
        private Renderer _sourceRenderer;
        private Transform _visual;
        private Renderer _visualRenderer;
        private int _hits;
        private float _spawnTime;
        private float _shakeUntil;
        private bool _vanished;
        private Vector3 _visualOffset;

        public PuckController Puck => _puck;
        public Vector3 Position => transform.position;
        public Vector3 Velocity => _puck != null && _puck.Rb != null ? _puck.Rb.linearVelocity : Vector3.zero;
        /// <summary>Équipe de celui qui l'a posé (ses coéquipiers bots savent que c'est un faux)</summary>
        public int TeamIndex => _owner != null ? _owner.TeamIndex : -1;
        public int HitsLeft => Mathf.Max(0, Mathf.RoundToInt(_settings.hitsToBreak) - _hits);

        /// <summary>Pose un palet en carton devant le joueur, lancé tout droit à la vitesse minimale du palet</summary>
        public static CardboardPuck Spawn(PlayerController owner, DecoySettings settings)
        {
            var real = PuckController.Main;
            if (real == null) return null;

            Vector3 direction = owner.Forward;
            direction.y = 0f;
            direction = direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector3.right;
            Vector3 position = owner.transform.position + direction * settings.spawnDistance;
            position.y = real.transform.position.y;

            var parent = MatchController.Instance != null ? MatchController.Instance.transform : null;
            var go = Instantiate(real.gameObject, position, real.transform.rotation, parent);
            go.name = "Palet en carton";
            var puck = go.GetComponent<PuckController>();
            puck.LaunchOnStart = false;
            puck.IsDecoy = true;

            var cardboard = go.AddComponent<CardboardPuck>();
            cardboard._puck = puck;
            cardboard._owner = owner;
            cardboard._settings = settings;
            cardboard._spawnTime = Time.time;
            cardboard.BuildLowPolyVisual();

            puck.Rb.isKinematic = false;
            puck.ApplyBlast(direction * puck.MinSpeed * settings.launchSpeedFactor, owner.BodyCollider);
            return cardboard;
        }

        /// <summary>
        /// Remplace l'apparence par un palet plat à 8 côtés, de la taille et de la couleur du vrai.
        /// Construit dans le repère du terrain (le modèle importé du palet n'a pas forcément Y vers le haut) et posé à plat :
        /// un objet à part qui suit la position du palet.
        /// </summary>
        private void BuildLowPolyVisual()
        {
            _sourceRenderer = GetComponent<Renderer>();
            if (_sourceRenderer == null) return;

            Bounds bounds = _sourceRenderer.bounds;
            _visualOffset = bounds.center - transform.position;
            _visual = new GameObject("Palet en carton (visuel)").transform;
            _visual.position = transform.position + _visualOffset;
            _visual.gameObject.AddComponent<MeshFilter>().sharedMesh = Prism(Sides, Vector3.zero, Mathf.Max(bounds.extents.x, bounds.extents.z), bounds.extents.y);
            _visualRenderer = _visual.gameObject.AddComponent<MeshRenderer>();
            _visualRenderer.sharedMaterial = new Material(_sourceRenderer.sharedMaterial);
            _visualRenderer.shadowCastingMode = _sourceRenderer.shadowCastingMode;
            // Le PuckController continue de colorer son renderer (caché) : la couleur est recopiée sur le carton
            _sourceRenderer.enabled = false;
        }

        /// <summary>Nombre de côtés du palet en carton : un palet avec moins de côtés, ça se voit en regardant bien</summary>
        private const int Sides = 8;

        private static Mesh Prism(int sides, Vector3 center, float radius, float halfHeight)
        {
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            Vector3 Corner(int i, float y) { float a = Mathf.PI * 2f / sides * (i + 0.5f); return center + new Vector3(Mathf.Cos(a) * radius, y, Mathf.Sin(a) * radius); }
            void Tri(Vector3 a, Vector3 b, Vector3 c)
            {
                int i = vertices.Count;
                vertices.Add(a); vertices.Add(b); vertices.Add(c);
                triangles.Add(i); triangles.Add(i + 1); triangles.Add(i + 2);
            }
            Vector3 top = center + Vector3.up * halfHeight, bottom = center - Vector3.up * halfHeight;
            for (int i = 0; i < sides; i++)
            {
                Vector3 t0 = Corner(i, halfHeight), t1 = Corner(i + 1, halfHeight);
                Vector3 b0 = Corner(i, -halfHeight), b1 = Corner(i + 1, -halfHeight);
                Tri(top, t1, t0);
                Tri(bottom, b0, b1);
                Tri(t0, t1, b1);
                Tri(t0, b1, b0);
            }
            var mesh = new Mesh { name = "Palet low poly" };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        void OnEnable()
        {
            All.Add(this);
            GameEvents.PuckHit += OnPuckHit;
        }

        void OnDisable()
        {
            All.Remove(this);
            GameEvents.PuckHit -= OnPuckHit;
        }

        /// <summary>Coup de queue (tir, dash-tir) : il tremble, et se casse au dernier</summary>
        private void OnPuckHit(PuckHitInfo info)
        {
            if (info.Puck != _puck || (info.Kind != PuckHitKind.Shoot && info.Kind != PuckHitKind.DashShoot)) return;
            _hits++;
            _shakeUntil = Time.time + ShakeDuration;
            if (HitsLeft <= 0) Vanish();
        }

        void Update()
        {
            if (_settings == null) return;
            if (_settings.maxLifetime > 0f && Time.time - _spawnTime > _settings.maxLifetime)
            {
                Vanish();
                return;
            }

            if (_visualRenderer != null && _sourceRenderer != null) _visualRenderer.sharedMaterial.color = _sourceRenderer.sharedMaterial.color;

        }

        void LateUpdate()
        {
            if (_visual == null) return;
            // Suit le palet, toujours à plat
            Vector3 position = transform.position + _visualOffset;
            Quaternion rotation = Quaternion.identity;
            if (Time.time < _shakeUntil)
            {
                // Il « a mal » : tremblement bref, plus fort à chaque coup reçu
                float k = (_shakeUntil - Time.time) / ShakeDuration * (0.6f + 0.4f * _hits);
                Vector2 jitter = Random.insideUnitCircle * (0.08f * k);
                position += new Vector3(jitter.x, 0f, jitter.y);
                rotation = Quaternion.Euler(Random.Range(-12f, 12f) * k, Random.Range(-25f, 25f) * k, Random.Range(-12f, 12f) * k);
            }
            _visual.SetPositionAndRotation(position, rotation);
        }

        void OnDestroy()
        {
            if (_visualRenderer != null)
            {
                // Matériau et maillage créés pour ce carton (pas partagés) : sinon ils s'accumulent pendant la session
                Destroy(_visualRenderer.sharedMaterial);
                var filter = _visualRenderer.GetComponent<MeshFilter>();
                if (filter != null) Destroy(filter.sharedMesh);
            }
            if (_visual != null) Destroy(_visual.gameObject);
        }

        /// <summary>Disparaît dans un nuage (cassé, entré dans un but, fin de vie)</summary>
        public void Vanish()
        {
            if (_vanished) return;
            _vanished = true;
            GameEvents.RaiseDecoyVanished(transform.position);
            Destroy(gameObject);
        }

        public static void ClearAll()
        {
            foreach (var decoy in All.ToArray())
                if (decoy != null) Destroy(decoy.gameObject);
            All.Clear();
        }
    }
}
