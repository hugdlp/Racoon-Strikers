using System.Collections.Generic;
using Assets.Scripts.Match;
using Assets.Scripts.Player;
using Assets.Scripts.Puck;
using UnityEngine;

namespace Assets.Scripts.CameraRig
{
    /// <summary>
    /// Caméra de match : cadre le palet et les joueurs en même temps, zoome selon leur écartement,
    /// reste dans les limites du terrain et gère le tremblement / les focus de la juiciness.
    /// Part de l'angle de vue réglé dans la scène (orthographique ou perspective) ; un <see cref="CameraProfileData"/>
    /// appliqué (profil de caméra choisi avant le match ou en jeu) remplace tous ses réglages.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class MatchCamera : MonoBehaviour
    {
        public static MatchCamera Main { get; private set; }

        [Header("Cadrage")]
        [Tooltip("Poids du palet dans le point visé : 0 = centre des joueurs, 1 = palet")]
        [Range(0, 1)] [SerializeField] private float puckWeight = 0.6f;
        [Tooltip("Marge autour des cibles (unités monde)")]
        [SerializeField] private float padding = 2f;
        [Tooltip("Taille min (demi-hauteur visible). Taille orthographique ou équivalent en perspective")]
        [SerializeField] private float minSize = 4f;
        [Tooltip("Taille max (demi-hauteur visible)")]
        [SerializeField] private float maxSize = 5.5f;
        [Tooltip("Hauteur du sol sur lequel la caméra vise")]
        [SerializeField] private float groundHeight = 0f;
        [Tooltip("Ignore les joueurs KO dans le cadrage")]
        [SerializeField] private bool ignoreKnockedOutPlayers = false;
        [Tooltip("La caméra vise en avant du palet, selon sa vitesse (secondes d'avance)")]
        [SerializeField] private float lookAhead = 0f;
        [Tooltip("0 = suit les joueurs et le palet, 1 = reste centrée sur l'arène")]
        [Range(0, 1)] [SerializeField] private float arenaAnchor = 0f;
        [Tooltip("0 = zoome selon l'écartement des cibles, 1 = montre toujours l'arène entière")]
        [Range(0, 1)] [SerializeField] private float arenaZoom = 0f;
        [Tooltip("Autorise à dézoomer au-delà de la taille max pour montrer toute l'arène si les joueurs sont aux quatre coins")]
        [SerializeField] private bool zoomOutToArena = true;

        [Header("Lissage (temps réel, insensible aux ralentis)")]
        [SerializeField] private float followSmoothTime = 0.25f;
        [SerializeField] private float zoomSmoothTime = 0.45f;

        [Header("Limites du terrain")]
        [SerializeField] private bool clampToBounds = true;
        [Tooltip("Reprend les limites de l'arène (ArenaDefinition) si elle en définit")]
        [SerializeField] private bool useArenaBounds = true;
        [Tooltip("Centre (XZ) de la zone à ne pas dépasser (le terrain)")]
        [SerializeField] private Vector2 boundsCenter = Vector2.zero;
        [Tooltip("Taille (XZ) de la zone à ne pas dépasser : les bords de l'image restent dedans tant que le zoom le permet")]
        [SerializeField] private Vector2 boundsSize = new(20f, 13f);

        [Header("Tremblement")]
        [Tooltip("Décalage max quand le trauma est à 1")]
        [SerializeField] private float maxShakeOffset = 0.5f;
        [Tooltip("Rotation max (degrés) quand le trauma est à 1")]
        [SerializeField] private float maxShakeRoll = 2f;
        [SerializeField] private float shakeFrequency = 22f;
        [Tooltip("Trauma perdu par seconde")]
        [SerializeField] private float traumaDecay = 1.6f;

        private const float MinOrthoDistance = 25f;

        private Camera _camera;
        private Vector3 _lookOffset;      // position caméra - point visé au sol
        private float _orthoDistance;     // recul de la caméra en orthographique (n'influe pas sur l'image)
        private float _perspectiveTan;    // tan(fov/2) pour la perspective
        private Quaternion _baseRotation;

        // Limites fournies par l'arène chargée (remplacent boundsCenter / boundsSize si useArenaBounds)
        private bool _hasArenaBounds;
        private Vector2 _arenaBoundsCenter;
        private Vector2 _arenaBoundsSize;

        private Vector3 _lookPoint;
        private Vector3 _lookVelocity;
        private float _size;
        private float _sizeVelocity;
        private bool _initialized;

        private float _trauma;
        private float _shakeSeed;

        private Vector3 _focusPoint;
        private float _focusUntil;
        private float _focusZoom = 1f;
        private float _focusWeight = 0.7f;

        private readonly List<Vector3> _targets = new();

        /// <summary>Ajoute du tremblement (0..1, cumulable, plafonné à 1)</summary>
        public void AddTrauma(float amount) => _trauma = Mathf.Clamp01(_trauma + amount);

        /// <summary>Attire temporairement la caméra vers un point (ex : but marqué)</summary>
        /// <param name="zoom">Multiplicateur de taille (&lt;1 = zoom avant)</param>
        /// <param name="weight">0..1 : part du point dans le cadrage</param>
        public void Focus(Vector3 point, float duration, float zoom = 0.8f, float weight = 0.7f)
        {
            _focusPoint = point;
            _focusUntil = Time.unscaledTime + duration;
            _focusZoom = zoom;
            _focusWeight = weight;
        }

        void Awake()
        {
            _camera = GetComponent<Camera>();
            _baseRotation = transform.rotation;
            _shakeSeed = Random.value * 100f;

            // Point du sol visé par la caméra telle que placée dans la scène
            var ray = new Ray(transform.position, transform.forward);
            var ground = new Plane(Vector3.up, new Vector3(0, groundHeight, 0));
            Vector3 groundPoint = ground.Raycast(ray, out float distance)
                ? ray.GetPoint(distance)
                : transform.position + transform.forward * 10f;

            _lookOffset = transform.position - groundPoint;
            // En orthographique le recul ne change pas l'image, mais de trop près les toits passent derrière la caméra et sont coupés
            _orthoDistance = Mathf.Max(MinOrthoDistance, _lookOffset.magnitude);
            if (_camera.orthographic) _lookOffset = -(_baseRotation * Vector3.forward) * _orthoDistance;
            _perspectiveTan = Mathf.Tan(_camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
        }

        void Start()
        {
            ReadArenaBounds(ArenaLoader.FindPlacedArena() ?? FindAnyObjectByType<ArenaDefinition>());
        }

        void OnEnable()
        {
            Main = this;
            ArenaLoader.ArenaLoaded += ReadArenaBounds;
        }

        void OnDisable()
        {
            ArenaLoader.ArenaLoaded -= ReadArenaBounds;
            if (Main == this) Main = null;
        }

        #region Profils
        /// <summary>Réglages actuels de la caméra (ceux de la scène tant qu'aucun profil n'a été appliqué)</summary>
        public CameraProfileData Capture()
        {
            Vector3 euler = _baseRotation.eulerAngles;
            return new CameraProfileData
            {
                pitch = euler.x,
                yaw = euler.y > 180f ? euler.y - 360f : euler.y,
                orthographic = _camera.orthographic,
                fieldOfView = _camera.fieldOfView,
                puckWeight = puckWeight,
                padding = padding,
                minSize = minSize,
                maxSize = maxSize,
                lookAhead = lookAhead,
                arenaAnchor = arenaAnchor,
                arenaZoom = arenaZoom,
                zoomOutToArena = zoomOutToArena,
                ignoreKnockedOutPlayers = ignoreKnockedOutPlayers,
                followSmoothTime = followSmoothTime,
                zoomSmoothTime = zoomSmoothTime,
                clampToBounds = clampToBounds,
                useArenaBounds = useArenaBounds,
                boundsWidth = boundsSize.x,
                boundsDepth = boundsSize.y,
                maxShakeOffset = maxShakeOffset,
                maxShakeRoll = maxShakeRoll,
                shakeFrequency = shakeFrequency,
                traumaDecay = traumaDecay,
            };
        }

        /// <summary>Applique un profil : point de vue, projection et tous les réglages (le point visé et le zoom en cours sont gardés)</summary>
        public void Apply(CameraProfileData data)
        {
            if (data == null) return;
            if (_camera == null) _camera = GetComponent<Camera>();

            puckWeight = data.puckWeight;
            padding = data.padding;
            minSize = data.minSize;
            maxSize = Mathf.Max(data.maxSize, data.minSize);
            lookAhead = data.lookAhead;
            arenaAnchor = data.arenaAnchor;
            arenaZoom = data.arenaZoom;
            zoomOutToArena = data.zoomOutToArena;
            ignoreKnockedOutPlayers = data.ignoreKnockedOutPlayers;
            followSmoothTime = data.followSmoothTime;
            zoomSmoothTime = data.zoomSmoothTime;
            clampToBounds = data.clampToBounds;
            useArenaBounds = data.useArenaBounds;
            boundsSize = new Vector2(data.boundsWidth, data.boundsDepth);
            maxShakeOffset = data.maxShakeOffset;
            maxShakeRoll = data.maxShakeRoll;
            shakeFrequency = data.shakeFrequency;
            traumaDecay = data.traumaDecay;

            _baseRotation = Quaternion.Euler(Mathf.Clamp(data.pitch, 1f, 89.9f), data.yaw, 0f);
            _camera.orthographic = data.orthographic;
            _camera.fieldOfView = Mathf.Clamp(data.fieldOfView, 1f, 179f);
            _perspectiveTan = Mathf.Tan(_camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            _lookOffset = -(_baseRotation * Vector3.forward) * _orthoDistance;
        }

        private void ReadArenaBounds(ArenaDefinition arena)
        {
            _hasArenaBounds = arena != null && arena.cameraBoundsSize.x > 0 && arena.cameraBoundsSize.y > 0;
            if (!_hasArenaBounds) return;
            _arenaBoundsSize = arena.cameraBoundsSize;
            _arenaBoundsCenter = new Vector2(arena.transform.position.x, arena.transform.position.z);
        }

        private bool ArenaBoundsActive => useArenaBounds && _hasArenaBounds;
        private Vector2 BoundsCenter => ArenaBoundsActive ? _arenaBoundsCenter : boundsCenter;
        private Vector2 BoundsSize => ArenaBoundsActive ? _arenaBoundsSize : boundsSize;

        /// <summary>Taille qui montre tout le terrain (ses limites) à l'écran</summary>
        private float FitSize(float aspect)
        {
            Vector2 bounds = BoundsSize;
            float upPerUnit = Mathf.Abs(Vector3.Dot(Flat(_baseRotation * Vector3.forward), ScreenUp()));
            return Mathf.Max(bounds.x * 0.5f / aspect, bounds.y * 0.5f * upPerUnit);
        }
        #endregion

        void LateUpdate()
        {
            float dt = Time.unscaledDeltaTime;
            if (!ComputeFraming(out Vector3 targetPoint, out float targetSize))
            {
                if (!_initialized) return;
                targetPoint = _lookPoint;
                targetSize = _size;
            }

            if (!_initialized)
            {
                _lookPoint = targetPoint;
                _size = targetSize;
                _initialized = true;
            }
            else
            {
                _lookPoint = Vector3.SmoothDamp(_lookPoint, targetPoint, ref _lookVelocity, followSmoothTime, Mathf.Infinity, dt);
                _size = Mathf.SmoothDamp(_size, targetSize, ref _sizeVelocity, zoomSmoothTime, Mathf.Infinity, dt);
            }

            ApplyTransform();
            ApplyShake(dt);
        }

        private bool ComputeFraming(out Vector3 point, out float size)
        {
            point = Vector3.zero;
            size = minSize;

            _targets.Clear();
            Vector3 playersSum = Vector3.zero;
            int playerCount = 0;
            foreach (var player in PlayerController.All)
            {
                if (ignoreKnockedOutPlayers && player.State == PlayerState.KO) continue;
                // Éjecté hors du terrain (envol puis temps invisible, collision coupée) : le suivre ferait dézoomer
                // vers un point vide pendant que l'action continue. Le KO sur place du pétard garde sa collision : il reste cadré.
                if (player.IsEjected && player.BodyCollider != null && !player.BodyCollider.enabled) continue;
                var p = player.transform.position;
                _targets.Add(p);
                playersSum += p;
                playerCount++;
            }

            var puck = PuckController.Main;
            bool hasPuck = puck != null;
            Vector3 puckPos = hasPuck ? puck.transform.position : Vector3.zero;
            if (hasPuck)
            {
                // Anticipation : la caméra vise là où le palet va (le palet lui-même reste dans les cibles à cadrer)
                if (lookAhead > 0f && puck.Rb != null && !puck.Rb.isKinematic)
                {
                    Vector3 velocity = puck.Rb.linearVelocity;
                    velocity.y = 0f;
                    puckPos += velocity * lookAhead;
                }
                _targets.Add(puck.transform.position);
            }
            if (_targets.Count == 0) return false;

            if (playerCount == 0) point = puckPos;
            else if (!hasPuck) point = playersSum / playerCount;
            else point = Vector3.Lerp(playersSum / playerCount, puckPos, puckWeight);
            point.y = groundHeight;

            Vector2 boundsCenterNow = BoundsCenter;
            var arenaCenter = new Vector3(boundsCenterNow.x, groundHeight, boundsCenterNow.y);
            if (arenaAnchor > 0f) point = Vector3.Lerp(point, arenaCenter, arenaAnchor);

            float aspect = Mathf.Max(_camera.aspect, 0.01f);
            float fitSize = FitSize(aspect);
            float maxSizeNow = zoomOutToArena ? Mathf.Max(maxSize, fitSize) : maxSize;
            if (Time.unscaledTime < _focusUntil)
            {
                size = FrameWithFocus(ref point, aspect, maxSizeNow);
            }
            else
            {
                size = RequiredSize(point, aspect);
                if (size > maxSizeNow)
                {
                    size = maxSizeNow;
                    // Tout le monde ne rentre pas : le palet reste prioritaire
                    if (hasPuck) point = KeepInFrame(point, puck.transform.position, size, aspect);
                }
                size = Mathf.Max(size, minSize);
            }
            if (arenaZoom > 0f) size = Mathf.Lerp(size, fitSize, arenaZoom);

            if (clampToBounds)
            {
                // Garde les bords de l'image dans le terrain (centré si le terrain est plus petit que l'image)
                Vector2 half = BoundsSize * 0.5f;
                float halfWidth = size * aspect;
                float upPerUnit = Mathf.Abs(Vector3.Dot(Flat(_baseRotation * Vector3.forward), ScreenUp()));
                float halfDepth = upPerUnit > 0.01f ? size / upPerUnit : half.y;
                point.x = ClampCentered(point.x, boundsCenterNow.x, half.x - halfWidth);
                point.z = ClampCentered(point.z, boundsCenterNow.y, half.y - halfDepth);
            }
            return true;
        }

        /// <summary>
        /// Le point du focus (ex : but marqué) devient une cible de plus : la caméra s'en rapproche et zoome,
        /// sans jamais sortir un joueur du cadre (le zoom s'arrête dès que tout le monde est juste visible).
        /// </summary>
        private float FrameWithFocus(ref Vector3 point, float aspect, float maxSizeNow)
        {
            var focus = new Vector3(_focusPoint.x, groundHeight, _focusPoint.z);
            _targets.Add(focus);

            Vector3 start = point;
            float weight = _focusWeight;
            float size;
            while (true)
            {
                point = Vector3.Lerp(start, focus, weight);
                size = RequiredSize(point, aspect);
                if (size <= maxSizeNow || weight < 0.05f) break;
                weight *= 0.5f; // trop décentré pour garder tout le monde : on se rapproche moins du focus
            }
            return Mathf.Clamp(size, minSize * _focusZoom, maxSizeNow);
        }

        /// <summary>Demi-hauteur visible nécessaire pour voir toutes les cibles depuis ce point</summary>
        private float RequiredSize(Vector3 center, float aspect)
        {
            float needed = 0f;
            foreach (var target in _targets)
            {
                Vector3 d = target - center;
                float x = Mathf.Abs(Vector3.Dot(d, ScreenRight())) + padding;
                float y = Mathf.Abs(Vector3.Dot(d, ScreenUp())) + padding;
                needed = Mathf.Max(needed, y, x / aspect);
            }
            return needed;
        }

        /// <summary>Décale le point visé au sol pour que la cible reste dans le cadre</summary>
        private Vector3 KeepInFrame(Vector3 center, Vector3 target, float size, float aspect)
        {
            Vector3 right = ScreenRight();
            Vector3 up = ScreenUp();
            Vector3 d = target - center;

            float x = Vector3.Dot(d, right);
            float maxX = Mathf.Max(0, size * aspect - padding);
            if (Mathf.Abs(x) > maxX) center += Flat(right) * (x - Mathf.Sign(x) * maxX);

            // Déplacer le point au sol dans l'axe de la caméra fait bouger la cible verticalement à l'écran
            Vector3 groundForward = Flat(_baseRotation * Vector3.forward);
            float upPerUnit = Vector3.Dot(groundForward, up);
            float y = Vector3.Dot(target - center, up);
            float maxY = Mathf.Max(0, size - padding);
            if (Mathf.Abs(y) > maxY && Mathf.Abs(upPerUnit) > 0.01f)
                center += groundForward * ((y - Mathf.Sign(y) * maxY) / upPerUnit);

            return center;
        }

        private void ApplyTransform()
        {
            transform.rotation = _baseRotation;
            if (_camera.orthographic)
            {
                transform.position = _lookPoint + _lookOffset;
                _camera.orthographicSize = _size;
            }
            else
            {
                // En perspective : on recule/avance le long de l'axe de vue pour obtenir la demi-hauteur voulue
                float distance = _size / Mathf.Max(_perspectiveTan, 0.01f);
                transform.position = _lookPoint + _lookOffset.normalized * distance;
            }
        }

        private void ApplyShake(float dt)
        {
            if (_trauma <= 0) return;

            float shake = _trauma * _trauma;
            float t = Time.unscaledTime * shakeFrequency;
            float nx = Mathf.PerlinNoise(_shakeSeed, t) * 2f - 1f;
            float ny = Mathf.PerlinNoise(_shakeSeed + 10f, t) * 2f - 1f;
            float nr = Mathf.PerlinNoise(_shakeSeed + 20f, t) * 2f - 1f;

            transform.position += (transform.right * nx + transform.up * ny) * (maxShakeOffset * shake);
            transform.rotation = _baseRotation * Quaternion.Euler(0, 0, nr * maxShakeRoll * shake);

            _trauma = Mathf.Max(0, _trauma - traumaDecay * dt);
        }

        private Vector3 ScreenUp() => _baseRotation * Vector3.up;
        private Vector3 ScreenRight() => _baseRotation * Vector3.right;

        private static float ClampCentered(float value, float center, float range) =>
            range <= 0 ? center : Mathf.Clamp(value, center - range, center + range);

        private static Vector3 Flat(Vector3 v)
        {
            v.y = 0;
            return v.sqrMagnitude > 0.0001f ? v.normalized : Vector3.zero;
        }

        private void OnDrawGizmosSelected()
        {
            if (!clampToBounds) return;
            Vector2 center = BoundsCenter, size = BoundsSize;
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireCube(new Vector3(center.x, groundHeight, center.y), new Vector3(size.x, 0.1f, size.y));
        }
    }
}
