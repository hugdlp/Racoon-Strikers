using System.Collections.Generic;
using Assets.Scripts.Core;
using Assets.Scripts.Match;
using Assets.Scripts.Player;
using Assets.Scripts.Puck;
using UnityEngine;

namespace Assets.Scripts.Items
{
    /// <summary>
    /// Conserve lancée (lance-conserve) : file tout droit, traverse le palet et les barrières des joueurs,
    /// s'arrête au premier mur ou au bout de sa portée. Le premier adversaire touché est éjecté vers l'arrière.
    /// </summary>
    public class CanProjectile : MonoBehaviour
    {
        private const float WallProbeRadius = 0.1f;
        private static int _wallMask = -1;

        private PlayerController _thrower;
        private CanThrowerSettings _settings;
        private Vector3 _direction;
        private Vector3 _side;
        private float _travelled;
        private float _roll;
        private Transform _model;
        /// <summary>Tampon de OverlapSphereNonAlloc (pas d'allocation à chaque pas physique)</summary>
        private static readonly Collider[] _overlaps = new Collider[8];

        /// <summary>Joueur à qui appartient la conserve (le lanceur, ou celui qui l'a renvoyée à la batte)</summary>
        public PlayerController Thrower => _thrower;
        /// <summary>Direction de vol (à plat)</summary>
        public Vector3 Direction => _direction;

        /// <summary>
        /// Renvoyée par une batte : elle repart tout droit dans <paramref name="direction"/>, avec toute sa portée,
        /// et appartient au frappeur (elle peut éjecter son ancien lanceur, plus le frappeur).
        /// </summary>
        public void Redirect(PlayerController batter, Vector3 direction)
        {
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.0001f) return;
            _thrower = batter;
            _direction = direction.normalized;
            _side = Vector3.Cross(Vector3.up, _direction).normalized;
            _travelled = 0f;
            UpdateModel();
        }

        /// <summary>Conserves en vol : retirées par <see cref="ClearAll"/> à la remise à zéro</summary>
        public static readonly List<CanProjectile> All = new();

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        /// <summary>Nouveau match, R du mode test : les conserves en vol disparaissent (leur fumée se dissipe)</summary>
        public static void ClearAll()
        {
            foreach (var projectile in All.ToArray())
            {
                if (projectile == null) continue;
                projectile.Despawn();
                // Destroy est différé : désactivée tout de suite, elle ne peut plus toucher personne d'ici la fin de la frame
                projectile.gameObject.SetActive(false);
            }
            All.Clear();
        }

        public static CanProjectile Launch(PlayerController thrower, Vector3 direction, CanThrowerSettings settings)
        {
            direction.y = 0f;
            direction = direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector3.right;

            var go = new GameObject("Conserve lancée");
            // Enfant de l'arène, comme le caddie : elle disparaît avec elle (retour au menu)
            if (MatchController.Instance != null) go.transform.SetParent(MatchController.Instance.transform, true);
            // Part du centre du lanceur : collée à un caddie, elle ne naît pas déjà dedans (le lancer de rayon ne le verrait pas)
            go.transform.position = thrower.transform.position;
            var projectile = go.AddComponent<CanProjectile>();
            projectile._thrower = thrower;
            projectile._settings = settings;
            projectile._direction = direction;
            projectile._side = Vector3.Cross(Vector3.up, direction).normalized;

            var config = ItemsTuningController.Config;
            projectile._model = ItemVisuals.CreateTinCan(go.transform, settings.color, settings.labelColor, config.visualScale * settings.projectileScale).transform;
            // Fumée derrière la boîte : elle sort d'un lance-conserve
            ItemVisuals.CreateSmokeTrail(go.transform, settings.projectileScale);

            projectile.UpdateModel();
            return projectile;
        }

        /// <summary>Ce que le palet percute (murs, buts...) sans les joueurs ni le palet : la conserve passe les barrières des joueurs</summary>
        public static int WallMask
        {
            get
            {
                if (_wallMask >= 0) return _wallMask;
                int puckLayer = PuckController.All.Count > 0 ? PuckController.All[0].gameObject.layer : LayerMask.NameToLayer("Puck");
                int playerLayer = LayerMask.NameToLayer("Player");
                _wallMask = 0;
                for (int layer = 0; layer < 32; layer++)
                    if (puckLayer < 0 || (!Physics.GetIgnoreLayerCollision(puckLayer, layer) && layer != puckLayer && layer != playerLayer)) _wallMask |= 1 << layer;
                return _wallMask;
            }
        }

