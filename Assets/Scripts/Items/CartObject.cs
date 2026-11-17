using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Core;
using Assets.Scripts.Match;
using Assets.Scripts.Player;
using UnityEngine;

namespace Assets.Scripts.Items
{
    /// <summary>
    /// Caddie : une monture à roulettes.
    /// <list type="bullet">
    /// <item>Piloté : X le sort et on monte dessus ; n'importe qui peut monter sur un caddie libre (X près de la poignée, une flèche
    /// l'indique). Le pilote le lâche avec X (il garde son élan) ou l'envoie droit devant en tirant (ou en dashant).</item>
    /// <item>Libre : il roule sur son élan et freine (roulettes), garde son orientation et tourne un peu selon les coups.
    /// Un tir ou un dash dedans l'envoie dans la direction où regarde le joueur (comme un coup de pied). Le palet rebondit
    /// dessus et le fait rouler. Contre un mur il s'arrête.</item>
    /// <item>Envoyé assez vite, il enferme le premier adversaire touché et continue sa route avec lui : le prisonnier sort
    /// en martelant, ou le caddie s'arrête, ou il tape un mur et le prisonnier est éjecté.</item>
    /// <item>Il casse au bout de 3 coups de raton ou 3 coups de palet ; un tir ultra le casse d'un coup, une explosion aussi.</item>
    /// </list>
    /// </summary>
    // Après le PlayerController : le caddie piloté suit la position du joueur de ce pas (sinon il a un pas de retard et saccade)
    [DefaultExecutionOrder(100)]
    public class CartObject : MonoBehaviour
    {
        private enum Mode { Pushed, Free, Ejected }

        /// <summary>Distance entre le joueur et le centre du caddie piloté</summary>
        private const float PushDistance = 0.75f;
        /// <summary>Distance au bord du caddie à partir de laquelle un adversaire est attrapé (le caddie le pousse avant que son centre y soit)</summary>
        private const float TrapReach = 0.4f;
        /// <summary>Un dash qui a commencé il y a moins que ça compte comme un coup (le dash s'arrête au contact)</summary>
        private const float DashKickWindow = 0.4f;
        /// <summary>Un même joueur ne frappe pas deux fois de suite le caddie avec le même coup</summary>
        private const float KickCooldown = 0.3f;

        public static readonly List<CartObject> All = new();

        private CartSettings _settings;
        private Mode _mode;
        private Rigidbody _rb;
        private BoxCollider _collider;
        private Transform _visual;
        private PlayerController _pilot;
        /// <summary>Dernier raton qui l'a frappé ou envoyé : ses adversaires se font enfermer</summary>
        private PlayerController _lastKicker;
        private readonly Dictionary<PlayerController, float> _lastKickTimes = new();
        private Vector3 _velocity;
        private float _spin;
        private PlayerController _prisoner;
        private int _raccoonHits;
        private int _puckHits;
        private float _lastPuckHitTime = -10f;
        private bool _vanished;
        private readonly List<Collider> _ignored = new();
        /// <summary>Collisions coupées avec le pilote qui vient de poser / d'envoyer le caddie (ou le prisonnier qui sort), rétablies dès qu'ils ne se chevauchent plus</summary>
        private readonly List<Collider> _ignoredUntilClear = new();

        // Éjection par une conserve
        private Vector3 _ejectFrom;
        private Vector3 _ejectDirection;
        private float _ejectTime;

        // Visuel : tremble quand on le frappe, et se tord un peu à chaque coup
        private Quaternion _bend = Quaternion.identity;
        private float _wobbleTime = -1f;
        private float _wobbleStrength;

        // Monture : flèche au-dessus de la poignée, aide des touches
        private Transform _arrow;
        private PlayerController _arrowFor;

        public float SpawnTime { get; private set; }
        /// <summary>Moment où le pilote actuel est monté</summary>
        public float MountTime { get; private set; }
        public bool IsPushed => _mode == Mode.Pushed;
        public PlayerController Pilot => _pilot;
        public PlayerController Prisoner => _prisoner;
        public Vector3 Velocity => _velocity;

        /// <summary>Poignée (barre rouge, à l'arrière), au sol</summary>
        public Vector3 HandlePoint
        {
            get
            {
                Vector3 point = transform.position - Flat(transform.forward) * (_settings.length * 0.5f + 0.1f);
                point.y = 0f;
                return point;
            }
        }

        /// <summary>Le point (au sol) est-il dans le caddie ?</summary>
        public bool Contains(Vector3 point)
        {
            Vector3 local = transform.InverseTransformPoint(point);
            // Un peu de marge : un pétard qui tombe sur le bord atterrit dedans
            const float margin = 0.15f;
            return Mathf.Abs(local.x) <= _settings.width * 0.5f + margin && Mathf.Abs(local.z) <= _settings.length * 0.5f + margin;
        }

