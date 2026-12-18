using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace CityDriver
{
    /// <summary>
    /// A round map at the top left, turned so that the car always points up: roads, the route, the destination
    /// and a north mark. It is painted pixel by pixel into one texture.
    /// </summary>
    internal sealed class MiniMap
    {
        private const int Size = 256;
        private const float Half = Size / 2f;
        private const float Radius = Half - 6f;
        private const float Interval = 1f / 15f;

        private static readonly Color Ground = new Color(0.07f, 0.10f, 0.13f, 0.88f);
        private static readonly Color Rim = new Color(0.75f, 0.82f, 0.90f, 1f);
        private static readonly Color Road = new Color(0.55f, 0.60f, 0.66f, 1f);
        private static readonly Color Way = new Color(0.15f, 0.65f, 1f, 1f);
        private static readonly Color Target = new Color(1f, 0.28f, 0.22f, 1f);

        private readonly Color32[] m_Pixels = new Color32[Size * Size];
        private Texture2D m_Texture;
        private GUIStyle m_North;
        private float m_Next;

        private float2 m_Car;
        private float2 m_Forward;
        private float m_Scale;

        /// <summary>Road centre lines near the car, as pairs of points (x east, z north).</summary>
        public readonly List<float4> Roads = new List<float4>();

        /// <summary>Where the map is drawn, in screen pixels from the top left.</summary>
        public static Rect Area(float scale) => new Rect(20f * scale, 90f * scale, 250f * scale, 250f * scale);

        public void Draw(float3 car, float yaw, float metres, IReadOnlyList<float3> route, float3? destination)
        {
            if (Event.current.type != EventType.Repaint)
                return;

            m_Car = car.xz;
            m_Forward = new float2(math.sin(yaw), math.cos(yaw));
            m_Scale = Radius / metres;

            if (m_Texture == null)
                m_Texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            if (UnityEngine.Time.realtimeSinceStartup >= m_Next)
            {
                m_Next = UnityEngine.Time.realtimeSinceStartup + Interval;
                Paint(route, destination);
            }

            float scale = math.max(0.75f, Screen.height / 1080f);
            var area = Area(scale);
            float size = area.width;
            GUI.DrawTexture(area, m_Texture);

            if (m_North == null)
            {
                m_North = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
                m_North.normal.textColor = Color.white;
            }
            m_North.fontSize = (int)(15f * scale);
            var north = Turned(new float2(0f, 1f)) * (size / 2f * 0.86f);
            GUI.Label(new Rect(area.center.x + north.x - 12f, area.center.y - north.y - 12f, 24f, 24f), "N", m_North);
        }

        /// <summary>A world direction as (right, up) on the map.</summary>
        private float2 Turned(float2 direction) => new float2(
            direction.x * m_Forward.y - direction.y * m_Forward.x,
            math.dot(direction, m_Forward));

        /// <summary>A world position in texture pixels, origin at the bottom left.</summary>
        private float2 ToMap(float2 world) => Half + Turned(world - m_Car) * m_Scale;

        private void Paint(IReadOnlyList<float3> route, float3? destination)
        {
            var clear = new Color32(0, 0, 0, 0);
            var ground = (Color32)Ground;
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                float d = math.distance(new float2(x + 0.5f, y + 0.5f), new float2(Half, Half));
                m_Pixels[y * Size + x] = d <= Radius ? ground : d <= Half - 1f ? (Color32)Rim : clear;
            }

            foreach (var road in Roads)
                Line(ToMap(road.xy), ToMap(road.zw), 3.5f, Road);

            if (route != null)
                for (int i = 1; i < route.Count; i++)
                    Line(ToMap(route[i - 1].xz), ToMap(route[i].xz), 7f, Way);

            if (destination.HasValue)
            {
                // A destination outside the map sits on its edge, showing the direction to it.
                var from = ToMap(destination.Value.xz) - Half;
                float length = math.length(from);
                if (length > Radius - 9f)
                    from *= (Radius - 9f) / length;
                Line(Half + from, Half + from, 17f, Rim);
                Line(Half + from, Half + from, 12f, Target);
            }

            // The car: an arrow head pointing up.
            var tip = new float2(Half, Half + 13f);
            var left = new float2(Half - 9f, Half - 10f);
            var right = new float2(Half + 9f, Half - 10f);
            var notch = new float2(Half, Half - 4f);
            Line(tip, left, 5f, Color.white);
            Line(tip, right, 5f, Color.white);
            Line(left, notch, 5f, Color.white);
            Line(right, notch, 5f, Color.white);
            Line(tip, notch, 7f, Color.white);

            m_Texture.SetPixels32(m_Pixels);
            m_Texture.Apply(false);
        }

        /// <summary>A line with round ends and soft edges, kept inside the map.</summary>
        private void Line(float2 a, float2 b, float width, Color colour)
        {
            float half = width / 2f;
            int x0 = math.max(0, (int)(math.min(a.x, b.x) - half - 1f));
            int x1 = math.min(Size - 1, (int)(math.max(a.x, b.x) + half + 1f));
            int y0 = math.max(0, (int)(math.min(a.y, b.y) - half - 1f));
            int y1 = math.min(Size - 1, (int)(math.max(a.y, b.y) + half + 1f));

            var along = b - a;
            float squared = math.max(math.lengthsq(along), 0.0001f);
            var centre = new float2(Half, Half);
            for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                var p = new float2(x + 0.5f, y + 0.5f);
                if (math.distancesq(p, centre) > Radius * Radius)
                    continue;

                float t = math.saturate(math.dot(p - a, along) / squared);
                float cover = math.saturate(half - math.distance(p, a + along * t) + 0.5f);
                if (cover > 0f)
                    m_Pixels[y * Size + x] = Color32.Lerp(m_Pixels[y * Size + x], colour, cover);
            }
        }
    }
}
