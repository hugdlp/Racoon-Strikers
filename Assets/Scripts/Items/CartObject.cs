using System.Collections.Generic;
using Assets.Scripts.Core;
using Assets.Scripts.Match;
using Assets.Scripts.Player;
using UnityEngine;

namespace Assets.Scripts.Items
{
    /// <summary>
    /// Caddie : poussé devant le joueur (X), posé comme bouclier (X à nouveau, ou au bout d'un moment). Son propriétaire
    /// le lance en dashant dedans (qu'il le pousse ou qu'il soit posé). Le palet rebondit dessus comme sur un mur, le décale
    /// un peu et ressort un peu ralenti. Un pétard qui tombe dedans y reste (on peut l'envoyer avec) ; une explosion le détruit.
    /// Lancé, il enferme le premier adversaire qu'il touche ; contre un mur, il se renverse et disparaît.
    /// </summary>
    // Après le PlayerController : le caddie poussé suit la position du joueur de ce pas (sinon il a un pas de retard et saccade)
    [DefaultExecutionOrder(100)]
    public class CartObject : MonoBehaviour
    {
        private enum Mode { Pushed, Placed, Launched, Trapping, Ejected }

        /// <summary>Distance entre le joueur et le centre du caddie poussé</summary>
        private const float PushDistance = 0.75f;
        /// <summary>Distance au centre du caddie lancé à partir de laquelle un adversaire est attrapé</summary>
        private const float TrapRadius = 0.6f;

        public static readonly List<CartObject> All = new();

        private PlayerController _pusher;
        /// <summary>Celui qui l'a sorti : lui seul peut le lancer en dashant dedans</summary>
        private PlayerController _owner;
        private float _launchSpeed;
        /// <summary>Vitesse du caddie qui roule tout seul (roulettes) et sa rotation (°/s)</summary>
        private Vector3 _rollVelocity;
        private float _spin;
        private Vector3 _ejectFrom;
        private CartSettings _settings;
        private Mode _mode;
        private float _modeTime;
        private Rigidbody _rb;
        private BoxCollider _collider;
        private Vector3 _direction;
        private float _travelled;
        private PlayerController _prisoner;
        private bool _vanished;
        private readonly List<Collider> _ignored = new();

        public bool IsPushed => _mode == Mode.Pushed;
        public PlayerController Pusher => _pusher;
        public PlayerController Owner => _owner;
        public bool IsLaunched => _mode == Mode.Launched;
        /// <summary>Le point (au sol) est-il dans le caddie ?</summary>
        public bool Contains(Vector3 point)
        {
            Vector3 local = transform.InverseTransformPoint(point);
            // Un peu de marge : un pétard qui tombe sur le bord atterrit dedans
            const float margin = 0.15f;
            return Mathf.Abs(local.x) <= _settings.width * 0.5f + margin && Mathf.Abs(local.z) <= _settings.length * 0.5f + margin;
        }
        public float SpawnTime { get; private set; }

        public static CartObject Spawn(PlayerController pusher, CartSettings settings)
        {
            var go = new GameObject("Caddie");
            if (MatchController.Instance != null) go.transform.SetParent(MatchController.Instance.transform, false);
            go.layer = 0; // Default : le palet et les joueurs le percutent comme un mur

            Vector3 forward = Flat(pusher.Forward);
            go.transform.SetPositionAndRotation(PushPosition(pusher, forward, settings), Quaternion.LookRotation(forward));

            var cart = go.AddComponent<CartObject>();
            cart._pusher = pusher;
            cart._owner = pusher;
            cart._settings = settings;
            cart._mode = Mode.Pushed;
            cart._modeTime = Time.time;
            cart.SpawnTime = Time.time;

            cart._rb = go.AddComponent<Rigidbody>();
            cart._rb.isKinematic = true;
            cart._rb.interpolation = RigidbodyInterpolation.Interpolate;
            cart._collider = go.AddComponent<BoxCollider>();
            // Du sol (un peu dessous : le centre du palet est à y = 0) jusqu'au haut de la cage
            cart._collider.size = new Vector3(settings.width, settings.height + 0.1f, settings.length);
            cart._collider.center = new Vector3(0f, settings.height * 0.5f - 0.05f, 0f);

            ItemVisuals.CreateCart(go.transform, settings);
            cart.Ignore(pusher.BodyCollider);
            pusher.MoveFactor = settings.pushSpeedFactor;
            pusher.CartDriving = settings;
            return cart;
        }