        #region Apparition, monture
        /// <summary>X avec un caddie en main : il apparaît devant le joueur, qui monte dessus</summary>
        public static CartObject Spawn(PlayerController pilot, CartSettings settings)
        {
            // Trop de caddies sur le terrain : les plus vieux cassent
            var others = All.Where(c => c != null && !c._vanished).OrderBy(c => c.SpawnTime).ToList();
            int max = Mathf.Max(1, Mathf.RoundToInt(settings.maxCarts));
            for (int i = 0; i <= others.Count - max; i++) others[i].Break();

            var go = new GameObject("Caddie");
            if (MatchController.Instance != null) go.transform.SetParent(MatchController.Instance.transform, false);
            go.layer = 0; // Default : le palet et les joueurs le percutent comme un mur

            Vector3 forward = Flat(pilot.Forward);
            // Le caddie n'existe pas encore : tous les caddies du terrain comptent comme des murs
            go.transform.SetPositionAndRotation(PushPosition(pilot, forward, settings, null), Quaternion.LookRotation(forward));

            var cart = go.AddComponent<CartObject>();
            cart._settings = settings;
            cart.SpawnTime = Time.time;
            cart._rb = go.AddComponent<Rigidbody>();
            cart._rb.isKinematic = true;
            cart._rb.interpolation = RigidbodyInterpolation.Interpolate;
            cart._collider = go.AddComponent<BoxCollider>();
            // Du sol (un peu dessous : le centre du palet est à y = 0) jusqu'au haut de la cage
            cart._collider.size = new Vector3(settings.width, settings.height + 0.1f, settings.length);
            cart._collider.center = new Vector3(0f, settings.height * 0.5f - 0.05f, 0f);
            cart._visual = ItemVisuals.CreateCart(go.transform, settings).transform;
            cart._arrow = ItemVisuals.CreateMountArrow(go.transform, settings.mountArrowColor).transform;
            cart._arrow.gameObject.SetActive(false);

            cart.Mount(pilot, snap: false);
            return cart;
        }

        /// <summary>Caddie sur lequel ce joueur peut monter maintenant (le plus proche), ou null</summary>
        public static CartObject FindMountable(PlayerController player)
        {
            CartObject best = null;
            float bestDistance = float.MaxValue;
            foreach (var cart in All)
            {
                if (cart == null || !cart.CanBeMountedBy(player)) continue;
                float distance = FlatDistance(player.transform.position, cart.HandlePoint);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = cart;
                }
            }
            return best;
        }

        public bool CanBeMountedBy(PlayerController player)
        {
            if (_vanished || _mode != Mode.Free || _prisoner != null || player == null) return false;
            if (_velocity.magnitude > _settings.mountMaxSpeed) return false;
            if (player.CartDriving != null || player.IsTrapped || player.IsEjected || player.State != PlayerState.Default) return false;
            return FlatDistance(player.transform.position, HandlePoint) <= _settings.mountReach;
        }

        /// <summary>Le joueur monte dessus (poignée en main) : il le pilote</summary>
        public void Mount(PlayerController player, bool snap = true)
        {
            if (player == null || _vanished) return;
            _pilot = player;
            _mode = Mode.Pushed;
            MountTime = Time.time;
            _velocity = Vector3.zero;
            _spin = 0f;
            // Piloter n'est pas envoyer : le frappeur d'avant (un adversaire, peut-être) est oublié, sinon le pilote qui
            // pose ce caddie en roulant se faisait enfermer dedans. Seul un vrai coup (Kick : tir, dash, envoi) le réarme.
            _lastKicker = null;
            _ignoredUntilClear.Remove(player.BodyCollider);
            Ignore(player.BodyCollider);
            if (snap)
            {
                // Il se met derrière la poignée, dans l'axe du caddie
                Vector3 forward = Flat(transform.forward);
                Vector3 position = transform.position - forward * PushDistance;
                position.y = player.transform.position.y;
                player.SnapTo(position, forward);
            }
            player.MoveFactor = _settings.pushSpeedFactor;
            player.CartDriving = _settings;
            if (player.Items != null) player.Items.Cart = this;
        }

        /// <summary>Le pilote lâche la poignée (X) : le caddie continue sur son élan</summary>
        public void Dismount()
        {
            if (_mode != Mode.Pushed) return;
            Vector3 velocity = _pilot != null && _pilot.Body != null ? Flat3(_pilot.Body.linearVelocity) : Vector3.zero;
            ReleasePilot();
            _mode = Mode.Free;
            _velocity = velocity;
        }

        /// <summary>Le pilote tire (ou dashe) : le caddie part droit devant</summary>
        public void LaunchByPilot()
        {
            if (_mode != Mode.Pushed || _pilot == null) return;
            var pilot = _pilot;
            Vector3 direction = Flat(transform.forward);
            ReleasePilot();
            _mode = Mode.Free;
            // Frappé dans l'axe, par l'arrière : pas de rotation
            Kick(pilot, direction * (_settings.launchSpeed * pilot.ShootBoost), transform.position - direction * _settings.length * 0.5f);
        }
        #endregion

        void OnEnable()
        {
            All.Add(this);
            GameEvents.PlayerSwung += OnPlayerSwung;
        }

        void OnDisable()
        {
            All.Remove(this);
            GameEvents.PlayerSwung -= OnPlayerSwung;
        }

        void OnDestroy()
        {
            ReleasePilot();
            FreePrisoner(place: false);
        }

        #region Coups
        /// <summary>Coup de batte : envoyé comme par un pilote (prison possible), compte un coup de raton pour l'usure</summary>
        public void BatHit(PlayerController batter, Vector3 velocity, Vector3 contact) => Kick(batter, velocity, contact);

