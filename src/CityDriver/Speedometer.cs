using Unity.Mathematics;
using UnityEngine;

namespace CityDriver
{
    /// <summary>
    /// A round gauge at the lower left: a lit arc and needle for the speed, the speed in figures and the gear.
    /// Its pictures are painted in code, so the mod ships no image files.
    /// </summary>
    internal sealed class Speedometer
    {
        // Degrees clockwise from straight up: the scale runs from lower left to lower right.
        private const float StartAngle = -135f;
        private const float Sweep = 270f;
        private const float MphPerKmh = 0.621371f;
        private const float RedZone = 0.85f;
        private const int TextureSize = 512;
        private const int ArcSegments = 90;

        // Radii as parts of the gauge radius.
        private const float ArcInner = 0.83f, ArcOuter = 0.93f;

        private static readonly Color Accent = new Color(0.20f, 0.72f, 1f);
        private static readonly Color Warning = new Color(1f, 0.33f, 0.25f);
        private static readonly Color Muted = new Color(0.55f, 0.62f, 0.70f);

        private Texture2D m_Face;
        private float m_FaceMax;
        private float m_FaceStep;
        private Texture2D m_Needle;
        private Texture2D m_Hub;
        private GUIStyle m_Text;
        private float m_Shown;
        private float m_Last;

        /// <summary>
        /// Lower left: the game shows its messages at the lower right, where the gauge would cover them.
        /// </summary>
        public static Vector2 Centre(float scale) => new Vector2(150f * scale, Screen.height - 260f * scale);

        public void Draw(float kmh, float topKmh, bool miles, string gear)
        {
            if (Event.current.type != EventType.Repaint)
                return;

            float unit = miles ? MphPerKmh : 1f;
            float value = kmh * unit;
            float step = miles ? 20f : 40f;
            float max = math.ceil(topKmh * unit / step) * step;
            Prepare(max, step);

            // The needle follows quickly but without jitter.
            float now = UnityEngine.Time.realtimeSinceStartup;
            float dt = math.min(now - m_Last, 0.1f);
            m_Last = now;
            m_Shown = math.lerp(m_Shown, value, 1f - math.exp(-14f * dt));
            float fill = math.saturate(m_Shown / max);

            float scale = math.max(0.75f, Screen.height / 1080f);
            float size = 240f * scale;
            float radius = size / 2f;
            var centre = Centre(scale);
            var whole = new Rect(centre.x - radius, centre.y - radius, size, size);
            var colour = GUI.color;

            GUI.DrawTexture(whole, m_Face);

            // Lit part of the arc.
            float segment = Sweep / ArcSegments;
            float middle = radius * (ArcInner + ArcOuter) / 2f;
            float chord = middle * math.radians(segment) + 1.5f;
            for (int i = 0; i < ArcSegments; i++)
            {
                float part = (i + 0.5f) / ArcSegments;
                if (part > fill)
                    break;
                GUI.color = part > RedZone ? Warning : Color.Lerp(Accent * 0.7f, Accent, part);
                Turned(centre, StartAngle + (i + 0.5f) * segment, new Rect(centre.x - chord / 2f,
                    centre.y - radius * ArcOuter, chord, radius * (ArcOuter - ArcInner)), Texture2D.whiteTexture);
            }

            float needle = StartAngle + Sweep * fill;
            float width = 12f * scale;
            var blade = new Rect(centre.x - width / 2f, centre.y - radius * 0.80f, width, radius * 0.98f);
            GUI.color = new Color(0f, 0f, 0f, 0.45f);
            Turned(centre + new Vector2(2f, 3f) * scale, needle,
                new Rect(blade.x + 2f * scale, blade.y + 3f * scale, blade.width, blade.height), m_Needle);
            GUI.color = Warning;
            Turned(centre, needle, blade, m_Needle);
            float hub = radius * 0.17f;
            GUI.color = colour;
            GUI.DrawTexture(new Rect(centre.x - hub / 2f, centre.y - hub / 2f, hub, hub), m_Hub);

            // Scale figures.
            for (float mark = 0f; mark <= max + 0.1f; mark += step)
            {
                float angle = math.radians(StartAngle + Sweep * mark / max);
                var at = centre + new Vector2(math.sin(angle), -math.cos(angle)) * radius * 0.62f;
                Write(new Rect(at.x - 25f, at.y - 10f, 50f, 20f), mark.ToString("F0"), 13f * scale,
                    FontStyle.Normal, mark >= max * RedZone ? Warning : Color.white);
            }

            Write(new Rect(centre.x - 70f * scale, centre.y + 20f * scale, 140f * scale, 44f * scale),
                value.ToString("F0"), 40f * scale, FontStyle.Bold, Color.white);
            Write(new Rect(centre.x - 50f * scale, centre.y + 60f * scale, 100f * scale, 18f * scale),
                miles ? "mph" : "km/h", 12f * scale, FontStyle.Normal, Muted);

            // Gear: the one in use is lit.
            var gears = new[] { "P", "R", "D" };
            for (int i = 0; i < gears.Length; i++)
            {
                bool on = gears[i] == gear;
                Write(new Rect(centre.x + (i - 1) * 24f * scale - 12f * scale, centre.y + 82f * scale,
                        24f * scale, 22f * scale), gears[i], (on ? 19f : 14f) * scale,
                    on ? FontStyle.Bold : FontStyle.Normal, on ? (gears[i] == "R" ? Warning : Accent) : Muted);
            }
            GUI.color = colour;
        }

