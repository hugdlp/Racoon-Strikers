using UnityEngine;
using UnityEngine.UIElements;

namespace Assets.Scripts.Menus
{
    public enum JaggedShape { Card, Band, Slash, Tile, Tag }

    /// <summary>
    /// Forme découpée façon comics : aplat, trait noir, ombre noire épaisse dessous et éclats qui dépassent.
    /// Utilisable dans l'UI Builder (Project > Custom Controls) : forme, couleur, graine (change la découpe), ombre.
    /// </summary>
    [UxmlElement]
    public partial class JaggedCard : VisualElement
    {
        private static readonly Color Ink = new(0.075f, 0.065f, 0.06f);

        // Découpes en fraction de la taille, dans le sens des aiguilles d'une montre depuis le coin haut gauche
        private static readonly Vector2[] CardShape =
        {
            new(0.02f, 0.005f), new(0.955f, 0f), new(0.958f, 0.085f), new(1f, 0.095f), new(0.985f, 0.84f), new(0.955f, 0.845f), new(0.945f, 1f), new(0.045f, 1f), new(0.03f, 0.62f),
        };
        private static readonly Vector2[] BandShape =
        {
            new(0f, 0.10f), new(0.365f, 0.06f), new(0.366f, 0f), new(0.503f, 0.02f), new(0.504f, 0.09f), new(0.533f, 0.09f), new(0.534f, 0.01f), new(0.845f, 0.09f), new(1f, 0.09f),
            new(1f, 0.90f), new(0.615f, 0.90f), new(0.614f, 1f), new(0.478f, 0.975f), new(0.477f, 0.90f), new(0.449f, 0.90f), new(0.448f, 0.97f), new(0f, 0.90f),
        };
        private static readonly Vector2[] SlashShape = { new(0f, 1f), new(0.24f, 0.18f), new(0.36f, 0f), new(1f, 0f), new(1f, 1f) };
        private static readonly Vector2[] TileShape = { new(0.01f, 0.015f), new(0.93f, 0f), new(0.935f, 0.05f), new(1f, 0.055f), new(0.99f, 1f), new(0f, 0.98f) };
        private static readonly Vector2[] TagShape = { new(0.02f, 0.08f), new(1f, 0f), new(0.975f, 0.94f), new(0f, 1f) };

        private JaggedShape _shape = JaggedShape.Card;
        private Color _fill = Color.white;
        private int _seed;
        private float _shadow = 7f;
        private float _stroke = 2f;

        [UxmlAttribute] public JaggedShape shape { get => _shape; set { _shape = value; MarkDirtyRepaint(); } }
        [UxmlAttribute] public Color fill { get => _fill; set { if (_fill == value) return; _fill = value; MarkDirtyRepaint(); } }
        [UxmlAttribute] public int seed { get => _seed; set { _seed = value; MarkDirtyRepaint(); } }
        [UxmlAttribute] public float shadow { get => _shadow; set { if (_shadow == value) return; _shadow = value; MarkDirtyRepaint(); } }
        [UxmlAttribute] public float stroke { get => _stroke; set { _stroke = value; MarkDirtyRepaint(); } }

        public JaggedCard() => generateVisualContent += Draw;

        private Vector2[] Points => _shape switch
        {
            JaggedShape.Band => BandShape,
            JaggedShape.Slash => SlashShape,
            JaggedShape.Tile => TileShape,
            JaggedShape.Tag => TagShape,
            _ => CardShape,
        };

        private void Draw(MeshGenerationContext context)
        {
            float w = layout.width, h = layout.height;
            if (float.IsNaN(w) || w < 2f || h < 2f || _fill.a <= 0f) return;
            var painter = context.painter2D;
            var points = Points;
            var random = new System.Random(_seed * 7919 + 17);
            var line = new Vector2[points.Length];
            float jitter = _shape == JaggedShape.Band || _shape == JaggedShape.Slash ? 0f : 0.012f;
            for (int i = 0; i < points.Length; i++)
                line[i] = new Vector2((points[i].x + Jitter(random, jitter)) * w, (points[i].y + Jitter(random, jitter)) * h);

            if (_shape == JaggedShape.Card)
            {
                // Éclats de papier derrière la carte : un à gauche, un à droite
                float left = 0.52f + Jitter(random, 0.06f), right = 0.70f + Jitter(random, 0.06f);
                Polygon(painter, _fill, true, new Vector2(0.03f * w, left * h), new Vector2(-0.025f * w, (left + 0.28f) * h), new Vector2(0.012f * w, (left + 0.26f) * h), new Vector2(0.05f * w, (left + 0.30f) * h));
                Polygon(painter, _fill, true, new Vector2(0.985f * w, right * h), new Vector2(1.025f * w, (right - 0.10f) * h), new Vector2(1.012f * w, (right + 0.17f) * h), new Vector2(0.95f * w, (right + 0.20f) * h));
            }
            if (_shadow > 0f)
            {
                var low = (Vector2[])line.Clone();
                for (int i = 0; i < low.Length; i++) low[i].y += _shadow;
                Polygon(painter, Ink, true, low);
            }
            Polygon(painter, _fill, _stroke > 0f, line);
        }

        private static float Jitter(System.Random random, float amount) => ((float)random.NextDouble() * 2f - 1f) * amount;

        private void Polygon(Painter2D painter, Color color, bool outline, params Vector2[] points)
        {
            painter.fillColor = color;
            painter.strokeColor = Ink;
            painter.lineWidth = Mathf.Max(_stroke, 0.01f);
            painter.lineJoin = LineJoin.Miter;
            painter.BeginPath();
            painter.MoveTo(points[0]);
            for (int i = 1; i < points.Length; i++) painter.LineTo(points[i]);
            painter.ClosePath();
            painter.Fill();
            if (outline && _stroke > 0f) painter.Stroke();
        }
    }
}