        /// <summary>Un joueur tire à côté du caddie : un coup de pied dedans, il part là où regarde le joueur</summary>
        private void OnPlayerSwung(PlayerController player, float power01)
        {
            if (_vanished || _mode == Mode.Ejected || player == null || player == _pilot || player == _prisoner) return;
            Vector3 from = player.transform.position;
            from.y = transform.position.y + _collider.center.y;
            Vector3 closest = _collider.ClosestPoint(from);
            Vector3 toCart = Flat3(closest - from);
            if (toCart.magnitude > _settings.kickReach) return;
            Vector3 facing = Flat(player.Forward);
            if (toCart.sqrMagnitude > 0.0001f && Vector3.Angle(facing, toCart) > 80f) return;
            float speed = Mathf.Lerp(_settings.kickSpeedMin, _settings.kickSpeedMax, power01) * player.ShootBoost;
            Kick(player, facing * speed, closest);
        }

        /// <summary>
        /// Coup de raton (tir, dash, envoi par le pilote) : le caddie part à cette vitesse en gardant son orientation,
        /// avec un peu de rotation selon où il est frappé. Compte pour l'usure (casse au 3e).
        /// </summary>
        private void Kick(PlayerController kicker, Vector3 velocity, Vector3 contact)
        {
            if (_vanished || _mode == Mode.Ejected) return;
            if (kicker != null)
            {
                if (_lastKickTimes.TryGetValue(kicker, out float last) && Time.time - last < KickCooldown) return;
                _lastKickTimes[kicker] = Time.time;
            }
            // Frappé dans les mains de son pilote : il le lui arrache
            if (_mode == Mode.Pushed)
            {
                ReleasePilot();
                _mode = Mode.Free;
            }

            _raccoonHits++;
            if (_raccoonHits >= Mathf.RoundToInt(_settings.hitsToBreak))
            {
                Break();
                return;
            }

            velocity.y = 0f;
            _velocity = velocity;
            Vector3 lever = Flat3(contact - transform.position);
            float spin = velocity.sqrMagnitude > 0.0001f ? Vector3.Cross(lever, velocity.normalized).y * _settings.kickSpin : 0f;
            _spin = Mathf.Clamp(spin, -540f, 540f);
            _lastKicker = kicker;
            // Le frappeur ne se cogne pas dans le caddie qui part
            if (kicker != null) IgnoreUntilClear(kicker.BodyCollider);
            Hurt(0.6f);
            GameEvents.RaiseItemBounced(ItemKind.Cart, transform.position);
        }

        void OnCollisionEnter(Collision collision)
        {
            if (_vanished || _mode == Mode.Ejected || collision.rigidbody == null) return;

            // Dash dedans : un coup de pied
            var player = collision.rigidbody.GetComponent<PlayerController>();
            if (player != null)
            {
                bool dashing = player.State == PlayerState.Dashing || player.State == PlayerState.Gliding || Time.time - player.LastDashTime < DashKickWindow;
                if (player != _pilot && player != _prisoner && dashing)
                {
                    Vector3 contact = collision.contactCount > 0 ? collision.GetContact(0).point : player.transform.position;
                    Kick(player, Flat(player.Forward) * (_settings.dashKickSpeed * player.ShootBoost), contact);
                }
                return;
            }

            var puck = collision.rigidbody.GetComponent<Assets.Scripts.Puck.PuckController>();
            if (puck == null) return;
            // Tir ultra : il vole en éclats, le palet rebondit dessus plus amorti
            if (puck.IsUltra)
            {
                puck.SlowNextStep(_settings.ultraPuckSlowFactor);
                Break();
                return;
            }
            puck.SlowNextStep(_settings.puckSlowFactor);

            // Roulettes : le coup donne de l'élan au caddie (et le fait tourner s'il est excentré)
            Vector3 impulse = Flat3(puck.LastVelocity) * _settings.puckImpulse;
            Vector3 point = collision.contactCount > 0 ? collision.GetContact(0).point : puck.transform.position;
            float spin = Vector3.Cross(Flat3(point - transform.position), impulse).y * _settings.spinFactor;
            if (_mode == Mode.Free)
            {
                // Un palet peut pousser le caddie jusqu'à une vitesse max, mais ne freine pas un caddie envoyé plus vite
                float max = Mathf.Max(_settings.maxRollSpeed, _velocity.magnitude);
                _velocity = Vector3.ClampMagnitude(_velocity + impulse, max);
                _spin = Mathf.Clamp(_spin + spin, -720f, 720f);
            }
            else if (_mode == Mode.Pushed && _pilot != null)
            {
                // Le pilote encaisse le choc avec son caddie : tout l'attelage recule
                _pilot.Body.linearVelocity += impulse * 0.6f;
            }

            // Usure : seulement un vrai coup (pas un pinch ni un palet qui frotte), et pas deux fois pour le même choc
            float impactSpeed = Flat3(puck.LastVelocity).magnitude;
            if (impactSpeed < _settings.puckHitMinSpeed || Time.time - _lastPuckHitTime < 0.25f) return;
            _lastPuckHitTime = Time.time;
            _puckHits++;
            if (_puckHits >= Mathf.RoundToInt(_settings.puckHitsToBreak)) Break();
            else Hurt(0.4f);
        }

