using System.Collections.Generic;
using CityDriver.Core;
using Game.Common;
using Game.Objects;
using Game.Prefabs;
using Game.Rendering;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Transform = Game.Objects.Transform;

namespace CityDriver
{
    /// <summary>The vehicles and buildings around the driven car, as boxes to bump into in solid mode.</summary>
    internal sealed class Obstacles
    {
        private const float Reach = 120f;
        /// <summary>Taken off each side, so that the boxes do not catch on air.</summary>
        private const float Forgiveness = 0.15f;

        private struct Obstacle
        {
            public Box Box;
            public float Bottom, Top;
            public Entity Entity;
        }

        private readonly List<Obstacle> m_Buildings = new List<Obstacle>();
        private readonly List<Obstacle> m_Cars = new List<Obstacle>();
        private float m_NextBuildings;

        /// <summary>Call once a frame before asking about depth. cars and buildings are queries with a Transform.</summary>
        public void Collect(EntityManager em, EntityQuery cars, EntityQuery buildings, Entity own, float3 at, float now)
        {
            // Buildings stay where they are, so looking once a second is enough.
            if (now >= m_NextBuildings)
            {
                m_NextBuildings = now + 1f;
                Gather(em, buildings, own, at, m_Buildings);
            }
            Gather(em, cars, own, at, m_Cars);
        }

        public void Clear()
        {
            m_Buildings.Clear();
            m_Cars.Clear();
            m_NextBuildings = 0f;
        }

        /// <summary>
        /// How deep the car would be inside the obstacle it is furthest into. Buildings are left out on roads,
        /// because the outline of some reaches over the street.
        /// </summary>
        public float Depth(in Box car, float height, bool onRoad, out Entity hit)
        {
            float depth = 0f;
            hit = Entity.Null;
            Deepest(m_Cars, car, height, ref depth, ref hit);
            if (!onRoad)
                Deepest(m_Buildings, car, height, ref depth, ref hit);
            return depth;
        }

        private static void Deepest(List<Obstacle> obstacles, in Box car, float height, ref float depth, ref Entity hit)
        {
            foreach (var obstacle in obstacles)
            {
                // Above or below, such as on a bridge or in a tunnel.
                if (height + 1.5f < obstacle.Bottom || height > obstacle.Top)
                    continue;
                float inside = Box.Depth(car, obstacle.Box);
                if (inside > depth)
                {
                    depth = inside;
                    hit = obstacle.Entity;
                }
            }
        }

        private static void Gather(EntityManager em, EntityQuery query, Entity own, float3 at, List<Obstacle> into)
        {
            into.Clear();
            using var entities = query.ToEntityArray(Allocator.TempJob);
            using var transforms = query.ToComponentDataArray<Transform>(Allocator.TempJob);
            for (int i = 0; i < entities.Length; i++)
            {
                var entity = entities[i];
                if (math.distancesq(transforms[i].m_Position.xz, at.xz) > Reach * Reach || entity == own
                    || !em.HasComponent<PrefabRef>(entity))
                    continue;

                var prefab = em.GetComponentData<PrefabRef>(entity).m_Prefab;
                if (!em.HasComponent<ObjectGeometryData>(prefab))
                    continue;

                var position = transforms[i].m_Position;
                var rotation = transforms[i].m_Rotation;
                // Moving cars are drawn a little behind where the simulation has them: use what is seen.
                if (em.HasComponent<InterpolatedTransform>(entity))
                {
                    var seen = em.GetComponentData<InterpolatedTransform>(entity);
                    if (math.distancesq(seen.m_Position, position) < 400f)
                    {
                        position = seen.m_Position;
                        rotation = seen.m_Rotation;
                    }
                }

                var bounds = em.GetComponentData<ObjectGeometryData>(prefab).m_Bounds;
                float3 middle = (bounds.min + bounds.max) / 2f;
                float3 half = (bounds.max - bounds.min) / 2f;
                float3 centre = position + math.mul(rotation, new float3(middle.x, 0f, middle.z));
                float3 forward = math.mul(rotation, new float3(0f, 0f, 1f));
                into.Add(new Obstacle
                {
                    Box = new Box(centre.x, centre.z, math.atan2(forward.x, forward.z),
                        math.max(0.1f, half.x - Forgiveness), math.max(0.1f, half.z - Forgiveness)),
                    Bottom = position.y + bounds.min.y,
                    Top = position.y + bounds.max.y,
                    Entity = entity,
                });
            }
        }
    }
}
