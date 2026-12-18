using Unity.Mathematics;
using UnityEngine;

namespace CityDriver
{
    /// <summary>Every feature with its keys and a sentence about it.</summary>
    internal sealed class HelpPanel
    {
        private static readonly string[,] Rows =
        {
            { "Ctrl+Shift+D", "Drive a car", "Then click any car; press again to get out." },
            { "W / S", "Drive and brake", "Hold S when stopped to reverse." },
            { "A / D", "Steer", "Arrow keys work too." },
            { "G", "Ghost / solid", "Ghost passes through everything; solid can crash." },
            { "Q / E", "Turn signals", "Left or right; they switch off after the turn." },
            { "N", "Navigation", "Click a place; WASD/right-drag moves, scroll zooms, Backspace cancels." },
            { "C", "Camera", "In car, hood, close, near, far and top views." },
            { "Right mouse", "Look around", "Hold and move the mouse." },
            { "R", "Back to road", "Puts you on the nearest road if you get stuck." },
            { "[  /  ]", "Steering sensitivity", "Lower is calmer, higher is sharper." },
            { "Space", "Pause traffic", "The game's own key; handy for choosing a car." },
            { "P", "Side panel", "Shows or hides the settings on the right." },
            { "H", "This help", "Shows or hides this window." },
        };

        private GUIStyle m_Title, m_Key, m_Name, m_About;

        public static Rect Area(float scale)
        {
            float width = 780f * scale, height = (Rows.GetLength(0) * 34f + 104f) * scale;
            return new Rect((Screen.width - width) / 2f, math.max(10f, (Screen.height - height) / 2f), width, height);
        }

        /// <summary>Returns true when the close button is clicked.</summary>
        public bool Draw(float scale)
        {
            if (m_Title == null)
            {
                m_Title = Style(FontStyle.Bold, Color.white);
                m_Key = Style(FontStyle.Bold, new Color(0.35f, 0.75f, 1f));
                m_Name = Style(FontStyle.Bold, Color.white);
                m_About = Style(FontStyle.Normal, new Color(0.75f, 0.84f, 0.95f));
            }
            m_Title.fontSize = (int)(22f * scale);
            m_Key.fontSize = m_Name.fontSize = m_About.fontSize = (int)(15f * scale);

            var area = Area(scale);
            var colour = GUI.color;
            GUI.color = new Color(0.04f, 0.07f, 0.11f, 0.95f);
            GUI.DrawTexture(area, Texture2D.whiteTexture);
            GUI.color = colour;

            GUI.Label(new Rect(area.x + 24f * scale, area.y + 14f * scale, 500f * scale, 32f * scale),
                "CityDriver  -  how to play", m_Title);
            float y = area.y + 58f * scale;
            for (int i = 0; i < Rows.GetLength(0); i++, y += 34f * scale)
            {
                GUI.Label(new Rect(area.x + 24f * scale, y, 130f * scale, 30f * scale), Rows[i, 0], m_Key);
                GUI.Label(new Rect(area.x + 160f * scale, y, 180f * scale, 30f * scale), Rows[i, 1], m_Name);
                GUI.Label(new Rect(area.x + 345f * scale, y, 420f * scale, 30f * scale), Rows[i, 2], m_About);
            }
            return GUI.Button(new Rect(area.xMax - 134f * scale, area.y + 14f * scale, 110f * scale, 28f * scale),
                "Close (H)");
        }

        private static GUIStyle Style(FontStyle font, Color colour)
        {
            var style = new GUIStyle(GUI.skin.label) { fontStyle = font, clipping = TextClipping.Clip, wordWrap = false };
            style.normal.textColor = colour;
            return style;
        }
    }
}
