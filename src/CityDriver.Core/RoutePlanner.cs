using System;
using System.Collections.Generic;

namespace CityDriver.Core
{
    /// <summary>One road between two junctions.</summary>
    public struct RoadLink
    {
        public int From;
        public int To;
        public float Length;

        /// <summary>Closed from From to To, or from To to From (one-way roads).</summary>
        public bool NoForward;
        public bool NoBackward;
    }

    /// <summary>Shortest route over a road graph (A*) that respects one-way roads.</summary>
    public static class RoutePlanner
    {
        /// <summary>
        /// Returns the links to drive along from start to goal node, or null when they are not connected.
        /// estimate gives a lower bound of the distance from a node to the goal.
        /// </summary>
        public static List<int> Find(IReadOnlyList<RoadLink> links, int start, int goal, Func<int, float> estimate)
        {
            var neighbours = new Dictionary<int, List<int>>();
            for (int i = 0; i < links.Count; i++)
            {
                Add(neighbours, links[i].From, i);
                Add(neighbours, links[i].To, i);
            }

            var cost = new Dictionary<int, float> { [start] = 0f };
            var cameBy = new Dictionary<int, int>();
            var done = new HashSet<int>();
            var open = new SortedSet<(float Priority, int Node)> { (estimate(start), start) };

            while (open.Count > 0)
            {
                var best = open.Min;
                open.Remove(best);
                int node = best.Node;
                if (node == goal)
                    return Trace(links, cameBy, start, goal);
                if (!done.Add(node) || !neighbours.TryGetValue(node, out var out_))
                    continue;

                foreach (int index in out_)
                {
                    var link = links[index];
                    if (link.From == node ? link.NoForward : link.NoBackward)
                        continue;
                    int next = link.From == node ? link.To : link.From;
                    float total = cost[node] + link.Length;
                    if (done.Contains(next) || (cost.TryGetValue(next, out float known) && known <= total))
                        continue;

                    cost[next] = total;
                    cameBy[next] = index;
                    open.Add((total + estimate(next), next));
                }
            }
            return null;
        }

        private static List<int> Trace(IReadOnlyList<RoadLink> links, Dictionary<int, int> cameBy, int start, int goal)
        {
            var route = new List<int>();
            for (int node = goal; node != start;)
            {
                int index = cameBy[node];
                route.Add(index);
                node = links[index].From == node ? links[index].To : links[index].From;
            }
            route.Reverse();
            return route;
        }

        private static void Add(Dictionary<int, List<int>> map, int node, int link)
        {
            if (!map.TryGetValue(node, out var list))
                map[node] = list = new List<int>(4);
            list.Add(link);
        }
    }
}
