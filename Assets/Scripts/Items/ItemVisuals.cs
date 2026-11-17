using System.Collections.Generic;
using UnityEngine;

namespace Assets.Scripts.Items
{
    /// <summary>
    /// Visuels provisoires des objets, construits en code (pas de modèle) : canette en cylindres, cercles au sol en LineRenderer.
    /// À remplacer par les modèles et les FX des artistes.
    /// </summary>
    public static class ItemVisuals
    {
        private static Material _lineMaterial;
        private static Shader _litShader;

        /// <summary>Matériau des lignes (cercles, traînée) : Sprites/Default, comme la ligne de visée</summary>
        public static Material LineMaterial
        {
            get
            {
                if (_lineMaterial == null) _lineMaterial = new Material(Shader.Find("Sprites/Default")) { name = "Objets (lignes)" };
                return _lineMaterial;
            }
        }

        // Matériaux partagés par couleur : Destroy(gameObject) ne libère pas les matériaux créés en code, et chaque pièce
        // de chaque visuel (une trentaine par caddie) en créait un. Les couleurs viennent de la config : il y en a peu.
        // Ne jamais modifier la couleur d'un matériau rendu par LitMaterial (il est partagé) : redemander LitMaterial(autre couleur)
        private static readonly Dictionary<Color, Material> _litCache = new();
        private static readonly Dictionary<Color, Material> _arrowMaterials = new();
        private static Mesh _arrowMesh;

        public static Material LitMaterial(Color color)
        {
            // Test != null : un matériau détruit (sortie du Play mode) est recréé
            if (_litCache.TryGetValue(color, out var cached) && cached != null) return cached;
            if (_litShader == null) _litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard") ?? Shader.Find("Sprites/Default");
            var material = new Material(_litShader) { color = color };
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", 0.75f);
            if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", 0.3f);
            _litCache[color] = material;
            return material;
        }

        /// <summary>Taille de la canette à l'échelle 1 (proche de la taille d'un joueur : lisible en vue de dessus)</summary>
        private const float CanSize = 1.4f;

        /// <summary>Modèle provisoire d'un objet, pivot au centre</summary>
        public static GameObject CreateModel(ItemKind kind, Transform parent, ItemsConfig config, float scale) => kind switch
        {
            ItemKind.Chocolate => CreateChocolate(parent, config.chocolate.color, config.chocolate.wrapperColor, scale),
            ItemKind.CanThrower => CreateTinCan(parent, config.canThrower.color, config.canThrower.labelColor, scale),
            ItemKind.Firecracker => CreateFirecracker(parent, config.firecracker.color, config.firecracker.accentColor, scale),
            ItemKind.Decoy => CreateDecoyIcon(parent, config.decoy.color, scale),
            ItemKind.Cart => CreateCartIcon(parent, config.cart, scale),
            ItemKind.Bat => CreateBat(parent, config.bat.color, config.bat.accentColor, scale),
            _ => CreateCan(parent, config.ColorOf(kind), scale),
        };

        /// <summary>Batte de baseball : manche fin à poignée blanche, bout épais (axe sur Y, bout vers le haut), pivot au centre, sans collider</summary>
        public static GameObject CreateBat(Transform parent, Color wood, Color grip, float scale)
        {
            var root = new GameObject("Batte");
            root.transform.SetParent(parent, false);
            root.transform.localScale = Vector3.one * (scale * CanSize);
            Cylinder(root.transform, "Manche", new Vector3(0f, -0.12f, 0f), new Vector3(0.05f, 0.14f, 0.05f), wood);
            Cylinder(root.transform, "Poignee", new Vector3(0f, -0.22f, 0f), new Vector3(0.056f, 0.05f, 0.056f), grip);
            Cylinder(root.transform, "Pommeau", new Vector3(0f, -0.275f, 0f), new Vector3(0.075f, 0.012f, 0.075f), wood);
            Cylinder(root.transform, "Milieu", new Vector3(0f, 0.06f, 0f), new Vector3(0.075f, 0.08f, 0.075f), wood);
            Cylinder(root.transform, "Bout", new Vector3(0f, 0.2f, 0f), new Vector3(0.1f, 0.09f, 0.1f), wood);
            return root;
        }

