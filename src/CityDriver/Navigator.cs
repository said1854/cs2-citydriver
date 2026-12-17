using System.Collections.Generic;
using CityDriver.Core;
using Colossal.Mathematics;
using Game.Common;
using Game.Net;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Edge = Game.Net.Edge;

namespace CityDriver
{
    /// <summary>A junction where the route turns: the points just before, at and after it.</summary>
    internal struct Turn
    {
        public float3 Before;
        public float3 Corner;
        public float3 After;
        public bool Right;
        /// <summary>Index of the corner in the route points.</summary>
        public int Index;
    }

    /// <summary>Plans a route over the city's roads and says where to go next.</summary>
    internal sealed class Navigator
    {
        private const float ArriveDistance = 25f;
        private const float OffRouteDistance = 45f;
        private const float TurnAngle = 0.5f;
        private const float ArrowLength = 14f;

        private readonly List<float3> m_Points = new List<float3>();
        private float3 m_Destination;
        private float m_NextPlan;

        public bool Active { get; private set; }

        private readonly List<Turn> m_Turns = new List<Turn>();

        /// <summary>Route points from the car onwards.</summary>
        public IReadOnlyList<float3> Points => m_Points;

        /// <summary>The turns still ahead, nearest first.</summary>
        public IReadOnlyList<Turn> Turns => m_Turns;

        public string Status { get; private set; }

        public float3 Destination => m_Destination;

        public void Clear()
        {
            Active = false;
            Status = null;
            m_Points.Clear();
            m_Turns.Clear();
        }

        /// <summary>The route is planned on the next update, from wherever the car is then.</summary>
        public void SetDestination(float3 position)
        {
            m_Destination = position;
            m_NextPlan = 0f;
            m_Points.Clear();
            m_Turns.Clear();
            Status = null;
            Active = true;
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
            for (int i = m_Turns.Count - 1; i >= 0; i--)
            {
                var turn = m_Turns[i];
                turn.Index -= nearest;
                if (turn.Index < 0)
                    m_Turns.RemoveAt(i);
                else
                    m_Turns[i] = turn;
            }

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
            float turnAt = 0f;
            for (int i = 1; i < m_Points.Count; i++)
            {
                total += math.distance(m_Points[i - 1].xz, m_Points[i].xz);
                if (m_Turns.Count > 0 && i == m_Turns[0].Index)
                    turnAt = total;
            }

            string next = m_Turns.Count == 0
                ? "Continue"
                : $"Turn {(m_Turns[0].Right ? "right" : "left")} in {Distance(turnAt)}";
            return $"{next}. {Distance(total)} to go";
        }

        /// <summary>The point about this far along the route from a point; negative goes back.</summary>
        private float3 Along(int index, float metres)
        {
            int step = metres < 0f ? -1 : 1;
            float left = math.abs(metres);
            var at = m_Points[index];
            for (int i = index + step; i >= 0 && i < m_Points.Count; i += step)
            {
                float length = math.distance(at.xz, m_Points[i].xz);
                if (length >= left)
                    return math.lerp(at, m_Points[i], left / math.max(length, 0.001f));
                left -= length;
                at = m_Points[i];
            }
            return at;
        }

        private void AddTurn(int index)
        {
            var turn = new Turn
            {
                Before = Along(index, -ArrowLength),
                Corner = m_Points[index],
                After = Along(index, ArrowLength),
                Index = index,
            };
            float2 before = math.normalizesafe(turn.Corner.xz - turn.Before.xz);
            float2 after = math.normalizesafe(turn.After.xz - turn.Corner.xz);
            // Positive is to the right (x east, z north).
            float angle = math.atan2(before.y * after.x - before.x * after.y, math.dot(before, after));
            if (math.abs(angle) <= TurnAngle)
                return;
            // Two junctions close together show one arrow.
            if (m_Turns.Count > 0
                && math.distance(m_Turns[m_Turns.Count - 1].Corner.xz, turn.Corner.xz) < ArrowLength * 2f)
                return;

            turn.Right = angle > 0f;
            m_Turns.Add(turn);
        }

        private static string Distance(float metres) =>
            metres >= 1000f ? $"{metres / 1000f:F1} km" : $"{math.round(metres / 10f) * 10f:F0} m";

