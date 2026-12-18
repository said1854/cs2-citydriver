using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace CityDriver
{
    /// <summary>Messages, the driving panel, the map and the speedometer.</summary>
    internal sealed class Hud : MonoBehaviour
    {
        private string m_Text;
        private float m_HideAt;
        private readonly Speedometer m_Speedometer = new Speedometer();

        public bool Driving;
        public bool Picking;
        /// <summary>A city is open, so the button for choosing a car can be shown.</summary>
        public bool InCity;
        /// <summary>Text over the car under the mouse pointer while choosing one.</summary>
        public string Hover;
        public float3 HoverPosition;
        public Action ChooseClicked;
        public float SpeedKmh;
        public string Gear;
        public IReadOnlyList<float3> Route;
        public float3 CarPosition;
        public float CarYaw;
        public float Steer;
        public int Signal;
        private readonly HelpPanel m_Help = new HelpPanel();
        private Texture2D m_Arrow;
        private Texture2D m_You;
        private GUIStyle m_YouText;
        private bool m_HelpOpen;

        private bool HelpOpen => m_HelpOpen || (Driving && Mod.Settings != null && !Mod.Settings.HelpSeen);

        public void ToggleHelp()
        {
            m_HelpOpen = !HelpOpen;
            if (!m_HelpOpen)
                RememberHelpSeen();
        }

        public void TogglePanel()
        {
            Mod.Settings.HidePanel = !Mod.Settings.HidePanel;
            Mod.Settings.ApplyAndSave();
        }

        private static void RememberHelpSeen()
        {
            if (Mod.Settings.HelpSeen)
                return;
            Mod.Settings.HelpSeen = true;
            Mod.Settings.ApplyAndSave();
        }
        internal IReadOnlyList<Turn> Turns;
        private readonly TurnSigns m_Signs = new TurnSigns();
        private readonly Cockpit m_Cockpit = new Cockpit();
        private GUIStyle m_Title, m_Detail;
        internal DriveInfo Info;
        private readonly RoadInfo m_RoadInfo = new RoadInfo();
        public float3? Destination;
        public float MapMetres = 200f;
        public readonly MiniMap Map = new MiniMap();
        internal Guidance? Navigation;

        public Action StopClicked;
        public Action ViewClicked;
        public Action RecoverClicked;
        public Action SolidClicked;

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

        private static float Scale => math.max(0.75f, Screen.height / 1080f);

        private static Rect PanelArea => new Rect(Screen.width - 290f, Screen.height / 2f - 230f, 270f, 285f);
        private static Rect ShowPanelArea => new Rect(Screen.width - 160f, Screen.height / 2f - 230f, 140f, 28f);
        private static Rect HelpButtonArea => new Rect(20f, Screen.height / 2f + 28f, 250f, 28f);

        private static Rect StartArea => new Rect(20f, Screen.height / 2f - 20f, 250f, 40f);

        /// <summary>Whether the driving panel or the map lies under this mouse position.</summary>
        public bool Covers(Vector2 mouse)
        {
            var point = new Vector2(mouse.x, Screen.height - mouse.y);
            if (HelpOpen && HelpPanel.Area(Scale).Contains(point))
                return true;
            if (!Driving)
                return StartArea.Contains(point) || HelpButtonArea.Contains(point);
            var side = Mod.Settings.HidePanel ? ShowPanelArea : PanelArea;
            return side.Contains(point) || MiniMap.Area(Scale).Contains(point);
        }

        private void OnGUI()
        {
            float middle = Screen.width / 2f;
            if (UnityEngine.Time.realtimeSinceStartup < m_HideAt)
                GUI.Box(new Rect(middle - 340f, 80f, 680f, 30f), m_Text);

            var settings = Mod.Settings;
            if (!Driving && InCity)
            {
                if (GUI.Button(StartArea, "Drive a car (Ctrl+Shift+D)"))
                    ChooseClicked?.Invoke();
                if (GUI.Button(HelpButtonArea, "Help (H)"))
                    ToggleHelp();
                DrawHover();
                if (HelpOpen && m_Help.Draw(Scale))
                    ToggleHelp();
            }
            if (!Driving || settings == null)
                return;

            var view = (CameraView)settings.CameraView;
            if (!Picking)
            {
                m_Signs.DrawWorld(Turns, CarPosition);
                if (view == CameraView.InCar)
                    m_Cockpit.Draw(Steer);
            }

            if (Picking)
                DrawYouAreHere();
            Map.Draw(CarPosition, CarYaw, MapMetres, Route, Destination);
            if (Navigation is Guidance guidance)
                DrawGuidance(guidance, middle);

            m_Speedometer.Draw(SpeedKmh, settings.TopSpeedKmh, settings.Miles, Gear);
            m_RoadInfo.Draw(Info, SpeedKmh, settings.Miles);
            DrawSignals();
            DrawSidePanel(settings, view);
            // Last, so that it lies over everything else.
            if (HelpOpen && m_Help.Draw(Scale))
                ToggleHelp();
        }

        private void DrawSidePanel(Settings settings, CameraView view)
        {
            if (settings.HidePanel)
            {
                if (GUI.Button(ShowPanelArea, "Panel (P)"))
                    TogglePanel();
                return;
            }

            float x = PanelArea.x, y = PanelArea.y;
            GUI.Box(PanelArea, "CityDriver");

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

            if (GUI.Button(new Rect(x + 10f, y + 95f, 250f, 26f), $"Camera: {(view == CameraView.InCar ? "In car" : view.ToString())} (C)"))
                ViewClicked?.Invoke();
            if (GUI.Button(new Rect(x + 10f, y + 125f, 250f, 26f), "Back to road (R)"))
                RecoverClicked?.Invoke();
            if (GUI.Button(new Rect(x + 10f, y + 155f, 250f, 26f), "Stop navigation"))
                StopClicked?.Invoke();
            if (GUI.Button(new Rect(x + 10f, y + 188f, 250f, 26f), $"Mode: {(settings.Solid ? "Solid" : "Ghost")} (G)"))
                SolidClicked?.Invoke();
            if (GUI.Button(new Rect(x + 10f, y + 218f, 250f, 26f), "Help (H)"))
                ToggleHelp();
            if (GUI.Button(new Rect(x + 10f, y + 248f, 250f, 26f), "Hide panel (P)"))
                TogglePanel();
        }

        /// <summary>The navigation card at the top: an arrow, what to do, and what comes after.</summary>
        private void DrawGuidance(Guidance guidance, float middle)
        {
            if (m_Title == null)
            {
                m_Title = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, clipping = TextClipping.Clip, wordWrap = false };
                m_Title.normal.textColor = Color.white;
                m_Detail = new GUIStyle(GUI.skin.label) { clipping = TextClipping.Clip, wordWrap = false };
                m_Detail.normal.textColor = new Color(0.75f, 0.84f, 0.95f);
            }
            float scale = Scale;
            m_Title.fontSize = (int)(24f * scale);
            m_Detail.fontSize = (int)(15f * scale);

            var card = new Rect(middle - 360f * scale, 115f * scale, 720f * scale, 90f * scale);
            var colour = GUI.color;
            GUI.color = new Color(0.04f, 0.07f, 0.11f, 0.90f);
            GUI.DrawTexture(card, Texture2D.whiteTexture);
            GUI.color = colour;

            m_Signs.DrawIcon(new Rect(card.x + 8f * scale, card.y + 8f * scale, 74f * scale, 74f * scale), guidance.Icon);
            float x = card.x + 96f * scale, width = card.width - 104f * scale;
            GUI.Label(new Rect(x, card.y + 14f * scale, width, 34f * scale), guidance.Title, m_Title);
            GUI.Label(new Rect(x, card.y + 52f * scale, width, 24f * scale), guidance.Detail, m_Detail);
        }

        /// <summary>Blinking arrows inside the speedometer while an indicator is on.</summary>
        private void DrawSignals()
        {
            if (Signal == 0 || UnityEngine.Time.realtimeSinceStartup % 0.8f > 0.45f)
                return;
            if (m_Arrow == null)
                m_Arrow = Speedometer.Paint(64, 64, (x, y) =>
                    new Color(1f, 1f, 1f, Mathf.Clamp01((x - 6f) * 0.5f - Mathf.Abs(y - 32f) + 0.5f) * Mathf.Clamp01(58f - x)));

            float size = 30f * Scale;
            // Either side of the hub: left arrow to its left, right arrow to its right.
            var centre = Speedometer.Centre(Scale);
            var area = new Rect(centre.x + Signal * 34f * Scale - size / 2f, centre.y - 40f * Scale, size, size);
            var colour = GUI.color;
            GUI.color = new Color(0.25f, 1f, 0.35f);
            // The picture points left; mirrored for the right.
            GUI.DrawTextureWithTexCoords(area, m_Arrow, Signal < 0 ? new Rect(0f, 0f, 1f, 1f) : new Rect(1f, 0f, -1f, 1f));
            GUI.color = colour;
        }

        /// <summary>
        /// Marks the car while a destination is chosen: from that height it is hard to see. When the map has been
        /// moved away from it, the marker waits at the edge of the screen and points back.
        /// </summary>
        private void DrawYouAreHere()
        {
            var camera = Camera.main;
            if (Event.current.type != EventType.Repaint || camera == null)
                return;
            if (m_You == null)
                m_You = Speedometer.Paint(96, 96, (x, y) =>
                {
                    // An arrow head pointing up, with a notch at the back and a white rim.
                    float side = Mathf.Abs(x - 48f);
                    float inside = Mathf.Min((y - 6f) * 0.45f - side, 80f - side * 0.55f - y);
                    var colour = inside > 6f ? new Color(0.05f, 0.50f, 1f) : Color.white;
                    colour.a = Mathf.Clamp01(inside + 0.5f);
                    return colour;
                });
            if (m_YouText == null)
                m_YouText = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.UpperCenter, fontStyle = FontStyle.Bold, clipping = TextClipping.Overflow,
                };

            float scale = Scale;
            var world = (Vector3)CarPosition;
            var view = camera.WorldToViewportPoint(world);
            var at = new Vector2(view.x * Screen.width, (1f - view.y) * Screen.height);
            var centre = new Vector2(Screen.width / 2f, Screen.height / 2f);
            // Behind the camera the projection is mirrored.
            if (view.z <= 0f)
                at = centre - (at - centre) * 1000f;

            var room = centre - new Vector2(90f, 90f) * scale;
            var away = at - centre;
            float over = Mathf.Max(Mathf.Abs(away.x) / room.x, Mathf.Abs(away.y) / room.y);
            bool outside = view.z <= 0f || over > 1f;
            Vector2 direction;
            if (outside)
            {
                direction = away;
                at = centre + away / Mathf.Max(over, 0.001f);
            }
            else
            {
                var heading = new Vector3(math.sin(CarYaw), 0f, math.cos(CarYaw));
                var ahead = camera.WorldToViewportPoint(world + heading * 10f);
                direction = new Vector2(ahead.x * Screen.width, (1f - ahead.y) * Screen.height) - at;
            }

            float pulse = 1f + 0.12f * Mathf.Sin(UnityEngine.Time.realtimeSinceStartup * 5f);
            float size = 52f * scale * pulse;
            var matrix = GUI.matrix;
            GUIUtility.RotateAroundPivot(Mathf.Atan2(direction.x, -direction.y) * Mathf.Rad2Deg, at);
            GUI.DrawTexture(new Rect(at.x - size / 2f, at.y - size / 2f, size, size), m_You);
            GUI.matrix = matrix;

            m_YouText.fontSize = (int)(16f * scale);
            var label = new Rect(at.x - 100f * scale, at.y + 30f * scale, 200f * scale, 24f * scale);
            string text = outside ? "Your car" : "You are here";
            m_YouText.normal.textColor = Color.black;
            GUI.Label(new Rect(label.x + 2f, label.y + 2f, label.width, label.height), text, m_YouText);
            m_YouText.normal.textColor = Color.white;
            GUI.Label(label, text, m_YouText);
        }

        private void DrawHover()
        {
            var camera = Camera.main;
            if (Hover == null || camera == null)
                return;
            var view = camera.WorldToViewportPoint((Vector3)HoverPosition + Vector3.up * 2.5f);
            if (view.z > 0f)
                GUI.Box(new Rect(view.x * Screen.width - 140f, (1f - view.y) * Screen.height - 30f, 280f, 26f), Hover);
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
    }
}
