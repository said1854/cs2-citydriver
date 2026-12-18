using Unity.Mathematics;
using UnityEngine;

namespace CityDriver
{
    /// <summary>
    /// What the driver sees in front of them in the in-car view. The game's cars have no interiors, so the
    /// dashboard, window pillars and steering wheel are painted over the picture.
    /// </summary>
    internal sealed class Cockpit
    {
        private const float WheelTurn = 110f;

        private static readonly Color Trim = new Color(0.035f, 0.040f, 0.050f, 1f);
        private static readonly Color Shine = new Color(0.16f, 0.18f, 0.22f, 1f);

        private Texture2D m_Frame;
        private Texture2D m_Wheel;

        /// <summary>steer runs from -1 (left) to 1 (right).</summary>
        public void Draw(float steer)
        {
            if (Event.current.type != EventType.Repaint)
                return;
            if (m_Frame == null)
                m_Frame = PaintFrame();
            if (m_Wheel == null)
                m_Wheel = PaintWheel();

            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), m_Frame, ScaleMode.StretchToFill);

            float size = Screen.height * 0.34f;
            var centre = new Vector2(Screen.width * 0.36f, Screen.height * 1.05f);
            var matrix = GUI.matrix;
            GUIUtility.RotateAroundPivot(steer * WheelTurn, centre);
            GUI.DrawTexture(new Rect(centre.x - size / 2f, centre.y - size / 2f, size, size), m_Wheel);
            GUI.matrix = matrix;
        }

        /// <summary>Dashboard, window pillars and the edge of the roof; clear everywhere else.</summary>
        private static Texture2D PaintFrame()
        {
            const int width = 960, height = 540;
            return Speedometer.Paint(width, height, (x, y) =>
            {
                float u = x / width, v = y / height;
                // The dashboard is highest behind the wheel.
                float hump = 0.03f * math.exp(-math.pow((u - 0.36f) / 0.13f, 2f));
                float dash = 0.87f - hump + 0.04f * math.pow(math.abs(u - 0.5f) * 2f, 2f);
                float left = 0.06f - 0.06f * math.saturate(v / 0.87f);
                float right = 1f - left;

                float inside = math.max(math.max((v - dash) * height, (0.035f - v) * height),
                    math.max((left - u) * width, (u - right) * width));
                float alpha = math.saturate(inside + 0.5f);
                var colour = v > dash && v < dash + 0.012f ? Shine : Trim;
                colour.a = alpha;
                return colour;
            });
        }

        private static Texture2D PaintWheel()
        {
            const int size = 512;
            return Speedometer.Paint(size, size, (x, y) =>
            {
                var p = (new float2(x, y) - size / 2f) / (size / 2f);
                float d = math.length(p);
                float pixel = 2f / size;

                float rim = math.saturate((0.085f - math.abs(d - 0.88f)) / pixel + 0.5f);
                float hub = math.saturate((0.26f - d) / pixel + 0.5f);
                // Spokes to the left, to the right and downwards.
                bool spoke = d < 0.85f && ((math.abs(p.y) < 0.09f) || (math.abs(p.x) < 0.09f && p.y > 0f));
                float alpha = math.max(math.max(rim, hub), spoke ? 1f : 0f);

                var colour = math.abs(d - 0.91f) < 0.015f || d < 0.09f ? Shine : new Color(0.08f, 0.09f, 0.11f, 1f);
                colour.a = alpha;
                return colour;
            });
        }
    }
}