        void FixedUpdate()
        {
            float step = Mathf.Min(_settings.speed * Time.fixedDeltaTime, _settings.range - _travelled);
            Vector3 from = transform.position;
            Vector3 to = from + _direction * step;

            // Déjà dans un caddie (il a roulé sur la conserve) : il l'arrête
            int overlapCount = Physics.OverlapSphereNonAlloc(from, WallProbeRadius, _overlaps, WallMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < overlapCount; i++)
            {
                var inside = _overlaps[i].GetComponentInParent<CartObject>();
                if (inside == null) continue;
                inside.EjectBy(_direction);
                GameEvents.RaiseItemWallHit(ItemKind.CanThrower, from);
                Despawn();
                return;
            }

            // Mur (ou caddie) sur ce pas : rien derrière ne peut être touché
            bool wall = Physics.SphereCast(from, WallProbeRadius, _direction, out var wallHit, step, WallMask, QueryTriggerInteraction.Ignore);
            float reach = wall ? wallHit.distance + WallProbeRadius : step;

            // Adversaire sur le trajet de ce pas, devant le mur et pas caché derrière : éjecté
            foreach (var player in PlayerController.All)
            {
                if (player == _thrower || !player.CanBeEjected) continue;
                if (_thrower != null && player.TeamIndex >= 0 && player.TeamIndex == _thrower.TeamIndex) continue;
                Vector3 target = player.transform.position;
                if (DistanceToSegment(target, from, from + _direction * reach) > _settings.hitRadius) continue;
                Vector3 eye = from + _direction * Mathf.Clamp(Vector3.Dot(target - from, _direction), 0f, reach);
                target.y = eye.y;
                if (Physics.Linecast(eye, target, WallMask, QueryTriggerInteraction.Ignore)) continue;
                Hit(player);
                return;
            }

            if (wall)
            {
                // Un caddie arrête la conserve, mais il est éjecté
                var cart = wallHit.collider.GetComponentInParent<CartObject>();
                if (cart != null) cart.EjectBy(_direction);
                GameEvents.RaiseItemWallHit(ItemKind.CanThrower, wallHit.point);
                Despawn();
                return;
            }

            transform.position = to;
            _travelled += step;
            if (_travelled >= _settings.range - 0.001f) Despawn();
        }

        void Update()
        {
            // Tourne sur son axe en filant (comme un obus)
            _roll += Time.deltaTime * 720f;
            UpdateModel();
        }

        private void UpdateModel()
        {
            if (_model == null) return;
            // Tirée d'un canon : l'axe de la boîte suit la trajectoire, le fond vers l'avant
            _model.rotation = Quaternion.AngleAxis(_roll, _direction) * Quaternion.FromToRotation(Vector3.up, -_direction);
        }

        private void Hit(PlayerController target)
        {
            var settings = _settings;
            var direction = _direction;
            target.Eject(direction, settings.knockbackSpeed, settings.knockbackTime, settings.outTime, settings.removeFromPlay, settings.respawnImmunity,
                () => MatchController.Instance != null ? MatchController.Instance.GetRespawn(target) : (target.transform.position, -direction),
                settings.flightHeight);
            GameEvents.RaiseItemHit(_thrower, target, ItemKind.CanThrower);
            Despawn();
        }

        /// <summary>La boîte disparaît ; sa fumée reste et se dissipe</summary>
        private void Despawn()
        {
            var smoke = GetComponentInChildren<ParticleSystem>();
            if (smoke != null)
            {
                smoke.transform.SetParent(null, true);
                smoke.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                Destroy(smoke.gameObject, 1.2f);
            }
            Destroy(gameObject);
        }

        private static float DistanceToSegment(Vector3 point, Vector3 a, Vector3 b)
        {
            point.y = a.y = b.y = 0f;
            Vector3 ab = b - a;
            float t = ab.sqrMagnitude > 0f ? Mathf.Clamp01(Vector3.Dot(point - a, ab) / ab.sqrMagnitude) : 0f;
            return Vector3.Distance(point, a + ab * t);
        }
    }
}