        /// <summary>Boîte de conserve (plus trapue que la canette, étiquette colorée), axe sur Y, pivot au centre, sans collider</summary>
        public static GameObject CreateTinCan(Transform parent, Color metal, Color label, float scale)
        {
            var root = new GameObject("Conserve");
            root.transform.SetParent(parent, false);
            root.transform.localScale = Vector3.one * (scale * CanSize);
            Cylinder(root.transform, "Corps", Vector3.zero, new Vector3(0.24f, 0.13f, 0.24f), metal);
            Cylinder(root.transform, "Etiquette", Vector3.zero, new Vector3(0.246f, 0.08f, 0.246f), label);
            Cylinder(root.transform, "Couvercle", new Vector3(0f, 0.132f, 0f), new Vector3(0.2f, 0.006f, 0.2f), Color.Lerp(metal, Color.white, 0.3f));
            return root;
        }

        /// <summary>Pétard : bâton rouge à bandes dorées, mèche sombre en haut (axe sur Y), pivot au centre, sans collider</summary>
        public static GameObject CreateFirecracker(Transform parent, Color body, Color accent, float scale)
        {
            var root = new GameObject("Petard");
            root.transform.SetParent(parent, false);
            root.transform.localScale = Vector3.one * (scale * CanSize);
            Cylinder(root.transform, "Baton", Vector3.zero, new Vector3(0.13f, 0.17f, 0.13f), body);
            Cylinder(root.transform, "Bande", new Vector3(0f, 0.07f, 0f), new Vector3(0.135f, 0.025f, 0.135f), accent);
            Cylinder(root.transform, "Bande", new Vector3(0f, -0.07f, 0f), new Vector3(0.135f, 0.025f, 0.135f), accent);
            Cylinder(root.transform, "Meche", new Vector3(0f, 0.22f, 0f), new Vector3(0.025f, 0.06f, 0.025f), new Color(0.15f, 0.12f, 0.1f));
            return root;
        }

        /// <summary>Palet leurre : deux palets empilés en décalé, un plein et un « fantôme » de la couleur de l'objet</summary>
        public static GameObject CreateDecoyIcon(Transform parent, Color color, float scale)
        {
            var root = new GameObject("Leurre");
            root.transform.SetParent(parent, false);
            root.transform.localScale = Vector3.one * (scale * CanSize);
            // Axe des cylindres sur Y comme les autres objets : les palets sont « debout » puis penchés par le pivot
            Cylinder(root.transform, "Palet", new Vector3(0f, -0.04f, -0.06f), new Vector3(0.26f, 0.03f, 0.26f), new Color(0.12f, 0.12f, 0.14f));
            Cylinder(root.transform, "Faux", new Vector3(0f, 0.04f, 0.06f), new Vector3(0.26f, 0.03f, 0.26f), color);
            return root;
        }

