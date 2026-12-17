using Colossal.Collections;
using Colossal.Mathematics;
using Game.Common;
using Game.Net;
using Game.Simulation;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace CityDriver
{
    /// <summary>Height of the ground under a point: the nearest road lane (so bridges work), else the terrain.</summary>
    internal sealed class RoadSurface
    {
        private const float SearchRadius = 6f;
        private const float MaxLaneDistance = 4f;
        private const float MaxStep = 1.5f;

        private readonly TerrainSystem m_Terrain;
        private readonly Game.Net.SearchSystem m_Search;

        public RoadSurface(World world)
        {
            m_Terrain = world.GetOrCreateSystemManaged<TerrainSystem>();
            m_Search = world.GetOrCreateSystemManaged<Game.Net.SearchSystem>();
        }

        public float TerrainHeight(float3 position)
        {
            var terrain = m_Terrain.GetHeightData();
            return TerrainUtils.SampleHeight(ref terrain, position);
        }

        public float Height(EntityManager em, float3 position, out bool onRoad)
        {
            var tree = m_Search.GetNetSearchTree(true, out var dependencies);
            dependencies.Complete();

            using var found = new NativeList<Entity>(32, Allocator.Temp);
            var collector = new Collector
            {
                Bounds = new Bounds3(position - SearchRadius, position + SearchRadius),
                Items = found,
            };
            tree.Iterate(ref collector);

            float bestDistance = MaxLaneDistance;
            float height = 0f;
            onRoad = false;
            foreach (var net in found)
            {
                if (!em.HasBuffer<Game.Net.SubLane>(net))
                    continue;

                foreach (var sub in em.GetBuffer<Game.Net.SubLane>(net, true))
                {
                    var lane = sub.m_SubLane;
                    if (!em.HasComponent<Curve>(lane)
                        || !(em.HasComponent<Game.Net.CarLane>(lane) || em.HasComponent<Game.Net.ParkingLane>(lane)
                             || em.HasComponent<Game.Net.PedestrianLane>(lane)))
                        continue;

                    var curve = em.GetComponentData<Curve>(lane).m_Bezier;
                    float distance = MathUtils.Distance(curve.xz, position.xz, out float t);
                    if (distance >= bestDistance)
                        continue;

                    float y = MathUtils.Position(curve, t).y;
                    if (math.abs(y - position.y) > MaxStep)
                        continue;

                    bestDistance = distance;
                    height = y;
                    onRoad = true;
                }
            }

            if (onRoad)
                return height;

            return TerrainHeight(position);
        }

        private struct Collector : INativeQuadTreeIterator<Entity, QuadTreeBoundsXZ>, IUnsafeQuadTreeIterator<Entity, QuadTreeBoundsXZ>
        {
            public Bounds3 Bounds;
            public NativeList<Entity> Items;

            public bool Intersect(QuadTreeBoundsXZ bounds) => MathUtils.Intersect(bounds.m_Bounds.xz, Bounds.xz);

            public void Iterate(QuadTreeBoundsXZ bounds, Entity item)
            {
                if (MathUtils.Intersect(bounds.m_Bounds.xz, Bounds.xz))
                    Items.Add(item);
            }
        }
    }
}
