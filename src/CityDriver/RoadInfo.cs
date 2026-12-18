using System;
using Unity.Mathematics;
using UnityEngine;

namespace CityDriver
{
    /// <summary>What the game knows about where and when the car is being driven.</summary>
    internal struct DriveInfo
    {
        public string Street;
        public string District;
        /// <summary>Speed limit in km/h; zero when the car is not on a road.</summary>
        public float LimitKmh;
        public DateTime Time;
        public float Celsius;
        public string Weather;
    }

    /// <summary>Shows the street, district, time and weather above the speedometer, and the speed limit beside it.</summary>
    internal sealed class RoadInfo
    {
        private const float MphPerKmh = 0.621371f;

        private Texture2D m_Sign;
        private GUIStyle m_Text;

        public void Draw(in DriveInfo info, float speedKmh, bool miles)
        {
            if (Event.current.type != EventType.Repaint)
                return;
            if (m_Text == null)
                m_Text = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, clipping = TextClipping.Clip };
            if (m_Sign == null)
                m_Sign = PaintSign();

            float scale = math.max(0.75f, Screen.height / 1080f);
            var strip = new Rect(30f * scale, Screen.height - 450f * scale, 300f * scale, 62f * scale);
            var colour = GUI.color;
            GUI.color = new Color(0.04f, 0.07f, 0.11f, 0.85f);
            GUI.DrawTexture(strip, Texture2D.whiteTexture);
            GUI.color = colour;

            string place = info.Street == null ? info.District ?? "Off road"
                : info.District == null ? info.Street : $"{info.Street}  ·  {info.District}";
            Write(new Rect(strip.x + 6f, strip.y + 6f * scale, strip.width - 12f, 26f * scale), place,
                17f * scale, FontStyle.Bold, Color.white);

            string temperature = miles ? $"{info.Celsius * 1.8f + 32f:F0} °F" : $"{info.Celsius:F0} °C";
            Write(new Rect(strip.x + 6f, strip.y + 34f * scale, strip.width - 12f, 22f * scale),
                $"{info.Time:HH:mm}  ·  {temperature}  ·  {info.Weather}", 14f * scale, FontStyle.Normal,
                new Color(0.75f, 0.84f, 0.95f));

            if (info.LimitKmh <= 0f)
                return;

            float unit = miles ? MphPerKmh : 1f;
            float limit = math.round(info.LimitKmh * unit / 5f) * 5f;
            // A little over is forgiven, as on a real road.
            bool over = speedKmh * unit > limit + 3f;
            float size = 76f * scale;
            if (over)
                size *= 1f + 0.08f * math.abs(math.sin(UnityEngine.Time.realtimeSinceStartup * 5f));
            // Right of the gauge.
            var centre = new Vector2(320f * scale, Screen.height - 260f * scale);
            var sign = new Rect(centre.x - size / 2f, centre.y - size / 2f, size, size);
            GUI.DrawTexture(sign, m_Sign);
            Write(sign, limit.ToString("F0"), size * 0.36f, FontStyle.Bold,
                over ? new Color(0.85f, 0.05f, 0.05f) : Color.black);
        }

        private void Write(Rect rect, string text, float size, FontStyle font, Color colour)
        {
            m_Text.fontSize = (int)size;
            m_Text.fontStyle = font;
            m_Text.normal.textColor = colour;
            GUI.Label(rect, text, m_Text);
        }

        /// <summary>A white disc with a red ring.</summary>
        private static Texture2D PaintSign()
        {
            const int size = 192;
            return Speedometer.Paint(size, size, (x, y) =>
            {
                float d = math.distance(new float2(x, y), new float2(size / 2f, size / 2f));
                var colour = d > size * 0.37f ? new Color(0.85f, 0.08f, 0.08f) : Color.white;
                colour.a = math.saturate(size / 2f - 1f - d);
                return colour;
            });
        }
    }
}
