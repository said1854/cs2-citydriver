using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace CityDriver
{
    /// <summary>
    /// Arcade-style guidance: a sign floating over the junction where the route turns, chevrons floating into
    /// the street to take, and a small arrow beside the text at the top of the screen.
    /// </summary>
    internal sealed class TurnSigns
    {
        private const float Range = 220f;
        private const float SignHeight = 6.5f;
        private const float SignMetres = 5f;
        private const float ChevronHeight = 2.2f;
        private const float ChevronMetres = 2.6f;

        private static readonly Color Blue = new Color(0.05f, 0.50f, 1f, 0.95f);

        private readonly Texture2D[] m_Boards = new Texture2D[8];
        private Texture2D m_Chevron;
        private GUIStyle m_Text;

        /// <summary>The signs in the world, for the turns close ahead.</summary>
        public void DrawWorld(IReadOnlyList<Turn> turns, float3 car)
        {
            var camera = Camera.main;
            if (Event.current.type != EventType.Repaint || camera == null || turns == null)
                return;
            Prepare();

            // The next turn, and the one after it when they come in quick succession.
            for (int i = math.min(turns.Count, 2) - 1; i >= 0; i--)
            {
                var turn = turns[i];
                float distance = math.distance(turn.Corner.xz, car.xz);
                if (distance > Range || (i == 1 && math.distance(turns[0].Corner.xz, turn.Corner.xz) > 60f))
                    continue;

                float alpha = math.saturate((Range - distance) / 40f) * (i == 0 ? 1f : 0.6f);
                Chevrons(camera, turn, alpha);
                Sign(camera, turn, distance, alpha);
            }
        }

        /// <summary>A bent arrow for the panel at the top of the screen.</summary>
        public void DrawIcon(Rect area, Manoeuvre kind)
        {
            if (Event.current.type != EventType.Repaint)
                return;
            Prepare();
            Board(area, kind);
        }

        private void Sign(Camera camera, in Turn turn, float distance, float alpha)
        {
            float bob = math.sin(UnityEngine.Time.realtimeSinceStartup * 3f) * 0.25f;
            var world = (Vector3)turn.Corner + Vector3.up * (SignHeight + bob);
            if (!Project(camera, world, out var at, out float perMetre))
                return;

            float scale = Screen.height / 1080f;
            float size = math.clamp(SignMetres * perMetre, 46f * scale, 190f * scale);
            var area = new Rect(at.x - size / 2f, at.y - size / 2f, size, size);
            var colour = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, alpha);
            Board(area, turn.Kind);

            m_Text.fontSize = (int)math.max(13f * scale, size * 0.2f);
            var label = new Rect(area.center.x - 200f, area.yMax, 400f, m_Text.fontSize * 3f);
            string text = $"{math.round(distance / 5f) * 5f:F0} m";
            if (turn.Street != null)
                text += $"\n{turn.Street}";
            m_Text.normal.textColor = Color.black;
            GUI.Label(new Rect(label.x + 2f, label.y + 2f, label.width, label.height), text, m_Text);
            m_Text.normal.textColor = Color.white;
            GUI.Label(label, text, m_Text);
            GUI.color = colour;
        }

        private void Chevrons(Camera camera, in Turn turn, float alpha)
        {
            float3 outOf = math.normalizesafe(turn.After - turn.Corner);
            float wave = UnityEngine.Time.realtimeSinceStartup * 3f;
            var colour = GUI.color;
            for (int i = 0; i < 3; i++)
            {
                var world = (Vector3)(turn.Corner + outOf * (4f + i * 5f)) + Vector3.up * ChevronHeight;
                if (!Project(camera, world, out var at, out float perMetre)
                    || !Project(camera, world + (Vector3)outOf, out var ahead, out _))
                    continue;

                float size = math.min(ChevronMetres * perMetre, 140f * Screen.height / 1080f);
                var heading = ahead - at;
                float angle = math.degrees(math.atan2(heading.y, heading.x));
                // A light running along the row shows the way to go.
                float lit = 0.55f + 0.45f * math.max(0f, math.sin(wave - i * 1.4f));

                var matrix = GUI.matrix;
                GUIUtility.RotateAroundPivot(angle, at);
                GUI.color = new Color(Blue.r, Blue.g, Blue.b, alpha * lit);
                GUI.DrawTexture(new Rect(at.x - size / 2f, at.y - size / 2f, size, size), m_Chevron);
                GUI.matrix = matrix;
            }
            GUI.color = colour;
        }

        private void Board(Rect area, Manoeuvre kind)
        {
            // Left-hand arrows are the right-hand pictures mirrored.
            bool mirror = kind == Manoeuvre.Left || kind == Manoeuvre.KeepLeft || kind == Manoeuvre.LoopLeft;
            var shape = kind == Manoeuvre.Left ? Manoeuvre.Right
                : kind == Manoeuvre.KeepLeft ? Manoeuvre.KeepRight
                : kind == Manoeuvre.LoopLeft ? Manoeuvre.LoopRight : kind;
            if (m_Boards[(int)shape] == null)
                m_Boards[(int)shape] = PaintBoard(shape);
            GUI.DrawTextureWithTexCoords(area, m_Boards[(int)shape],
                mirror ? new Rect(1f, 0f, -1f, 1f) : new Rect(0f, 0f, 1f, 1f));
        }

        /// <summary>Where a world point falls on the screen, and how many pixels a metre spans there.</summary>
        private static bool Project(Camera camera, Vector3 world, out Vector2 screen, out float perMetre)
        {
            var view = camera.WorldToViewportPoint(world);
            screen = new Vector2(view.x * Screen.width, (1f - view.y) * Screen.height);
            perMetre = view.z <= 1f ? 0f : Screen.height / (2f * view.z * math.tan(math.radians(camera.fieldOfView) / 2f));
            return view.z > 1f;
        }

        private void Prepare()
        {
            if (m_Text == null)
                m_Text = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.UpperCenter, fontStyle = FontStyle.Bold, clipping = TextClipping.Overflow,
                };
            if (m_Chevron == null)
                m_Chevron = PaintChevron();
        }

        /// <summary>A rounded blue plate with a white rim and the arrow for one manoeuvre.</summary>
        private static Texture2D PaintBoard(Manoeuvre kind)
        {
            // The arrow's shaft as points, then where its head ends and which way it points.
            float2[] shaft;
            float2 tip, way;
            switch (kind)
            {
                case Manoeuvre.Right:
                    shaft = new[] { new float2(0.33f, 0.80f), new float2(0.33f, 0.40f), new float2(0.58f, 0.40f) };
                    tip = new float2(0.83f, 0.40f);
                    way = new float2(1f, 0f);
                    break;
                case Manoeuvre.KeepRight:
                    shaft = new[] { new float2(0.40f, 0.82f), new float2(0.40f, 0.55f), new float2(0.58f, 0.37f) };
                    tip = new float2(0.77f, 0.18f);
                    way = math.normalize(new float2(1f, -1f));
                    break;
                case Manoeuvre.LoopRight:
                    // Up, round to the right and back across itself.
                    shaft = new[]
                    {
                        new float2(0.38f, 0.84f), new float2(0.38f, 0.40f), new float2(0.44f, 0.24f),
                        new float2(0.59f, 0.18f), new float2(0.74f, 0.25f), new float2(0.80f, 0.40f),
                        new float2(0.74f, 0.55f), new float2(0.60f, 0.61f), new float2(0.38f, 0.61f),
                    };
                    tip = new float2(0.11f, 0.61f);
                    way = new float2(-1f, 0f);
                    break;
                case Manoeuvre.UTurn:
                    shaft = new[]
                    {
                        new float2(0.68f, 0.82f), new float2(0.68f, 0.34f), new float2(0.58f, 0.23f),
                        new float2(0.42f, 0.23f), new float2(0.32f, 0.34f), new float2(0.32f, 0.54f),
                    };
                    tip = new float2(0.32f, 0.80f);
                    way = new float2(0f, 1f);
                    break;
                default:
                    shaft = new[] { new float2(0.50f, 0.82f), new float2(0.50f, 0.42f) };
                    tip = new float2(0.50f, 0.15f);
                    way = new float2(0f, -1f);
                    break;
            }

            const int size = 256;
            return Speedometer.Paint(size, size, (x, y) =>
            {
                var p = new float2(x, y) / size;
                var corner = math.abs(p - 0.5f) - (0.48f - 0.14f);
                float edge = math.length(math.max(corner, 0f)) + math.min(math.max(corner.x, corner.y), 0f) - 0.14f;
                var colour = edge > -0.045f ? Color.white : Blue;

                float line = 1f;
                for (int i = 1; i < shaft.Length; i++)
                    line = math.min(line, Distance(p, shaft[i - 1], shaft[i]));
                // The head is a triangle: how far back from its tip, and how far to the side.
                float back = math.dot(tip - p, way);
                float side = math.abs(math.dot(p - tip, new float2(-way.y, way.x)));
                if (line < 0.07f || (back >= 0f && back <= 0.27f && side <= back * 0.75f))
                    colour = Color.white;

                colour.a = math.saturate(-edge * size + 0.5f);
                return colour;
            });
        }

        /// <summary>A thick chevron pointing right; white, to be tinted when drawn.</summary>
        private static Texture2D PaintChevron()
        {
            const int size = 128;
            return Speedometer.Paint(size, size, (x, y) =>
            {
                var p = new float2(x, y) / size;
                var tip = new float2(0.70f, 0.50f);
                float line = math.min(Distance(p, new float2(0.32f, 0.14f), tip), Distance(p, new float2(0.32f, 0.86f), tip));
                return new Color(1f, 1f, 1f, math.saturate((0.12f - line) * size + 0.5f));
            });
        }

        private static float Distance(float2 p, float2 a, float2 b)
        {
            var along = b - a;
            return math.distance(p, a + along * math.saturate(math.dot(p - a, along) / math.lengthsq(along)));
        }
    }
}
