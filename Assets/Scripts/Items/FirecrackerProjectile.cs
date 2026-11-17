using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Core;
using Assets.Scripts.Match;
using Assets.Scripts.Player;
using Assets.Scripts.Puck;
using UnityEngine;

namespace Assets.Scripts.Items
{
    /// <summary>
    /// Pétard lancé : vole en cloche jusqu'à son point de chute (au-dessus des barrières, raccourci par un mur),
    /// marqué au sol par un cercle rouge, puis explose après une courte mèche. Tous les joueurs dans la zone,
    /// lanceur compris, sont mis KO et repoussés depuis le centre ; le palet est soufflé.
    /// </summary>
    public class FirecrackerProjectile : MonoBehaviour
    {
        private const float GroundHeight = 0.08f;

        private PlayerController _thrower;
        private FirecrackerSettings _settings;
        private Vector3 _start;
        private Vector3 _landing;
        /// <summary>Premier contact avec le sol (les rebonds le mènent ensuite au point de chute marqué)</summary>
        private Vector3 _impact;
        private int _bounce = -1;
        private float _bounceStart;
        private Vector3 _bounceFrom;
        private Vector3 _direction;
        private float _launchTime;
        private float _landTime = -1f;
        private Transform _model;
        private LineRenderer _marker;
        private ParticleSystem _sparks;
        private bool _exploded;
        private int _explodingFrame = -1;
        /// <summary>Caddie dans lequel il est tombé : il le suit (on peut l'envoyer avec)</summary>
        private CartObject _carrier;
        /// <summary>Collider du caddie porteur : coupé quand une conserve l'éjecte (voir <see cref="CarrierGone"/>)</summary>
        private Collider _carrierCollider;
        private bool _hadCarrier;
        private Transform _markerRoot;
        /// <summary>Copie du matériau de l'éclair (sa couleur change à chaque frame) : détruite avec le pétard</summary>
        private Material _flashMaterial;

        /// <summary>Frappé à la batte : file tout droit au ras du sol et explose au premier contact ou à la fin de sa mèche</summary>
        private bool _batted;
        private float _batSpeed;
        private float _batUntil;
        private const float BattedHeight = 0.3f;
        private const float BattedProbeRadius = 0.12f;
        private const float BattedPlayerRadius = 0.4f;

        /// <summary>Joueur à qui appartient le pétard (le lanceur, ou celui qui l'a frappé à la batte)</summary>
        public PlayerController Thrower => _thrower;

        /// <summary>Position du pétard (modèle), en vol ou au sol</summary>
        public Vector3 Position => _model != null ? _model.position : transform.position;

        /// <summary>
        /// Peut être frappé par une batte : pas encore en train d'exploser, et pas posé dans un caddie
        /// (c'est alors le caddie qui est frappé, le pétard le suit)
        /// </summary>
        public bool CanBeBatted => !_exploded && _explodingFrame < 0 && !(_hadCarrier && !CarrierGone(_carrier, _carrierCollider));

        /// <summary>
        /// Coup de batte : le pétard part en flèche dans <paramref name="direction"/> et explose au premier joueur, mur ou caddie
        /// touché, ou au bout de <paramref name="fuse"/> secondes. Il appartient au frappeur (palet soufflé à son nom).
        /// </summary>
        public void Bat(PlayerController batter, Vector3 direction, float speed, float fuse)
        {
            if (!CanBeBatted) return;
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.0001f) return;
            _thrower = batter;
            _direction = direction.normalized;
            _batted = true;
            _batSpeed = speed;
            _batUntil = Time.time + fuse;
            _hadCarrier = false;
            _carrier = null;
            _carrierCollider = null;
            if (_sparks == null) _sparks = CreateSparks(_model, _settings.accentColor);
            Vector3 position = Position;
            _model.position = new Vector3(position.x, BattedHeight, position.z);
            _landing = new Vector3(position.x, 0f, position.z);
            _markerRoot.position = _landing + Vector3.up * 0.03f;
        }