        void OnEnable()
        {
            All.Add(this);
            GameEvents.PlayerDashed += OnPlayerDashed;
        }

        void OnDisable()
        {
            All.Remove(this);
            GameEvents.PlayerDashed -= OnPlayerDashed;
        }

        void OnDestroy() => ReleasePusher();

        /// <summary>
        /// Le propriétaire dashe dans son caddie (en le poussant, ou posé juste devant lui) : le caddie part tout droit
        /// dans la direction du dash, avec ce qu'il contient (pétard)
        /// </summary>
        private void OnPlayerDashed(PlayerController player)
        {
            if (player != _owner || _vanished || (_mode != Mode.Pushed && _mode != Mode.Placed)) return;
            Vector3 dir = Flat(player.Forward);
            Vector3 toCart = transform.position - player.transform.position;
            toCart.y = 0f;
            bool inReach = _mode == Mode.Pushed
                || (toCart.magnitude <= _settings.launchReach && Vector3.Angle(dir, toCart) <= 60f);
            if (inReach) Launch(dir);
        }

        /// <summary>
        /// Le palet rebondit dessus (il gère lui-même son rebond) : le caddie recule un peu, le palet est un peu ralenti.
        /// Un tir ultra fait exploser le caddie (rebond plus amorti).
        /// </summary>
        void OnCollisionEnter(Collision collision)
        {
            var puck = collision.rigidbody != null ? collision.rigidbody.GetComponent<Assets.Scripts.Puck.PuckController>() : null;
            if (puck == null || _vanished || _mode == Mode.Ejected) return;
            if (puck.IsUltra)
            {
                puck.SlowNextStep(_settings.ultraPuckSlowFactor);
                Explode();
                return;
            }
            puck.SlowNextStep(_settings.puckSlowFactor);

            // Roulettes : le coup donne de l'élan au caddie (et le fait tourner s'il est excentré)
            Vector3 incoming = puck.LastVelocity;
            incoming.y = 0f;
            Vector3 impulse = incoming * _settings.puckImpulse;
            Vector3 contact = collision.contactCount > 0 ? collision.GetContact(0).point : puck.transform.position;
            Vector3 lever = contact - transform.position;
            lever.y = 0f;
            float spin = Vector3.Cross(lever, impulse).y * _settings.spinFactor;
            if (_mode == Mode.Placed)
            {
                _rollVelocity = Vector3.ClampMagnitude(_rollVelocity + impulse, _settings.maxRollSpeed);
                _spin = Mathf.Clamp(_spin + spin, -720f, 720f);
            }
            else if (_mode == Mode.Pushed && _pusher != null)
            {
                // Le pousseur encaisse le choc avec son caddie : tout l'attelage recule
                _pusher.Body.linearVelocity += impulse * 0.6f;
            }
        }

        /// <summary>Un joueur qui fonce dans le caddie posé le pousse (il a des roulettes)</summary>
        void OnCollisionStay(Collision collision)
        {
            if (_mode != Mode.Placed || collision.rigidbody == null) return;
            var player = collision.rigidbody.GetComponent<PlayerController>();
            if (player == null) return;
            Vector3 v = player.Body.linearVelocity;
            v.y = 0f;
            Vector3 toCart = transform.position - player.transform.position;
            toCart.y = 0f;
            if (Vector3.Dot(v, toCart) <= 0f) return;
            Vector3 target = v * _settings.playerPush;
            _rollVelocity = Vector3.ClampMagnitude(Vector3.MoveTowards(_rollVelocity, target, 30f * Time.fixedDeltaTime), _settings.maxRollSpeed);
        }