        private void Plan(EntityManager em, EntityQuery roads, float3 from)
        {
            m_Points.Clear();
            m_Turns.Clear();
            using var edges = roads.ToEntityArray(Allocator.Temp);
            var ids = new Dictionary<Entity, int>();
            var positions = new List<float3>();
            var links = new List<RoadLink>(edges.Length);
            var curves = new List<Bezier4x3>(edges.Length);
            int startLink = -1, goalLink = -1;
            float startDistance = float.MaxValue, goalDistance = float.MaxValue;
            float startAt = 0f;
            int oneWay = 0;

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
                var link = new RoadLink
                {
                    From = Node(edge.m_Start, curve.m_Bezier.a),
                    To = Node(edge.m_End, curve.m_Bezier.d),
                    Length = curve.m_Length,
                };
                SetDirections(em, entity, curve.m_Bezier, ref link);
                if (link.NoForward || link.NoBackward)
                    oneWay++;
                links.Add(link);
                curves.Add(curve.m_Bezier);

                float toCar = MathUtils.Distance(curve.m_Bezier.xz, from.xz, out float t);
                toCar += math.abs(MathUtils.Position(curve.m_Bezier, t).y - from.y) * 2f;
                if (toCar < startDistance)
                {
                    startDistance = toCar;
                    startAt = t;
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

            // Start where the car is, not at a junction: split its road there into two halves.
            int start = positions.Count;
            var road = links[startLink];
            var shape = curves[startLink];
            positions.Add(MathUtils.Position(shape, startAt));
            links.Add(new RoadLink { From = road.From, To = start, Length = road.Length * startAt,
                NoForward = road.NoForward, NoBackward = road.NoBackward });
            curves.Add(MathUtils.Cut(shape, new float2(0f, startAt)));
            links.Add(new RoadLink { From = start, To = road.To, Length = road.Length * (1f - startAt),
                NoForward = road.NoForward, NoBackward = road.NoBackward });
            curves.Add(MathUtils.Cut(shape, new float2(startAt, 1f)));
            int goal = Closer(positions, links[goalLink], m_Destination);
            var route = RoutePlanner.Find(links, start, goal, n => math.distance(positions[n].xz, positions[goal].xz));
            if (route == null)
            {
                // Better a route that ignores one-way signs than none.
                for (int i = 0; i < links.Count; i++)
                {
                    var link = links[i];
                    link.NoForward = link.NoBackward = false;
                    links[i] = link;
                }
                route = RoutePlanner.Find(links, start, goal, n => math.distance(positions[n].xz, positions[goal].xz));
                Mod.Log.Info("Navigation: no route with one-way rules");
            }
            if (route == null)
            {
                Mod.Log.Info($"Navigation: no route over {links.Count} roads");
                return;
            }

            int at = start;
            var junctions = new List<int>();
            foreach (int index in route)
            {
                bool forward = links[index].From == at;
                int steps = math.clamp((int)(links[index].Length / 8f), 1, 100);
                if (m_Points.Count > 0)
                    junctions.Add(m_Points.Count);
                for (int i = 0; i <= steps; i++)
                {
                    float t = i / (float)steps;
                    m_Points.Add(MathUtils.Position(curves[index], forward ? t : 1f - t));
                }
                at = forward ? links[index].To : links[index].From;
            }
            m_Points.Add(m_Destination);
            foreach (int junction in junctions)
                AddTurn(junction);
            Mod.Log.Info($"Navigation: {route.Count} of {links.Count} roads, {m_Points.Count} points, {m_Turns.Count} turns, {oneWay} one-way roads");
        }

        /// <summary>Closes the direction that none of the road's driving lanes run in.</summary>
        private static void SetDirections(EntityManager em, Entity road, Bezier4x3 centre, ref RoadLink link)
        {
            if (!em.HasBuffer<Game.Net.SubLane>(road))
                return;

            bool forward = false, backward = false;
            foreach (var sub in em.GetBuffer<Game.Net.SubLane>(road, true))
            {
                var lane = sub.m_SubLane;
                if (!em.HasComponent<Game.Net.CarLane>(lane) || !em.HasComponent<Game.Net.EdgeLane>(lane)
                    || !em.HasComponent<Curve>(lane))
                    continue;

                var curve = em.GetComponentData<Curve>(lane).m_Bezier;
                MathUtils.Distance(centre.xz, MathUtils.Position(curve, 0.5f).xz, out float t);
                if (math.dot(MathUtils.Tangent(curve, 0.5f).xz, MathUtils.Tangent(centre, t).xz) >= 0f)
                    forward = true;
                else
                    backward = true;
            }

            link.NoForward = backward && !forward;
            link.NoBackward = forward && !backward;
        }

        private static int Closer(List<float3> positions, RoadLink link, float3 point) =>
            math.distance(positions[link.From].xz, point.xz) <= math.distance(positions[link.To].xz, point.xz)
                ? link.From
                : link.To;

    }
}
