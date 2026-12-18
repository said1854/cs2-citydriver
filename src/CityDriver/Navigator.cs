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
    internal enum Manoeuvre
    {
        Straight,
        Left,
        Right,
        KeepLeft,
        KeepRight,
        UTurn,
        // Circle round, such as on a motorway's loop ramp.
        LoopLeft,
        LoopRight,
    }

    /// <summary>A junction where the route needs the driver: the points just before, at and after it.</summary>
    internal struct Turn
    {
        public float3 Before;
        public float3 Corner;
        public float3 After;
        public Manoeuvre Kind;
        /// <summary>Name of the street to take, or null.</summary>
        public string Street;
        /// <summary>Index of the corner in the route points.</summary>
        public int Index;
    }

    /// <summary>What to tell the driver now.</summary>
    internal struct Guidance
    {
        public Manoeuvre Icon;
        public string Title;
        public string Detail;
    }

    /// <summary>Plans a route over the city's roads and says where to go next.</summary>
    internal sealed class Navigator
    {
        private const float ArriveDistance = 25f;
        private const float OffRouteDistance = 45f;
        private const float TurnAngle = 0.5f;
        private const float KeepAngle = 0.1f;
        /// <summary>Further than this from a turn, the advice is to carry on.</summary>
        private const float AnnounceDistance = 350f;
        private const float ArrowLength = 14f;
        /// <summary>How far before and after a junction the direction of the road is read.</summary>
        private const float LookDistance = 20f;

        private readonly List<float3> m_Points = new List<float3>();
        private float3 m_Destination;
        private float m_NextPlan;
        private bool m_Planned;
        private bool m_AgainstOneWay;
        private bool m_WasBehind;
        private float m_ArrivedUntil;

        /// <summary>Gives the name of the street a road belongs to, or null.</summary>
        public System.Func<Entity, string> StreetName;

        public bool Active { get; private set; }

        private readonly List<Turn> m_Turns = new List<Turn>();

        /// <summary>Route points from the car onwards.</summary>
        public IReadOnlyList<float3> Points => m_Points;

        /// <summary>The turns still ahead, nearest first.</summary>
        public IReadOnlyList<Turn> Turns => m_Turns;

        public Guidance? Guidance { get; private set; }

        public float3 Destination => m_Destination;

        public void Clear()
        {
            Active = false;
            Guidance = null;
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
            Guidance = null;
            m_Planned = false;
            m_WasBehind = false;
            Active = true;
        }

        /// <summary>Call each frame while driving. now is in seconds.</summary>
        public void Update(EntityManager em, EntityQuery roads, float3 car, float yaw, float now)
        {
            if (!Active)
            {
                // The arrival message leaves the screen after a while.
                if (Guidance.HasValue && now >= m_ArrivedUntil)
                    Guidance = null;
                return;
            }

            float left = math.distance(car.xz, m_Destination.xz);
            if (left < ArriveDistance)
            {
                Clear();
                m_ArrivedUntil = now + 6f;
                Guidance = new Guidance { Icon = Manoeuvre.Straight, Title = "You have arrived", Detail = "" };
                Mod.Log.Info($"Navigation: arrived at {car}");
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
                {
                    float miss = math.distance(turn.Corner.xz, car.xz);
                    Mod.Log.Info($"Navigation: passed {turn.Kind} \"{turn.Street}\", {miss:F0} m from the corner");
                    m_Turns.RemoveAt(i);
                }
                else
                    m_Turns[i] = turn;
            }

            if (nearestDistance > OffRouteDistance && now >= m_NextPlan)
            {
                m_NextPlan = now + 3f;
                Mod.Log.Info(m_Planned
                    ? $"Navigation: rerouting, {nearestDistance:F0} m off the route at {car} heading={math.degrees(yaw):F0}"
                    : $"Navigation: planning from {car} heading={math.degrees(yaw):F0} to {m_Destination}");
                Plan(em, roads, car);
                m_Planned = true;
            }

            Guidance = Describe(car, new float2(math.sin(yaw), math.cos(yaw)));
        }

        private Guidance Describe(float3 car, float2 heading)
        {
            if (m_Points.Count < 2)
                return new Guidance
                {
                    Icon = Manoeuvre.Straight,
                    Title = "No road leads there",
                    Detail = $"Destination {Distance(math.distance(car.xz, m_Destination.xz))} away",
                };

            float total = math.distance(car.xz, m_Points[0].xz);
            float first = 0f, second = 0f;
            for (int i = 1; i < m_Points.Count; i++)
            {
                total += math.distance(m_Points[i - 1].xz, m_Points[i].xz);
                if (m_Turns.Count > 0 && i == m_Turns[0].Index)
                    first = total;
                if (m_Turns.Count > 1 && i == m_Turns[1].Index)
                    second = total;
            }
            string left = $"{Distance(total)} to destination";
            if (m_AgainstOneWay)
                left += "  -  CAUTION: goes against a one-way street";

            // Is the route behind the car?
            float2 way = math.normalizesafe(Along(0, 30f).xz - car.xz);
            bool behind = math.dot(way, heading) < -0.4f;
            if (behind != m_WasBehind)
                Mod.Log.Info($"Navigation: route is {(behind ? "behind the car" : "ahead again")}");
            m_WasBehind = behind;
            if (behind)
                return new Guidance { Icon = Manoeuvre.UTurn, Title = "Turn around", Detail = left };

            if (m_Turns.Count == 0)
                return new Guidance { Icon = Manoeuvre.Straight, Title = $"Follow the road for {Distance(total)}", Detail = left };

            var turn = m_Turns[0];
            string onto = turn.Street == null ? "" : $" onto {turn.Street}";
            if (first > AnnounceDistance)
                return new Guidance
                {
                    Icon = Manoeuvre.Straight,
                    Title = $"Continue for {Distance(first)}",
                    Detail = $"Then {Words(turn.Kind).ToLowerInvariant()}{onto}  -  {left}",
                };

            string then = m_Turns.Count > 1 && second - first < 150f
                ? $"Then {Words(m_Turns[1].Kind).ToLowerInvariant()} after {Distance(second - first)}  -  "
                : "";
            string when = first < 25f ? "now" : $"in {Distance(first)}";
            return new Guidance { Icon = turn.Kind, Title = $"{Words(turn.Kind)} {when}{onto}", Detail = then + left };
        }

        private static string Words(Manoeuvre kind)
        {
            switch (kind)
            {
                case Manoeuvre.Left: return "Turn left";
                case Manoeuvre.Right: return "Turn right";
                case Manoeuvre.KeepLeft: return "Keep left";
                case Manoeuvre.KeepRight: return "Keep right";
                case Manoeuvre.UTurn: return "Turn around";
                case Manoeuvre.LoopLeft: return "Loop left";
                case Manoeuvre.LoopRight: return "Loop right";
                default: return "Go straight";
            }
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

        /// <summary>Which way a road leaves a junction, as an angle from straight on; positive is right.</summary>
        private static float Angle(float2 arriving, float2 leaving) => math.atan2(
            arriving.y * leaving.x - arriving.x * leaving.y, math.dot(arriving, leaving));

        /// <summary>
        /// arriving and leaving: which way the road points before and after the junction. others: the angles of
        /// the other roads that could be taken there.
        /// </summary>
        private void AddTurn(int index, Entity road, float2 arriving, float2 leaving, List<float> others)
        {
            var turn = new Turn
            {
                Before = Along(index, -ArrowLength),
                Corner = m_Points[index],
                After = m_Points[index] + new float3(leaving.x, 0f, leaving.y) * ArrowLength,
                Index = index,
            };
            float angle = Angle(arriving, leaving);

            if (math.abs(angle) > 2.6f)
                turn.Kind = Manoeuvre.UTurn;
            else if (math.abs(angle) > TurnAngle)
                turn.Kind = angle > 0f ? Manoeuvre.Right : Manoeuvre.Left;
            else if (math.abs(angle) > KeepAngle && others.Exists(o => math.abs(o) < math.abs(angle) - 0.08f))
                // A slight fork, such as a motorway exit: another road goes straighter.
                turn.Kind = angle > 0f ? Manoeuvre.KeepRight : Manoeuvre.KeepLeft;
            else
                return;

            // Two junctions close together show one sign.
            if (m_Turns.Count > 0
                && math.distance(m_Turns[m_Turns.Count - 1].Corner.xz, turn.Corner.xz) < ArrowLength * 2f)
                return;

            turn.Street = StreetName?.Invoke(road);
            m_Turns.Add(turn);
        }

        /// <summary>
        /// Where the route circles round, one instruction replaces the turns along the way: "turn left" at the end
        /// of a loop that is entered on the right would send the driver the wrong way. owners: the road each
        /// route point lies on.
        /// </summary>
        private void AddLoops(List<Entity> owners)
        {
            var x = new float[m_Points.Count];
            var z = new float[m_Points.Count];
            for (int i = 0; i < m_Points.Count; i++)
            {
                x[i] = m_Points[i].x;
                z[i] = m_Points[i].z;
            }

            foreach (var loop in Loops.Find(x, z))
            {
                // The ramp to the loop may leave the road well before it starts to curve.
                var keep = loop.Right ? Manoeuvre.KeepRight : Manoeuvre.KeepLeft;
                var side = loop.Right ? Manoeuvre.Right : Manoeuvre.Left;
                int entry = loop.Start;
                foreach (var turn in m_Turns)
                    if ((turn.Kind == keep || turn.Kind == side) && turn.Index <= loop.Start
                        && math.distance(turn.Corner.xz, m_Points[loop.Start].xz) < 150f)
                    {
                        entry = turn.Index;
                        break;
                    }

                int after = loop.End;
                float beyond = 0f;
                while (after < m_Points.Count - 1 && beyond < 60f)
                {
                    beyond += math.distance(m_Points[after].xz, m_Points[after + 1].xz);
                    after++;
                }
                var street = StreetName?.Invoke(owners[math.min(after, owners.Count - 1)]);

                m_Turns.RemoveAll(turn => turn.Index >= entry && turn.Index <= after);
                int at = 0;
                while (at < m_Turns.Count && m_Turns[at].Index < entry)
                    at++;
                m_Turns.Insert(at, new Turn
                {
                    Before = Along(entry, -ArrowLength),
                    Corner = m_Points[entry],
                    After = Along(entry, ArrowLength * 3f),
                    Kind = loop.Right ? Manoeuvre.LoopRight : Manoeuvre.LoopLeft,
                    Street = street,
                    Index = entry,
                });
                Mod.Log.Info($"Navigation: {(loop.Right ? "right" : "left")} loop from point {entry} to {loop.End} onto \"{street}\"");
            }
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
            var owners = new List<Entity>(edges.Length);
            int startLink = -1, goalLink = -1;
            float startDistance = float.MaxValue, goalDistance = float.MaxValue;
            float startAt = 0f, goalAt = 0f;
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
                owners.Add(entity);

                float toCar = MathUtils.Distance(curve.m_Bezier.xz, from.xz, out float t);
                toCar += math.abs(MathUtils.Position(curve.m_Bezier, t).y - from.y) * 2f;
                if (toCar < startDistance)
                {
                    startDistance = toCar;
                    startAt = t;
                    startLink = links.Count - 1;
                }
                float toGoal = MathUtils.Distance(curve.m_Bezier.xz, m_Destination.xz, out float g);
                if (toGoal < goalDistance)
                {
                    goalDistance = toGoal;
                    goalAt = g;
                    goalLink = links.Count - 1;
                }
            }
            if (startLink < 0)
                return;

            // Start and finish on the road itself, not at a junction: split those roads in two.
            int Split(int index, float t)
            {
                var whole = links[index];
                var shape = curves[index];
                int node = positions.Count;
                positions.Add(MathUtils.Position(shape, t));
                links.Add(new RoadLink { From = whole.From, To = node, Length = whole.Length * t,
                    NoForward = whole.NoForward, NoBackward = whole.NoBackward });
                curves.Add(MathUtils.Cut(shape, new float2(0f, t)));
                owners.Add(owners[index]);
                links.Add(new RoadLink { From = node, To = whole.To, Length = whole.Length * (1f - t),
                    NoForward = whole.NoForward, NoBackward = whole.NoBackward });
                curves.Add(MathUtils.Cut(shape, new float2(t, 1f)));
                owners.Add(owners[index]);
                return node;
            }

            var startRoad = links[startLink];
            var goalRoad = links[goalLink];
            int start = Split(startLink, startAt);
            if (goalLink == startLink)
            {
                // Both on one road: split the half that holds the destination.
                goalLink = goalAt < startAt ? links.Count - 2 : links.Count - 1;
                goalAt = goalAt < startAt
                    ? goalAt / math.max(startAt, 0.001f)
                    : (goalAt - startAt) / math.max(1f - startAt, 0.001f);
            }
            int goal = Split(goalLink, goalAt);
            float Guess(int n) => math.distance(positions[n].xz, positions[goal].xz);

            var route = RoutePlanner.Find(links, start, goal, Guess);
            m_AgainstOneWay = false;
            if (route == null)
            {
                Mod.Log.Info($"Navigation: no legal route. Car road {Describe(startRoad)} {startDistance:F0} m away, "
                             + $"destination road {Describe(goalRoad)} {goalDistance:F0} m away, "
                             + $"{Reachable(links, start)} of {positions.Count} junctions reachable");
                // Better a route that ignores one-way signs than none.
                for (int i = 0; i < links.Count; i++)
                {
                    var link = links[i];
                    link.NoForward = link.NoBackward = false;
                    links[i] = link;
                }
                route = RoutePlanner.Find(links, start, goal, Guess);
                m_AgainstOneWay = route != null;
            }
            if (route == null)
            {
                Mod.Log.Info($"Navigation: no route at all over {links.Count} roads");
                return;
            }

            // The roads at each junction, to tell forks from plain bends.
            var meeting = new Dictionary<int, List<int>>();
            for (int i = 0; i < links.Count; i++)
                foreach (int node in new[] { links[i].From, links[i].To })
                {
                    if (!meeting.TryGetValue(node, out var list))
                        meeting[node] = list = new List<int>();
                    list.Add(i);
                }

            // Which way a road points some way along it, seen when driving it from the given end.
            float2 Pointing(int index, bool forward, float metres)
            {
                float t = math.saturate(metres / math.max(links[index].Length, 0.001f));
                var tangent = MathUtils.Tangent(curves[index], forward ? t : 1f - t);
                return math.normalizesafe(forward ? tangent.xz : -tangent.xz);
            }

            // The route's direction a distance after (positive) or before the start of its road number k. Roads
            // shorter than that, such as the pieces inside a wide junction, are stepped over.
            float2 RouteDirection(List<(int link, bool forward)> driven, int k, float metres)
            {
                int step = metres < 0f ? -1 : 1;
                float rest = math.abs(metres);
                int i = step > 0 ? k : k - 1;
                while (rest > links[driven[i].link].Length && i + step >= 0 && i + step < driven.Count)
                {
                    rest -= links[driven[i].link].Length;
                    i += step;
                }
                var (index, forward) = driven[i];
                return Pointing(index, forward, step > 0 ? rest : links[index].Length - rest);
            }

            int at = start;
            var junctions = new List<(int point, int node, int from, int to, int road)>();
            var driven = new List<(int link, bool forward)>();
            int previous = -1;
            var roadsAlong = new List<Entity>();
            foreach (int index in route)
            {
                bool forward = links[index].From == at;
                int steps = math.clamp((int)(links[index].Length / 8f), 1, 100);
                if (previous >= 0)
                    junctions.Add((m_Points.Count, at, previous, index, driven.Count));
                previous = index;
                driven.Add((index, forward));
                for (int i = 0; i <= steps; i++)
                {
                    float t = i / (float)steps;
                    m_Points.Add(MathUtils.Position(curves[index], forward ? t : 1f - t));
                    roadsAlong.Add(owners[index]);
                }
                at = forward ? links[index].To : links[index].From;
            }
            m_Points.Add(m_Destination);
            foreach (var junction in junctions)
            {
                float2 arriving = RouteDirection(driven, junction.road, -LookDistance);
                var others = new List<float>();
                foreach (int other in meeting[junction.node])
                {
                    var link = links[other];
                    bool allowed = link.From == junction.node ? !link.NoForward : !link.NoBackward;
                    // Split roads are listed whole as well; skip pieces lying on the route's own roads.
                    if (other == junction.from || other == junction.to || !allowed
                        || owners[other] == owners[junction.from] || owners[other] == owners[junction.to])
                        continue;
                    others.Add(Angle(arriving, Pointing(other, link.From == junction.node, LookDistance)));
                }
                AddTurn(junction.point, owners[junction.to], arriving,
                    RouteDirection(driven, junction.road, LookDistance), others);
            }
            AddLoops(roadsAlong);

            var turns = new System.Text.StringBuilder();
            for (int i = 0; i < math.min(m_Turns.Count, 5); i++)
                turns.Append($" {m_Turns[i].Kind}@{m_Turns[i].Index}\"{m_Turns[i].Street}\"");
            Mod.Log.Info($"Navigation: {route.Count} of {links.Count} roads, {m_Points.Count} points, "
                         + $"{m_Turns.Count} turns, {oneWay} one-way roads, against one-way={m_AgainstOneWay}. First:{turns}");
        }

        private static string Describe(RoadLink link) =>
            link.NoForward ? "one-way backward" : link.NoBackward ? "one-way forward" : "two-way";

        /// <summary>How many junctions can be driven to from a start, for the log.</summary>
        private static int Reachable(List<RoadLink> links, int start)
        {
            var next = new Dictionary<int, List<int>>();
            void Add(int from, int to)
            {
                if (!next.TryGetValue(from, out var list))
                    next[from] = list = new List<int>();
                list.Add(to);
            }
            foreach (var link in links)
            {
                if (!link.NoForward)
                    Add(link.From, link.To);
                if (!link.NoBackward)
                    Add(link.To, link.From);
            }
            var seen = new HashSet<int> { start };
            var open = new Stack<int>();
            open.Push(start);
            while (open.Count > 0)
                if (next.TryGetValue(open.Pop(), out var list))
                    foreach (int node in list)
                        if (seen.Add(node))
                            open.Push(node);
            return seen.Count;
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

    }
}