        /// <summary>Caddie en barreaux (pivot au sol, avant vers +Z), de la taille des réglages, sans collider</summary>
        public static GameObject CreateCart(Transform parent, CartSettings settings)
        {
            var root = new GameObject("Caddie (visuel)");
            root.transform.SetParent(parent, false);
            float w = settings.width, l = settings.length, h = settings.height;
            float bar = 0.03f;
            Color metal = settings.color;
            float bottom = 0.14f;

            // Roues
            foreach (var x in new[] { -w * 0.4f, w * 0.4f })
                foreach (var z in new[] { -l * 0.4f, l * 0.4f })
                {
                    var wheel = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    wheel.name = "Roue";
                    Object.Destroy(wheel.GetComponent<Collider>());
                    wheel.transform.SetParent(root.transform, false);
                    wheel.transform.localPosition = new Vector3(x, 0.06f, z);
                    wheel.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                    wheel.transform.localScale = new Vector3(0.12f, 0.02f, 0.12f);
                    wheel.GetComponent<Renderer>().sharedMaterial = LitMaterial(new Color(0.1f, 0.1f, 0.12f));
                }

            // Fond du panier
            Box(root.transform, "Fond", new Vector3(0f, bottom, 0f), new Vector3(w, bar, l), metal);
            // Barres horizontales (bas et haut) sur les quatre côtés
            foreach (var y in new[] { bottom + (h - bottom) * 0.5f, h })
            {
                Box(root.transform, "Barre", new Vector3(-w * 0.5f, y, 0f), new Vector3(bar, bar, l), metal);
                Box(root.transform, "Barre", new Vector3(w * 0.5f, y, 0f), new Vector3(bar, bar, l), metal);
                Box(root.transform, "Barre", new Vector3(0f, y, l * 0.5f), new Vector3(w, bar, bar), metal);
                Box(root.transform, "Barre", new Vector3(0f, y, -l * 0.5f), new Vector3(w, bar, bar), metal);
            }
            // Barreaux verticaux
            for (int i = 0; i <= 3; i++)
            {
                float z = Mathf.Lerp(-l * 0.5f, l * 0.5f, i / 3f);
                Box(root.transform, "Barreau", new Vector3(-w * 0.5f, (bottom + h) * 0.5f, z), new Vector3(bar, h - bottom, bar), metal);
                Box(root.transform, "Barreau", new Vector3(w * 0.5f, (bottom + h) * 0.5f, z), new Vector3(bar, h - bottom, bar), metal);
            }
            for (int i = 1; i <= 2; i++)
            {
                float x = Mathf.Lerp(-w * 0.5f, w * 0.5f, i / 3f);
                Box(root.transform, "Barreau", new Vector3(x, (bottom + h) * 0.5f, l * 0.5f), new Vector3(bar, h - bottom, bar), metal);
                Box(root.transform, "Barreau", new Vector3(x, (bottom + h) * 0.5f, -l * 0.5f), new Vector3(bar, h - bottom, bar), metal);
            }
            // Poignée à l'arrière
            Box(root.transform, "Poignee", new Vector3(0f, h + 0.08f, -l * 0.5f - 0.08f), new Vector3(w * 0.9f, 0.05f, 0.05f), settings.handleColor);
            return root;
        }

        /// <summary>
        /// Flèche qui pointe vers le bas (au-dessus de la poignée d'un caddie : « monte ici »). Pyramide à 4 faces sur une tige,
        /// non éclairée pour rester bien visible, pointe au pivot.
        /// </summary>
        public static GameObject CreateMountArrow(Transform parent, Color color)
        {
            var root = new GameObject("Flèche (monter)");
            root.transform.SetParent(parent, false);

            const float tip = 0.22f, half = 0.13f;
            // Maillage et matériau partagés entre les caddies (sinon un de chaque par caddie, jamais libérés)
            if (_arrowMesh == null)
            {
                var mesh = new Mesh { name = "Flèche" };
                var vertices = new List<Vector3> { Vector3.zero };
                var corners = new[] { new Vector3(-half, tip, -half), new Vector3(half, tip, -half), new Vector3(half, tip, half), new Vector3(-half, tip, half) };
                vertices.AddRange(corners);
                var triangles = new List<int>();
                for (int i = 0; i < 4; i++)
                {
                    triangles.Add(0);
                    triangles.Add(1 + (i + 1) % 4);
                    triangles.Add(1 + i);
                }
                // Dessus de la pointe
                triangles.AddRange(new[] { 1, 2, 3, 1, 3, 4 });
                mesh.SetVertices(vertices);
                mesh.SetTriangles(triangles, 0);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                _arrowMesh = mesh;
            }

            if (!_arrowMaterials.TryGetValue(color, out var material) || material == null)
                _arrowMaterials[color] = material = new Material(LineMaterial) { name = "Flèche", color = color };
            var head = new GameObject("Pointe");
            head.transform.SetParent(root.transform, false);
            head.AddComponent<MeshFilter>().sharedMesh = _arrowMesh;
            head.AddComponent<MeshRenderer>().sharedMaterial = material;

            var shaft = GameObject.CreatePrimitive(PrimitiveType.Cube);
            shaft.name = "Tige";
            Object.Destroy(shaft.GetComponent<Collider>());
            shaft.transform.SetParent(root.transform, false);
            shaft.transform.localPosition = new Vector3(0f, tip + 0.1f, 0f);
            shaft.transform.localScale = new Vector3(0.08f, 0.2f, 0.08f);
            shaft.GetComponent<Renderer>().sharedMaterial = material;
            return root;
        }