        /// <summary>En flèche après un coup de batte : avance, et s'arrête (pour exploser) au premier obstacle</summary>
        private void UpdateBatted()
        {
            Vector3 from = new Vector3(_model.position.x, BattedHeight, _model.position.z);
            float step = _batSpeed * Time.deltaTime;
            Vector3 to = from + _direction * step;
            bool stop = false;

            // Mur ou caddie sur ce pas
            if (Physics.SphereCast(from, BattedProbeRadius, _direction, out var wallHit, step, CanProjectile.WallMask, QueryTriggerInteraction.Ignore))
            {
                to = from + _direction * wallHit.distance;
                stop = true;
            }
            // Joueur sur le trajet (sauf le frappeur, juste à côté au départ)
            foreach (var player in PlayerController.All)
            {
                if (player == _thrower || player.IsEjected) continue;
                Vector3 p = player.transform.position;
                p.y = BattedHeight;
                Vector3 segment = to - from;
                float t = segment.sqrMagnitude > 0f ? Mathf.Clamp01(Vector3.Dot(p - from, segment) / segment.sqrMagnitude) : 0f;
                if (Vector3.Distance(p, from + segment * t) > BattedPlayerRadius) continue;
                to = from + segment * t;
                stop = true;
            }

            _model.position = to;
            _model.rotation = Quaternion.AngleAxis(Time.time * 1080f, Vector3.Cross(Vector3.up, _direction)) * Quaternion.LookRotation(_direction) * Quaternion.Euler(90f, 0f, 0f);
            _landing = new Vector3(to.x, 0f, to.z);
            _markerRoot.position = _landing + Vector3.up * 0.03f;

            if (stop || Time.time >= _batUntil)
            {
                // Même chemin que la mèche au sol : hitstop éventuel, puis explosion dès que le temps repart
                _explodingFrame = Time.frameCount;
                GameEvents.RaiseItemExploding(ItemKind.Firecracker, _landing);
            }
        }

        /// <summary>Pétards en vol ou au sol (pas encore partis) : retirés par <see cref="ClearAll"/> à la remise à zéro</summary>
        public static readonly List<FirecrackerProjectile> All = new();

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        void OnDestroy()
        {
            if (_flashMaterial != null) Destroy(_flashMaterial);
        }

        /// <summary>
        /// Nouveau match, R du mode test : les pétards lancés disparaissent sans exploser (pas d'ItemExploding / ItemExploded),
        /// sinon ils mettent KO les joueurs qu'on vient de replacer.
        /// </summary>
        public static void ClearAll()
        {
            foreach (var projectile in All.ToArray())
            {
                if (projectile == null) continue;
                // Destroy est différé à la fin de la frame : désactivé tout de suite, il ne peut plus exploser dans son Update
                projectile.gameObject.SetActive(false);
                Destroy(projectile.gameObject);
            }
            All.Clear();
        }

