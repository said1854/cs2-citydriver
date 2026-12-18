// Use of the game's overlay renderer follows Drive the City II (MIT License). See NOTICE.md.
using Game;
using Game.Rendering;
using Unity.Mathematics;
using UnityEngine;

namespace CityDriver
{
    /// <summary>
    /// Paints the destination and the marker for choosing it, using the game's own overlay renderer so that they
    /// lie on the ground in true perspective.
    /// </summary>
    public partial class RouteOverlaySystem : GameSystemBase
    {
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
            bool route = m_Drive.Driving && navigator.Active;
            var pick = m_Drive.PickSpot;
            var hover = m_Drive.HoverSpot;
            if (!route && !pick.HasValue && !hover.HasValue)
                return;

            var buffer = m_Overlay.GetBuffer(out var dependencies);
            dependencies.Complete();

            if (pick.HasValue)
            {
                // Sized by its distance from the camera, so that it stays easy to see.
                var camera = Camera.main;
                float size = camera == null ? 14f
                    : math.clamp(math.distance((float3)camera.transform.position, pick.Value) * 0.04f, 6f, 120f);
                Ring(buffer, pick.Value, size, new Color(0.05f, 0.55f, 1f, 0.45f));
                Ring(buffer, pick.Value, size * 0.25f, Fill);
            }

            if (hover.HasValue)
                Ring(buffer, hover.Value, 9f, new Color(0.05f, 0.55f, 1f, 0.35f));

            if (route)
                Ring(buffer, navigator.Destination, 14f, new Color(1f, 0.25f, 0.2f, 0.45f));
            m_Overlay.AddBufferWriter(default);
        }

        private static void Ring(OverlayRenderSystem.Buffer buffer, float3 centre, float diameter, Color fill) =>
            buffer.DrawCircle(Edge, fill, diameter * 0.06f, OverlayRenderSystem.StyleFlags.Projected,
                new float2(0f, 1f), centre, diameter);
    }
}
