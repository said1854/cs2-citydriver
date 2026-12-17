using Unity.Mathematics;
using UnityEngine;

namespace CityDriver
{
    /// <summary>A round gauge with a needle, the speed in figures and the gear, drawn at the lower right.</summary>
    internal sealed class Speedometer
    {
        // Degrees clockwise from straight up: the scale runs from lower left to lower right.
        private const float StartAngle = -135f;
        private const float Sweep = 270f;
        private const float MphPerKmh = 0.621371f;

        private Texture2D m_Face;
        private GUIStyle m_Scale;
        private GUIStyle m_Figures;
        private GUIStyle m_Unit;

        public void Draw(float kmh, float topKmh, bool miles, string gear)
        {
            if (Event.current.type != EventType.Repaint)
                return;
            Prepare();

            float unit = miles ? MphPerKmh : 1f;
            float value = kmh * unit;
            float step = miles ? 20f : 40f;
            float max = math.ceil(topKmh * unit / step) * step;

            float scale = math.max(0.75f, Screen.height / 1080f);
            float size = 220f * scale;
            var centre = new Vector2(Screen.width - size / 2f - 30f * scale, Screen.height - size / 2f - 140f * scale);
            float radius = size / 2f;

            GUI.DrawTexture(new Rect(centre.x - radius, centre.y - radius, size, size), m_Face);

            m_Scale.fontSize = (int)(13f * scale);
            for (float mark = 0f; mark <= max + 0.1f; mark += step / 4f)
            {
                bool major = math.abs(mark % step) < 0.1f;
                float angle = StartAngle + Sweep * mark / max;
                Spoke(centre, angle, radius * (major ? 0.80f : 0.87f), radius * 0.95f, (major ? 3f : 1.5f) * scale,
                    Color.white);
                if (!major)
                    continue;

                float radians = math.radians(angle);
                var at = centre + new Vector2(math.sin(radians), -math.cos(radians)) * radius * 0.65f;
                GUI.Label(new Rect(at.x - 25f, at.y - 10f, 50f, 20f), mark.ToString("F0"), m_Scale);
            }

            float needle = StartAngle + Sweep * math.saturate(value / max);
            Spoke(centre, needle, -radius * 0.12f, radius * 0.86f, 4f * scale, new Color(1f, 0.3f, 0.2f));

            m_Figures.fontSize = (int)(34f * scale);
            m_Unit.fontSize = (int)(13f * scale);
            GUI.Label(new Rect(centre.x - 60f * scale, centre.y + 24f * scale, 120f * scale, 40f * scale),
                value.ToString("F0"), m_Figures);
            GUI.Label(new Rect(centre.x - 60f * scale, centre.y + 62f * scale, 120f * scale, 20f * scale),
                $"{(miles ? "mph" : "km/h")}   {gear}", m_Unit);
        }

        /// <summary>A line from radius "from" to radius "to" in the direction of the angle.</summary>
        private static void Spoke(Vector2 centre, float angle, float from, float to, float width, Color colour)
        {
            var matrix = GUI.matrix;
            var previous = GUI.color;
            GUI.color = colour;
            GUIUtility.RotateAroundPivot(angle, centre);
            GUI.DrawTexture(new Rect(centre.x - width / 2f, centre.y - to, width, to - from), Texture2D.whiteTexture);
            GUI.matrix = matrix;
            GUI.color = previous;
        }

        private void Prepare()
        {
            if (m_Face == null)
                m_Face = Disc(256);
            if (m_Scale != null)
                return;

            m_Scale = Centred(FontStyle.Normal);
            m_Figures = Centred(FontStyle.Bold);
            m_Unit = Centred(FontStyle.Normal);
        }

        private static GUIStyle Centred(FontStyle font)
        {
            var style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = font };
            style.normal.textColor = Color.white;
            return style;
        }

        /// <summary>A dark translucent disc with a light rim.</summary>
        private static Texture2D Disc(int size)
        {
            var pixels = new Color32[size * size];
            float radius = size / 2f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = math.distance(new float2(x + 0.5f, y + 0.5f), new float2(radius, radius));
                var colour = d > radius - 4f ? new Color(0.75f, 0.8f, 0.85f, 0.9f) : new Color(0.05f, 0.07f, 0.1f, 0.8f);
                colour.a *= math.saturate(radius - d);
                pixels[y * size + x] = colour;
            }

            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.SetPixels32(pixels);
            texture.Apply();
            return texture;
        }
    }
}