        /// <summary>Le caddie posé roule sur son élan, tourne, ralentit et rebondit sur les murs</summary>
        private void UpdateRolling()
        {
            float dt = Time.fixedDeltaTime;
            if (_rollVelocity.sqrMagnitude < 0.0004f && Mathf.Abs(_spin) < 1f)
            {
                _rollVelocity = Vector3.zero;
                _spin = 0f;
                return;
            }

            Vector3 step = _rollVelocity * dt;
            if (step.sqrMagnitude > 0f)
            {
                Vector3 center = transform.position + Vector3.up * _collider.center.y;
                Vector3 halfExtents = new Vector3(_settings.width * 0.5f, 0.15f, _settings.length * 0.5f);
                if (Physics.BoxCast(center, halfExtents, step.normalized, out var hit, transform.rotation, step.magnitude, CanProjectile.WallMask, QueryTriggerInteraction.Ignore)
                    && hit.collider != _collider)
                {
                    Vector3 normal = new Vector3(hit.normal.x, 0f, hit.normal.z).normalized;
                    _rollVelocity = Vector3.Reflect(_rollVelocity, normal) * _settings.wallBounce;
                    _spin *= -_settings.wallBounce;
                    step = Vector3.zero;
                }
            }

            _rb.MovePosition(transform.position + step);
            _rb.MoveRotation(Quaternion.AngleAxis(_spin * dt, Vector3.up) * transform.rotation);
            _rollVelocity = Vector3.MoveTowards(_rollVelocity, Vector3.zero, _settings.rollDeceleration * dt);
            _spin = Mathf.MoveTowards(_spin, 0f, _settings.rollDeceleration * 60f * dt);
        }

        /// <summary>Tir ultra : le caddie vole en éclats (explosion visuelle, sans dégâts)</summary>
        private void Explode()
        {
            _vanished = true;
            ReleasePusher();
            GameEvents.RaiseItemExploded(ItemKind.Cart, transform.position, 0.9f);
            Destroy(gameObject);
        }

        /// <summary>Touché par une conserve : il est éjecté (s'envole en tournant dans la direction du coup, puis disparaît)</summary>
        public void EjectBy(Vector3 direction)
        {
            if (_vanished || _mode == Mode.Ejected) return;
            ReleasePusher();
            _direction = Flat(direction);
            _ejectFrom = transform.position;
            _collider.enabled = false;
            _mode = Mode.Ejected;
            _modeTime = Time.time;
        }

        void FixedUpdate()
        {
            switch (_mode)
            {
                case Mode.Pushed:
                    if (_pusher == null || _pusher.IsEjected || _pusher.State == PlayerState.KO || Time.time - _modeTime > _settings.maxPushTime)
                    {
                        Place();
                        return;
                    }
                    Vector3 forward = Flat(_pusher.Forward);
                    _rb.MovePosition(PushPosition(_pusher, forward, _settings));
                    _rb.MoveRotation(Quaternion.LookRotation(forward));
                    break;

                case Mode.Launched:
                    UpdateLaunched();
                    break;

                case Mode.Trapping:
                    if (_prisoner == null || !_prisoner.IsTrapped) Despawn();
                    break;

                case Mode.Placed:
                    if (Time.time - _modeTime > _settings.placedLifetime) Despawn();
                    else UpdateRolling();
                    break;

                case Mode.Ejected:
                    float u = Mathf.Clamp01((Time.time - _modeTime) / Mathf.Max(0.05f, _settings.ejectTime));
                    Vector3 position = _ejectFrom + _direction * (_settings.ejectDistance * (1f - (1f - u) * (1f - u)));
                    position.y = _ejectFrom.y + _settings.ejectHeight * Mathf.Sin(u * Mathf.PI * 0.8f);
                    _rb.MovePosition(position);
                    _rb.MoveRotation(Quaternion.AngleAxis(-720f * u, Vector3.Cross(Vector3.up, _direction)) * Quaternion.LookRotation(_direction));
                    if (u >= 1f) Despawn();
                    break;
            }
        }

        /// <summary>Distance au premier vrai mur dans cette direction (les caddies ne comptent pas), ou -1</summary>
        public static float WallDistance(Vector3 from, Vector3 direction, float maxDistance)
        {
            float best = -1f;
            foreach (var hit in Physics.RaycastAll(from, direction, maxDistance, CanProjectile.WallMask, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.GetComponentInParent<CartObject>() != null) continue;
                if (best < 0f || hit.distance < best) best = hit.distance;
            }
            return best;
        }

        /// <summary>Devant le joueur, raccourci contre un mur (le caddie ne rentre pas dans le décor)</summary>
        private static Vector3 PushPosition(PlayerController pusher, Vector3 forward, CartSettings settings)
        {
            // Position physique du joueur à ce pas (pas celle interpolée de l'affichage)
            Vector3 from = pusher.Body != null ? pusher.Body.position : pusher.transform.position;
            float distance = PushDistance;
            float reach = PushDistance + settings.length * 0.5f;
            float wall = WallDistance(from, forward, reach);
            if (wall >= 0f) distance = Mathf.Max(0.3f, wall - settings.length * 0.5f - 0.05f);
            Vector3 position = from + forward * distance;
            position.y = 0f;
            return position;
        }

