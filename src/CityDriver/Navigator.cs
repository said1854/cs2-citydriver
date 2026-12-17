using System.Collections.Generic;
using CityDriver.Core;
using Colossal.Mathematics;
using Game.Common;
using Game.Net;
using Game.Objects;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Edge = Game.Net.Edge;
using Transform = Game.Objects.Transform;

namespace CityDriver
{
    /// <summary>Plans a route over the city's roads and says where to go next.</summary>
    internal sealed class Navigator
    {
        private const float ArriveDistance = 25f;
        private const float OffRouteDistance = 45f;
        private const float TurnAngle = 0.6f;

        private readonly List<float3> m_Points = new List<float3>();
        private float3 m_Destination;
        private float m_NextPlan;

        public bool Active { get; private set; }

        /// <summary>Route points from the car onwards.</summary>
        public IReadOnlyList<float3> Points => m_Points;

        public string Status { get; private set; }

        public void Clear()
        {
            Active = false;
            Status = null;
            m_Points.Clear();
        }

        /// <summary>Sets the destination to a clicked building, object, road or street.</summary>
        public bool SetDestination(EntityManager em, EntityQuery roads, Entity target, float3 from)
        {
            if (!TryGetPosition(em, target, out var position))
                return false;

            m_Destination = position;
            Active = true;
            Plan(em, roads, from);
            return true;
        }

        /// <summary>Call each frame while driving. now is in seconds.</summary>
        public void Update(EntityManager em, EntityQuery roads, float3 car, float now)
        {
            if (!Active)
                return;

            float left = math.distance(car.xz, m_Destination.xz);
            if (left < ArriveDistance)
            {
                Clear();
                Status = "You have arrived";
                return;
            }

            // Drop the points already passed.
            int nearest = 0;
            float nearestDistance = float.MaxValue;
            for (int i = 0; i < math.min(m_Points.Count, 40); i++)
            {
                float d = math.distance(m_Points[i].xz, car.xz);
                if (d < nearestDistance)
                {
                    nearest = i;
                    nearestDistance = d;
                }
            }
            m_Points.RemoveRange(0, nearest);

            if (nearestDistance > OffRouteDistance && now >= m_NextPlan)
            {
                m_NextPlan = now + 3f;
                Plan(em, roads, car);
            }

            Status = Describe(car);
        }

        private string Describe(float3 car)
        {
            if (m_Points.Count < 2)
                return $"No road route. Destination {Distance(math.distance(car.xz, m_Destination.xz))} away";

            float total = math.distance(car.xz, m_Points[0].xz);
            float turnAt = -1f;
            string turn = null;
            for (int i = 1; i < m_Points.Count; i++)
            {
                total += math.distance(m_Points[i - 1].xz, m_Points[i].xz);
                if (turn != null || i < 2 || i + 2 >= m_Points.Count)
                    continue;

                float2 before = math.normalizesafe(m_Points[i].xz - m_Points[i - 2].xz);
                float2 after = math.normalizesafe(m_Points[i + 2].xz - m_Points[i].xz);
                // Positive is to the right (x east, z north).
                float angle = math.atan2(before.y * after.x - before.x * after.y, math.dot(before, after));
                if (math.abs(angle) > TurnAngle)
                {
                    turn = angle > 0f ? "right" : "left";
                    turnAt = total;
                }
            }

            string next = turn == null ? "Continue" : $"Turn {turn} in {Distance(turnAt)}";
            return $"{next}. {Distance(total)} to go";
        }

        private static string Distance(float metres) =>
            metres >= 1000f ? $"{metres / 1000f:F1} km" : $"{math.round(metres / 10f) * 10f:F0} m";

        private void Plan(EntityManager em, EntityQuery roads, float3 from)
        {
            m_Points.Clear();
            using var edges = roads.ToEntityArray(Allocator.Temp);
            var ids = new Dictionary<Entity, int>();
            var positions = new List<float3>();
            var links = new List<RoadLink>(edges.Length);
            var curves = new List<Bezier4x3>(edges.Length);
            int startLink = -1, goalLink = -1;
            float startDistance = float.MaxValue, goalDistance = float.MaxValue;

            int Node(Entity node, float3 position)
            {
                if (!ids.TryGetValue(node, out int id))
                {
                    ids[node] = id = positions.Count;
                    positions.Add(position);
                }
                return id;
            }

            foreach (var entity in edges)
            {
                var edge = em.GetComponentData<Edge>(entity);
                var curve = em.GetComponentData<Curve>(entity);
                links.Add(new RoadLink
                {
                    From = Node(edge.m_Start, curve.m_Bezier.a),
                    To = Node(edge.m_End, curve.m_Bezier.d),
                    Length = curve.m_Length,
                });
                curves.Add(curve.m_Bezier);

                float toCar = MathUtils.Distance(curve.m_Bezier.xz, from.xz, out float t);
                toCar += math.abs(MathUtils.Position(curve.m_Bezier, t).y - from.y) * 2f;
                if (toCar < startDistance)
                {
                    startDistance = toCar;
                    startLink = links.Count - 1;
                }
                float toGoal = MathUtils.Distance(curve.m_Bezier.xz, m_Destination.xz, out _);
                if (toGoal < goalDistance)
                {
                    goalDistance = toGoal;
                    goalLink = links.Count - 1;
                }
            }
            if (startLink < 0)
                return;

            int start = Closer(positions, links[startLink], from);
            int goal = Closer(positions, links[goalLink], m_Destination);
            var route = RoutePlanner.Find(links, start, goal, n => math.distance(positions[n].xz, positions[goal].xz));
            if (route == null)
            {
                Mod.Log.Info($"Navigation: no route over {links.Count} roads");
                return;
            }

            int at = start;
            foreach (int index in route)
            {
                bool forward = links[index].From == at;
                int steps = math.clamp((int)(links[index].Length / 8f), 1, 100);
                for (int i = 0; i <= steps; i++)
                {
                    float t = i / (float)steps;
                    m_Points.Add(MathUtils.Position(curves[index], forward ? t : 1f - t));
                }
                at = forward ? links[index].To : links[index].From;
            }
            m_Points.Add(m_Destination);
            Mod.Log.Info($"Navigation: {route.Count} of {links.Count} roads, {m_Points.Count} points");
        }

        private static int Closer(List<float3> positions, RoadLink link, float3 point) =>
            math.distance(positions[link.From].xz, point.xz) <= math.distance(positions[link.To].xz, point.xz)
                ? link.From
                : link.To;

        private static bool TryGetPosition(EntityManager em, Entity target, out float3 position)
        {
            position = default;
            if (target == Entity.Null || !em.Exists(target) || em.HasComponent<Deleted>(target))
                return false;

            // A named street is a list of road pieces; take the middle one.
            if (em.HasBuffer<AggregateElement>(target))
            {
                var parts = em.GetBuffer<AggregateElement>(target, true);
                if (parts.Length == 0)
                    return false;
                target = parts[parts.Length / 2].m_Edge;
            }

            if (em.HasComponent<Transform>(target))
                position = em.GetComponentData<Transform>(target).m_Position;
            else if (em.HasComponent<Curve>(target))
                position = MathUtils.Position(em.GetComponentData<Curve>(target).m_Bezier, 0.5f);
            else
                return false;
            return true;
        }
    }
}
