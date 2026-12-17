// Use of the game's overlay renderer follows Drive the City II (MIT License). See NOTICE.md.
using Colossal.Mathematics;
using Game;
using Game.Rendering;
using Unity.Mathematics;
using UnityEngine;

namespace CityDriver
{
    /// <summary>
    /// Paints arrows on the road at the turns ahead, and a ring at the destination, using the game's own
    /// overlay renderer so that they lie on the ground in true perspective.
    /// </summary>
    public partial class RouteOverlaySystem : GameSystemBase
    {
        private const float Spacing = 9f;
        private const float Wing = 3.2f;
        private const float Range = 500f;

        private static readonly Color Edge = new Color(1f, 1f, 1f, 0.95f);
        private static readonly Color Fill = new Color(0.05f, 0.55f, 1f, 0.95f);

        private DriveSystem m_Drive;
        private OverlayRenderSystem m_Overlay;

        protected override void OnCreate()
        {
            base.OnCreate();
            m_Drive = World.GetOrCreateSystemManaged<DriveSystem>();
            m_Overlay = World.GetOrCreateSystemManaged<OverlayRenderSystem>();
        }

        protected override void OnUpdate()
        {
            var navigator = m_Drive.Navigator;
            if (!m_Drive.Driving || !navigator.Active)
                return;

            var buffer = m_Overlay.GetBuffer(out var dependencies);
            dependencies.Complete();

            foreach (var turn in navigator.Turns)
            {
                if (math.distance(turn.Corner.xz, m_Drive.CarPosition.xz) > Range)
                    continue;

                // Chevrons leading into the corner and out of it, each pointing the way to go.
                float3 into = math.normalizesafe(turn.Corner - turn.Before);
                float3 outOf = math.normalizesafe(turn.After - turn.Corner);
                for (int i = 3; i >= 1; i--)
                    Chevron(buffer, turn.Corner - into * (i * Spacing), into);
                for (int i = 1; i <= 2; i++)
                    Chevron(buffer, turn.Corner + outOf * (i * Spacing), outOf);
            }

            buffer.DrawCircle(Edge, new Color(1f, 0.25f, 0.2f, 0.45f), 0.8f, OverlayRenderSystem.StyleFlags.Projected,
                new float2(0f, 1f), navigator.Destination, 14f);
            m_Overlay.AddBufferWriter(default);
        }

        private static void Chevron(OverlayRenderSystem.Buffer buffer, float3 tip, float3 forward)
        {
            float3 side = math.normalizesafe(math.cross(math.up(), forward));
            Stroke(buffer, tip - forward * Wing + side * Wing, tip);
            Stroke(buffer, tip - forward * Wing - side * Wing, tip);
        }

        private static void Stroke(OverlayRenderSystem.Buffer buffer, float3 from, float3 to) =>
            buffer.DrawLine(Edge, Fill, 0.25f, OverlayRenderSystem.StyleFlags.Projected,
                new Line3.Segment(from, to), 1.8f, new float2(1f, 1f));
    }
}