        private void UpdateLaunched()
        {
            float step = _launchSpeed * Time.fixedDeltaTime;
            Vector3 center = transform.position + Vector3.up * _collider.center.y;
            Vector3 halfExtents = new Vector3(_settings.width * 0.5f, 0.15f, _settings.length * 0.5f);

            // Adversaire touché : il est enfermé dedans
            foreach (var player in PlayerController.All)
            {
                if (player == _owner || player.IsTrapped || !player.CanBeEjected) continue;
                if (_owner != null && player.TeamIndex >= 0 && player.TeamIndex == _owner.TeamIndex) continue;
                Vector3 offset = player.transform.position - (transform.position + _direction * step);
                offset.y = 0f;
                if (offset.magnitude > TrapRadius) continue;
                Trap(player);
                return;
            }

            // Mur : il se renverse et disparaît
            if (Physics.BoxCast(center, halfExtents, _direction, out _, transform.rotation, step, CanProjectile.WallMask, QueryTriggerInteraction.Ignore))
            {
                Despawn();
                return;
            }

            _rb.MovePosition(transform.position + _direction * step);
            _travelled += step;
            // Bout de course : il s'arrête là et sert de bouclier
            if (_travelled >= _settings.launchRange) Place();
        }

        /// <summary>Pose le caddie là où il est : il devient un mur pour le palet pendant quelques secondes</summary>
        public void Place()
        {
            if (_mode == Mode.Placed || _vanished) return;
            if (_pusher != null && _pusher.Body != null)
            {
                Vector3 v = _pusher.Body.linearVelocity;
                v.y = 0f;
                _rollVelocity = v;
            }
            ReleasePusher();
            _mode = Mode.Placed;
            _modeTime = Time.time;
        }

        private void Launch(Vector3 direction)
        {
            ReleasePusher(keepIgnored: true);
            // Le lanceur ne se cogne pas dans son caddie en dashant derrière
            Ignore(_owner != null ? _owner.BodyCollider : null);
            transform.rotation = Quaternion.LookRotation(direction);
            _direction = direction;
            // Chocolat : le dash l'envoie plus fort
            _launchSpeed = _settings.launchSpeed * (_owner != null ? _owner.ShootBoost : 1f);
            _mode = Mode.Launched;
            _modeTime = Time.time;
            _travelled = 0f;
        }

        private void Trap(PlayerController player)
        {
            _mode = Mode.Trapping;
            _prisoner = player;
            Ignore(player.BodyCollider);
            // Le joueur est mis dans la cage
            Vector3 inside = transform.position;
            inside.y = player.transform.position.y;
            player.PlaceInside(inside);
            player.Imprison(_settings.trapTime, _settings.mashReduce);
            GameEvents.RaiseItemHit(_owner, player, ItemKind.Cart);
        }

        /// <summary>Le caddie disparaît dans un nuage (fin de vie, mur, prisonnier libéré)</summary>
        public void Despawn()
        {
            if (_vanished) return;
            _vanished = true;
            GameEvents.RaiseItemDespawned(ItemKind.Cart, transform.position);
            Destroy(gameObject);
        }

        /// <summary>Le pousseur retrouve sa vitesse et n'a plus le caddie</summary>
        private void ReleasePusher(bool keepIgnored = false)
        {
            if (_pusher == null) return;
            _pusher.MoveFactor = 1f;
            _pusher.CartDriving = null;
            if (_pusher.Items != null && _pusher.Items.Cart == this) _pusher.Items.Cart = null;
            if (!keepIgnored) Unignore(_pusher.BodyCollider);
            _pusher = null;
        }

        private void Ignore(Collider other)
        {
            if (other == null || _collider == null || _ignored.Contains(other)) return;
            Physics.IgnoreCollision(_collider, other, true);
            _ignored.Add(other);
        }

        private void Unignore(Collider other)
        {
            if (other == null || _collider == null || !_ignored.Contains(other)) return;
            Physics.IgnoreCollision(_collider, other, false);
            _ignored.Remove(other);
        }

        private static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude > 0.0001f ? v.normalized : Vector3.forward;
        }

        /// <summary>Nouveau match : plus de caddie</summary>
        public static void ClearAll()
        {
            foreach (var cart in All.ToArray())
                if (cart != null)
                {
                    cart._vanished = true;
                    Destroy(cart.gameObject);
                }
            All.Clear();
        }
    }
}
