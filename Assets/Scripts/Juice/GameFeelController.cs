using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.CameraRig;
using Assets.Scripts.Core;
using Assets.Scripts.Match;
using Assets.Scripts.Player;
using Assets.Scripts.Puck;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Assets.Scripts.Juice
{
    /// <summary>Réglages de ressenti d'un impact</summary>
    [Serializable]
    public class ImpactFeel
    {
        [Tooltip("Gel de l'image (hitstop), en secondes réelles")]
        [Min(0)] public float hitstop;
        [Tooltip("Tremblement de caméra ajouté (0..1)")]
        [Range(0, 1)] public float shake;
        [Tooltip("Feedbacks additionnels : MMF_Player (Feel) > PlayFeedbacks, AudioSource > Play, Animator...")]
        public UnityEvent feedbacks = new();

        public ImpactFeel() { }

        public ImpactFeel(float hitstop, float shake)
        {
            this.hitstop = hitstop;
            this.shake = shake;
        }
    }

    /// <summary>
    /// Juiciness du match : écoute les GameEvents et joue hitstop, tremblement, ralenti, focus caméra,
    /// particules (FxLibrary + FxAnchor) et feedbacks Feel. Un seul par scène.
    /// </summary>
    public class GameFeelController : MonoBehaviour
    {
        [Tooltip("Emplacements des particules. Vide = pas de particules, le reste de la juiciness fonctionne")]
        [SerializeField] private FxLibrary fxLibrary;

        [Tooltip("Délai minimum (s réelles) entre la fin d'un hitstop et le suivant")]
        [SerializeField] private float minTimeBetweenHitstops = 0.15f;

        [Header("Particules")]
        [Tooltip("Hauteur minimale des effets : le sol est à 0, le centre du palet aussi")]
        [SerializeField] private float minFxHeight = 0.3f;
        [Tooltip("Durée max des effets qui suivent un joueur (dash, KO) : au-delà, ils traînent derrière lui")]
        [SerializeField] private float followFxMaxLifetime = 0.6f;
        [Tooltip("Temps pour effacer un effet continu (glissade, charge, palet rapide) quand il s'arrête")]
        [SerializeField] private float loopFadeOut = 0.3f;

        [Header("Frappe")]
        [SerializeField] private ImpactFeel shootWeak = new(0.02f, 0.1f);
        [SerializeField] private ImpactFeel shootStrong = new(0.08f, 0.45f);
        [Tooltip("Intensité à partir de laquelle le tir est 'fort' (FX PuckShootCharged + feedbacks shootStrong)")]
        [Range(0, 1)] [SerializeField] private float strongShotThreshold = 0.6f;
        [SerializeField] private ImpactFeel dashShoot = new(0.05f, 0.3f);
        [SerializeField] private ImpactFeel pinch = new(0f, 0.05f);
        [SerializeField] private ImpactFeel stop = new(0.03f, 0.12f);

        [Header("Rebond")]
        [Tooltip("Valeurs à intensité max, réduites selon la vitesse d'impact")]
        [SerializeField] private ImpactFeel bounce = new(0.02f, 0.2f);
        [Tooltip("Vitesse d'impact minimale pour déclencher le rebond")]
        [SerializeField] private float minBounceSpeed = 4f;

        [Header("Joueurs")]
        [SerializeField] private ImpactFeel dash = new(0f, 0.05f);
        [SerializeField] private ImpactFeel knockOut = new(0.1f, 0.5f);

        [Header("But")]
        [SerializeField] private ImpactFeel goal = new(0.12f, 0.8f);
        [Range(0.05f, 1)] [SerializeField] private float goalSlowMotionScale = 0.3f;
        [Tooltip("Durée du ralenti (s réelles)")]
        [SerializeField] private float goalSlowMotionDuration = 0.8f;
        [SerializeField] private float goalCameraFocusDuration = 1.2f;
        [Tooltip("< 1 = zoom avant sur le but")]
        [SerializeField] private float goalCameraZoom = 0.75f;
        [SerializeField] private float scoreTextPunchScale = 1.6f;
        [SerializeField] private float scoreTextPunchDuration = 0.35f;

        [Header("Fin de match")]
        [SerializeField] private ImpactFeel matchEnd = new(0f, 0.3f);

        [Header("Tir ultra")]
        [Tooltip("Palet relancé à pleine vitesse : gel marqué, image en noir et blanc comme dans un anime")]
        [SerializeField] private ImpactFeel ultraShot = new(0.28f, 0.9f);
        [Tooltip("Un tir ultra éjecte un joueur")]
        [SerializeField] private ImpactFeel ultraHit = new(0.15f, 0.7f);
        [Tooltip("Contraste de l'image noir et blanc")]
        [Range(0, 100)] [SerializeField] private float mangaContrast = 70f;

        [Header("Objets")]
        [Tooltip("Lancer d'une conserve")]
        [SerializeField] private ImpactFeel canThrow = new(0f, 0.12f);
        [Tooltip("Conserve qui s'écrase sur un mur")]
        [SerializeField] private ImpactFeel canWallHit = new(0f, 0.18f);
        [Tooltip("Conserve qui touche un joueur (s'ajoute au KO)")]
        [SerializeField] private ImpactFeel canPlayerHit = new(0.05f, 0.45f);
        [Tooltip("Caddie lancé qui enferme un joueur")]
        [SerializeField] private ImpactFeel cartTrap = new(0.05f, 0.4f);
        [Tooltip("Pétard : gel juste avant l'explosion (mèche finie)")]
        [SerializeField] private ImpactFeel firecrackerBeforeExplosion = new(0.09f, 0f);
        [Tooltip("Pétard : explosion")]
        [SerializeField] private ImpactFeel firecrackerExplosion = new(0f, 0.85f);
        [Tooltip("Coup de batte qui touche quelque chose (palet, objet, joueur) : « bonk » de home run. Rien pour un coup dans le vide")]
        [SerializeField] private ImpactFeel batHit = new(0.1f, 0.6f);

        private float _hitstopUntil;
        private float _lastHitstopDuration; // durée du dernier gel accepté (anti-rafale)
        private float _slowMotionUntil;
        private float _slowMotionScale = 1f;
        private bool _ownsTimeScale;
        private float _lastBounceTime;

        private class LoopInstance
        {
            public GameObject Root;
            public ParticleSystem[] Systems;
            public bool Active;
            public float StoppedAt = -1f;
        }

        private readonly Dictionary<(Component owner, FxLoop loop), LoopInstance> _loops = new();
        private readonly Dictionary<GameObject, float> _lifetimeCache = new();
        private readonly Dictionary<Transform, Vector3> _punchBaseScales = new();
        private float _nextLoopCleanup;

        #region Abonnements
        void OnEnable()
        {
            GameEvents.PuckHit += OnPuckHit;
            GameEvents.PuckBounced += OnPuckBounced;
            GameEvents.PlayerDashed += OnPlayerDashed;
            GameEvents.PlayerKnockedOut += OnPlayerKnockedOut;
            GameEvents.GoalScored += OnGoalScored;
            GameEvents.MatchEnded += OnMatchEnded;
            GameEvents.ItemUsed += OnItemUsed;
            GameEvents.ItemWallHit += OnItemWallHit;
            GameEvents.ItemHit += OnItemHit;
            GameEvents.ItemExploding += OnItemExploding;
            GameEvents.ItemExploded += OnItemExploded;
            GameEvents.PlayerEjected += OnPlayerEjected;
            GameEvents.PlayerVanished += OnPlayerVanished;
            GameEvents.PlayerRespawned += OnPlayerRespawned;
            GameEvents.DecoyVanished += OnDecoyVanished;
            GameEvents.ItemBounced += OnItemBounced;
            GameEvents.UltraShot += OnUltraShot;
            GameEvents.ItemDespawned += OnItemDespawned;
            GameEvents.UltraHit += OnUltraHit;
            GameEvents.BatHit += OnBatHit;
        }

        void OnDisable()
        {
            GameEvents.PuckHit -= OnPuckHit;
            GameEvents.PuckBounced -= OnPuckBounced;
            GameEvents.PlayerDashed -= OnPlayerDashed;
            GameEvents.PlayerKnockedOut -= OnPlayerKnockedOut;
            GameEvents.GoalScored -= OnGoalScored;
            GameEvents.MatchEnded -= OnMatchEnded;
            GameEvents.ItemUsed -= OnItemUsed;
            GameEvents.ItemWallHit -= OnItemWallHit;
            GameEvents.ItemHit -= OnItemHit;
            GameEvents.ItemExploding -= OnItemExploding;
            GameEvents.ItemExploded -= OnItemExploded;
            GameEvents.PlayerEjected -= OnPlayerEjected;
            GameEvents.PlayerVanished -= OnPlayerVanished;
            GameEvents.PlayerRespawned -= OnPlayerRespawned;
            GameEvents.DecoyVanished -= OnDecoyVanished;
            GameEvents.ItemBounced -= OnItemBounced;
            GameEvents.UltraShot -= OnUltraShot;
            GameEvents.ItemDespawned -= OnItemDespawned;
            GameEvents.UltraHit -= OnUltraHit;
            GameEvents.BatHit -= OnBatHit;
            if (_mangaVolume != null) _mangaVolume.weight = 0f;

            if (_ownsTimeScale) Time.timeScale = 1f;
            _ownsTimeScale = false;
        }
        #endregion

        void Update()
        {
            UpdateTimeScale();
            UpdateLoops();
            if (_mangaVolume != null) _mangaVolume.weight = Time.unscaledTime < _mangaUntil ? 1f : 0f;
        }

        #region Noir et blanc (tir ultra)
        private Volume _mangaVolume;
        private float _mangaUntil;

        /// <summary>Image en noir et blanc très contrastée pendant <paramref name="duration"/> secondes réelles</summary>
        public void MangaFlash(float duration)
        {
            if (duration <= 0f) return;
            if (_mangaVolume == null)
            {
                var go = new GameObject("Noir et blanc (tir ultra)");
                go.transform.SetParent(transform, false);
                _mangaVolume = go.AddComponent<Volume>();
                _mangaVolume.isGlobal = true;
                _mangaVolume.priority = 100f;
                var profile = ScriptableObject.CreateInstance<VolumeProfile>();
                var color = profile.Add<ColorAdjustments>(true);
                color.saturation.Override(-100f);
                color.contrast.Override(mangaContrast);
                _mangaVolume.sharedProfile = profile;
                // Le post-traitement doit être actif sur la caméra pour que le volume s'applique
                var cam = Camera.main;
                var data = cam != null ? cam.GetComponent<UniversalAdditionalCameraData>() : null;
                if (data != null) data.renderPostProcessing = true;
            }
            _mangaUntil = Mathf.Max(_mangaUntil, Time.unscaledTime + duration);
            _mangaVolume.weight = 1f;
        }
        #endregion

        #region Réactions aux événements
        private void OnPuckHit(PuckHitInfo info)
        {
            Vector3 position = AnchorOr(info.Puck, FxAnchorPoint.Center, info.Point);
            switch (info.Kind)
            {
                case PuckHitKind.Shoot:
                    bool strong = info.Intensity >= strongShotThreshold;
                    Hitstop(Mathf.Lerp(shootWeak.hitstop, shootStrong.hitstop, info.Intensity));
                    AddShake(Mathf.Lerp(shootWeak.shake, shootStrong.shake, info.Intensity));
                    (strong ? shootStrong : shootWeak).feedbacks?.Invoke();
                    PlayFx(strong ? FxEvent.PuckShootCharged : FxEvent.PuckShoot, position, info.Direction, 1f + info.Intensity * 0.5f);
                    break;
                case PuckHitKind.DashShoot:
                    Play(dashShoot);
                    PlayFx(FxEvent.PuckDashShoot, position, info.Direction);
                    break;
                case PuckHitKind.Pinch:
                    Play(pinch);
                    PlayFx(FxEvent.PuckPinch, position, info.Direction);
                    break;
                case PuckHitKind.Stop:
                    Play(stop, Mathf.Lerp(0.5f, 1f, info.Intensity));
                    PlayFx(FxEvent.PuckStop, position, info.Player != null ? info.Player.Forward : Vector3.forward);
                    break;
            }
        }

        private void OnPuckBounced(PuckBounceInfo info)
        {
            if (info.Speed < minBounceSpeed || Time.unscaledTime < _lastBounceTime + 0.05f) return;
            _lastBounceTime = Time.unscaledTime;

            float intensity = Mathf.Lerp(0.3f, 1f, info.Intensity);
            Play(bounce, intensity);
            PlayFx(FxEvent.PuckBounce, info.Point, info.Normal, intensity);
        }

        private void OnPlayerDashed(PlayerController player)
        {
            Play(dash);
            // L'effet est rattaché au joueur : il le suit pendant le dash
            Transform feet = FxAnchor.Find(player, FxAnchorPoint.Feet) ?? player.transform;
            PlayFx(FxEvent.PlayerDash, feet.position, -player.Forward, 1f, feet);
        }

        private void OnPlayerKnockedOut(PlayerController player)
        {
            Play(knockOut);
            Transform head = FxAnchor.Find(player, FxAnchorPoint.Head);
            PlayFx(FxEvent.PlayerKnockOut, head != null ? head.position : player.transform.position + Vector3.up * 0.5f, Vector3.up, 1f, head != null ? head : player.transform);
        }

        private void OnGoalScored(GoalInfo info)
        {
            Play(goal);
            SlowMotion(goalSlowMotionScale, goalSlowMotionDuration);

            Vector3 goalPoint = info.Goal != null
                ? AnchorOr(info.Goal, FxAnchorPoint.GoalMouth, AnchorOr(info.Goal.transform.parent, FxAnchorPoint.GoalMouth, info.Point))
                : info.Point;
            if (MatchCamera.Main != null) MatchCamera.Main.Focus(goalPoint, goalCameraFocusDuration, goalCameraZoom);

            Vector3 puckDir = info.Puck != null ? info.Puck.Rb.linearVelocity : Vector3.zero;
            PlayFx(FxEvent.Goal, goalPoint, puckDir);

            var scoreText = MatchHud.Instance != null ? MatchHud.Instance.GetScoreText(info.ScoringTeam) : null;
            if (scoreText != null) StartCoroutine(Punch(scoreText.transform, scoreTextPunchScale, scoreTextPunchDuration));
        }

        private void OnMatchEnded(TeamState winner)
        {
            Play(matchEnd);
            Vector3 center = MatchController.Instance != null ? MatchController.Instance.KickoffPosition : Vector3.zero;
            PlayFx(FxEvent.MatchWin, center, Vector3.up);
        }

        // Objets : la boisson et le chocolat n'ont pas de juiciness (choix de l'utilisateur)
        private void OnItemUsed(PlayerController player, Assets.Scripts.Items.ItemKind kind)
        {
            if (kind == Assets.Scripts.Items.ItemKind.CanThrower) Play(canThrow);
        }

        private void OnItemWallHit(Assets.Scripts.Items.ItemKind kind, Vector3 point)
        {
            // Conserve qui s'écrase, caddie lancé qui tape un mur
            if (kind != Assets.Scripts.Items.ItemKind.CanThrower && kind != Assets.Scripts.Items.ItemKind.Cart) return;
            Play(canWallHit);
            PlayFx(FxEvent.CanWallHit, point, Vector3.up);
        }

        private void OnItemHit(PlayerController thrower, PlayerController target, Assets.Scripts.Items.ItemKind kind)
        {
            if (kind == Assets.Scripts.Items.ItemKind.CanThrower) Play(canPlayerHit);
            else if (kind == Assets.Scripts.Items.ItemKind.Cart)
            {
                Play(cartTrap);
                PlayFx(FxEvent.PlayerEjected, target.transform.position + Vector3.up * 0.4f, Vector3.up, 0.7f);
            }
        }

        private void OnItemDespawned(Assets.Scripts.Items.ItemKind kind, Vector3 position) => PlayFx(FxEvent.DecoyPoof, position, Vector3.up);

        private void OnItemExploding(Assets.Scripts.Items.ItemKind kind, Vector3 position) => Play(firecrackerBeforeExplosion);

        private void OnItemExploded(Assets.Scripts.Items.ItemKind kind, Vector3 position, float radius)
        {
            // Caddie qui saute sous un tir ultra : explosion plus petite que celle du pétard
            Play(firecrackerExplosion, kind == Assets.Scripts.Items.ItemKind.Firecracker ? 1f : 0.6f);
            // Les effets sont faits pour un rayon d'environ 1.5
            PlayFx(FxEvent.ItemExplosion, position, Vector3.up, Mathf.Max(0.3f, radius / 1.5f));
        }

        private void OnPlayerEjected(PlayerController player, bool leavesPlay)
        {
            Transform center = FxAnchor.Find(player, FxAnchorPoint.Center) ?? player.transform;
            PlayFx(FxEvent.PlayerEjected, center.position, Vector3.up);
        }

        // Le joueur est déjà caché : l'effet reste à l'endroit où il disparaît
        private void OnPlayerVanished(PlayerController player) => PlayFx(FxEvent.PlayerVanish, player.transform.position, Vector3.up);

        private void OnDecoyVanished(Vector3 position) => PlayFx(FxEvent.DecoyPoof, position, Vector3.up);

        private void OnUltraShot(PuckController puck, PlayerController shooter)
        {
            Play(ultraShot);
            MangaFlash(ultraShot.hitstop + 0.06f);
        }

        /// <summary>Batte qui touche : levé avant les événements du palet ou du joueur touché, son hitstop passe en premier</summary>
        private void OnBatHit(PlayerController batter, Vector3 point)
        {
            Play(batHit);
            PlayFx(FxEvent.CanWallHit, point, Vector3.up, 0.8f);
        }

        private void OnUltraHit(PuckController puck, PlayerController victim)
        {
            Play(ultraHit);
            MangaFlash(ultraHit.hitstop + 0.04f);
        }

        // Petits rebonds : petites particules, pas de shake. Comme tous les FX, PlayFx les remonte à minFxHeight
        // (pour ne pas les couper par le sol) : le petit décalage vers le haut ne sert qu'au cas où minFxHeight est à 0
        private void OnItemBounced(Assets.Scripts.Items.ItemKind kind, Vector3 position) => PlayFx(FxEvent.ItemBounce, position + Vector3.up * 0.05f, Vector3.up, 0.6f);

        private void OnPlayerRespawned(PlayerController player)
        {
            Transform feet = FxAnchor.Find(player, FxAnchorPoint.Feet) ?? player.transform;
            PlayFx(FxEvent.PlayerRespawn, feet.position, Vector3.up);
        }
        #endregion

        #region Temps (hitstop et ralenti)
        public void Hitstop(float duration)
        {
            if (duration <= 0) return;

            // Anti-rafale : des impacts en chaîne ne doivent pas figer le jeu. Seuls les gels plus marqués que le précédent
            // passent pendant la fenêtre : un micro-gel de rebond ne mange plus celui d'un but, d'un KO ou d'un tir ultra
            float now = Time.unscaledTime;
            bool inCooldown = now >= _hitstopUntil && now < _hitstopUntil + minTimeBetweenHitstops;
            if (inCooldown && duration <= _lastHitstopDuration) return;

            // Pendant un gel en cours, on retient le plus fort de la série (sinon un petit gel ferait baisser le seuil)
            bool ongoing = now < _hitstopUntil;
            _lastHitstopDuration = ongoing ? Mathf.Max(_lastHitstopDuration, duration) : duration;
            _hitstopUntil = Mathf.Max(_hitstopUntil, now + duration);
            UpdateTimeScale();
        }

        public void SlowMotion(float scale, float duration)
        {
            if (duration <= 0) return;
            _slowMotionScale = scale;
            _slowMotionUntil = Mathf.Max(_slowMotionUntil, Time.unscaledTime + duration);
            UpdateTimeScale();
        }

        /// <summary>Pause gérée ailleurs (menu) : les effets ne touchent plus au timeScale tant qu'elle dure</summary>
        public static bool Paused { get; set; }

        private void UpdateTimeScale()
        {
            if (Paused) return;
            float now = Time.unscaledTime;
            float target = 1f;
            if (now < _slowMotionUntil) target = _slowMotionScale;
            if (now < _hitstopUntil) target = 0f;

            // Ne touche au timeScale que pendant nos effets (ne pas écraser une pause gérée ailleurs)
            if (target < 1f || _ownsTimeScale)
            {
                Time.timeScale = target;
                _ownsTimeScale = target < 1f;
            }
        }
        #endregion

        #region Particules
        private void Play(ImpactFeel feel, float intensity = 1f)
        {
            Hitstop(feel.hitstop * intensity);
            AddShake(feel.shake * intensity);
            feel.feedbacks?.Invoke();
        }

        private static void AddShake(float amount)
        {
            if (amount > 0 && MatchCamera.Main != null) MatchCamera.Main.AddTrauma(amount);
        }

        /// <param name="follow">Si renseigné, l'effet est rattaché à cet objet et le suit (dash, KO)</param>
        public void PlayFx(FxEvent fxEvent, Vector3 position, Vector3 direction, float scaleMultiplier = 1f, Transform follow = null)
        {
            if (fxLibrary == null) return;
            var slot = fxLibrary.Get(fxEvent);
            if (slot == null) return;

            Quaternion rotation = slot.alignToDirection && direction.sqrMagnitude > 0.0001f
                ? Quaternion.LookRotation(direction.normalized)
                : Quaternion.identity;

            position.y = Mathf.Max(position.y, minFxHeight);
            foreach (var prefab in slot.prefabs)
            {
                if (prefab == null) continue;
                var instance = Instantiate(prefab, position, rotation);
                instance.transform.localScale *= slot.scale * scaleMultiplier;
                float lifetime = slot.lifetime > 0 ? slot.lifetime : AutoLifetime(prefab);

                if (follow != null)
                {
                    // Suit en position seulement (pas de rotation : le KO fait tourner le joueur) et ne traîne pas
                    var follower = instance.AddComponent<FxFollow>();
                    follower.target = follow;
                    follower.offset = position - follow.position;
                    follower.minHeight = minFxHeight;
                    if (lifetime > followFxMaxLifetime)
                    {
                        ScaleParticleLifetime(instance, followFxMaxLifetime / lifetime);
                        lifetime = followFxMaxLifetime;
                    }
                }
                Destroy(instance, lifetime);
            }
        }

        private static void ScaleParticleLifetime(GameObject instance, float factor)
        {
            foreach (var ps in instance.GetComponentsInChildren<ParticleSystem>(true))
            {
                var main = ps.main;
                main.startLifetimeMultiplier *= factor;
            }
        }

        private float AutoLifetime(GameObject prefab)
        {
            if (_lifetimeCache.TryGetValue(prefab, out float cached)) return cached;

            float lifetime = 0f;
            foreach (var ps in prefab.GetComponentsInChildren<ParticleSystem>(true))
            {
                var main = ps.main;
                float duration = main.loop ? 3f : main.duration + main.startDelay.constantMax + main.startLifetime.constantMax;
                lifetime = Mathf.Max(lifetime, duration);
            }
            lifetime = lifetime <= 0 ? 3f : Mathf.Clamp(lifetime, 0.5f, 10f);
            _lifetimeCache[prefab] = lifetime;
            return lifetime;
        }

        private void UpdateLoops()
        {
            if (fxLibrary == null) return;

            foreach (var puck in PuckController.All)
                SetLoop(puck, FxLoop.PuckFast, puck.Speed > puck.EjectionSpeed, FxAnchorPoint.Center);

            foreach (var player in PlayerController.All)
            {
                SetLoop(player, FxLoop.PlayerCharging, player.State == PlayerState.Charging, FxAnchorPoint.Feet);
                SetLoop(player, FxLoop.PlayerGliding, player.State == PlayerState.Dashing || player.State == PlayerState.Gliding, FxAnchorPoint.Feet);
            }

            foreach (var pair in _loops)
            {
                var instance = pair.Value;
                // Arrêté depuis un moment : on efface ce qui reste au lieu de laisser traîner la fumée
                if (!instance.Active && instance.StoppedAt >= 0f && Time.unscaledTime - instance.StoppedAt > loopFadeOut)
                {
                    foreach (var ps in instance.Systems) ps.Clear(true);
                    instance.StoppedAt = -1f;
                }
            }

            if (Time.unscaledTime > _nextLoopCleanup)
            {
                _nextLoopCleanup = Time.unscaledTime + 0.5f;
                foreach (var key in _loops.Keys.Where(k => k.owner == null).ToList())
                {
                    // Les effets ne sont plus enfants du joueur : à détruire quand il disparaît
                    if (_loops[key].Root != null) Destroy(_loops[key].Root);
                    _loops.Remove(key);
                }
            }
        }

        private void SetLoop(Component owner, FxLoop loop, bool active, FxAnchorPoint anchorPoint)
        {
            var key = (owner, loop);
            _loops.TryGetValue(key, out var instance);

            if (instance == null || instance.Root == null)
            {
                if (!active) return;
                var slot = fxLibrary.Get(loop);
                if (slot == null || slot.prefab == null) return;

                Transform anchor = FxAnchor.Find(owner, anchorPoint);
                if (anchor == null) anchor = owner.transform;
                Vector3 position = anchor.position;
                position.y = Mathf.Max(position.y, minFxHeight);
                var go = Instantiate(slot.prefab, position, Quaternion.identity);
                go.transform.localScale = Vector3.one * slot.scale;
                var follower = go.AddComponent<FxFollow>();
                follower.target = anchor;
                follower.minHeight = minFxHeight;

                instance = new LoopInstance { Root = go, Systems = go.GetComponentsInChildren<ParticleSystem>(true), Active = false };
                foreach (var ps in instance.Systems) ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                _loops[key] = instance;
            }

            if (instance.Active == active) return;
            instance.Active = active;
            instance.StoppedAt = active ? -1f : Time.unscaledTime;
            foreach (var ps in instance.Systems)
            {
                if (active) ps.Play(true);
                else ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
        }

        private static Vector3 AnchorOr(Component root, FxAnchorPoint point, Vector3 fallback)
        {
            var anchor = FxAnchor.Find(root, point);
            return anchor != null ? anchor.position : fallback;
        }
        #endregion

        private IEnumerator Punch(Transform target, float scale, float duration)
        {
            if (!_punchBaseScales.TryGetValue(target, out var baseScale))
            {
                baseScale = target.localScale;
                _punchBaseScales[target] = baseScale;
            }

            for (float t = 0; t < duration; t += Time.unscaledDeltaTime)
            {
                float k = 1f - t / duration;
                target.localScale = baseScale * (1f + (scale - 1f) * k * k);
                yield return null;
            }
            target.localScale = baseScale;
        }
    }
}