        /// <summary>Un joueur qui marche dans le caddie libre le pousse (il a des roulettes)</summary>
        void OnCollisionStay(Collision collision)
        {
            if (_mode != Mode.Free || collision.rigidbody == null) return;
            var player = collision.rigidbody.GetComponent<PlayerController>();
            if (player == null || player == _prisoner) return;
            // Ce qu'il essaie de faire (après le contact, sa vitesse réelle est déjà nulle : il ne pousserait jamais)
            Vector3 v = player.DesiredVelocity;
            Vector3 toCart = Flat3(transform.position - player.transform.position);
            if (Vector3.Dot(v, toCart) <= 0f) return;
            Vector3 target = v * _settings.playerPush;
            if (_velocity.magnitude >= target.magnitude) return;
            _velocity = Vector3.MoveTowards(_velocity, target, 30f * Time.fixedDeltaTime);
        }
        #endregion

        void FixedUpdate()
        {
            if (_vanished) return;
            // Tombé dans un but (envoyé, roulé ou poussé) : il disparaît (pouf), le prisonnier est relâché dans son camp.
            // Il bouchait le but et gênait la mise en jeu
            if (_mode != Mode.Ejected && InGoal())
            {
                Despawn();
                return;
            }
            switch (_mode)
            {
                case Mode.Pushed:
                    if (_pilot == null || _pilot.IsEjected || _pilot.IsTrapped || _pilot.State == PlayerState.KO)
                    {
                        Dismount();
                        return;
                    }
                    Vector3 forward = Flat(_pilot.Forward);
                    _rb.MovePosition(PushPosition(_pilot, forward, _settings, this));
                    _rb.MoveRotation(Quaternion.LookRotation(forward));
                    break;

                case Mode.Free:
                    if (_prisoner != null && (!_prisoner.IsTrapped || _prisoner.IsEjected)) FreePrisoner(place: !_prisoner.IsEjected);
                    UpdateMotion();
                    if (_prisoner != null)
                    {
                        Vector3 inside = _rb.position;
                        inside.y = _prisoner.transform.position.y;
                        _prisoner.PlaceInside(inside);
                    }
                    break;

                case Mode.Ejected:
                    float u = Mathf.Clamp01((Time.time - _ejectTime) / Mathf.Max(0.05f, _settings.ejectTime));
                    Vector3 position = _ejectFrom + _ejectDirection * (_settings.ejectDistance * (1f - (1f - u) * (1f - u)));
                    position.y = _ejectFrom.y + _settings.ejectHeight * Mathf.Sin(u * Mathf.PI * 0.8f);
                    _rb.MovePosition(position);
                    _rb.MoveRotation(Quaternion.AngleAxis(-720f * u, Vector3.Cross(Vector3.up, _ejectDirection)) * Quaternion.LookRotation(_ejectDirection));
                    if (u >= 1f) Despawn();
                    break;
            }

            // Le joueur qui l'a posé, frappé ou qui en sort le percute de nouveau dès qu'ils ne se chevauchent plus
            // (avant : il fallait s'éloigner d'un mètre, on traversait le caddie en restant tout près)
            for (int i = _ignoredUntilClear.Count - 1; i >= 0; i--)
            {
                var other = _ignoredUntilClear[i];
                if (other == null || !Overlaps(other))
                {
                    _ignoredUntilClear.RemoveAt(i);
                    if (other != null && (_pilot == null || other != _pilot.BodyCollider) && (_prisoner == null || other != _prisoner.BodyCollider))
                        Unignore(other);
                }
            }
        }

        /// <summary>Le caddie libre roule sur son élan : enferme un adversaire, s'arrête contre les murs, freine</summary>
        private static readonly Collider[] _goalOverlaps = new Collider[8];

        /// <summary>Le centre du caddie est dans le trigger d'un but (il y est entré en roulant ou poussé)</summary>
        private bool InGoal()
        {
            Vector3 center = transform.position + Vector3.up * _collider.center.y;
            int count = Physics.OverlapSphereNonAlloc(center, 0.1f, _goalOverlaps, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++)
                if (_goalOverlaps[i] != null && _goalOverlaps[i].isTrigger && _goalOverlaps[i].GetComponent<Assets.Scripts.Match.GoalTriggerNotifier>() != null) return true;
            return false;
        }

