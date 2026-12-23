using System;
using System.Collections;
using System.Collections.Generic;
using Assets.Scripts.Core;
using Assets.Scripts.Items;
using CartSettings = Assets.Scripts.Items.CartSettings;
using Assets.Scripts.PlayerZones;
using Assets.Scripts.Puck;
using Assets.Scripts.Tuning;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Assets.Scripts.Player
{
    /// <summary>
    /// États du joueur. <see cref="Hit"/> = sonné (tir reçu ou tacle) : court, repoussé, ne peut rien faire.
    /// <see cref="KO"/> = mis KO par un palet rapide : long, immobile. KO prime sur Hit, les deux interrompent l'action en cours.
    /// </summary>
    public enum PlayerState { Default, Dashing, Charging, Shooting, Gliding, Straff, KO, Hit }

    public class PlayerController : MonoBehaviour
    {
        /// <summary>Tous les joueurs actifs (humains et bots)</summary>
        public static readonly List<PlayerController> All = new();

        /// <summary>Règle du mode de jeu (posée par le MatchController) : les coéquipiers peuvent-ils se sonner / se mettre KO ?</summary>
        public static bool FriendlyFire = true;

        [Header("Settings")]
        /// <summary>Vitesse de déplacement normale</summary>
        [SerializeField] private float speed = 15f;
        /// <summary>Vitesse de déplacement pendant le dash</summary>
        [SerializeField] private float dashSpeed = 25f;
        [SerializeField] private float straffSpeed = 25f;

        /// <summary>Vitesse de déplacement pendant la glissade</summary>
        [SerializeField] private float glideSpeed = 20f;
        /// <summary>Durée max en secondes en dessous de laquelle le tir est considéré comme un tap (tir faible instantané)</summary>
        [SerializeField] private float tapThreshold = 0.2f;
        /// <summary>Durée max de la charge en secondes (100% = shootMaxPower)</summary>
        [SerializeField] private float maxChargeTime = 1.0f;
        /// <summary>Durée en secondes pour atteindre la trajectoire complète (60 steps)</summary>
        [SerializeField] private float maxSwerveFeedbackTime = 1.0f;
        /// <summary>Durée max du dash en secondes</summary>
        [SerializeField] private float dashTime = 1.0f;
        [SerializeField] private float strafTime = 0.1f;
        /// <summary>Durée max de la glissade en secondes</summary>
        [SerializeField] private float glideTime = 1.0f;
        /// <summary>Puissance de tir minimale (tap ou début de charge)</summary>
        [SerializeField] private float shootMinPower = 1.0f;
        /// <summary>Puissance de tir maximale (charge complète)</summary>
        [SerializeField] private float shootMaxPower = 1.0f;
        /// <summary>Puissance transmise au palet lors d'un dash</summary>
        [SerializeField] private float dashPower = 1.0f;
        /// <summary>Friction lors de la glissade</summary>
        [SerializeField] private float glideFriction = 0.95f;
        [SerializeField] private float glideCurveStrength = 1;
        /// <summary>Fraction de la vitesse gardée pendant la charge (palet hors de la zone d'arrêt)</summary>
        [SerializeField] private float chargingMoveFactor = 0.2f;
        /// <summary>Rapidité de l'orientation vers la direction du stick</summary>
        [SerializeField] private float turnSpeed = 20f;
        [Tooltip("Le dash vise le point où il croisera le palet (vitesses du palet et du dash). Décoché = ancienne visée : position du palet 0.08 s plus tard")]
        [SerializeField] private bool predictDashIntercept = true;

        [Header("Cooldowns")]
        /// <summary>Temps minimum entre deux dashs</summary>
        [SerializeField] private float dashCooldown = 0.5f;
        /// <summary>Temps minimum entre deux tirs</summary>
        [SerializeField] private float shootCooldown = 0.3f;

        [Header("Contacts (joueur sonné)")]
        /// <summary>Durée pendant laquelle un joueur sonné (coup de queue, tacle) ne peut rien faire</summary>
        [SerializeField] private float hitStunTime = 0.4f;
        /// <summary>Portée du coup de queue (tir) : les autres joueurs à moins de cette distance (monde) sont sonnés</summary>
        [SerializeField] private float swingRadius = 1f;
        /// <summary>Vitesse de recul d'un joueur sonné par un coup de queue</summary>
        [SerializeField] private float swingKnockback = 6f;
        /// <summary>Vitesse de recul d'un joueur percuté par un dash ou une glissade</summary>
        [SerializeField] private float tackleKnockback = 8f;
        /// <summary>Vitesse minimale du dash / de la glissade (vers la cible) pour sonner un joueur percuté</summary>
        [SerializeField] private float tackleMinSpeed = 6f;
        /// <summary>Freinage du recul d'un joueur sonné (par seconde) : plus bas = il glisse plus loin (jusqu'au palet)</summary>
        [SerializeField] private float hitBrake = 5f;

        [Header("References")]
        [SerializeField] private ShootTriggerController shootTrigger;
        [SerializeField] private DashTriggerController dashTrigger;
        [SerializeField] private DashShootTriggerController dashShootTrigger;
        [SerializeField] private StraffTriggerController straffTrigger;
        [SerializeField] private StopTriggerController stopTrigger;
        [SerializeField] private PlayerVisuals visuals;
        [SerializeField] private LineRenderer swerveTraj;

        private Rigidbody _rb;
        private BoxCollider _collider;

        private PlayerState _state = PlayerState.Default;
        private Vector2 _moveInput;
        private float _chargeStartTime;
        private float _chargeElapsedTime;
        private float _glideElapsedTime;
        private float _glideCurrentSpeed;
        private float _aimElapsedTime;
        private float _nextDashTime;
        private float _nextShootTime;
        private float _hitUntil;
        private bool _wantsToCharge;
        private bool _wantsToDash;
        private Vector3 _dashDirection;
        private bool _dashPuckHit;
        private Vector3 _hitDirection;        // direction du recul quand on est sonné
        private bool _hitPuckHit;             // le palet a déjà été frappé pendant ce recul
        private Vector3 _lastFrameVelocity;   // vitesse avant la résolution des collisions du pas physique (tacles)
        private Coroutine _straffCoroutine;
        private Coroutine _dashCoroutine;
        private Coroutine _spinCoroutine;
        private Coroutine _expandCoroutine;
        private Coroutine _koCoroutine;
        private TuningBinding[] _tuning;
        private AimLineView _aimLine;
        private PlayerItems _items;

        public PlayerState State => _state;
        public bool IsCharging => _chargeElapsedTime > tapThreshold;
        /// <summary>Progression de la charge en cours (0..1)</summary>
        public float ChargeRatio => _state == PlayerState.Charging ? Mathf.Clamp01(_chargeElapsedTime / maxChargeTime) : 0f;
        /// <summary>Direction "avant" du joueur (le joueur regarde selon son axe X)</summary>
        public Vector3 Forward => transform.right;
        public Collider BodyCollider => _collider;
        public Rigidbody Body => _rb;
        /// <summary>Réglages du caddie que le joueur pousse (null sinon) : il conduit alors comme un caddie</summary>
        public CartSettings CartDriving { get; set; }
        private float _cartKickTime;
        /// <summary>Part de la vitesse due au pivot du virage (pas de l'élan : on la retire au pas suivant)</summary>
        private Vector3 _cartPivotVelocity;
        /// <summary>Vitesse de déplacement actuelle (bonus d'objet compris)</summary>
        public float MoveSpeed => speed * SpeedBoost * MoveFactor;
        public PlayerVisuals Visuals => visuals;
        /// <summary>Objet tenu et effets en cours</summary>
        public PlayerItems Items => _items;
        /// <summary>Multiplicateur de vitesse de déplacement (objets). La charge n'en profite pas</summary>
        public float SpeedBoost { get; set; } = 1f;
        /// <summary>Multiplicateur de vitesse du dash et de la glissade (objets)</summary>
        public float DashBoost { get; set; } = 1f;
        /// <summary>Multiplicateur de vitesse de déplacement lié à ce que le joueur pousse (caddie), indépendant des effets</summary>
        public float MoveFactor { get; set; } = 1f;
        /// <summary>Enfermé (caddie) : ne bouge plus, ne tire plus ; marteler les boutons écourte la prison</summary>
        public bool IsTrapped { get; private set; }
        /// <summary>Début du dernier dash (le dash s'arrête au premier contact : un caddie touché doit encore savoir qu'on dashait)</summary>
        public float LastDashTime { get; private set; } = -10f;
        private float _trapUntil;
        private float _trapMash;

        /// <summary>Multiplicateur de puissance des tirs : tap, charge, straff (objets). Pris en compte par l'aperçu et la visée des bots</summary>
        public float ShootBoost { get; set; } = 1f;
        public bool ShootZoneHasPuck => shootTrigger.HasPuck;
        public bool DashZoneHasPuck => dashTrigger.HasPuck;
        public bool StopZoneHasPuck => stopTrigger.HasPuck;
        /// <summary>Sonné ou KO : ne peut rien faire</summary>
        public bool IsStunned => _state == PlayerState.KO || _state == PlayerState.Hit;

        /// <summary>Index de l'équipe dans le match (-1 = pas d'équipe)</summary>
        public int TeamIndex { get; private set; } = -1;
        public bool IsBot { get; set; }
        /// <summary>Affiche la trajectoire prévue pendant la charge (désactivé pour les bots)</summary>
        public bool ShowAimPreview { get; set; } = true;

        void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            // L'orientation est pilotée par le code : un choc ne doit pas faire tourner le joueur (toupie, dérive en poussant un caddie).
            // Pas de FreezeRotationY : il bloquerait aussi les rotations écrites par le code. Une inertie énorme rend les chocs sans effet.
            _rb.inertiaTensor = Vector3.one * 1e6f;
            _collider = GetComponent<BoxCollider>();
            _tuning = CreateTuningBindings();
            TuningBinding.ReportOrigins(_tuning);

            // Affichage de la trajectoire visée (lissage, couleurs) : ajouté s'il n'est pas déjà sur le prefab
            _aimLine = swerveTraj.GetComponent<AimLineView>();
            if (_aimLine == null) _aimLine = swerveTraj.gameObject.AddComponent<AimLineView>();

            // Emplacement d'objet (bouton X) : ajouté s'il n'est pas déjà sur le prefab
            _items = GetComponent<PlayerItems>();
            if (_items == null) _items = gameObject.AddComponent<PlayerItems>();
        }

        void OnEnable()
        {
            All.Add(this);
            PhysicsTuning.Changed += ApplyTuning;
            ApplyTuning();
        }

        void OnDisable()
        {
            All.Remove(this);
            PhysicsTuning.Changed -= ApplyTuning;
        }

        private void ApplyTuning() => TuningBinding.ApplyAll(_tuning, PhysicsTuning.Active);

        /// <summary>Réglages physiques pilotables par une config PhysicsTuning (valeurs d'origine = celles du prefab / de la scène)</summary>
        public TuningBinding[] CreateTuningBindings() => new[]
        {
            new TuningBinding(nameof(PhysicsTuning.moveSpeed), () => speed, v => speed = v),
            new TuningBinding(nameof(PhysicsTuning.chargingMoveFactor), () => chargingMoveFactor, v => chargingMoveFactor = v),
            new TuningBinding(nameof(PhysicsTuning.turnSpeed), () => turnSpeed, v => turnSpeed = v),

            new TuningBinding(nameof(PhysicsTuning.shootMinPower), () => shootMinPower, v => shootMinPower = v),
            new TuningBinding(nameof(PhysicsTuning.shootMaxPower), () => shootMaxPower, v => shootMaxPower = v),
            new TuningBinding(nameof(PhysicsTuning.maxChargeTime), () => maxChargeTime, v => maxChargeTime = v),
            new TuningBinding(nameof(PhysicsTuning.tapThreshold), () => tapThreshold, v => tapThreshold = v),
            new TuningBinding(nameof(PhysicsTuning.shootCooldown), () => shootCooldown, v => shootCooldown = v),

            new TuningBinding(nameof(PhysicsTuning.dashSpeed), () => dashSpeed, v => dashSpeed = v),
            new TuningBinding(nameof(PhysicsTuning.dashTime), () => dashTime, v => dashTime = v),
            new TuningBinding(nameof(PhysicsTuning.dashPower), () => dashPower, v => dashPower = v),
            new TuningBinding(nameof(PhysicsTuning.dashCooldown), () => dashCooldown, v => dashCooldown = v),
            new TuningBinding(nameof(PhysicsTuning.glideSpeed), () => glideSpeed, v => glideSpeed = v),
            new TuningBinding(nameof(PhysicsTuning.glideTime), () => glideTime, v => glideTime = v),
            new TuningBinding(nameof(PhysicsTuning.glideFriction), () => glideFriction, v => glideFriction = v),
            new TuningBinding(nameof(PhysicsTuning.glideCurveStrength), () => glideCurveStrength, v => glideCurveStrength = v),

            new TuningBinding(nameof(PhysicsTuning.straffSpeed), () => straffSpeed, v => straffSpeed = v),
            new TuningBinding(nameof(PhysicsTuning.straffTime), () => strafTime, v => strafTime = v),

            new TuningBinding(nameof(PhysicsTuning.stopZoneRadius), () => stopTrigger.Radius, v => stopTrigger.Radius = v),
            new TuningBinding(nameof(PhysicsTuning.shootZoneRadius), () => shootTrigger.BaseRadius, v => shootTrigger.BaseRadius = v),
            new TuningBinding(nameof(PhysicsTuning.shootZoneExpandedRadius), () => shootTrigger.ExpandedRadius, v => shootTrigger.ExpandedRadius = v),
            new TuningBinding(nameof(PhysicsTuning.dashZoneRadius), () => dashTrigger.Radius, v => dashTrigger.Radius = v),
            new TuningBinding(nameof(PhysicsTuning.dashShootZoneRadius), () => dashShootTrigger.Radius, v => dashShootTrigger.Radius = v),
            new TuningBinding(nameof(PhysicsTuning.straffZoneRadius), () => straffTrigger.Radius, v => straffTrigger.Radius = v),

            new TuningBinding(nameof(PhysicsTuning.hitStunTime), () => hitStunTime, v => hitStunTime = v),
            new TuningBinding(nameof(PhysicsTuning.swingRadius), () => swingRadius, v => swingRadius = v),
            new TuningBinding(nameof(PhysicsTuning.swingKnockback), () => swingKnockback, v => swingKnockback = v),
            new TuningBinding(nameof(PhysicsTuning.tackleKnockback), () => tackleKnockback, v => tackleKnockback = v),
            new TuningBinding(nameof(PhysicsTuning.tackleMinSpeed), () => tackleMinSpeed, v => tackleMinSpeed = v),
            new TuningBinding(nameof(PhysicsTuning.hitBrake), () => hitBrake, v => hitBrake = v),
        };

        public void AssignTeam(int teamIndex, Color teamColor, bool applyColor)
        {
            TeamIndex = teamIndex;
            if (!applyColor) return;
            visuals.SetBaseColor(teamColor);
            _aimLine.SetColor(teamColor);
        }

        /// <summary>Replace le joueur pour une mise en jeu et annule toute action en cours (éjection comprise)</summary>
        public void PlaceForKickoff(Vector3 position, Vector3 facing)
        {
            // Replacé pendant l'envol d'une éjection : la position demandée reprend sa hauteur actuelle (en l'air).
            // Sans gravité et Y bloqué, il resterait à flotter, ses zones ne toucheraient plus le palet.
            if (IsEjected) position.y = _ejectGroundY;
            StopAllCoroutines();
            EndEjection();
            IsTrapped = false;
            ResetAt(position, facing);
        }

        #region Prison (caddie)
        /// <summary>Met le joueur à cette position (dans le caddie qui l'enferme)</summary>
        public void PlaceInside(Vector3 position)
        {
            _rb.linearVelocity = Vector3.zero;
            _rb.position = position;
            transform.position = position;
        }

        /// <summary>Enfermé pendant <paramref name="duration"/> s : ne bouge plus, ne tire plus. Chaque bouton pressé retire <paramref name="mashReduce"/> s</summary>
        public void Imprison(float duration, float mashReduce)
        {
            if (IsTrapped || IsEjected) return;
            StopAllCoroutines();
            _dashCoroutine = _straffCoroutine = _spinCoroutine = _expandCoroutine = _koCoroutine = null;
            visuals.ResetRotation(); // un coup de queue coupé en plein tour laissait le visuel de travers
            _dashPuckHit = false;
            _wantsToCharge = false;
            _wantsToDash = false;
            DropCharge();
            shootTrigger.ResetCollider();
            visuals.SetDefault();
            visuals.ResetScale();

            _state = PlayerState.KO;
            IsTrapped = true;
            _trapUntil = Time.time + duration;
            _trapMash = mashReduce;
            StartCoroutine(TrapCoroutine());
        }

        private IEnumerator TrapCoroutine()
        {
            Quaternion rotation = transform.rotation;
            while (Time.time < _trapUntil)
            {
                _rb.linearVelocity = Vector3.zero;
                // Il se débat dans la cage
                transform.rotation = rotation * Quaternion.Euler(0f, Mathf.Sin(Time.time * 25f) * 12f, 0f);
                yield return null;
            }
            transform.rotation = rotation;
            IsTrapped = false;
            _state = PlayerState.Default;
        }

        /// <summary>Fin de la prison tout de suite (le caddie casse, ou il est éjecté)</summary>
        public void EndTrap()
        {
            if (IsTrapped) _trapUntil = 0f;
        }

        /// <summary>Met le joueur à cette position et cette orientation, sans changer son état (monter sur un caddie)</summary>
        public void SnapTo(Vector3 position, Vector3 facing)
        {
            _rb.linearVelocity = Vector3.zero;
            _rb.position = position;
            transform.position = position;
            facing.y = 0f;
            if (facing.sqrMagnitude > 0.0001f) transform.right = facing.normalized;
            _rb.rotation = transform.rotation;
        }

        /// <summary>Le prisonnier martèle les boutons : il sort plus vite</summary>
        private bool Mash()
        {
            if (!IsTrapped) return false;
            _trapUntil -= _trapMash;
            return true;
        }
        #endregion

        #region Éjection (lance-conserve)
        private readonly List<(Renderer renderer, bool enabled)> _hiddenRenderers = new();
        private float _ejectionImmuneUntil;
        /// <summary>Hauteur au sol avant l'éjection (l'envol monte le joueur ; une mise en jeu pendant l'envol doit la retrouver)</summary>
        private float _ejectGroundY;

        private Renderer BodyRenderer => visuals != null ? visuals.GetComponent<Renderer>() : GetComponent<Renderer>();

        /// <summary>Éjecté par un objet : projeté, puis hors du jeu jusqu'à sa réapparition</summary>
        public bool IsEjected { get; private set; }
        /// <summary>Peut être touché par une conserve (pas déjà éjecté, pas juste réapparu)</summary>
        public bool CanBeEjected => !IsEjected && Time.time >= _ejectionImmuneUntil;

        /// <summary>
        /// Projette le joueur (KO, il tourne sur lui-même), puis soit il sort du jeu et réapparaît à
        /// <paramref name="respawnAt"/> après <paramref name="outTime"/>, soit il reste KO sur place pendant <paramref name="outTime"/>.
        /// Une mise en jeu (PlaceForKickoff) l'annule.
        /// </summary>
        public void Eject(Vector3 direction, float knockbackSpeed, float knockbackTime, float outTime, bool removeFromPlay, float immunity,
            Func<(Vector3 position, Vector3 facing)> respawnAt, float flightHeight = 0f)
        {
            if (!CanBeEjected) return;
            StopAllCoroutines();
            _dashCoroutine = _straffCoroutine = _spinCoroutine = _expandCoroutine = _koCoroutine = null;
            visuals.ResetRotation(); // un coup de queue coupé en plein tour laissait le visuel de travers
            _dashPuckHit = false;
            _wantsToCharge = false;
            _wantsToDash = false;
            DropCharge();
            shootTrigger.ResetCollider();
            visuals.SetDefault();
            visuals.ResetScale();
            _rb.angularDamping = 15;

            _state = PlayerState.KO;
            IsTrapped = false;
            IsEjected = true;
            direction.y = 0f;
            direction = direction.sqrMagnitude > 0.0001f ? direction.normalized : -Forward;
            GameEvents.RaisePlayerKnockedOut(this);
            GameEvents.RaisePlayerEjected(this, removeFromPlay);
            StartCoroutine(EjectionCoroutine(direction, knockbackSpeed, knockbackTime, outTime, removeFromPlay, immunity, respawnAt, flightHeight));
        }

        private IEnumerator EjectionCoroutine(Vector3 direction, float knockbackSpeed, float knockbackTime, float outTime, bool removeFromPlay, float immunity,
            Func<(Vector3 position, Vector3 facing)> respawnAt, float flightHeight)
        {
            Quaternion startRotation = transform.rotation;
            _ejectGroundY = transform.position.y;
            float duration = Mathf.Max(0.01f, knockbackTime);

            if (removeFromPlay && flightHeight > 0f)
            {
                // Envol hors du terrain : en cloche, il fait des saltos, rien ne l'arrête (collision coupée)
                _collider.enabled = false;
                _rb.isKinematic = true;
                Vector3 side = Vector3.Cross(Vector3.up, direction);
                Vector3 from = transform.position;
                for (float t = 0f; t < duration; t += Time.deltaTime)
                {
                    float u = t / duration;
                    // Part vite puis ralentit à l'horizontale, monte puis redescend un peu
                    Vector3 position = from + direction * (knockbackSpeed * duration * (1f - (1f - u) * (1f - u)) * 0.6f);
                    position.y = from.y + flightHeight * Mathf.Sin(u * Mathf.PI * 0.8f);
                    transform.position = position;
                    transform.rotation = Quaternion.AngleAxis(-900f * t, side) * Quaternion.AngleAxis(720f * t, Vector3.up) * startRotation;
                    yield return null;
                }
            }
            else
            {
                // KO visible dès l'impact (même couleur que le KO par le palet), pendant qu'il est projeté
                var koBody = BodyRenderer;
                if (koBody != null) koBody.material.color = Color.blue;
                // Projeté vers l'arrière en tournant, de moins en moins vite
                for (float t = 0f; t < duration; t += Time.deltaTime)
                {
                    float k = 1f - t / duration;
                    _rb.linearVelocity = direction * (knockbackSpeed * k);
                    transform.rotation = startRotation * Quaternion.Euler(0f, 1080f * t, 0f);
                    yield return null;
                }
                _rb.linearVelocity = Vector3.zero;
                transform.rotation = startRotation;
            }

            if (!removeFromPlay)
            {
                // KO sur place, bien visible : couleur de KO et tours sur lui-même, comme un KO par le palet
                float koStart = Time.time;
                yield return StartCoroutine(visuals.KOCoroutine(null));
                float left = outTime - (Time.time - koStart);
                if (left > 0f) yield return new WaitForSeconds(left);
                visuals.SetDefault();
                IsEjected = false;
                _state = PlayerState.Default;
                yield break;
            }

            // Hors du jeu : disparaît dans un nuage, traversé par le palet
            GameEvents.RaisePlayerVanished(this);
            SetPresent(false);
            yield return new WaitForSeconds(outTime);

            var (position2, facing) = respawnAt != null ? respawnAt() : (transform.position, Forward);
            // L'envol l'a emmené en l'air : il revient au sol
            position2.y = _ejectGroundY;
            SetPresent(true);
            _rb.isKinematic = false;
            transform.rotation = startRotation;
            IsEjected = false;
            ResetAt(position2, facing);
            _ejectionImmuneUntil = Time.time + immunity;
            GameEvents.RaisePlayerRespawned(this);

            // Clignote pendant l'invulnérabilité
            var body = BodyRenderer;
            for (float t = 0f; t < immunity && body != null; t += 0.1f)
            {
                body.enabled = !body.enabled;
                yield return new WaitForSeconds(0.1f);
            }
            if (body != null) body.enabled = true;
        }

        /// <summary>Cache le joueur et coupe sa collision (hors du jeu), ou le remet</summary>
        private void SetPresent(bool present)
        {
            if (!present)
            {
                _hiddenRenderers.Clear();
                foreach (var r in GetComponentsInChildren<Renderer>()) _hiddenRenderers.Add((r, r.enabled));
                foreach (var (r, _) in _hiddenRenderers) r.enabled = false;
                _collider.enabled = false;
                if (!_rb.isKinematic) _rb.linearVelocity = Vector3.zero;
                return;
            }
            foreach (var (r, wasEnabled) in _hiddenRenderers)
                if (r != null) r.enabled = wasEnabled;
            _hiddenRenderers.Clear();
            _collider.enabled = true;
            var body = BodyRenderer;
            if (body != null) body.enabled = true;
        }

        private void EndEjection()
        {
            if (_rb.isKinematic) _rb.isKinematic = false;
            if (_hiddenRenderers.Count > 0 || !_collider.enabled) SetPresent(true);
            var body = BodyRenderer;
            if (body != null) body.enabled = true;
            IsEjected = false;
        }
        #endregion

        private void ResetAt(Vector3 position, Vector3 facing)
        {
            _dashCoroutine = _straffCoroutine = _spinCoroutine = _expandCoroutine = _koCoroutine = null;
            _dashPuckHit = false;
            _wantsToCharge = false;
            _wantsToDash = false;
            _chargeElapsedTime = 0;
            _rb.angularDamping = 15;
            _state = PlayerState.Default;

            shootTrigger.ResetCollider();
            _aimLine.HideImmediate();
            visuals.SetDefault();
            visuals.ResetScale();
            visuals.ResetRotation();

            _rb.linearVelocity = Vector3.zero;
            _rb.angularVelocity = Vector3.zero;
            _rb.position = position;
            transform.position = position;
            facing.y = 0;
            if (facing != Vector3.zero) transform.right = facing.normalized;
            // Rigidbody interpolé : sans ça il remet son ancienne rotation au pas physique suivant
            _rb.rotation = transform.rotation;
        }

        void Update()
        {
            switch (_state)
            {
                case PlayerState.Charging:
                    visuals.Charge(_chargeElapsedTime / maxChargeTime);
                    HandleChargeLogic();
                    HandleChargeSwerve();
                    break;
                case PlayerState.Default:
                    visuals.SetDefault();
                    HandlePuckCollision();
                    HandleChargeIntention();
                    _straffCoroutine = null;
                    break;
                case PlayerState.Dashing:
                    visuals.Dash();
                    HandleChargeIntention();
                    break;
                case PlayerState.Straff:
                    visuals.Dash();
                    HandleChargeIntention();
                    break;
                case PlayerState.Shooting:
                    visuals.Shoot();
                    HandleChargeIntention();
                    break;
                case PlayerState.KO:
                    // Filet de sécurité : jamais de ligne de visée pendant un KO, quel qu'en soit le chemin
                    _aimLine.Hide();
                    break;
                case PlayerState.Hit:
                    if (Time.time >= _hitUntil)
                    {
                        visuals.ResetScale();
                        _state = PlayerState.Default;
                    }
                    break;
                case PlayerState.Gliding:
                    visuals.Dash();
                    HandlePuckCollision();
                    HandleChargeIntention();
                    break;
            }
        }

        void FixedUpdate()
        {
            // L'orientation est pilotée par le code : une rotation reçue d'un choc ne doit pas persister (toupie)
            if (!_rb.isKinematic) _rb.angularVelocity = Vector3.zero;
            if (CartDriving == null || _state != PlayerState.Default) _cartPivotVelocity = Vector3.zero;

            _lastFrameVelocity = _rb.linearVelocity;
            switch (_state)
            {
                case PlayerState.Charging:
                    ApplyMovement();
                    break;
                case PlayerState.Default:
                    ApplyMovement();
                    break;
                case PlayerState.Straff:
                    ApplyStraffMovement();
                    break;
                case PlayerState.Dashing:
                    HandleDashMovement();
                    break;
                case PlayerState.Shooting:
                    ApplyMovement();
                    break;
                case PlayerState.Gliding:
                    ApplyGliding();
                    break;
                case PlayerState.Hit:
                    // Recul qui s'amortit, le stick ne répond pas ; envoyé sur le palet, le joueur le frappe comme un dash
                    _rb.linearVelocity = Vector3.Lerp(_rb.linearVelocity, Vector3.zero, hitBrake * Time.fixedDeltaTime);
                    HandleHitPuckStrike();
                    break;
            }
        }

        private void HandleChargeLogic()
        {
            float duration = Time.time - _chargeStartTime;
            _chargeElapsedTime = duration;
            if (duration > tapThreshold) visuals.PulseScale(duration / maxChargeTime);


            //puck logic
            if (!_wantsToCharge) return;

            // Libère le palet arrêté qui sort de la StopZone (et seulement lui : la sortie du palet en carton
            // ne doit pas lâcher le vrai palet tenu au centre)
            if (stopTrigger.ReleaseExitedStoppedPucks()) return;

            var puck = stopTrigger.Puck;
            if (puck != null)
            {
                if (puck.IsUltra) return; // un tir ultra ne s'arrête pas
                // Palet qui vient de sortir (déjà libéré par la StopZone si son Update est passé avant) : ne pas le
                // re-stopper hors de la zone, plus rien ne le libérerait (la ShootZone ne le fait plus)
                if (stopTrigger.IsLeaving(puck)) return;
                if (!puck.CanBeStopBy(_collider)) return;
                puck.SetState(PuckState.Stopped);
            }
        }

        private void HandleChargeSwerve()
        {
            if (!shootTrigger.HasPuck || !ShowAimPreview)
            {
                _aimLine.Hide();
                return;
            }

            //min et max
            _aimElapsedTime += Time.deltaTime;
            var simulatedSteps = (int)Math.Max(60 * Math.Min(_aimElapsedTime / maxSwerveFeedbackTime, 1), 10);

            var (baseDir, targetDir, spinDir) = shootTrigger.Puck.ComputeShootDirections(_collider);
            var speed = shootTrigger.Puck.ComputeShootSpeed(ComputeChargePower());
            var points = shootTrigger.Puck.SimulateSwerve(baseDir, targetDir, speed, simulatedSteps);

            _aimLine.Show(points);
        }

        private void HandleChargeIntention()
        {
            if (_wantsToCharge
                && Time.time >= _nextShootTime
                && _state != PlayerState.Charging
                && _state != PlayerState.Dashing)
            {
                _state = PlayerState.Charging;
                _chargeStartTime = Time.time;
                _chargeElapsedTime = 0;
            }

            _aimElapsedTime = 0;
            _aimLine.Hide();
        }

        private void HandlePuckCollision()
        {
            if (stopTrigger.HasPuck && !stopTrigger.Puck.IsUltra)
            {
                TryPuckImpact(stopTrigger.Puck);
                stopTrigger.Puck.PinchPuck(_collider);
            }
        }

        private void ApplyMovement()
        {
            if (CartDriving != null && _state == PlayerState.Default)
            {
                ApplyCartDriving(CartDriving);
                return;
            }

            Vector3 moveDir = new Vector3(_moveInput.x, 0, _moveInput.y);
            float currentSpeed = speed * SpeedBoost * MoveFactor;
            if (_state == PlayerState.Charging)
            {
                if (stopTrigger.HasPuck)
                {
                    currentSpeed = 0;
                }
                else
                {
                    currentSpeed = speed * chargingMoveFactor;
                }
            }

            _rb.linearVelocity = moveDir * currentSpeed;

            if (moveDir != Vector3.zero)
                transform.right = Vector3.Slerp(transform.right, moveDir, Time.deltaTime * turnSpeed);
        }

        /// <summary>
        /// En poussant un caddie : on tourne lentement (vitesse de virage limitée), on avance dans l'axe du caddie avec de l'élan
        /// (accélération par poussées de pied, glisse quand on lâche le stick), et le côté dérape un peu en virage.
        /// </summary>
        private void ApplyCartDriving(CartSettings cart)
        {
            float dt = Time.fixedDeltaTime;
            Vector3 input = new Vector3(_moveInput.x, 0f, _moveInput.y);
            Vector3 facing = Forward;
            facing.y = 0f;
            facing = facing.sqrMagnitude > 0.0001f ? facing.normalized : Vector3.right;

            // Vitesse propre (sans le pivot du pas précédent)
            Vector3 velocity = _rb.linearVelocity - _cartPivotVelocity;
            velocity.y = 0f;
            _cartPivotVelocity = Vector3.zero;

            if (input.sqrMagnitude > 0.01f)
            {
                Vector3 turned = Vector3.RotateTowards(facing, input.normalized, cart.turnRate * Mathf.Deg2Rad * dt, 0f);
                // Il pilote le caddie : on tourne autour d'un point devant soi, le joueur passe derrière son caddie
                if (cart.pivotDistance > 0f)
                    _cartPivotVelocity = (facing - turned) * (cart.pivotDistance / dt);
                // L'élan suit le virage (un caddie roule dans l'axe de ses roues), sauf un peu qui dérape
                velocity = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(facing, turned), 1f - cart.driftInTurns) * velocity;
                facing = turned;
                transform.right = facing;
            }

            float forwardSpeed = Vector3.Dot(velocity, facing);
            Vector3 lateral = velocity - facing * forwardSpeed;

            // On pousse dans l'axe : la part du stick qui va vers l'avant
            float push = Mathf.Clamp01(Vector3.Dot(input, facing));
            float target = speed * SpeedBoost * MoveFactor * push;
            if (Vector3.Dot(input, facing) < -0.3f)
                forwardSpeed = Mathf.MoveTowards(forwardSpeed, 0f, cart.braking * dt);
            else if (target > forwardSpeed)
            {
                // Poussées de pied : l'accélération arrive par à-coups réguliers
                _cartKickTime += dt;
                float phase = _cartKickTime / Mathf.Max(0.05f, cart.kickPeriod);
                float kick = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(phase * Mathf.PI * 2f)), 3f);
                // Poussées de pied légères : la vitesse monte vite, avec juste un petit rythme
                forwardSpeed = Mathf.MoveTowards(forwardSpeed, target, cart.acceleration * (0.6f + 1.2f * kick) * dt);
            }
            else forwardSpeed = Mathf.MoveTowards(forwardSpeed, target, cart.deceleration * dt);

            // Mur juste devant le caddie : on ne peut pas avancer plus
            // Les autres caddies l'arrêtent comme un mur (seul le sien est ignoré)
            if (forwardSpeed > 0f && Assets.Scripts.Items.CartObject.WallDistance(_rb.position, facing, 0.75f + cart.length * 0.5f + 0.1f, Items != null ? Items.Cart : null) >= 0f)
                forwardSpeed = 0f;

            lateral = Vector3.MoveTowards(lateral, Vector3.zero, cart.lateralGrip * dt);
            _rb.linearVelocity = facing * forwardSpeed + lateral + _cartPivotVelocity;
        }

        private void ApplyStraffMovement()
        {
            if (_straffCoroutine != null) return;
            _straffCoroutine = StartCoroutine(StraffCoroutine());
        }

        private void ApplyGliding()
        {
            if (!_wantsToDash)
            {
                _state = PlayerState.Default;
                return;
            }

            Vector3 moveDir = new Vector3(_moveInput.x, 0, _moveInput.y);
            Vector3 dashRight = Vector3.Cross(Vector3.up, _dashDirection).normalized;
            float lateralInput = Vector3.Dot(moveDir, dashRight);
            _dashDirection = (_dashDirection + dashRight * (lateralInput * glideCurveStrength * Time.deltaTime)).normalized;


            if (_glideElapsedTime <= 0)
            {
                _glideCurrentSpeed = glideSpeed * DashBoost;

            }
            else
            {
                _glideCurrentSpeed *= Mathf.Pow(glideFriction, Time.deltaTime);
            }

            transform.right = _dashDirection;
            _rb.linearVelocity = _glideCurrentSpeed * _dashDirection;

            _glideElapsedTime += Time.deltaTime;
            if (_glideElapsedTime > glideTime) _state = PlayerState.Default;
        }

        private void HandleDashMovement()
        {
            // Chaque zone a sa propre référence au palet (elles ne le voient pas toujours à la même frame) : lire celle qui le détecte
            if (stopTrigger.HasPuck && stopTrigger.Puck.State == PuckState.Stopped)
            {
                stopTrigger.Puck.PinchPuck(_collider);
                return;
            }
            if (_dashPuckHit) return;
            if (dashShootTrigger.HasPuck)
            {
                var computedDashTime = ComputeDashTime(dashTime, dashShootTrigger.Puck);
                var dashRatio = computedDashTime / dashTime;
                var minDashPower = dashPower / 3f;
                var computedDashPower = dashShootTrigger.Puck.State == PuckState.Stopped ? minDashPower : Math.Max(minDashPower, dashPower * dashRatio);

                dashShootTrigger.Puck.ExecuteDashShoot(_dashDirection, _collider, computedDashPower);
                _dashPuckHit = true;
            }
        }

        #region Contacts : KO, sonné, tacles
        /// <summary>Peut-on sonner / mettre KO ce joueur ? (règle du friendly fire du mode)</summary>
        public bool CanHurt(PlayerController other) => FriendlyFire || TeamIndex < 0 || other.TeamIndex != TeamIndex;

        /// <summary>
        /// Palet arrivé dans la zone d'arrêt : KO s'il dépasse la vitesse d'éjection. Vrai si le joueur a été mis KO.
        /// Son propre tir ne le touche jamais ; celui d'un coéquipier seulement si le friendly fire est autorisé.
        /// (Un palet plus lent ne fait rien : seul le coup de queue d'un tir sonne, voir <see cref="SwingHit"/>.)
        /// </summary>
        public bool TryPuckImpact(PuckController puck)
        {
            if (IsStunned || !puck.CanEject || puck.LastStriker == _collider) return false;
            var striker = puck.LastStriker != null ? puck.LastStriker.GetComponent<PlayerController>() : null;
            if (striker != null && !striker.CanHurt(this)) return false;

            KnockOut();
            return true;
        }

        /// <summary>Coup de queue d'un tir : les autres joueurs à portée du tireur sont sonnés et repoussés (règle du friendly fire)</summary>
        private void SwingHit()
        {
            foreach (var other in All)
            {
                if (other == this || other.IsStunned || !CanHurt(other)) continue;
                Vector3 toOther = other.transform.position - transform.position;
                toOther.y = 0f;
                if (toOther.sqrMagnitude > swingRadius * swingRadius) continue;
                other.Hit(Flat(toOther) * swingKnockback, this);
            }
        }

        /// <summary>Mis KO par un palet rapide : immobile pendant l'animation, l'action en cours est annulée</summary>
        public void KnockOut()
        {
            // Déjà éjecté (hors du jeu ou projeté) : le palet ne le remet pas KO.
            // Déjà KO (ou enfermé, qui est aussi l'état KO) : pas de deuxième KOCoroutine, dont la fin couperait plus tard
            // la charge ou le dash repris entre-temps
            if (IsEjected || _state == PlayerState.KO) return;
            // Coup de queue, straff ou dash en cours : leur fin remettrait l'état à Default en plein KO
            StopActions();
            visuals.SetDefault();
            _rb.linearVelocity = Vector3.zero;
            // Mis KO en pleine charge (palet reçu trop vite) : la ligne de visée restait affichée pendant tout le KO,
            // et le palet qu'il tenait arrêté restait figé à ses pieds
            DropCharge();
            _state = PlayerState.KO;
            // Ne rend la main que s'il est toujours dans ce KO (pas enfermé ni éjecté entre-temps)
            _koCoroutine = StartCoroutine(visuals.KOCoroutine(() =>
            {
                if (_state == PlayerState.KO && !IsTrapped && !IsEjected) _state = PlayerState.Default;
            }));
            GameEvents.RaisePlayerKnockedOut(this);
        }

        /// <summary>
        /// Sonné (coup de queue, tacle) : repoussé selon <paramref name="knockback"/>, ne peut rien faire pendant hitStunTime.
        /// Le recul est un dash subi : s'il envoie le joueur sur le palet, celui-ci part comme sur un dash (envoyer un coéquipier
        /// ou un adversaire sur le palet est une vraie technique). Ignoré si déjà sonné ou KO.
        /// </summary>
        public void Hit(Vector3 knockback, PlayerController attacker = null)
        {
            if (IsStunned) return;
            StopActions();
            knockback.y = 0f;
            _state = PlayerState.Hit;
            _hitUntil = Time.time + hitStunTime;
            _hitDirection = Flat(knockback);
            _hitPuckHit = false;
            transform.right = _hitDirection != Vector3.zero ? _hitDirection : transform.right;
            _rb.linearVelocity = knockback;
            visuals.Hit();
            GameEvents.RaisePlayerHit(new PlayerHitInfo { Player = this, Attacker = attacker, Direction = _hitDirection });
        }

        /// <summary>
        /// Joueur sonné envoyé sur le palet : même zone et même formule que le dash (puissance selon la vitesse du recul), une fois par coup reçu.
        /// Un palet que quelqu'un vient de tirer n'est pas repris (le tir du tireur n'est pas annulé par le joueur qu'il bouscule).
        /// </summary>
        private void HandleHitPuckStrike()
        {
            if (_hitPuckHit || !dashShootTrigger.HasPuck) return;
            var puck = dashShootTrigger.Puck;
            if (puck.RecentlyStruck) return;

            float speedRatio = Mathf.Clamp01(_rb.linearVelocity.magnitude / Mathf.Max(dashSpeed, 0.01f));
            float power = Mathf.Max(dashPower / 3f, dashPower * speedRatio);
            puck.ExecuteDashShoot(_hitDirection, _collider, power);
            _hitPuckHit = true;
        }

        /// <summary>Dash ou glissade qui percute un joueur : il est sonné et repoussé si la vitesse vers lui suffit et que la règle l'autorise</summary>
        private void Tackle(PlayerController other)
        {
            Vector3 toOther = Flat(other.transform.position - transform.position);
            if (toOther == Vector3.zero || !CanHurt(other)) return;
            if (Vector3.Dot(_lastFrameVelocity, toOther) < tackleMinSpeed) return;
            other.Hit(toOther * tackleKnockback, this);
        }

        /// <summary>
        /// Interrompt proprement l'action en cours (dash, glissade, straff, tir, charge) : coroutines, zone de tir élargie,
        /// visuels (rotation du tir, taille), palet qu'on était en train de stopper.
        /// </summary>
        private void StopActions()
        {
            if (_dashCoroutine != null) StopCoroutine(_dashCoroutine);
            if (_straffCoroutine != null) StopCoroutine(_straffCoroutine);
            if (_spinCoroutine != null) StopCoroutine(_spinCoroutine);
            if (_expandCoroutine != null) StopCoroutine(_expandCoroutine);
            if (_koCoroutine != null) StopCoroutine(_koCoroutine);
            _dashCoroutine = _straffCoroutine = _spinCoroutine = _expandCoroutine = _koCoroutine = null;
            _dashPuckHit = false;
            _chargeElapsedTime = 0;
            _rb.angularDamping = 15;

            shootTrigger.ResetCollider();
            _aimLine.Hide();
            visuals.ResetRotation();
            visuals.ResetScale();

            // Un joueur sonné ou KO ne retient pas le palet qu'il était en train de stopper
            if (stopTrigger.HasPuck && stopTrigger.Puck.State == PuckState.Stopped) stopTrigger.Puck.SetState(PuckState.Free);
        }

        /// <summary>Fin anticipée du dash / de la glissade (mur, joueur percuté)</summary>
        private void EndDash()
        {
            if (_dashCoroutine != null) StopCoroutine(_dashCoroutine);
            _dashCoroutine = null;
            _dashPuckHit = false;
            _rb.angularDamping = 15;
            _state = PlayerState.Default;
        }

        void OnCollisionEnter(Collision collision)
        {
            if (_state != PlayerState.Dashing && _state != PlayerState.Gliding) return;
            if (collision.collider.TryGetComponent<PlayerController>(out var other)) Tackle(other);
            EndDash();
        }

        private static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude > 0.0001f ? v.normalized : Vector3.zero;
        }
        #endregion

        #region Input Handlers
        // Appelés par le PlayerInput (Invoke Unity Events) pour les humains
        public void OnMove(InputAction.CallbackContext context) => SetMoveInput(context.ReadValue<Vector2>());

        public void OnShoot(InputAction.CallbackContext context)
        {
            if (context.performed) PressShoot();
            else if (context.canceled) ReleaseShoot();
        }

        public void OnDash(InputAction.CallbackContext context)
        {
            if (context.performed) PressDash();
            if (context.canceled) ReleaseDash();
        }
        #endregion

        #region Commandes (humains et bots)
        public void SetMoveInput(Vector2 move) => _moveInput = Vector2.ClampMagnitude(move, 1f);

        /// <summary>Vitesse que le joueur cherche à avoir (stick × vitesse), même s'il est bloqué contre quelque chose</summary>
        public Vector3 DesiredVelocity => _state == PlayerState.Default ? new Vector3(_moveInput.x, 0f, _moveInput.y) * MoveSpeed : Vector3.zero;

        public void PressShoot()
        {
            if (Mash()) return;
            // Sur un caddie : tirer l'envoie droit devant
            if (TryLaunchCart()) return;
            _wantsToCharge = true;
        }

        /// <summary>Le joueur pilote un caddie : tir ou dash l'envoie droit devant</summary>
        private bool TryLaunchCart()
        {
            if (CartDriving == null || Items == null || Items.Cart == null || !Items.Cart.IsPushed || _state != PlayerState.Default) return false;
            Items.Cart.LaunchByPilot();
            return true;
        }

        public void ReleaseShoot()
        {
            _wantsToCharge = false;
            if (_state == PlayerState.Charging)
            {
                ExecuteShootSequence(ComputeChargePower());
                visuals.ResetScale();
                _nextShootTime = Time.time + shootCooldown;
            }
        }

        public void PressDash()
        {
            if (Mash()) return;
            if (TryLaunchCart()) return;
            if ((_state == PlayerState.Default || _state == PlayerState.Charging) && Time.time >= _nextDashTime)
            {
                _nextDashTime = Time.time + dashCooldown;
                _dashCoroutine = StartCoroutine(DashCoroutine());
                _glideElapsedTime = 0;
                _wantsToDash = true;
            }
        }

        public void ReleaseDash() => _wantsToDash = false;

        /// <summary>Relâche toutes les commandes sans déclencher d'action (pas de tir)</summary>
        public void ClearInputs()
        {
            _moveInput = Vector2.zero;
            _wantsToCharge = false;
            _wantsToDash = false;
        }

        /// <summary>
        /// Charge interrompue par un KO, une éjection ou une prison : cache la ligne de visée tout de suite et relâche
        /// le palet que le joueur tenait arrêté (sinon il reste figé à ses pieds jusqu'à la fin du KO)
        /// </summary>
        private void DropCharge()
        {
            bool wasCharging = _state == PlayerState.Charging;
            _chargeElapsedTime = 0;
            _aimElapsedTime = 0;
            _aimLine.HideImmediate();
            if (wasCharging && stopTrigger.HasPuck && stopTrigger.Puck.State == PuckState.Stopped) stopTrigger.Puck.Reset();
        }

        /// <summary>
        /// Coup de batte : petit dash vers le palet (straff, comme pour le tir) quand la batte ne l'atteindrait pas :
        /// palet dans la zone de straff mais hors de l'arc (à côté, derrière), ou devant mais un peu trop loin
        /// (jusqu'à portée + <see cref="Assets.Scripts.Items.BatSettings.lungeDistance"/>).
        /// Le joueur ne se tourne pas : la batte frappe là où il regarde.
        /// </summary>
        public void BatLunge(Assets.Scripts.Items.BatSettings bat)
        {
            if (_state != PlayerState.Default && _state != PlayerState.Gliding) return;
            var puck = PuckController.Main;
            if (puck == null || puck.Rb.isKinematic) return;
            Vector3 toPuck = puck.transform.position - transform.position;
            toPuck.y = 0f;
            float distance = toPuck.magnitude;
            if (distance < 0.3f) return;
            bool inArc = Vector3.Angle(Forward, toPuck) <= bat.arcAngle * 0.5f;
            bool beside = straffTrigger.HasPuck && straffTrigger.Puck == puck && !inArc;
            bool tooFar = inArc && distance > bat.reach && distance <= bat.reach + bat.lungeDistance;
            if (!beside && !tooFar) return;
            if (_straffCoroutine != null) StopCoroutine(_straffCoroutine);
            _state = PlayerState.Straff;
            // S'arrête juste avant le palet (il ne lui rentre pas dedans) : la batte le prend au passage
            float speed = Mathf.Min(straffSpeed, Mathf.Max(0f, distance - 0.35f) / Mathf.Max(0.01f, strafTime));
            _straffCoroutine = StartCoroutine(BatLungeCoroutine(toPuck / distance, speed));
        }

        private IEnumerator BatLungeCoroutine(Vector3 direction, float speed)
        {
            _rb.angularVelocity = Vector3.zero;
            _rb.linearVelocity = direction * speed;
            yield return new WaitForSeconds(strafTime);
            if (_state == PlayerState.Straff) _state = PlayerState.Default;
            _straffCoroutine = null;
        }

        /// <summary>
        /// Relâche tout et annule une charge en cours SANS tirer (pause, bot figé du mode test) : le joueur revient à
        /// l'état normal et le palet qu'il tenait arrêté repart.
        /// </summary>
        public void CancelCharge()
        {
            ClearInputs();
            if (_state != PlayerState.Charging) return;
            _state = PlayerState.Default;
            _chargeElapsedTime = 0;
            _aimElapsedTime = 0;
            visuals.ResetScale();
            _aimLine.HideImmediate();
            if (stopTrigger.HasPuck && stopTrigger.Puck.State == PuckState.Stopped) stopTrigger.Puck.Reset();
        }
        #endregion

        private void ExecuteShootSequence(float power)
        {
            _state = PlayerState.Shooting;
            float spinDir = 1;
            // Coup de queue, palet ou pas : un caddie juste devant prend le coup
            GameEvents.RaisePlayerSwung(this, Mathf.InverseLerp(shootMinPower, shootMaxPower, power / Mathf.Max(0.01f, ShootBoost)));

            _expandCoroutine = StartCoroutine(ExpandCoroutine());

            if (shootTrigger.HasPuck)
            {
                spinDir = shootTrigger.Puck.ExecuteShoot(_collider, power, Mathf.InverseLerp(shootMinPower, shootMaxPower, power));
            }
            else if (straffTrigger.HasPuck)
            {
                spinDir = straffTrigger.Puck.ExecuteShoot(_collider, shootMinPower * ShootBoost, 0f);
                _state = PlayerState.Straff;
            }

            // Le coup de queue sonne les joueurs trop proches, palet touché ou non
            SwingHit();

            // La fin de l'animation ne doit pas effacer un KO / sonné arrivé entre-temps, ni couper un dash lancé juste après un straff
            _spinCoroutine = StartCoroutine(visuals.SpinCoroutine(spinDir, () =>
            {
                _spinCoroutine = null;
                if (_state == PlayerState.Shooting || _state == PlayerState.Straff) _state = PlayerState.Default;
            }));
        }

        private Vector3 ComputeDashDirection(PuckController puck, float predictionTime = 0.08f)
        {
            Vector3 predictedPuckPos = puck.transform.position + (puck.Rb.linearVelocity * predictionTime);

            Vector3 dashDir = (predictedPuckPos - transform.position).normalized;

            return new Vector3(dashDir.x, 0, dashDir.z);
        }

        private static readonly List<Vector3> PredictedPuck = new();
        private static int _puckWallMask = -1;

        /// <summary>
        /// Direction du dash vers le point de rencontre avec le palet : premier instant où le joueur, lancé à
        /// <paramref name="dashVelocity"/>, peut être là où sera le palet. La trajectoire du palet est simulée comme
        /// sa physique (un tir part très vite puis freine fort, et courbe), rebonds sur les murs compris.
        /// Palet hors d'atteinte : vise sa position à la fin du dash.
        /// </summary>
        private Vector3 ComputeDashInterceptDirection(PuckController puck, float dashVelocity, float maxTime)
        {
            if (_puckWallMask < 0)
            {
                // Ce que le palet percute vraiment (pas les barrières des joueurs), sans les joueurs qui bougent
                int puckLayer = puck.gameObject.layer;
                _puckWallMask = 0;
                for (int layer = 0; layer < 32; layer++)
                    if (!Physics.GetIgnoreLayerCollision(puckLayer, layer) && layer != gameObject.layer && layer != puckLayer) _puckWallMask |= 1 << layer;
            }

            Vector3 me = transform.position;
            me.y = 0f;
            puck.PredictTrajectory(maxTime, PredictedPuck, _puckWallMask);
            Vector3 target = puck.transform.position;
            float dt = Time.fixedDeltaTime;
            for (int i = 0; i < PredictedPuck.Count; i++)
            {
                target = PredictedPuck[i];
                Vector3 flat = new Vector3(target.x, 0f, target.z);
                if (Vector3.Distance(me, flat) <= dashVelocity * (i + 1) * dt) break;
            }

            Vector3 dir = target - transform.position;
            dir.y = 0f;
            return dir.sqrMagnitude > 0.0001f ? dir.normalized : transform.right;
        }

        private float ComputeDashTime(float dashMaxTime, PuckController puck)
        {
            float dist = Vector3.Distance(transform.position, puck.transform.position);
            return dashMaxTime * Mathf.Max(Mathf.Clamp01(dist), 0.05f);
        }

        private float ComputeChargePower()
        {
            float duration = Time.time - _chargeStartTime;
            float power = duration < tapThreshold
                ? shootMinPower
                : Mathf.Lerp(shootMinPower, shootMaxPower, duration / maxChargeTime);
            return power * ShootBoost;
        }

        /// <summary>Puissance qu'aurait un tir relâché maintenant (utilisé par les bots pour simuler)</summary>
        public float CurrentShootPower => _state == PlayerState.Charging ? ComputeChargePower() : shootMinPower * ShootBoost;

        private IEnumerator DashCoroutine()
        {
            _state = PlayerState.Dashing;
            _dashPuckHit = false;

            if (stopTrigger.HasPuck && stopTrigger.Puck.State == PuckState.Stopped)
            {
                _state = PlayerState.Default;
                yield break;
            }

            var computedDashTime = dashTrigger.HasPuck
                  ? ComputeDashTime(dashTime, dashTrigger.Puck)
                  : dashTime;

            var dashRatio = computedDashTime / dashTime;

            Vector3 dashDir = !dashTrigger.HasPuck ? transform.right
                : predictDashIntercept ? ComputeDashInterceptDirection(dashTrigger.Puck, dashSpeed * DashBoost * dashRatio, computedDashTime)
                : ComputeDashDirection(dashTrigger.Puck);

            _rb.angularDamping = 0;
            transform.right = dashDir;
            _dashDirection = dashDir;

            _rb.angularVelocity = Vector3.zero;

            _rb.linearVelocity = dashDir * dashSpeed * DashBoost * dashRatio;

            LastDashTime = Time.time;
            GameEvents.RaisePlayerDashed(this);

            for (float a = 0; a < computedDashTime; a += Time.deltaTime)
            {
                yield return null;
                if (_dashPuckHit) a = computedDashTime;
            }

            // Dash interrompu entre-temps (mur, tacle, KO, sonné) : l'état a déjà changé, on ne le réécrit pas
            if (_state != PlayerState.Dashing) yield break;

            transform.right = dashDir;
            _rb.angularDamping = 15;

            if (_dashPuckHit)
            {
                _rb.linearVelocity = Vector3.zero;
                _dashPuckHit = false;

                yield return new WaitForSeconds(0.1f);

                if (_state == PlayerState.Dashing) _state = PlayerState.Default;
            }
            else
            {
                _state = _wantsToDash ? PlayerState.Gliding : PlayerState.Default;
            }
            _dashCoroutine = null;
        }

        private IEnumerator StraffCoroutine()
        {

            Vector3 straffDir = straffTrigger.HasPuck
                ? ComputeDashDirection(straffTrigger.Puck, 0)
                : transform.right;

            _rb.angularDamping = 0;
            transform.right = straffDir;

            _rb.angularVelocity = Vector3.zero;
            _rb.linearVelocity = straffDir * straffSpeed;

            transform.right = straffDir;
            _rb.angularDamping = 15;


            yield return new WaitForSeconds(strafTime);

            if (_state == PlayerState.Straff) _state = PlayerState.Default;
            _straffCoroutine = null;
        }


        private IEnumerator ExpandCoroutine()
        {
            shootTrigger.ExpandCollider();
            yield return new WaitForSeconds(0.3f);
            shootTrigger.ResetCollider();
            _expandCoroutine = null;
        }

        private void OnDrawGizmos()
        {
            if (!Application.isPlaying || _rb == null || !_wantsToCharge || _state != PlayerState.Charging) return;

            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(transform.position, 1f);
        }

    }
}
