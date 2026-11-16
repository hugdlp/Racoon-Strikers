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

        public static CanProjectile Launch(PlayerController thrower, Vector3 direction, CanThrowerSettings settings)
        {
            direction.y = 0f;
            direction = direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector3.right;

            var go = new GameObject("Conserve lancée");
            go.transform.position = thrower.transform.position + direction * 0.35f;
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

            // Adversaire sur le trajet de ce pas : éjecté
            foreach (var player in PlayerController.All)
            {
                if (player == _thrower || !player.CanBeEjected) continue;
                if (_thrower != null && player.TeamIndex >= 0 && player.TeamIndex == _thrower.TeamIndex) continue;
                if (DistanceToSegment(player.transform.position, from, to) > _settings.hitRadius) continue;
                Hit(player);
                return;
            }

            if (Physics.SphereCast(from, WallProbeRadius, _direction, out var wallHit, step, WallMask, QueryTriggerInteraction.Ignore))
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
