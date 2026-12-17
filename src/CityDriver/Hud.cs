using System;
using System.Collections.Generic;
using UnityEngine;

namespace CityDriver
{
    /// <summary>Messages, the driving panel and the turn arrows.</summary>
    internal sealed class Hud : MonoBehaviour
    {
        private string m_Text;
        private float m_HideAt;
        private readonly Speedometer m_Speedometer = new Speedometer();

        public bool Driving;
        public float SpeedKmh;
        public string Gear;
        public IReadOnlyList<Turn> Turns;
        public string Navigation;
        public Camera View;

        public Action StopClicked;
        public Action ViewClicked;
        public Action RecoverClicked;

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

            DrawTurns();
            if (Navigation != null)
                GUI.Box(new Rect(middle - 200f, 115f, 400f, 30f), Navigation);

            m_Speedometer.Draw(SpeedKmh, settings.TopSpeedKmh, settings.Miles, Gear);

            float x = Screen.width - 290f, y = Screen.height / 2f - 190f;
            GUI.Box(new Rect(x, y, 270f, 270f), "CityDriver");

            int steering = Stepper(x, y + 30f, $"Steering {settings.SteeringSensitivity}%", settings.SteeringSensitivity,
                Settings.SteeringStep, Settings.MinSteering, Settings.MaxSteering);
            int top = Stepper(x, y + 60f, $"Top speed {settings.TopSpeedKmh} km/h", settings.TopSpeedKmh,
                Settings.TopSpeedStep, Settings.MinTopSpeed, Settings.MaxTopSpeed);
            if (steering != settings.SteeringSensitivity || top != settings.TopSpeedKmh)
            {
                settings.SteeringSensitivity = steering;
                settings.TopSpeedKmh = top;
                settings.ApplyAndSave();
            }

            if (GUI.Button(new Rect(x + 10f, y + 95f, 250f, 26f), $"Camera: {(CameraView)settings.CameraView} (C)"))
                ViewClicked?.Invoke();
            if (GUI.Button(new Rect(x + 10f, y + 125f, 250f, 26f), "Back to road (R)"))
                RecoverClicked?.Invoke();
            if (GUI.Button(new Rect(x + 10f, y + 155f, 250f, 26f), "Stop navigation"))
                StopClicked?.Invoke();
            GUI.Label(new Rect(x + 10f, y + 188f, 250f, 80f),
                "W/S drive and brake, A/D steer\nRight mouse: look around\nN: navigate to mouse pointer\n" +
                "Ctrl+Shift+D: leave");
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

        /// <summary>A bent arrow lying on the road at each turn coming up.</summary>
        private void DrawTurns()
        {
            if (Turns == null || View == null || Event.current.type != EventType.Repaint)
                return;

            var colour = GUI.color;
            foreach (var turn in Turns)
            {
                var corner = (Vector3)turn.Corner + Vector3.up * 0.6f;
                if (Vector3.Distance(View.transform.position, corner) > 350f)
                    continue;

                var tail = (Vector3)turn.Before + Vector3.up * 0.6f;
                var tip = (Vector3)turn.After + Vector3.up * 0.6f;
                var forward = (tip - corner).normalized;
                var side = Vector3.Cross(Vector3.up, forward);

                GUI.color = new Color(0.1f, 0.65f, 1f, 0.95f);
                Segment(tail, corner);
                Segment(corner, tip);
                Segment(tip, tip - forward * 6f + side * 4f);
                Segment(tip, tip - forward * 6f - side * 4f);
            }
            GUI.color = colour;
        }

        /// <summary>A line between two points in the world, thicker when near.</summary>
        private void Segment(Vector3 from, Vector3 to)
        {
            var a = View.WorldToScreenPoint(from);
            var b = View.WorldToScreenPoint(to);
            if (a.z <= 1f || b.z <= 1f)
                return;

            var start = new Vector2(a.x, Screen.height - a.y);
            var line = new Vector2(b.x, Screen.height - b.y) - start;
            float width = Mathf.Clamp(600f / ((a.z + b.z) / 2f), 3f, 18f);

            var matrix = GUI.matrix;
            GUIUtility.RotateAroundPivot(Mathf.Atan2(line.y, line.x) * Mathf.Rad2Deg, start);
            GUI.DrawTexture(new Rect(start.x, start.y - width / 2f, line.magnitude + width / 2f, width),
                Texture2D.whiteTexture);
            GUI.matrix = matrix;
        }
    }
}