        /// <summary>Petit caddie pour l'objet au sol et au-dessus de la tête (pivot au centre)</summary>
        public static GameObject CreateCartIcon(Transform parent, CartSettings settings, float scale)
        {
            var root = new GameObject("Caddie (icône)");
            root.transform.SetParent(parent, false);
            root.transform.localScale = Vector3.one * (scale * 0.55f);
            var cart = CreateCart(root.transform, settings);
            cart.transform.localPosition = new Vector3(0f, -settings.height * 0.5f, 0f);
            return root;
        }

        private static void Cylinder(Transform parent, string name, Vector3 position, Vector3 size, Color color)
        {
            var part = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            part.name = name;
            Object.Destroy(part.GetComponent<Collider>());
            part.transform.SetParent(parent, false);
            part.transform.localPosition = position;
            part.transform.localScale = size;
            part.GetComponent<Renderer>().sharedMaterial = LitMaterial(color);
        }

        /// <summary>Tablette de chocolat à moitié dans son papier (~0.45 de long à l'échelle 1), pivot au centre, sans collider</summary>
        public static GameObject CreateChocolate(Transform parent, Color chocolate, Color wrapper, float scale)
        {
            var root = new GameObject("Chocolat");
            root.transform.SetParent(parent, false);
            root.transform.localScale = Vector3.one * (scale * CanSize);

            // À plat (grande face vers le haut) : la caméra regarde presque de dessus, une tablette debout ne montrerait que sa tranche
            Box(root.transform, "Tablette", Vector3.zero, new Vector3(0.24f, 0.05f, 0.36f), chocolate);
            Box(root.transform, "Papier", new Vector3(0f, 0f, -0.07f), new Vector3(0.25f, 0.06f, 0.22f), wrapper);
            // Carrés de la tablette, sur la partie déballée
            for (int col = 0; col < 2; col++)
                Box(root.transform, "Carre", new Vector3(col == 0 ? -0.055f : 0.055f, 0.027f, 0.115f), new Vector3(0.095f, 0.012f, 0.095f), Color.Lerp(chocolate, Color.white, 0.15f));
            return root;
        }

        private static void Box(Transform parent, string name, Vector3 position, Vector3 size, Color color)
        {
            var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
            part.name = name;
            Object.Destroy(part.GetComponent<Collider>());
            part.transform.SetParent(parent, false);
            part.transform.localPosition = position;
            part.transform.localScale = size;
            part.GetComponent<Renderer>().sharedMaterial = LitMaterial(color);
        }

        private static Material _softMaterial;