        public static FirecrackerProjectile Launch(PlayerController thrower, Vector3 direction, FirecrackerSettings settings)
        {
            direction.y = 0f;
            direction = direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector3.right;
            Vector3 start = thrower.transform.position + direction * 0.3f;

            // Point de chute devant le joueur, avant le premier mur (il passe au-dessus des barrières des joueurs)
            // Il vole au-dessus des caddies (il peut tomber dedans) : seuls les vrais murs raccourcissent le lancer
            float range = settings.range;
            foreach (var hit in Physics.SphereCastAll(start, 0.15f, direction, range, CanProjectile.WallMask, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.GetComponentInParent<CartObject>() != null) continue;
                range = Mathf.Min(range, Mathf.Max(0f, hit.distance - 0.2f));
            }
            Vector3 landing = start + direction * range;
            landing.y = 0f;
            // Les petits rebonds finissent au point marqué : le premier contact est un peu avant
            Vector3 impact = landing - direction * Mathf.Min(settings.BouncesDistance, Mathf.Max(0f, range - 0.5f));
            impact.y = 0f;

            var go = new GameObject("Pétard lancé");
            // Enfant de l'arène, comme le caddie : il disparaît avec elle (retour au menu)
            if (MatchController.Instance != null) go.transform.SetParent(MatchController.Instance.transform, true);
            go.transform.position = start;
            var projectile = go.AddComponent<FirecrackerProjectile>();
            projectile._thrower = thrower;
            projectile._settings = settings;
            projectile._start = start;
            projectile._landing = landing;
            projectile._impact = impact;
            projectile._direction = direction;
            projectile._launchTime = Time.time;

            var config = ItemsTuningController.Config;
            projectile._model = ItemVisuals.CreateFirecracker(go.transform, settings.color, settings.accentColor, config.visualScale).transform;

            // Zone de l'explosion, visible dès le lancer : on peut s'écarter
            var markerRoot = new GameObject("Zone du pétard").transform;
            projectile._markerRoot = markerRoot;
            markerRoot.SetParent(go.transform, false);
            markerRoot.position = landing + Vector3.up * 0.03f;
            projectile._marker = ItemVisuals.CreateRing(markerRoot, "Cercle", settings.radius, 0.05f, ItemVisuals.WithAlpha(settings.color, 0.7f));
            return projectile;
        }

        void Update()
        {
            if (_exploded) return;
            float age = Time.time - _launchTime;

            if (_batted)
            {
                if (_explodingFrame < 0 && Time.deltaTime > 0f) UpdateBatted();
                if (_explodingFrame >= 0 && Time.frameCount > _explodingFrame && Time.timeScale > 0f) Explode();
                return;
            }

            // Dans un caddie : il suit le caddie (lancé ou poussé) ; caddie détruit : il reste où il est
            if (_hadCarrier && !CarrierGone(_carrier, _carrierCollider))
            {
                _landing = new Vector3(_carrier.transform.position.x, 0f, _carrier.transform.position.z);
                _model.position = _carrier.transform.position + Vector3.up * 0.25f;
                _markerRoot.position = _landing + Vector3.up * 0.03f;
            }
            else if (_hadCarrier)
            {
                // Le caddie a disparu (éjecté, renversé) : le pétard retombe au sol là où il était.
                // Éjecté par une conserve, il s'envole sur plusieurs mètres (par-dessus les murs) : on ne le suit pas,
                // le pétard reste à la dernière position du caddie avant le coup (le cercle ne ment pas)
                _hadCarrier = false;
                _carrier = null;
                _carrierCollider = null;
                _model.position = _landing + Vector3.up * GroundHeight;
                _model.rotation = Quaternion.LookRotation(_direction) * Quaternion.Euler(90f, 0f, 0f);
            }

            if (_landTime < 0f && _bounce < 0)
            {
                // En vol : cloche, le pétard tourne sur lui-même
                float u = Mathf.Clamp01(age / Mathf.Max(0.01f, _settings.flightTime));
                Vector3 ground = Vector3.Lerp(new Vector3(_start.x, GroundHeight, _start.z), _impact + Vector3.up * GroundHeight, u);
                _model.position = ground + Vector3.up * (4f * _settings.arcHeight * u * (1f - u) + Mathf.Lerp(_start.y, 0f, u));
                _model.rotation = Quaternion.AngleAxis(age * 720f, Vector3.Cross(Vector3.up, _direction)) * Quaternion.LookRotation(_direction) * Quaternion.Euler(90f, 0f, 0f);
                if (u >= 1f) Touchdown();
            }
            else if (_bounce >= 0)
            {
                // Petits rebonds, de plus en plus courts
                var (distance, height, time) = _settings.Bounce(_bounce);
                float u = Mathf.Clamp01((Time.time - _bounceStart) / Mathf.Max(0.01f, time));
                Vector3 ground = _bounceFrom + _direction * (distance * u);
                _model.position = ground + Vector3.up * (GroundHeight + 4f * height * u * (1f - u));
                _model.rotation = Quaternion.AngleAxis(Mathf.Sin(u * Mathf.PI) * 25f, Vector3.Cross(Vector3.up, _direction)) * Quaternion.LookRotation(_direction) * Quaternion.Euler(90f, 0f, 0f);
                if (u >= 1f) Touchdown();
            }
            else if (_landTime >= 0f && _explodingFrame < 0 && Time.time - _landTime >= _settings.fuseTime)
            {
                // Mèche finie : le jeu peut se figer un instant (hitstop) avant le boum
                _explodingFrame = Time.frameCount;
                GameEvents.RaiseItemExploding(ItemKind.Firecracker, _landing);
            }
            // L'explosion part dès que le temps repart (au plus tôt la frame suivante)
            if (_explodingFrame >= 0 && Time.frameCount > _explodingFrame && Time.timeScale > 0f)
            {
                Explode();
                return;
            }

            // Le cercle bat de plus en plus vite à l'approche de l'explosion
            float total = _settings.TotalTime;
            float k = Mathf.Clamp01(age / Mathf.Max(0.01f, total));
            float pulse = 0.5f + 0.5f * Mathf.Sin(age * Mathf.Lerp(8f, 30f, k));
            _marker.startColor = _marker.endColor = ItemVisuals.WithAlpha(_settings.color, Mathf.Lerp(0.35f, 0.9f, k) * (0.6f + 0.4f * pulse));
        }

