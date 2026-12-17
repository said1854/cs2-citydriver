using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace CityDriver
{
    /// <summary>Messages, the driving panel and the route dots.</summary>
    internal sealed class Hud : MonoBehaviour
    {
        private string m_Text;
        private float m_HideAt;

        public bool Driving;
        public float SpeedKmh;
        public IReadOnlyList<float3> Route;
        public string Navigation;
        public Camera View;

        public Action NavigateClicked;
        public Action StopClicked;

        public void Show(string text, float seconds)
        {
            m_Text = text;
            m_HideAt = UnityEngine.Time.realtimeSinceStartup + seconds;
        }

        public void Hide()
        {
            m_HideAt = 0f;
            Driving = false;
        }

        private void OnGUI()
        {
            float middle = Screen.width / 2f;
            if (UnityEngine.Time.realtimeSinceStartup < m_HideAt)
                GUI.Box(new Rect(middle - 260f, 80f, 520f, 30f), m_Text);

            var settings = Mod.Settings;
            if (!Driving || settings == null)
                return;

            DrawRoute();
            if (Navigation != null)
                GUI.Box(new Rect(middle - 200f, 115f, 400f, 30f), Navigation);

            float x = Screen.width - 290f, y = Screen.height / 2f - 100f;
            GUI.Box(new Rect(x, y, 270f, 200f), $"{SpeedKmh:F0} km/h");

            int steering = Stepper(x, y + 30f, $"Steering {settings.SteeringSensitivity}%", settings.SteeringSensitivity,
                Settings.SteeringStep, Settings.MinSteering, Settings.MaxSteering);
            int top = Stepper(x, y + 60f, $"Top speed {settings.TopSpeedKmh}", settings.TopSpeedKmh,
                Settings.TopSpeedStep, Settings.MinTopSpeed, Settings.MaxTopSpeed);
            if (steering != settings.SteeringSensitivity || top != settings.TopSpeedKmh)
            {
                settings.SteeringSensitivity = steering;
                settings.TopSpeedKmh = top;
                settings.ApplyAndSave();
            }

            if (GUI.Button(new Rect(x + 10f, y + 95f, 250f, 26f), "Navigate to clicked place (N)"))
                NavigateClicked?.Invoke();
            if (GUI.Button(new Rect(x + 10f, y + 125f, 250f, 26f), "Stop navigation"))
                StopClicked?.Invoke();
            GUI.Label(new Rect(x + 10f, y + 155f, 250f, 44f), "W/S drive and brake, A/D steer\n[ and ] sensitivity, Ctrl+Shift+D leave");
        }

        private static int Stepper(float x, float y, string label, int value, int step, int min, int max)
        {
            if (GUI.Button(new Rect(x + 10f, y, 40f, 26f), "-"))
                value -= step;
            GUI.Label(new Rect(x + 70f, y + 4f, 140f, 22f), label);
            if (GUI.Button(new Rect(x + 220f, y, 40f, 26f), "+"))
                value += step;
            return Mathf.Clamp(value, min, max);
        }

        private void DrawRoute()
        {
            if (Route == null || View == null || Event.current.type != EventType.Repaint)
                return;

            var colour = GUI.color;
            GUI.color = new Color(0.2f, 0.7f, 1f);
            for (int i = 1; i < math.min(Route.Count, 60); i++)
            {
                var screen = View.WorldToScreenPoint((Vector3)Route[i] + Vector3.up);
                if (screen.z <= 1f)
                    continue;
                float size = Mathf.Clamp(500f / screen.z, 4f, 16f);
                GUI.DrawTexture(new Rect(screen.x - size / 2f, Screen.height - screen.y - size / 2f, size, size),
                    Texture2D.whiteTexture);
            }
            GUI.color = colour;
        }
    }
}
