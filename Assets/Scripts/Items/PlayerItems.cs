using System.Collections.Generic;
using Assets.Scripts.Core;
using Assets.Scripts.Juice;
using Assets.Scripts.Match;
using Assets.Scripts.Player;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Assets.Scripts.Items
{
    /// <summary>
    /// Emplacement d'objet d'un joueur (un seul) et effet en cours. Ajouté par le PlayerController.
    /// Humains : action « Objet » du PlayerInput (bouton X / touche E). Bots : <see cref="TryUse"/>.
    /// On garde son objet si on est mis KO ou après un but ; il est perdu au début d'un nouveau match.
    /// Un seul effet à la fois : en prendre un autre (boisson, chocolat) remplace celui en cours ; reprendre le même relance sa durée.
    /// </summary>
    [RequireComponent(typeof(PlayerController))]
    public class PlayerItems : MonoBehaviour
    {
        public const string ActionName = "Objet";
        private const string LegacyActionName = "Interact";

        private PlayerController _player;
        private InputAction _action;

        private float _effectUntil;
        private float _effectDuration;
        private float _effectFadeOut;
        private Color _effectColor;

        // Visuels : objets à part (le joueur tourne sur lui-même en tirant), ils suivent sa position
        private Transform _fxRoot;
        private Transform _heldIcon;
        private ItemKind _heldIconKind;
        private TrailRenderer _trail;
        private ParticleSystem _crumbs;

        public ItemKind Held { get; private set; }
        /// <summary>Caddie que le joueur pousse (null sinon)</summary>
        public CartObject Cart { get; set; }

        public bool HasItem => Held != ItemKind.None;
        /// <summary>Effet en cours (None si aucun)</summary>
        public ItemKind ActiveEffect { get; private set; }
        public bool HasEffect => ActiveEffect != ItemKind.None && Time.time < _effectUntil;
        /// <summary>Temps restant de l'effet en cours (0 si aucun)</summary>
        public float EffectTimeLeft => HasEffect ? _effectUntil - Time.time : 0f;

        void Awake() => _player = GetComponent<PlayerController>();



        void Start()
        {
            // Après le OnEnable du PlayerInput : ses actions (copie propre à ce joueur) existent
            var input = GetComponent<PlayerInput>();
            if (input == null || input.actions == null) return;
            _action = input.actions.FindAction(ActionName) ?? input.actions.FindAction(LegacyActionName);
            if (_action != null) _action.performed += OnActionPerformed;
            else Debug.LogWarning($"[Objets] Pas d'action « {ActionName} » dans les contrôles de {name} : il ne pourra pas utiliser d'objet.", this);
        }

        void OnDestroy()
        {
            if (_action != null) _action.performed -= OnActionPerformed;
            if (_fxRoot != null) Destroy(_fxRoot.gameObject);
        }

        private void OnActionPerformed(InputAction.CallbackContext context)
        {
            // Joueur « garé » pendant le menu, ou jeu en pause. On teste la vraie pause du menu, pas Time.timeScale :
            // les hitstops (tir ultra, frappe forte, pétard) le mettent aussi à 0, et c'est justement là qu'on réagit
            if (!_player.enabled || GameFeelController.Paused) return;
            PressItem();
        }

        /// <summary>
        /// Bouton objet (humains et bots) : lâche le caddie qu'on pilote ; sinon monte sur le caddie dont on tient presque la
        /// poignée (une flèche l'indique) ; sinon utilise l'objet tenu.
        /// </summary>
        public bool PressItem()
        {
            if (_player.IsTrapped) return false;
            if (Cart != null && Cart.IsPushed)
            {
                Cart.Dismount();
                return true;
            }
            var mountable = CartObject.FindMountable(_player);
            if (mountable != null)
            {
                mountable.Mount(_player);
                return true;
            }
            return TryUse();
        }

        private readonly Dictionary<string, string> _labels = new();
        private string _labelsScheme;

        /// <summary>Nom court du bouton d'une action pour l'appareil du joueur (« X », « E »...), pour l'aide à l'écran</summary>
        public string ButtonLabel(string actionName, string fallback)
        {
            var input = GetComponent<PlayerInput>();
            if (input == null || input.actions == null) return fallback;
            string scheme = input.currentControlScheme ?? "";
            if (scheme != _labelsScheme)
            {
                _labels.Clear();
                _labelsScheme = scheme;
            }
            if (_labels.TryGetValue(actionName, out var label)) return label;
            var action = input.actions.FindAction(actionName);
            label = fallback;
            if (action != null)
            {
                string text = string.IsNullOrEmpty(scheme) ? action.GetBindingDisplayString() : action.GetBindingDisplayString(InputBinding.MaskByGroup(scheme));
                if (!string.IsNullOrWhiteSpace(text)) label = text.Split('|')[0].Trim();
                if (label == "LMB") label = "Clic";
                else if (label == "RMB") label = "Clic droit";
            }
            _labels[actionName] = label;
            return label;
        }

        /// <summary>Met cet objet dans la main, à la place de celui qu'on tenait (mode test des objets ; None = main vide)</summary>
        public void SetHeld(ItemKind kind)
        {
            Held = kind;
            if (kind != ItemKind.None) GameEvents.RaiseItemPickedUp(_player, kind);
        }

        /// <summary>Donne un objet (ramassage). Faux si l'emplacement est déjà pris</summary>
        public bool Give(ItemKind kind)
        {
            if (HasItem || kind == ItemKind.None) return false;
            Held = kind;
            GameEvents.RaiseItemPickedUp(_player, kind);
            return true;
        }

        /// <summary>Utilise l'objet tenu. Faux s'il n'y en a pas ou si le joueur ne peut pas agir (KO)</summary>
        public bool TryUse()
        {
            if (!HasItem || _player.State == PlayerState.KO) return false;
            // Hors du jeu (pause après un but, engagement, fin de match) : l'objet reste en main pour la manche suivante.
            // Sinon un caddie ou un carton sorti pendant la pause échappe au nettoyage du but et gêne l'engagement.
            // Le mode test des objets passe aussi par l'engagement (R) : on l'y laisse libre
            var match = MatchController.Instance;
            if (match != null && !match.IsItemTest && match.Phase != MatchPhase.Playing) return false;
            var config = ItemsTuningController.Config;
            var kind = Held;
            switch (kind)
            {
                case ItemKind.EnergyDrink:
                    var drink = config.energyDrink;
                    StartEffect(kind, drink.duration, drink.fadeOutDuration, drink.color, drink.speedMultiplier, drink.dashMultiplier, 1f);
                    break;
                case ItemKind.Chocolate:
                    var chocolate = config.chocolate;
                    StartEffect(kind, chocolate.duration, chocolate.fadeOutDuration, chocolate.color, chocolate.speedMultiplier, chocolate.dashMultiplier, chocolate.shootMultiplier);
                    break;
                case ItemKind.CanThrower:
                    // Lancée tout droit, dans la direction où regarde le joueur
                    CanProjectile.Launch(_player, _player.Forward, config.canThrower);
                    break;
                case ItemKind.Firecracker:
                    FirecrackerProjectile.Launch(_player, _player.Forward, config.firecracker);
                    break;
                case ItemKind.Decoy:
                    CardboardPuck.Spawn(_player, config.decoy);
                    break;
                case ItemKind.Cart:
                    Cart = CartObject.Spawn(_player, config.cart);
                    break;
                case ItemKind.Bat:
                    // Un seul coup, tout de suite : la batte est consommée, touché ou raté.
                    // Palet un peu loin (zone de straff) : petit dash vers lui, comme pour un tir
                    _player.BatLunge(config.bat);
                    BatSwing.Swing(_player, config.bat);
                    break;
            }
            Held = ItemKind.None;
            GameEvents.RaiseItemUsed(_player, kind);
            return true;
        }

        /// <summary>Lance un effet : remplace celui en cours (les effets ne se cumulent pas), ou relance sa durée si c'est le même</summary>
        private void StartEffect(ItemKind kind, float duration, float fadeOut, Color color, float speed, float dash, float shoot)
        {
            if (HasEffect && ActiveEffect != kind) GameEvents.RaiseItemEffectEnded(_player, ActiveEffect);
            ActiveEffect = kind;
            _effectDuration = duration;
            _effectUntil = Time.time + duration;
            _effectFadeOut = fadeOut;
            _effectColor = color;
            _player.SpeedBoost = speed;
            _player.DashBoost = dash;
            _player.ShootBoost = shoot;
        }

        /// <summary>Retire l'objet tenu et l'effet en cours (nouveau match)</summary>
        public void ClearAll()
        {
            Held = ItemKind.None;
            Cart = null;
            _player.MoveFactor = 1f;
            _player.CartDriving = null;
            EndEffect(false);
        }

        void Update()
        {
            if (ActiveEffect != ItemKind.None && Time.time >= _effectUntil) EndEffect(true);
        }

        private void EndEffect(bool notify)
        {
            var ended = ActiveEffect;
            ActiveEffect = ItemKind.None;
            _effectUntil = 0f;
            _player.SpeedBoost = 1f;
            _player.DashBoost = 1f;
            _player.ShootBoost = 1f;
            if (notify && ended != ItemKind.None) GameEvents.RaiseItemEffectEnded(_player, ended);
        }

        void LateUpdate() => UpdateVisuals();

        #region Visuels provisoires
        private void UpdateVisuals()
        {
            bool trailing = _trail != null && _trail.positionCount > 0;
            bool crumbing = _crumbs != null && _crumbs.particleCount > 0;
            if (_fxRoot == null)
            {
                if (!HasItem && !HasEffect && !trailing && !crumbing) return;
                _fxRoot = new GameObject($"Objets ({name})").transform;
            }

            Vector3 feet = transform.position;
            feet.y = 0f;
            // Téléporté (mise en jeu, réapparition après une éjection) : la traînée ne doit pas tracer un trait à travers le terrain
            bool teleported = (feet - _fxRoot.position).sqrMagnitude > 1f;
            _fxRoot.position = feet;
            if (teleported && _trail != null) _trail.Clear();

            UpdateHeldIcon();

            // Éjecté (envolé puis hors jeu, invisible) : ni traînée ni miettes, comme l'icône tenue
            bool present = !_player.IsEjected;
            // Pas de compteur : sur la fin, l'effet visuel s'amenuise (1 pendant l'effet, vers 0 à la fin)
            float fadeWindow = Mathf.Min(_effectFadeOut, _effectDuration * 0.5f);
            float intensity = !HasEffect ? 0f : fadeWindow > 0f ? Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(EffectTimeLeft / fadeWindow)) : 1f;
            UpdateTrail(present && HasEffect && ActiveEffect == ItemKind.EnergyDrink, intensity);
            UpdateCrumbs(present && HasEffect && ActiveEffect == ItemKind.Chocolate, intensity);
        }

        /// <summary>L'objet tenu flotte au-dessus de la tête</summary>
        private void UpdateHeldIcon()
        {
            var iconKind = Held;
            if (_heldIcon != null && _heldIconKind != iconKind)
            {
                Destroy(_heldIcon.gameObject);
                _heldIcon = null;
            }
            if (iconKind == ItemKind.None) return;

            var config = ItemsTuningController.Config;
            if (_heldIcon != null) _heldIcon.gameObject.SetActive(!_player.IsEjected);
            if (_heldIcon == null)
            {
                _heldIcon = new GameObject("Objet tenu").transform;
                _heldIcon.SetParent(_fxRoot, false);
                var model = ItemVisuals.CreateModel(iconKind, _heldIcon, config, config.visualScale * 0.6f);
                model.transform.localRotation = Quaternion.Euler(0f, 0f, 38f);
                _heldIconKind = iconKind;
            }

            float top = _player.BodyCollider != null ? _player.BodyCollider.bounds.max.y : transform.position.y + 0.5f;
            _heldIcon.position = new Vector3(transform.position.x, top + 0.3f + Mathf.Sin(Time.time * 3f) * 0.03f, transform.position.z);
            _heldIcon.rotation = Quaternion.Euler(0f, Time.time * 120f, 0f);
        }

        /// <summary>Boisson : traînée à la couleur de la canette, qui s'amincit, raccourcit et pâlit sur la fin</summary>
        private void UpdateTrail(bool active, float intensity)
        {
            if (_trail == null)
            {
                if (!active) return;
                var trailGo = new GameObject("Traînée");
                trailGo.transform.SetParent(_fxRoot, false);
                trailGo.transform.localPosition = Vector3.up * 0.15f;
                _trail = trailGo.AddComponent<TrailRenderer>();
                _trail.sharedMaterial = ItemVisuals.LineMaterial;
                _trail.minVertexDistance = 0.05f;
                _trail.widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0f));
                _trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _trail.numCapVertices = 2;
            }

            _trail.emitting = active;
            if (!active) return;
            _trail.widthMultiplier = Mathf.Lerp(0.06f, 0.22f, intensity);
            _trail.time = Mathf.Lerp(0.1f, 0.28f, intensity);
            // Gradient et clés alloués une fois (appelé à chaque frame pendant tout l'effet)
            _trailColorKeys[0] = new GradientColorKey(_effectColor, 0f);
            _trailColorKeys[1] = new GradientColorKey(_effectColor, 1f);
            _trailAlphaKeys[0] = new GradientAlphaKey(Mathf.Lerp(0.25f, 0.75f, intensity), 0f);
            _trailAlphaKeys[1] = new GradientAlphaKey(0f, 1f);
            _trailGradient.SetKeys(_trailColorKeys, _trailAlphaKeys);
            _trail.colorGradient = _trailGradient;
        }

        private readonly Gradient _trailGradient = new();
        private readonly GradientColorKey[] _trailColorKeys = new GradientColorKey[2];
        private readonly GradientAlphaKey[] _trailAlphaKeys = new GradientAlphaKey[2];

        /// <summary>Chocolat : quelques miettes qui tombent du joueur, de moins en moins sur la fin</summary>
        private void UpdateCrumbs(bool active, float intensity)
        {
            if (_crumbs == null)
            {
                if (!active) return;
                _crumbs = ItemVisuals.CreateCrumbs(_fxRoot, _effectColor);
            }
            var emission = _crumbs.emission;
            emission.rateOverTime = active ? Mathf.Lerp(3f, 16f, intensity) : 0f;
        }
        #endregion
    }
}