        private void UpdateMotion()
        {
            float dt = Time.fixedDeltaTime;
            // Déjà un peu dans un mur (posé ou envoyé collé au mur, coin rentré en tournant) : on l'en sort d'abord.
            // Le BoxCast plus bas ignore ce qu'il chevauche au départ (distance 0) : sans ça il traversait le mur.
            Vector3 push = Depenetrate();
            float speed = _velocity.magnitude;
            // Le frappeur ne compte que tant que l'élan de son coup dure : une poussée à pied, l'élan gardé en posant
            // ou un palet qui fait rouler un vieux caddie n'enferment personne
            if (speed < _settings.trapMinSpeed) _lastKicker = null;
            if (speed < 0.02f && Mathf.Abs(_spin) < 1f)
            {
                _velocity = Vector3.zero;
                _spin = 0f;
                if (push != Vector3.zero) _rb.MovePosition(transform.position + push);
                return;
            }

            Vector3 step = _velocity * dt;

            // Envoyé assez vite : il ramasse le premier adversaire de celui qui l'a frappé
            if (_prisoner == null && _lastKicker != null && speed >= _settings.trapMinSpeed)
            {
                foreach (var player in PlayerController.All)
                {
                    if (player == null || player == _lastKicker || player.IsTrapped || !player.CanBeEjected) continue;
                    if (player.TeamIndex >= 0 && player.TeamIndex == _lastKicker.TeamIndex) continue;
                    // Au contact du caddie, ou juste devant lui (il arrive)
                    Vector3 at = player.transform.position;
                    at.y = transform.position.y + _collider.center.y;
                    Vector3 closest = _collider.ClosestPoint(at - step);
                    if (FlatDistance(closest, at - step) > TrapReach) continue;
                    Trap(player);
                    break;
                }
            }

            if (step.sqrMagnitude > 0f)
            {
                Vector3 center = transform.position + push + Vector3.up * _collider.center.y;
                Vector3 halfExtents = new Vector3(_settings.width * 0.5f, 0.15f, _settings.length * 0.5f);
                RaycastHit? wall = null;
                foreach (var hit in Physics.BoxCastAll(center, halfExtents, step.normalized, transform.rotation, step.magnitude, CanProjectile.WallMask, QueryTriggerInteraction.Ignore))
                {
                    if (hit.collider == _collider || hit.distance <= 0f) continue;
                    if (wall == null || hit.distance < wall.Value.distance) wall = hit;
                }
                if (wall != null)
                {
                    Vector3 normal = Flat3(wall.Value.normal);
                    normal = normal.sqrMagnitude > 0.0001f ? normal.normalized : -step.normalized;
                    float impact = Mathf.Max(0f, Vector3.Dot(_velocity, -normal));
                    // Il tape le mur avec quelqu'un dedans : le prisonnier est éjecté par-dessus
                    if (_prisoner != null && impact >= _settings.crashEjectSpeed) EjectPrisoner(step.normalized);
                    if (impact >= 4f) GameEvents.RaiseItemWallHit(ItemKind.Cart, wall.Value.point);
                    _velocity = Vector3.Reflect(_velocity, normal) * _settings.wallBounce;
                    _spin *= -_settings.wallBounce;
                    // Avance jusqu'au mur sans le traverser
                    step = step.normalized * Mathf.Max(0f, wall.Value.distance - 0.01f);
                }
            }

            _rb.MovePosition(transform.position + push + step);
            _rb.MoveRotation(Quaternion.AngleAxis(_spin * dt, Vector3.up) * transform.rotation);
            _velocity = Vector3.MoveTowards(_velocity, Vector3.zero, _settings.rollDeceleration * dt);
            _spin = Mathf.MoveTowards(_spin, 0f, _settings.rollDeceleration * 60f * dt);
        }

        /// <summary>
        /// Sort le caddie libre des murs qu'il chevauche déjà (seulement à l'horizontale : le sol ne compte pas) et
        /// amortit l'élan qui va dans le mur, comme un rebond. Rend le déplacement à ajouter à ce pas.
        /// </summary>
        private Vector3 Depenetrate()
        {
            Vector3 push = Vector3.zero;
            if (_collider == null || !_collider.enabled) return push;
            // Pose testée un peu au-dessus du sol : le bas du collider est 0.1 sous le sol (sol à y = 0),
            // il chevauche toujours le sol et ce n'est pas un mur
            Vector3 position = _rb.position + Vector3.up * 0.12f;
            Quaternion rotation = _rb.rotation;
            Vector3 boxCenter = position + rotation * _collider.center;
            foreach (var other in Physics.OverlapBox(boxCenter, _collider.size * 0.5f, rotation, CanProjectile.WallMask, QueryTriggerInteraction.Ignore))
            {
                // Les autres caddies ne sont pas des murs ici (ils se repoussent déjà par le BoxCast)
                if (other == _collider || other.GetComponentInParent<CartObject>() != null) continue;
                if (!Physics.ComputePenetration(_collider, position + push, rotation, other, other.transform.position, other.transform.rotation, out Vector3 direction, out float depth)) continue;
                Vector3 flat = Flat3(direction);
                // Contact surtout vertical (bord du sol, marche) : ignoré
                if (flat.sqrMagnitude < 0.25f || depth < 0.005f) continue;
                flat.Normalize();
                // Sortie la plus courte : juste tant qu'il est à moins de la moitié dans le mur. PushPosition mesure toute
                // la largeur du caddie, donc il n'entre que de quelques centimètres (coin qui tourne, pilote collé au mur)
                push += flat * depth;
                float into = Vector3.Dot(_velocity, -flat);
                if (into > 0f)
                {
                    // Comme un choc contre le mur : le prisonnier est éjecté, l'élan rebondit
                    if (_prisoner != null && into >= _settings.crashEjectSpeed) EjectPrisoner(-flat);
                    _velocity = Vector3.Reflect(_velocity, flat) * _settings.wallBounce;
                    _spin *= -_settings.wallBounce;
                }
            }
            return push;
        }

        #region Prison
        private void Trap(PlayerController player)
        {
            // Un pilote attrapé lâche son caddie
            if (player.Items != null && player.Items.Cart != null && player.Items.Cart != this) player.Items.Cart.Dismount();
            _prisoner = player;
            Ignore(player.BodyCollider);
            player.Imprison(_settings.trapTime, _settings.mashReduce);
            _velocity *= _settings.trapSlowFactor;
            GameEvents.RaiseItemHit(_lastKicker, player, ItemKind.Cart);
            // Un envoi n'enferme qu'une fois : sinon le prisonnier qui sort en martelant était aussitôt ré-enfermé
            // par le même caddie, qui roule encore vite
            _lastKicker = null;
        }