        /// <summary>Particules rondes et douces (texture en dégradé radial générée au lancement)</summary>
        public static Material SoftMaterial
        {
            get
            {
                if (_softMaterial != null) return _softMaterial;
                const int size = 64;
                var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Fumée (dégradé)" };
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(size * 0.5f, size * 0.5f)) / (size * 0.5f);
                        float a = Mathf.Clamp01(1f - d);
                        texture.SetPixel(x, y, new Color(1f, 1f, 1f, a * a * (3f - 2f * a)));
                    }
                texture.Apply();
                _softMaterial = new Material(Shader.Find("Sprites/Default")) { name = "Objets (particules douces)", mainTexture = texture };
                return _softMaterial;
            }
        }

        /// <summary>Fumée qui sort derrière un projectile (émise selon la distance parcourue, dans le monde)</summary>
        public static ParticleSystem CreateSmokeTrail(Transform parent, float scale)
        {
            var go = new GameObject("Fumée");
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.75f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.1f, 0.4f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.18f * scale, 0.3f * scale);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 1f, 1f, 0.85f), new Color(0.82f, 0.82f, 0.8f, 0.85f));
            main.gravityModifier = -0.05f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 200;

            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.rateOverDistance = 9f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.05f * scale;

            // Grossit et s'efface
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.6f), new Keyframe(1f, 1.8f)));
            var color = ps.colorOverLifetime;
            color.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.75f, 0.75f, 0.75f), 1f) },
                new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0f, 1f) });
            color.color = gradient;

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = SoftMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ps.Play();
            return ps;
        }

        /// <summary>Miettes (petits carrés) qui tombent autour du joueur ; le débit se règle par l'émission</summary>
        public static ParticleSystem CreateCrumbs(Transform parent, Color color)
        {
            var go = new GameObject("Miettes");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.up * 0.45f;
            // Le cône émet vers le haut : les miettes sautent un peu puis retombent (sinon elles passent sous le sol aussitôt)
            go.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.loop = true;
            main.duration = 1f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.4f, 0.55f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.9f, 1.6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.1f);
            main.startColor = new ParticleSystem.MinMaxGradient(Color.Lerp(color, Color.white, 0.1f), Color.Lerp(color, Color.white, 0.35f));
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI);
            main.gravityModifier = 1.2f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 60;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 40f;
            shape.radius = 0.1f;

            var emission = ps.emission;
            emission.rateOverTime = 0f;

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = LineMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            ps.Play();
            return ps;
        }

        /// <summary>Canette (hauteur ~0.42 à l'échelle 1), pivot au centre, sans collider</summary>
        public static GameObject CreateCan(Transform parent, Color color, float scale)
        {
            var root = new GameObject("Canette");
            root.transform.SetParent(parent, false);
            root.transform.localScale = Vector3.one * (scale * CanSize);

            var metal = new Color(0.82f, 0.84f, 0.86f);
            var band = Color.Lerp(color, Color.black, 0.65f);

            // Le cylindre primitif fait 2 de haut et 1 de diamètre
            Part("Corps", new Vector3(0f, 0f, 0f), new Vector3(0.2f, 0.15f, 0.2f), color);
            Part("Bandeau", new Vector3(0f, 0.03f, 0f), new Vector3(0.206f, 0.035f, 0.206f), band);
            Part("Haut", new Vector3(0f, 0.155f, 0f), new Vector3(0.17f, 0.008f, 0.17f), metal);
            Part("Bas", new Vector3(0f, -0.155f, 0f), new Vector3(0.17f, 0.008f, 0.17f), metal);
            return root;

            void Part(string name, Vector3 position, Vector3 size, Color partColor)
            {
                var part = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                part.name = name;
                Object.Destroy(part.GetComponent<Collider>());
                part.transform.SetParent(root.transform, false);
                part.transform.localPosition = position;
                part.transform.localScale = size;
                part.GetComponent<Renderer>().sharedMaterial = LitMaterial(partColor);
            }
        }

        /// <summary>Cercle (ou arc) horizontal en LineRenderer, dans le repère local du parent</summary>
        public static LineRenderer CreateRing(Transform parent, string name, float radius, float width, Color color, int segments = 64)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var line = go.AddComponent<LineRenderer>();
            line.sharedMaterial = LineMaterial;
            line.useWorldSpace = false;
            line.loop = true;
            line.alignment = LineAlignment.TransformZ;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.numCapVertices = 2;
            // Couché sur le sol : la ligne est dessinée face à l'axe Z local, tourné vers le haut
            go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            line.widthMultiplier = width;
            line.startColor = line.endColor = color;
            SetArc(line, radius, 1f, segments);
            return line;
        }

        /// <summary>Redessine un cercle (fraction 1) ou un arc (fraction &lt; 1, part du haut, sens horaire)</summary>
        public static void SetArc(LineRenderer line, float radius, float fraction, int segments = 64)
        {
            fraction = Mathf.Clamp01(fraction);
            bool full = fraction >= 0.999f;
            line.loop = full;
            int count = full ? segments : Mathf.Max(2, Mathf.CeilToInt(segments * fraction) + 1);
            if (line.positionCount != count) line.positionCount = count;
            for (int i = 0; i < count; i++)
            {
                float t = full ? (float)i / segments : (float)i / (count - 1) * fraction;
                float angle = Mathf.PI * 0.5f - t * Mathf.PI * 2f;
                line.SetPosition(i, new Vector3(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius, 0f));
            }
        }

        public static Color WithAlpha(Color color, float alpha)
        {
            color.a = alpha;
            return color;
        }
    }
}