        /// <summary>Contact avec le sol : rebond suivant, ou arrêt (la mèche finit de brûler)</summary>
        private void Touchdown()
        {
            Vector3 ground = new Vector3(_model.position.x, 0f, _model.position.z);
            GameEvents.RaiseItemBounced(ItemKind.Firecracker, ground);
            // La mèche est allumée dès le premier contact
            if (_sparks == null) _sparks = CreateSparks(_model, _settings.accentColor);

            // Tombé dans un caddie : il y reste
            foreach (var cart in CartObject.All)
            {
                // Pas dans un caddie éjecté qui vole au-dessus de lui (Contains ignore la hauteur)
                var cartCollider = cart != null ? cart.GetComponent<BoxCollider>() : null;
                if (CarrierGone(cart, cartCollider) || !cart.Contains(ground)) continue;
                _carrier = cart;
                _carrierCollider = cartCollider;
                _hadCarrier = true;
                _bounce = -1;
                _landTime = Time.time;
                _landing = new Vector3(cart.transform.position.x, 0f, cart.transform.position.z);
                _model.position = _landing + Vector3.up * 0.25f;
                _markerRoot.position = _landing + Vector3.up * 0.03f;
                return;
            }

            _bounce++;
            if (_bounce < _settings.Bounces && _settings.Bounce(_bounce).distance > 0.01f)
            {
                _bounceStart = Time.time;
                _bounceFrom = ground;
                return;
            }

            // Couché au sol, au point marqué
            _bounce = -1;
            _landTime = Time.time;
            _model.position = _landing + Vector3.up * GroundHeight;
            _model.rotation = Quaternion.LookRotation(_direction) * Quaternion.Euler(90f, 0f, 0f);
        }

        /// <summary>
        /// Caddie détruit, ou éjecté par une conserve (il s'envole puis disparaît). CartObject n'expose pas son état :
        /// son BoxCollider n'est coupé que par l'éjection (CartObject.EjectBy), c'est ce qu'on teste.
        /// </summary>
        private static bool CarrierGone(CartObject cart, Collider cartCollider) =>
            cart == null || cartCollider == null || !cartCollider.enabled;