        /// <summary>Le caddie tape un mur avec le prisonnier : il est éjecté (comme par la conserve)</summary>
        private void EjectPrisoner(Vector3 direction)
        {
            var prisoner = _prisoner;
            if (prisoner == null) return;
            _prisoner = null;
            if (!prisoner.CanBeEjected)
            {
                prisoner.EndTrap();
                return;
            }
            var can = ItemsTuningController.Config.canThrower;
            prisoner.Eject(direction, can.knockbackSpeed, can.knockbackTime, can.outTime, can.removeFromPlay, can.respawnImmunity,
                () => MatchController.Instance != null ? MatchController.Instance.GetRespawn(prisoner) : (prisoner.transform.position, -direction),
                can.flightHeight);
            IgnoreUntilClear(prisoner.BodyCollider);
        }

        /// <summary>Le prisonnier sort (il a fini de se débattre, ou le caddie casse) : posé à côté du caddie, dans son camp</summary>
        private void FreePrisoner(bool place)
        {
            var prisoner = _prisoner;
            if (prisoner == null) return;
            _prisoner = null;
            prisoner.EndTrap();
            if (!place || prisoner.IsEjected || _settings == null) return;

            Vector3 center = transform.position;
            Vector3 right = Flat(transform.right);
            Vector3 forward = Flat(transform.forward);
            float side = _settings.width * 0.5f + 0.35f;
            float end = _settings.length * 0.5f + 0.35f;
            var candidates = new[] { center + right * side, center - right * side, center - forward * end, center + forward * end };
            Vector3 home = MatchController.Instance != null ? MatchController.Instance.GetRespawn(prisoner).position : prisoner.transform.position;
            int delimiters = LayerMask.GetMask("PlayerDelimiter");
            Vector3 target = home;
            foreach (var candidate in candidates)
            {
                Vector3 c = candidate;
                c.y = prisoner.transform.position.y;
                // Place libre (au-dessus du sol, sans compter ce caddie)
                bool blocked = false;
                foreach (var hit in Physics.OverlapSphere(new Vector3(c.x, 0.4f, c.z), 0.2f, CanProjectile.WallMask, QueryTriggerInteraction.Ignore))
                    if (hit != _collider) { blocked = true; break; }
                if (blocked) continue;
                // Pas de l'autre côté d'une barrière : il resterait coincé dans le mauvais camp
                Vector3 h = home;
                h.y = c.y;
                if (delimiters != 0 && Physics.Linecast(h, c, delimiters, QueryTriggerInteraction.Ignore)) continue;
                target = c;
                break;
            }
            target.y = prisoner.transform.position.y;
            prisoner.PlaceInside(target);
            IgnoreUntilClear(prisoner.BodyCollider);
        }
        #endregion

        #region Usure, fin
        /// <summary>Il vole en éclats (3e coup, tir ultra) : explosion visuelle, sans dégâts</summary>
        public void Break()
        {
            if (_vanished) return;
            _vanished = true;
            ReleasePilot();
            FreePrisoner(place: true);
            GameEvents.RaiseItemExploded(ItemKind.Cart, transform.position, 0.9f);
            Destroy(gameObject);
        }

        /// <summary>Touché par une conserve : il est éjecté (s'envole en tournant dans la direction du coup, puis disparaît)</summary>
        public void EjectBy(Vector3 direction)
        {
            if (_vanished || _mode == Mode.Ejected) return;
            ReleasePilot();
            FreePrisoner(place: true);
            _ejectDirection = Flat(direction);
            _ejectFrom = transform.position;
            _ejectTime = Time.time;
            _collider.enabled = false;
            _mode = Mode.Ejected;
        }

        /// <summary>Le caddie disparaît dans un nuage (explosion d'un pétard, fin de l'éjection)</summary>
        public void Despawn()
        {
            if (_vanished) return;
            _vanished = true;
            ReleasePilot();
            FreePrisoner(place: true);
            GameEvents.RaiseItemDespawned(ItemKind.Cart, transform.position);
            Destroy(gameObject);
        }

        /// <summary>Il prend un coup : il tremble, et se tord un peu (de plus en plus abîmé)</summary>
        private void Hurt(float strength)
        {
            _wobbleTime = Time.time;
            _wobbleStrength = strength;
            int hits = _raccoonHits + _puckHits;
            _bend = Quaternion.Euler(Random.Range(-1f, 1f) * 3f * hits, 0f, Random.Range(-1f, 1f) * 4f * hits);
        }
        #endregion

        void Update()
        {
            // Tremblement d'un coup + caddie de plus en plus tordu
            if (_visual != null)
            {
                Quaternion wobble = Quaternion.identity;
                float t = Time.time - _wobbleTime;
                if (_wobbleTime >= 0f && t < 0.35f)
                {
                    float fade = 1f - t / 0.35f;
                    wobble = Quaternion.Euler(Mathf.Sin(t * 70f) * 8f * _wobbleStrength * fade, Mathf.Sin(t * 55f) * 6f * _wobbleStrength * fade, 0f);
                }
                _visual.localRotation = _bend * wobble;
            }
            UpdateMountArrow();
        }

