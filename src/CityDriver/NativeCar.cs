// Method for taking a car away from the traffic AI and handing it back adapted from
// Drive the City II (https://github.com/michelbr84/DriveTheCityII), MIT License. See NOTICE.md.
using System.Collections.Generic;
using Game.Common;
using Game.Objects;
using Game.Pathfind;
using Game.Vehicles;
using Unity.Entities;
using Unity.Mathematics;
using Temp = Game.Tools.Temp;
using Transform = Game.Objects.Transform;

namespace CityDriver
{
    /// <summary>All changes to the game's own car entities.</summary>
    internal static class NativeCar
    {
        /// <summary>
        /// Excludes the car from the traffic AI: the game leaves cars with a TripSource alone. The car is also
        /// removed from its lanes so that traffic does not queue behind the place where it was.
        /// </summary>
        public static void Take(EntityManager em, Entity car)
        {
            if (em.HasComponent<ParkedCar>(car))
                Unpark(em, car);

            RemoveFromLanes(em, car);
            Exclude(em, car);
        }

        /// <summary>Returns the car to the traffic AI, which finds a lane and a route from where the car now is.</summary>
        public static void HandBack(EntityManager em, Entity car, float speed)
        {
            if (em.HasComponent<CarCurrentLane>(car))
            {
                var lane = em.GetComponentData<CarCurrentLane>(car);
                // Put the old lane entry back so that the game can move it to the new lane itself.
                if (lane.m_Lane != Entity.Null && em.Exists(lane.m_Lane) && em.HasBuffer<Game.Net.LaneObject>(lane.m_Lane))
                    Game.Net.NetUtils.AddLaneObject(em.GetBuffer<Game.Net.LaneObject>(lane.m_Lane), car, lane.m_CurvePosition.xx);
                lane.m_LaneFlags |= Game.Vehicles.CarLaneFlags.Obsolete;
                em.SetComponentData(car, lane);
            }

            var transform = em.GetComponentData<Transform>(car);
            float3 forward = math.mul(transform.m_Rotation, new float3(0f, 0f, 1f));
            float3 velocity = forward * math.max(0f, speed);

            if (em.HasComponent<CarNavigation>(car))
                em.SetComponentData(car, new CarNavigation
                {
                    m_TargetPosition = transform.m_Position + forward * 4f,
                    m_MaxSpeed = math.max(0f, speed),
                });
            if (em.HasComponent<Moving>(car))
                em.SetComponentData(car, new Moving { m_Velocity = velocity });
            if (em.HasComponent<Blocker>(car))
                em.SetComponentData(car, default(Blocker));
            if (em.HasComponent<PathOwner>(car))
            {
                var path = em.GetComponentData<PathOwner>(car);
                path.m_State |= PathFlags.Obsolete;
                path.m_State &= ~PathFlags.Stuck;
                em.SetComponentData(car, path);
            }
            if (em.HasComponent<TripSource>(car))
                em.RemoveComponent<TripSource>(car);
            if (em.HasComponent<Moving>(car))
                Add<Game.Rendering.Swaying>(em, car);
        }

        public static void Exclude(EntityManager em, Entity car)
        {
            var excluded = new TripSource(Entity.Null) { m_Timer = int.MaxValue };
            if (em.HasComponent<TripSource>(car))
                em.SetComponentData(car, excluded);
            else
                em.AddComponentData(car, excluded);
            // The game's suspension effect is worked out for cars it moves itself; on a car moved by hand it
            // makes the body hop. HandBack puts it back.
            if (em.HasComponent<Game.Rendering.Swaying>(car))
                em.RemoveComponent<Game.Rendering.Swaying>(car);
        }

        /// <summary>Writes the pose to every place the renderer reads it from.</summary>
        public static void WritePose(EntityManager em, Entity car, float3 position, quaternion rotation, float3 velocity)
        {
            em.SetComponentData(car, new Transform { m_Position = position, m_Rotation = rotation });
            if (em.HasComponent<Moving>(car))
                em.SetComponentData(car, new Moving { m_Velocity = velocity });
            if (!em.HasBuffer<TransformFrame>(car))
                return;

            var frames = em.GetBuffer<TransformFrame>(car);
            for (int i = 0; i < frames.Length; i++)
            {
                var frame = frames[i];
                frame.m_Position = position;
                frame.m_Rotation = rotation;
                frame.m_Velocity = float3.zero;
                frames[i] = frame;
            }
        }