        private void Explode()
        {
            _exploded = true;
            Vector3 center = _landing;
            float radius = _settings.radius;
            var thrower = _thrower;

            foreach (var player in PlayerController.All.ToList())
            {
                Vector3 offset = player.transform.position - center;
                offset.y = 0f;
                float distance = offset.magnitude;
                if (distance > radius || !player.CanBeEjected) continue;
                Vector3 away = distance > 0.05f ? offset / distance : -_direction;
                float speed = _settings.knockbackSpeed * Mathf.Lerp(1f, 0.5f, distance / radius);
                player.Eject(away, speed, _settings.knockbackTime, _settings.koTime, false, 0f, null);
                GameEvents.RaiseItemHit(thrower, player, ItemKind.Firecracker);
            }

            foreach (var puck in PuckController.All)
            {
                Vector3 offset = puck.transform.position - center;
                offset.y = 0f;
                if (offset.magnitude > radius + 0.2f) continue;
                Vector3 away = offset.magnitude > 0.05f ? offset.normalized : _direction;
                // Plus le palet est au cœur de l'explosion, plus il part vite : au centre, c'est un vrai tir qui met KO
                float blast = Mathf.Lerp(_settings.puckBlastCoreSpeed, _settings.puckBlastSpeed, Mathf.Clamp01(offset.magnitude / radius));
                puck.ApplyBlast(away * blast, thrower != null ? thrower.BodyCollider : null);
            }

            // Les caddies dans la zone sont détruits
            foreach (var cart in CartObject.All.ToList())
            {
                if (cart == null) continue;
                Vector3 offset = cart.transform.position - center;
                offset.y = 0f;
                if (offset.magnitude <= radius + 0.3f) cart.Despawn();
            }

            GameEvents.RaiseItemExploded(ItemKind.Firecracker, center, radius);
            StartCoroutine(ExplosionFx(center, radius));
        }

        /// <summary>Visuel provisoire : éclair qui s'étend et s'efface, puis disparition</summary>
        private IEnumerator ExplosionFx(Vector3 center, float radius)
        {
            _model.gameObject.SetActive(false);
            _marker.gameObject.SetActive(false);
            if (_sparks != null) _sparks.Stop();

            var flash = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(flash.GetComponent<Collider>());
            flash.transform.SetParent(transform, false);
            flash.transform.position = center + Vector3.up * 0.1f;
            var flashRenderer = flash.GetComponent<Renderer>();
            // Copie propre à cette explosion (sa couleur change à chaque frame), détruite dans OnDestroy
            _flashMaterial = new Material(ItemVisuals.LineMaterial);
            flashRenderer.sharedMaterial = _flashMaterial;
            flashRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            var ringRoot = new GameObject("Onde").transform;
            ringRoot.SetParent(transform, false);
            ringRoot.position = center + Vector3.up * 0.04f;
            var ring = ItemVisuals.CreateRing(ringRoot, "Cercle", radius, 0.08f, _settings.accentColor);

            const float duration = 0.35f;
            for (float t = 0f; t < duration; t += Time.deltaTime)
            {
                float u = t / duration;
                float size = Mathf.Lerp(0.4f, 2f, Mathf.Sqrt(u)) * radius;
                flash.transform.localScale = new Vector3(size, 0.25f, size);
                _flashMaterial.color = ItemVisuals.WithAlpha(Color.Lerp(Color.white, _settings.accentColor, u), 0.8f * (1f - u));
                ItemVisuals.SetArc(ring, radius * Mathf.Lerp(0.6f, 1.25f, u), 1f);
                ring.startColor = ring.endColor = ItemVisuals.WithAlpha(_settings.accentColor, 1f - u);
                yield return null;
            }
            Destroy(gameObject);
        }

        private static ParticleSystem CreateSparks(Transform parent, Color color)
        {
            var go = new GameObject("Etincelles");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.up * 0.32f;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.12f, 0.25f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 1.8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.07f);
            main.startColor = new ParticleSystem.MinMaxGradient(color, Color.white);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 40;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.03f;
            var emission = ps.emission;
            emission.rateOverTime = 40f;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = ItemVisuals.LineMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ps.Play();
            return ps;
        }
    }
}