        #region Flèche de monture et aide des touches
        /// <summary>Un humain près de la poignée d'un caddie libre : une flèche montre qu'on peut monter dessus</summary>
        private void UpdateMountArrow()
        {
            if (_arrow == null) return;
            _arrowFor = null;
            float best = float.MaxValue;
            foreach (var player in PlayerController.All)
            {
                // Seulement sur le caddie que X prendra (le plus proche) : deux caddies voisins n'affichent pas chacun leur flèche
                if (player == null || !IsHuman(player) || FindMountable(player) != this) continue;
                float distance = FlatDistance(player.transform.position, HandlePoint);
                if (distance < best)
                {
                    best = distance;
                    _arrowFor = player;
                }
            }
            bool show = _arrowFor != null;
            if (_arrow.gameObject.activeSelf != show) _arrow.gameObject.SetActive(show);
            if (!show) return;
            float bob = Mathf.Sin(Time.time * 6f) * 0.06f;
            _arrow.position = HandlePoint + Vector3.up * (_settings.height + 0.45f + bob);
            _arrow.rotation = Quaternion.AngleAxis(Time.time * 90f, Vector3.up);
            _arrow.localScale = Vector3.one * 1.6f;
        }

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || _settings == null || _vanished) return;
            // Menu ou pause : l'aide passait par-dessus le panneau (et celle du pilote restait figée, Time.time arrêté)
            if (MatchMenu.Instance != null && MatchMenu.Instance.State != MatchMenu.MenuState.Playing) return;
            var camera = Camera.main;
            if (camera == null) return;

            if (_arrowFor != null)
            {
                string item = _arrowFor.Items != null ? _arrowFor.Items.ButtonLabel(PlayerItems.ActionName, "X") : "X";
                DrawHint(camera, HandlePoint, $"{item} : piloter", 1f);
            }
            else if (_mode == Mode.Pushed && _pilot != null && IsHuman(_pilot) && _settings.hintTime > 0f)
            {
                float t = Time.time - MountTime;
                if (t > _settings.hintTime) return;
                float alpha = Mathf.Clamp01((_settings.hintTime - t) / 0.5f);
                string shoot = _pilot.Items != null ? _pilot.Items.ButtonLabel("Attack", "tir") : "tir";
                string item = _pilot.Items != null ? _pilot.Items.ButtonLabel(PlayerItems.ActionName, "X") : "X";
                DrawHint(camera, transform.position, $"{shoot} : envoyer     {item} : poser", alpha);
            }
            else if (_mode == Mode.Free && _prisoner != null && _prisoner.IsTrapped && !_prisoner.IsEjected && IsHuman(_prisoner))
            {
                // Le prisonnier ne voit sinon que son raton qui gigote : rien ne dit que marteler le fait sortir plus vite
                string shoot = _prisoner.Items != null ? _prisoner.Items.ButtonLabel("Attack", "tir") : "tir";
                string dash = _prisoner.Items != null ? _prisoner.Items.ButtonLabel("Dash", "dash") : "dash";
                DrawHint(camera, transform.position, $"{shoot} / {dash} : martèle pour sortir !", 1f);
            }
        }

        private static GUIStyle _hintStyle;

        /// <summary>Texte d'aide sous ce point (au sol) à l'écran : la flèche reste visible au-dessus</summary>
        private static void DrawHint(Camera camera, Vector3 world, string text, float alpha)
        {
            Vector3 screen = camera.WorldToScreenPoint(world);
            screen.y -= Screen.height * 0.07f;
            if (screen.z <= 0f) return;
            _hintStyle ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, wordWrap = false };
            _hintStyle.fontSize = Mathf.RoundToInt(Mathf.Clamp(Screen.height / 45f, 12f, 32f));
            var content = new GUIContent(text);
            Vector2 size = _hintStyle.CalcSize(content);
            var rect = new Rect(screen.x - size.x * 0.5f, Screen.height - screen.y - size.y * 0.5f, size.x, size.y);
            Color old = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.6f * alpha);
            GUI.DrawTexture(new Rect(rect.x - 8f, rect.y - 2f, rect.width + 16f, rect.height + 4f), Texture2D.whiteTexture);
            GUI.color = new Color(1f, 1f, 1f, alpha);
            GUI.Label(rect, content, _hintStyle);
            GUI.color = old;
        }

        private static bool IsHuman(PlayerController player)
        {
            var bot = player.GetComponent<Assets.Scripts.Bot.BotController>();
            return (bot == null || !bot.enabled) && player.GetComponent<UnityEngine.InputSystem.PlayerInput>() != null;
        }
        #endregion

        #region Outils
        /// <summary>Distance au premier vrai mur dans cette direction (aucun caddie ne compte), ou -1</summary>
        public static float WallDistance(Vector3 from, Vector3 direction, float maxDistance)
        {
            return WallDistance(from, direction, maxDistance, null, ignoreAllCarts: true);
        }

        /// <summary>
        /// Distance au premier mur dans cette direction, ou -1 : seul le caddie <paramref name="ignore"/> (celui qu'on pilote)
        /// est sauté, les autres caddies arrêtent le pilote comme un mur (deux caddies kinematic ne se séparent jamais seuls)
        /// </summary>
        public static float WallDistance(Vector3 from, Vector3 direction, float maxDistance, CartObject ignore)
        {
            return WallDistance(from, direction, maxDistance, ignore, ignoreAllCarts: false);
        }

        private static float WallDistance(Vector3 from, Vector3 direction, float maxDistance, CartObject ignore, bool ignoreAllCarts)
        {
            float best = -1f;
            foreach (var hit in Physics.RaycastAll(from, direction, maxDistance, CanProjectile.WallMask, QueryTriggerInteraction.Ignore))
            {
                var cart = hit.collider.GetComponentInParent<CartObject>();
                if (cart != null && (ignoreAllCarts || cart == ignore || cart._vanished)) continue;
                if (best < 0f || hit.distance < best) best = hit.distance;
            }
            return best;
        }

        /// <summary>Devant le joueur, raccourci contre un mur ou un autre caddie (le caddie ne rentre pas dans le décor)</summary>
        private static Vector3 PushPosition(PlayerController pilot, Vector3 forward, CartSettings settings, CartObject self)
        {
            // Position physique du joueur à ce pas (pas celle interpolée de l'affichage)
            Vector3 from = pilot.Body != null ? pilot.Body.position : pilot.transform.position;
            float distance = PushDistance;
            // Toute la largeur du caddie (pas un seul rayon au centre : un mur en biais ou un coin passaient à côté).
            // Une tranche fine de l'empreinte part du joueur : l'arrière du caddie ne compte pas (dos au mur, il reste devant).
            const float slice = 0.05f;
            Vector3 center = new Vector3(from.x, settings.height * 0.5f - 0.05f, from.z);
            Vector3 halfExtents = new Vector3(settings.width * 0.5f, 0.15f, slice);
            float reach = PushDistance + settings.length * 0.5f;
            Quaternion orientation = Quaternion.LookRotation(forward);
            Vector3 right = orientation * Vector3.right;
            foreach (var hit in Physics.BoxCastAll(center, halfExtents, forward, orientation, reach, CanProjectile.WallMask, QueryTriggerInteraction.Ignore))
            {
                var cart = hit.collider.GetComponentInParent<CartObject>();
                if (cart != null && (cart == self || cart._vanished)) continue;
                if (hit.distance <= 0f)
                {
                    // Chevauché au départ : le BoxCast ne dit pas où ce mur est devant. Un mur longé (sur le côté) ne compte pas,
                    // mais un mur en biais tout près (pilote collé au mur qui tourne vers lui) si : rayons au centre et aux bords
                    // sur ce collider. Ceux qui partent de dedans ne touchent rien, les autres donnent où l'avant le rencontre.
                    for (int side = -1; side <= 1; side++)
                    {
                        // Bords un peu rentrés : un rayon qui frôle un mur longé ne doit pas le toucher
                        var ray = new Ray(center + right * (side * (settings.width * 0.5f - 0.02f)), forward);
                        if (hit.collider.Raycast(ray, out var edgeHit, reach) && edgeHit.distance > 0f)
                            distance = Mathf.Min(distance, Mathf.Max(0f, edgeHit.distance - settings.length * 0.5f - 0.05f));
                    }
                    continue;
                }
                // L'avant du caddie s'arrête juste avant le mur. Plus de plancher à 0.3 : il mettait le caddie dans le mur
                // quand le pilote tournait face à un mur tout proche (il chevauche alors un peu le pilote, sans collision entre eux)
                distance = Mathf.Min(distance, Mathf.Max(0f, hit.distance + slice - settings.length * 0.5f - 0.05f));
            }
            Vector3 position = from + forward * distance;
            position.y = 0f;
            return position;
        }

        /// <summary>Le pilote retrouve sa vitesse et n'a plus le caddie</summary>
        private void ReleasePilot()
        {
            if (_pilot == null) return;
            // Seulement s'il pilote encore ce caddie-ci (un caddie détruit en différé ne doit pas lui retirer le suivant)
            bool mine = _pilot.Items == null || _pilot.Items.Cart == this || _pilot.Items.Cart == null;
            if (mine)
            {
                _pilot.MoveFactor = 1f;
                _pilot.CartDriving = null;
            }
            if (_pilot.Items != null && _pilot.Items.Cart == this) _pilot.Items.Cart = null;
            // Il est juste derrière : on rétablit la collision quand il s'est éloigné
            IgnoreUntilClear(_pilot.BodyCollider);
            _pilot = null;
        }

        /// <summary>Le caddie et ce collider se chevauchent-ils (avec une petite marge) ?</summary>
        private bool Overlaps(Collider other)
        {
            if (other == null || _collider == null || !other.enabled) return false;
            return Physics.ComputePenetration(_collider, _rb.position, _rb.rotation, other, other.transform.position, other.transform.rotation, out _, out float depth)
                   && depth > 0.005f;
        }

        private void IgnoreUntilClear(Collider other)
        {
            if (other == null) return;
            Ignore(other);
            if (!_ignoredUntilClear.Contains(other)) _ignoredUntilClear.Add(other);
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

        private static float FlatDistance(Vector3 a, Vector3 b)
        {
            a.y = 0f;
            b.y = 0f;
            return Vector3.Distance(a, b);
        }

        private static Vector3 Flat3(Vector3 v)
        {
            v.y = 0f;
            return v;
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
        #endregion
    }
}