        /// <summary>Lights the car's own indicators: -1 left, 1 right, 0 off.</summary>
        public static void Signal(EntityManager em, Entity car, int signal)
        {
            if (!em.HasBuffer<TransformFrame>(car))
                return;

            var frames = em.GetBuffer<TransformFrame>(car);
            for (int i = 0; i < frames.Length; i++)
            {
                var frame = frames[i];
                frame.m_Flags &= ~(TransformFlags.TurningLeft | TransformFlags.TurningRight);
                if (signal != 0)
                    frame.m_Flags |= signal < 0 ? TransformFlags.TurningLeft : TransformFlags.TurningRight;
                frames[i] = frame;
            }
        }

        /// <summary>Turns a parked car into a moving one, as the game does when a resident drives off.</summary>
        private static void Unpark(EntityManager em, Entity car)
        {
            var parked = em.GetComponentData<ParkedCar>(car);
            var transform = em.GetComponentData<Transform>(car);
            var flags = Game.Vehicles.CarLaneFlags.EndReached | Game.Vehicles.CarLaneFlags.ParkingSpace
                        | Game.Vehicles.CarLaneFlags.FixedLane;
            if (parked.m_Lane != Entity.Null && em.HasComponent<Game.Net.ConnectionLane>(parked.m_Lane))
            {
                var connection = em.GetComponentData<Game.Net.ConnectionLane>(parked.m_Lane);
                flags |= (connection.m_Flags & Game.Net.ConnectionLaneFlags.Area) != 0
                    ? Game.Vehicles.CarLaneFlags.Area
                    : Game.Vehicles.CarLaneFlags.Connection;
            }

            em.RemoveComponent<ParkedCar>(car);
            if (em.HasComponent<Stopped>(car))
                em.RemoveComponent<Stopped>(car);
            Add<Moving>(em, car);
            Add<TransformFrame>(em, car);
            Add<Game.Rendering.InterpolatedTransform>(em, car);
            Add<CarNavigation>(em, car);
            Add<CarNavigationLane>(em, car);
            Add<CarCurrentLane>(em, car);
            Add<PathOwner>(em, car);
            Add<Target>(em, car);
            Add<Blocker>(em, car);
            Add<PathElement>(em, car);
            Add<Game.Rendering.Swaying>(em, car);
            Add<Updated>(em, car);

            em.SetComponentData(car, new CarCurrentLane(parked, flags));
            em.SetComponentData(car, new Game.Rendering.InterpolatedTransform(transform));
            em.SetComponentData(car, new CarNavigation
            {
                m_TargetPosition = transform.m_Position,
                m_TargetRotation = transform.m_Rotation,
            });
            var frames = em.GetBuffer<TransformFrame>(car);
            frames.ResizeUninitialized(4);
            for (int i = 0; i < 4; i++)
                frames[i] = new TransformFrame { m_Position = transform.m_Position, m_Rotation = transform.m_Rotation };

            if (parked.m_Lane != Entity.Null && em.Exists(parked.m_Lane)
                && (em.HasComponent<Game.Net.ParkingLane>(parked.m_Lane) || em.HasComponent<Game.Net.GarageLane>(parked.m_Lane)))
                Add<PathfindUpdated>(em, parked.m_Lane);
        }

        private static void RemoveFromLanes(EntityManager em, Entity car)
        {
            if (!em.HasComponent<CarCurrentLane>(car))
                return;

            var current = em.GetComponentData<CarCurrentLane>(car);
            var lanes = new List<Entity> { current.m_Lane, current.m_ChangeLane };
            if (em.HasBuffer<BlockedLane>(car))
            {
                foreach (var blocked in em.GetBuffer<BlockedLane>(car, true))
                    lanes.Add(blocked.m_Lane);
                em.GetBuffer<BlockedLane>(car).Clear();
            }

            foreach (var lane in lanes)
            {
                if (lane != Entity.Null && em.Exists(lane) && em.HasBuffer<Game.Net.LaneObject>(lane))
                    Game.Net.NetUtils.RemoveLaneObject(em.GetBuffer<Game.Net.LaneObject>(lane), car);
            }

            current.m_ChangeLane = Entity.Null;
            em.SetComponentData(car, current);
        }

        private static void Add<T>(EntityManager em, Entity entity)
        {
            var type = ComponentType.ReadWrite<T>();
            if (!em.HasComponent(entity, type))
                em.AddComponent(entity, type);
        }
    }
}