        private static void Turned(Vector2 pivot, float angle, Rect rect, Texture texture)
        {
            var matrix = GUI.matrix;
            GUIUtility.RotateAroundPivot(angle, pivot);
            GUI.DrawTexture(rect, texture);
            GUI.matrix = matrix;
        }

        private void Write(Rect rect, string text, float size, FontStyle font, Color colour)
        {
            m_Text.fontSize = (int)size;
            m_Text.fontStyle = font;
            m_Text.normal.textColor = new Color(0f, 0f, 0f, 0.7f);
            GUI.Label(new Rect(rect.x + 1f, rect.y + 1f, rect.width, rect.height), text, m_Text);
            m_Text.normal.textColor = colour;
            GUI.Label(rect, text, m_Text);
        }

        private void Prepare(float max, float step)
        {
            if (m_Text == null)
                m_Text = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, clipping = TextClipping.Overflow };
            if (m_Needle == null)
                m_Needle = PaintNeedle();
            if (m_Hub == null)
                m_Hub = PaintHub();
            if (m_Face != null && m_FaceMax == max && m_FaceStep == step)
                return;

            if (m_Face != null)
                Object.Destroy(m_Face);
            m_Face = PaintFace(max, step);
            m_FaceMax = max;
            m_FaceStep = step;
        }

        /// <summary>Dial, rim, unlit arc and tick marks. Repainted only when the scale changes.</summary>
        private static Texture2D PaintFace(float max, float step)
        {
            float half = TextureSize / 2f;
            float minor = step / 4f;
            return Paint(TextureSize, TextureSize, (x, y) =>
            {
                var from = new float2(x - half, y - half);
                float d = math.length(from) / half;
                float pixel = 1f / half;

                // Darker towards the rim, with a soft shadow outside it.
                var colour = Color.Lerp(new Color(0.10f, 0.14f, 0.20f, 0.90f), new Color(0.03f, 0.04f, 0.07f, 0.92f), d);
                Over(ref colour, new Color(0.70f, 0.78f, 0.88f, 1f), Band(d, 0.955f, 0.975f, pixel));
                colour.a *= math.saturate((0.975f - d) / pixel + 0.5f);
                if (d > 0.975f)
                    colour = new Color(0f, 0f, 0f, 0.45f * math.saturate((1f - d) / 0.025f));

                // Angle clockwise from straight up, matching the screen (y grows downwards).
                float angle = math.degrees(math.atan2(from.x, -from.y));
                float along = (angle - StartAngle) / Sweep;
                if (along < 0f || along > 1f)
                    return colour;

                var track = along > RedZone ? new Color(0.45f, 0.12f, 0.10f, 0.9f) : new Color(0.20f, 0.25f, 0.33f, 0.9f);
                Over(ref colour, track, Band(d, ArcInner, ArcOuter, pixel));

                float value = along * max;
                float nearest = math.round(value / minor) * minor;
                bool major = math.abs(nearest / step - math.round(nearest / step)) < 0.01f;
                float across = math.abs(value - nearest) / max * math.radians(Sweep) * d * half;
                float line = math.saturate((major ? 3.2f : 1.6f) - across);
                Over(ref colour, major ? Color.white : new Color(0.7f, 0.75f, 0.82f, 1f),
                    line * Band(d, major ? 0.73f : 0.77f, 0.81f, pixel));
                return colour;
            });
        }

        /// <summary>A blade pointing up, wide at the pivot and narrow at the tip, with a short tail.</summary>
        private static Texture2D PaintNeedle()
        {
            const int width = 32, height = 256;
            const float pivot = height * 0.80f / 0.98f;
            return Paint(width, height, (x, y) =>
            {
                float wide = y < pivot ? math.lerp(2f, 13f, y / pivot) : math.lerp(13f, 8f, (y - pivot) / (height - pivot));
                float alpha = math.saturate(wide - math.abs(x - width / 2f) + 0.5f) * math.saturate(height - y);
                return new Color(1f, 1f, 1f, alpha);
            });
        }

        private static Texture2D PaintHub()
        {
            const int size = 96;
            return Paint(size, size, (x, y) =>
            {
                float d = math.distance(new float2(x, y), new float2(size / 2f, size / 2f));
                var colour = Color.Lerp(new Color(0.30f, 0.35f, 0.42f), new Color(0.10f, 0.12f, 0.16f), d / (size / 2f));
                Over(ref colour, new Color(0.75f, 0.82f, 0.90f), math.saturate(d - (size / 2f - 7f)));
                colour.a = math.saturate(size / 2f - d);
                return colour;
            });
        }

        /// <summary>1 inside the ring between the two radii, with soft edges one pixel wide.</summary>
        private static float Band(float d, float inner, float outer, float pixel) =>
            math.saturate((d - inner) / pixel + 0.5f) * math.saturate((outer - d) / pixel + 0.5f);

        private static void Over(ref Color under, Color over, float amount)
        {
            float a = over.a * amount;
            under.r = math.lerp(under.r, over.r, a);
            under.g = math.lerp(under.g, over.g, a);
            under.b = math.lerp(under.b, over.b, a);
            under.a = math.max(under.a, a);
        }

        /// <summary>Makes a texture from a colour per pixel; x and y count from the top left.</summary>
        internal static Texture2D Paint(int width, int height, System.Func<float, float, Color> colour)
        {
            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                pixels[(height - 1 - y) * width + x] = colour(x + 0.5f, y + 0.5f);

            var texture = new Texture2D(width, height, TextureFormat.RGBA32, true)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Trilinear,
            };
            texture.SetPixels32(pixels);
            texture.Apply(true);
            return texture;
        }
    }
}
