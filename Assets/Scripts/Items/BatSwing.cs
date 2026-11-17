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
    /// Coup de batte de baseball (un seul par objet) : pendant <see cref="BatSettings.activeTime"/>, tout ce qui entre dans
    /// l'arc devant le joueur est frappé une fois et part tout droit là où il regarde, sans courbe :
    /// palet (tir droit qui met KO ; ultra sous chocolat ; un palet plus rapide garde sa vitesse), conserve renvoyée,
    /// pétard qui file et explose au premier contact, caddie envoyé, adversaire mis KO et repoussé.
    /// Visuel provisoire : la batte balaie l'arc, avec une traînée blanche.
    /// </summary>
    public class BatSwing : MonoBehaviour
    {
        /// <summary>Hauteur des tests de mur (au-dessus du sol, sous le haut des murs)</summary>
        private const float ProbeHeight = 0.3f;
        /// <summary>Durée du balayage visuel de la batte</summary>
        private const float SweepTime = 0.1f;
        /// <summary>Durée totale du visuel (le trait s'efface après le balayage)</summary>
        private const float VisualTime = 0.32f;

        private PlayerController _batter;
        private BatSettings _settings;
        private float _start;
        private bool _hitSomething;
        private readonly HashSet<Object> _done = new();
        private Transform _pivot;
        private LineRenderer _arc;

        /// <summary>Coups de batte en cours (pour les tests)</summary>
        public static readonly List<BatSwing> All = new();
        /// <summary>Le coup a touché quelque chose (palet, objet ou joueur)</summary>
        public bool HitSomething => _hitSomething;

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        public static BatSwing Swing(PlayerController batter, BatSettings settings)
        {
            var go = new GameObject("Coup de batte");
            // Enfant de l'arène, comme les autres objets : il disparaît avec elle (retour au menu)
            if (MatchController.Instance != null) go.transform.SetParent(MatchController.Instance.transform, true);
            go.transform.position = Flat(batter.transform.position);
            var swing = go.AddComponent<BatSwing>();
            swing._batter = batter;
            swing._settings = settings;
            swing._start = Time.time;
            swing.CreateVisual();
            // Le coup part tout de suite : ce qui est déjà dans l'arc est frappé cette frame
            swing.CheckHits();
            return swing;
        }

        void FixedUpdate()
        {
            if (_batter == null || _batter.IsEjected) return;
            if (Time.time - _start <= _settings.activeTime) CheckHits();
        }

        #region Coups
        private void CheckHits()
        {
            Vector3 origin = Flat(_batter.transform.position);
            Vector3 forward = Flat(_batter.Forward).normalized;
            if (forward.sqrMagnitude < 0.01f) return;
            bool chocolate = _batter.Items != null && _batter.Items.HasEffect && _batter.Items.ActiveEffect == ItemKind.Chocolate;

            // Palets (le vrai et les cartons)
            foreach (var puck in PuckController.All.ToArray())
            {
                if (puck == null || _done.Contains(puck) || puck.Rb.isKinematic) continue;
                Vector3 position = Flat(puck.transform.position);
                if (!InArc(origin, forward, position, 0.15f) || Blocked(origin, position)) continue;
                _done.Add(puck);
                Notify(position);
                puck.BatHit(_batter, forward, chocolate ? _settings.chocolatePuckSpeed : _settings.puckSpeed);
            }

            // Conserves en vol : renvoyées, elles appartiennent au frappeur
            foreach (var can in CanProjectile.All.ToArray())
            {
                if (can == null || _done.Contains(can)) continue;
                Vector3 position = Flat(can.transform.position);
                if (!InArc(origin, forward, position, 0.3f) || Blocked(origin, position)) continue;
                _done.Add(can);
                Notify(position);
                can.Redirect(_batter, forward);
            }

            // Pétards (en vol ou au sol) : partent en flèche et explosent au premier contact
            foreach (var firecracker in FirecrackerProjectile.All.ToArray())
            {
                if (firecracker == null || _done.Contains(firecracker) || !firecracker.CanBeBatted) continue;
                Vector3 position = Flat(firecracker.Position);
                if (!InArc(origin, forward, position, 0.2f) || Blocked(origin, position)) continue;
                _done.Add(firecracker);
                Notify(position);
                firecracker.Bat(_batter, forward, _settings.firecrackerSpeed, _settings.firecrackerFuse);
            }

            // Caddies : envoyés comme par leur pilote (frappé dans les mains d'un adversaire, il lui est arraché)
            foreach (var cart in CartObject.All.ToArray())
            {
                if (cart == null || _done.Contains(cart) || cart.Pilot == _batter) continue;
                var box = cart.GetComponent<BoxCollider>();
                if (box == null || !box.enabled) continue;
                Vector3 contact = box.ClosestPoint(new Vector3(origin.x, cart.transform.position.y + box.center.y, origin.z));
                if (!InArc(origin, forward, Flat(contact), 0f)) continue;
                _done.Add(cart);
                Notify(Flat(contact));
                cart.BatHit(_batter, forward * (_settings.cartSpeed * _batter.ShootBoost), contact);
            }

            // Adversaires : KO et repoussés là où regarde le frappeur
            foreach (var player in PlayerController.All.ToArray())
            {
                if (player == null || player == _batter || _done.Contains(player) || !player.CanBeEjected || player.IsTrapped) continue;
                if (player.TeamIndex >= 0 && player.TeamIndex == _batter.TeamIndex) continue;
                Vector3 position = Flat(player.transform.position);
                if (!InArc(origin, forward, position, 0.25f) || Blocked(origin, position)) continue;
                _done.Add(player);
                Notify(position);
                var s = _settings;
                player.Eject(forward, s.knockbackSpeed, s.knockbackTime, s.koTime, false, 0f, null);
                GameEvents.RaiseItemHit(_batter, player, ItemKind.Bat);
            }
        }

        /// <summary>Premier contact du coup : hitstop et « bonk » (une fois par coup, avant les événements du palet)</summary>
        private void Notify(Vector3 point)
        {
            if (_hitSomething) return;
            _hitSomething = true;
            GameEvents.RaiseBatHit(_batter, point + Vector3.up * ProbeHeight);
        }

        /// <summary>Dans l'arc : à portée (plus <paramref name="extra"/>, la taille de la cible) et dans l'angle devant le joueur</summary>
        private bool InArc(Vector3 origin, Vector3 forward, Vector3 position, float extra)
        {
            Vector3 offset = position - origin;
            float distance = offset.magnitude;
            if (distance > _settings.reach + extra) return false;
            // Collé au joueur : touché quel que soit l'angle (sinon un palet sous ses pieds passerait)
            if (distance < 0.3f) return true;
            return Vector3.Angle(forward, offset) <= _settings.arcAngle * 0.5f;
        }

        /// <summary>Un mur (ou un caddie) entre le joueur et la cible : la batte ne frappe pas à travers</summary>
        private static bool Blocked(Vector3 origin, Vector3 position)
        {
            Vector3 up = Vector3.up * ProbeHeight;
            return Physics.Linecast(origin + up, position + up, CanProjectile.WallMask, QueryTriggerInteraction.Ignore);
        }

        private static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);
        #endregion

        #region Visuel provisoire
        private void CreateVisual()
        {
            var config = ItemsTuningController.Config;
            _pivot = new GameObject("Batte (coup)").transform;
            _pivot.SetParent(transform, false);
            _pivot.localPosition = Vector3.up * 0.35f;
            // Batte couchée dans l'axe +X du pivot, le bout vers l'extérieur : le pivot tourne autour du joueur
            var model = ItemVisuals.CreateBat(_pivot, _settings.color, _settings.accentColor, config.visualScale * 0.9f);
            model.transform.localRotation = Quaternion.Euler(0f, 0f, -90f);
            model.transform.localPosition = Vector3.right * (_settings.reach * 0.5f);

            var arcGo = new GameObject("Arc du coup");
            arcGo.transform.SetParent(transform, false);
            _arc = arcGo.AddComponent<LineRenderer>();
            _arc.sharedMaterial = ItemVisuals.LineMaterial;
            _arc.useWorldSpace = true;
            _arc.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _arc.numCapVertices = 2;
            _arc.widthCurve = new AnimationCurve(new Keyframe(0f, 0.02f), new Keyframe(1f, 0.16f));
            _arc.positionCount = 0;
            UpdateVisual();
        }

        void Update()
        {
            if (_batter == null || Time.time - _start > VisualTime)
            {
                Destroy(gameObject);
                return;
            }
            UpdateVisual();
        }

        private void UpdateVisual()
        {
            // Suit le joueur (il continue à bouger pendant le coup) ; éjecté, il n'y a plus rien à voir
            bool visible = !_batter.IsEjected;
            _pivot.gameObject.SetActive(visible);
            _arc.enabled = visible;
            if (!visible) return;
            transform.position = Flat(_batter.transform.position);

            float age = Time.time - _start;
            float sweep = Mathf.Clamp01(age / SweepTime);
            float half = _settings.arcAngle * 0.5f;
            // Balaie de la droite vers la gauche du joueur (son avant est transform.right)
            float startAngle = half, current = Mathf.Lerp(half, -half, 1f - (1f - sweep) * (1f - sweep));
            Vector3 forward = Flat(_batter.Forward).normalized;
            if (forward.sqrMagnitude < 0.01f) forward = Vector3.right;
            // Euler(0, θ, 0) envoie +X sur (cos θ, 0, -sin θ) : θ = atan2(-z, x) aligne l'axe de la batte sur l'avant du joueur
            float yaw = Mathf.Atan2(-forward.z, forward.x) * Mathf.Rad2Deg;
            _pivot.rotation = Quaternion.Euler(0f, yaw + current, 0f);

            // Traînée blanche sur la partie balayée, qui s'efface après le coup
            const int segments = 20;
            _arc.positionCount = segments + 1;
            float radius = _settings.reach * 0.85f;
            for (int i = 0; i <= segments; i++)
            {
                float a = Mathf.Lerp(startAngle, current, i / (float)segments);
                _arc.SetPosition(i, transform.position + Vector3.up * 0.35f + Quaternion.AngleAxis(a, Vector3.up) * forward * radius);
            }
            float fade = 1f - Mathf.Clamp01((age - SweepTime) / (VisualTime - SweepTime));
            _arc.startColor = ItemVisuals.WithAlpha(_settings.accentColor, 0.05f * fade);
            _arc.endColor = ItemVisuals.WithAlpha(_settings.accentColor, 0.85f * fade);
            _pivot.gameObject.SetActive(fade > 0.35f);
        }
        #endregion
    }
}
