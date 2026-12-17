using System;
using System.Linq;
using Colossal.Serialization.Entities;
using CityDriver.Core;
using Colossal.Mathematics;
using Game;
using Game.Common;
using Game.Objects;
using Game.Prefabs;
using Game.Rendering;
using Game.SceneFlow;
using Game.Serialization;
using Game.Simulation;
using Game.Tools;
using Game.Vehicles;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine.InputSystem;
using Transform = Game.Objects.Transform;

namespace CityDriver
{
    /// <summary>Takes over a car, drives it, and hands it back.</summary>
    public partial class DriveSystem : GameSystemBase, IPreSerialize
    {
        private const float NearestCarRange = 80f;

        private readonly VehicleMotor m_Motor = new VehicleMotor();
        private readonly Fall m_Fall = new Fall();
        private readonly Navigator m_Navigator = new Navigator();
        private RoadSurface m_Surface;
        private EntityQuery m_Roads;
        private SimulationSystem m_Simulation;
        private float m_PrefabMaxSpeed;
        private float m_Pitch;
        private ToolSystem m_Tools;
        private CameraUpdateSystem m_Camera;
        private PrefabSystem m_Prefabs;
        private EntityQuery m_Cars;
        private Hud m_Hud;

        private Entity m_Car;
        private Entity m_Released;
        private VehicleSpec m_Spec;
        private float3 m_Position;
        private quaternion m_Rotation;
        private float m_Yaw;
        private float m_RideHeight;
        private float m_NextReport;
        private float m_NextBumpReport;
        private float m_NextMapRoads;
        private float m_MaxDrift;
        private float3 m_ReleasePosition;
        private float m_ReleasedAt;
        private int m_ReleaseReports;
        private bool m_ReclaimAfterSave;

        public bool Driving => m_Car != Entity.Null;
        public float3 CarPosition => m_Position;
        public float CarYaw => m_Yaw;
        public float CarSpeed => m_Motor.Speed;
        public float CarPitch => m_Pitch;
        internal Navigator Navigator => m_Navigator;
        public float3 CarSize { get; private set; }

        protected override void OnCreate()
        {
            base.OnCreate();
            m_Surface = new RoadSurface(World);
            m_Simulation = World.GetOrCreateSystemManaged<SimulationSystem>();
            m_Tools = World.GetOrCreateSystemManaged<ToolSystem>();
            m_Camera = World.GetOrCreateSystemManaged<CameraUpdateSystem>();
            m_Prefabs = World.GetOrCreateSystemManaged<PrefabSystem>();
            m_Cars = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Car>(), ComponentType.ReadOnly<Transform>() },
                None = new[]
                {
                    ComponentType.ReadOnly<Deleted>(), ComponentType.ReadOnly<Game.Tools.Temp>(),
                    ComponentType.ReadOnly<CarTrailer>(),
                },
            });
            m_Roads = GetEntityQuery(new EntityQueryDesc
            {
                All = new[]
                {
                    ComponentType.ReadOnly<Game.Net.Road>(), ComponentType.ReadOnly<Game.Net.Edge>(),
                    ComponentType.ReadOnly<Game.Net.Curve>(),
                },
                None = new[] { ComponentType.ReadOnly<Deleted>(), ComponentType.ReadOnly<Game.Tools.Temp>() },
            });
        }

        protected override void OnUpdate()
        {
            try
            {
                var keyboard = Keyboard.current;
                if (keyboard == null || GameManager.instance.gameMode != GameMode.Game)
                    return;

                if (keyboard.nKey.wasPressedThisFrame && !keyboard.ctrlKey.isPressed)
                    Navigate();

                // A key combination, to stay clear of other mods' shortcuts.
                if (keyboard.ctrlKey.isPressed && keyboard.shiftKey.isPressed && keyboard.dKey.wasPressedThisFrame)
                {
                    if (Driving)
                        Release("key");
                    else
                        TakeOver();
                }
                else if (Driving)
                {
                    Drive(keyboard);
                }

                ReportReleased();
            }
            catch (Exception ex)
            {
                Mod.Log.Error(ex, "Driving failed; handing the car back");
                Release("error");
            }
        }

        protected override void OnGamePreload(Purpose purpose, GameMode mode)
        {
            base.OnGamePreload(purpose, mode);
            // The city is being replaced, so the entities are gone: only forget them.
            m_Car = Entity.Null;
            m_Released = Entity.Null;
            m_Navigator.Clear();
            m_Hud?.Hide();
        }

        protected override void OnDestroy()
        {
            if (m_Hud != null)
                UnityEngine.Object.Destroy(m_Hud.gameObject);
            base.OnDestroy();
        }

        /// <summary>A save must never contain a car that the traffic AI ignores.</summary>
        public void PreSerialize(Context context)
        {
            m_ReclaimAfterSave = Driving && EntityManager.Exists(m_Car);
            if (m_ReclaimAfterSave)
                NativeCar.HandBack(EntityManager, m_Car, 0f);
        }

        public void AfterSave()
        {
            if (!m_ReclaimAfterSave)
                return;
            m_ReclaimAfterSave = false;
            NativeCar.Exclude(EntityManager, m_Car);
            Mod.Log.Info("Saved: the driven car was stored as normal traffic and taken back");
        }

        private void TakeOver()
        {
            var car = m_Tools.selected;
            string how = "selected";
            if (!CanDrive(car, out string reason))
            {
                if (car != Entity.Null && EntityManager.Exists(car))
                    Mod.Log.Info($"Selected entity {car} not used: {reason}");
                car = NearestCar();
                how = "nearest";
            }
            if (car == Entity.Null)
            {
                Show("No car nearby. Click a car, then press Ctrl+Shift+D.", 4f);
                Mod.Log.Info("Take over: no drivable car found");
                return;
            }

            var prefab = EntityManager.GetComponentData<PrefabRef>(car).m_Prefab;
            var data = EntityManager.GetComponentData<CarData>(prefab);
            var geometry = EntityManager.GetComponentData<ObjectGeometryData>(prefab);
            m_Spec = new VehicleSpec
            {
                MaxSpeed = math.max(10f, data.m_MaxSpeed),
                Acceleration = math.clamp(data.m_Acceleration, 2f, 5f),
                Braking = math.max(4f, data.m_Braking),
                Length = geometry.m_Size.z,
            };
            CarSize = geometry.m_Size;

            m_PrefabMaxSpeed = m_Spec.MaxSpeed;
            bool parked = EntityManager.HasComponent<ParkedCar>(car);
            using (var types = EntityManager.GetComponentTypes(car, Allocator.Temp))
                Mod.Log.Info($"Take over {how} car {car} \"{m_Prefabs.GetPrefabName(prefab)}\" parked={parked} "
                             + $"max={m_Spec.MaxSpeed:F1} accel={m_Spec.Acceleration:F1} brake={m_Spec.Braking:F1} "
                             + $"length={m_Spec.Length:F1} components: "
                             + string.Join(", ", types.ToArray().Select(t => t.GetManagedType()?.Name)));

            float speed = EntityManager.HasComponent<Moving>(car)
                ? math.length(EntityManager.GetComponentData<Moving>(car).m_Velocity)
                : 0f;
            var transform = EntityManager.GetComponentData<Transform>(car);
            NativeCar.Take(EntityManager, car);

            m_Car = car;
            m_Released = Entity.Null;
            m_Position = transform.m_Position;
            m_Rotation = transform.m_Rotation;
            float3 forward = math.mul(m_Rotation, new float3(0f, 0f, 1f));
            m_Yaw = math.atan2(forward.x, forward.z);
            float ground = m_Surface.Height(EntityManager, m_Position, out _);
            m_RideHeight = math.clamp(m_Position.y - ground, -0.5f, 0.5f);
            m_Motor.Reset(math.min(speed, TopSpeed()));
            m_Fall.Reset();
            m_Pitch = 0f;
            m_MaxDrift = 0f;
            m_NextReport = 0f;
        }

        private void Drive(Keyboard keyboard)
        {
            if (!EntityManager.Exists(m_Car) || EntityManager.HasComponent<Deleted>(m_Car))
            {
                Mod.Log.Info("The driven car was removed by the game");
                m_Car = Entity.Null;
                m_Hud?.Hide();
                return;
            }

            // If another system moved the car since the last frame, this shows it.
            var actual = EntityManager.GetComponentData<Transform>(m_Car).m_Position;
            m_MaxDrift = math.max(m_MaxDrift, math.distance(actual, m_Position));

            float dt = math.min(UnityEngine.Time.deltaTime, 0.05f);
            float throttle = Axis(keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed,
                keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed);
            float steer = Axis(keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed,
                keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed);
            if (keyboard.leftBracketKey.wasPressedThisFrame)
                ChangeSteering(-Settings.SteeringStep);
            if (keyboard.rightBracketKey.wasPressedThisFrame)
                ChangeSteering(Settings.SteeringStep);

            if (keyboard.cKey.wasPressedThisFrame)
                NextView();
            if (keyboard.rKey.wasPressedThisFrame)
                Recover();

            // Wheels in the air can neither push nor steer.
            if (m_Fall.Airborne)
                throttle = steer = 0f;

            m_Spec.MaxSpeed = TopSpeed();
            m_Motor.Sensitivity = Mod.Settings.SteeringSensitivity / 100f;
            m_Yaw += m_Motor.Step(m_Spec, throttle, steer, dt);
            var forward = new float3(math.sin(m_Yaw), 0f, math.cos(m_Yaw));
            var next = m_Position + forward * (m_Motor.Speed * dt);

            float ground = m_Surface.Height(EntityManager, next, out bool onRoad) + m_RideHeight;
            if (ground - next.y > 1.5f)
            {
                // Too high to climb: a cliff or a tunnel wall.
                m_Motor.Reset(0f);
                next = m_Position;
                ground = m_Position.y;
            }

            float reach = 0.3f + math.abs(m_Motor.Speed) * dt * 0.6f;
            next.y = m_Fall.Step(next.y, ground, reach, dt, out float impact);
            if (impact > 8f)
            {
                m_Motor.Reset(m_Motor.Speed * 0.5f);
                Mod.Log.Info($"Landed at {impact:F1} m/s");
            }

            if (!m_Fall.Airborne)
            {
                float target = next.y;
                next.y = math.lerp(m_Position.y, target, 1f - math.exp(-25f * dt));
                // More than a steep slope would explain.
                if (math.abs(target - m_Position.y) > 0.15f + 0.25f * math.abs(m_Motor.Speed) * dt && UnityEngine.Time.realtimeSinceStartup >= m_NextBumpReport)
                {
                    m_NextBumpReport = UnityEngine.Time.realtimeSinceStartup + 0.5f;
                    Mod.Log.Info($"Bump: {target - m_Position.y:F2} m at {next} speed={m_Motor.Speed:F1} onRoad={onRoad}");
                }

                float half = math.max(1f, m_Spec.Length * 0.35f);
                float front = m_Surface.Height(EntityManager, next + forward * half, out _);
                float back = m_Surface.Height(EntityManager, next - forward * half, out _);
                // A probe far off the ground under the car has found something else, such as the land below a bridge.
                if (math.abs(front - ground + m_RideHeight) > half * 0.4f)
                    front = ground - m_RideHeight;
                if (math.abs(back - ground + m_RideHeight) > half * 0.4f)
                    back = ground - m_RideHeight;
                float pitch = math.clamp(math.atan2(front - back, 2f * half), -0.4f, 0.4f);
                m_Pitch = math.lerp(m_Pitch, pitch, 1f - math.exp(-8f * dt));
            }
            var rotation = quaternion.Euler(-m_Pitch, m_Yaw, 0f);
            var velocity = new float3(math.sin(m_Yaw), 0f, math.cos(m_Yaw)) * m_Motor.Speed;

            m_Position = next;
            m_Rotation = rotation;
            NativeCar.Exclude(EntityManager, m_Car);
            NativeCar.WritePose(EntityManager, m_Car, m_Position, m_Rotation, velocity);

            m_Navigator.Update(EntityManager, m_Roads, m_Position, UnityEngine.Time.realtimeSinceStartup);
            var hud = Panel();
            hud.Driving = true;
            hud.SpeedKmh = math.abs(m_Motor.Speed) * 3.6f;
            hud.Gear = m_Motor.Speed < -0.1f ? "R" : m_Motor.Speed > 0.1f || throttle != 0f ? "D" : "P";
            hud.Navigation = m_Navigator.Status;
            hud.CarPosition = m_Position;
            hud.CarYaw = m_Yaw;
            hud.Route = m_Navigator.Active ? m_Navigator.Points : null;
            hud.Destination = m_Navigator.Active ? m_Navigator.Destination : (float3?)null;
            hud.MapMetres = 180f + math.abs(m_Motor.Speed) * 4f;
            if (UnityEngine.Time.realtimeSinceStartup >= m_NextMapRoads)
            {
                m_NextMapRoads = UnityEngine.Time.realtimeSinceStartup + 1f;
                CollectMapRoads(hud.Map.Roads);
            }

            if (UnityEngine.Time.realtimeSinceStartup >= m_NextReport)
            {
                m_NextReport = UnityEngine.Time.realtimeSinceStartup + 2f;
                Mod.Log.Info($"Driving: pos={m_Position} speed={m_Motor.Speed:F1} onRoad={onRoad} "
                             + $"airborne={m_Fall.Airborne} drift={m_MaxDrift:F3} "
                             + $"steering={Mod.Settings.SteeringSensitivity} top={Mod.Settings.TopSpeedKmh}");
                m_MaxDrift = 0f;
            }
        }

        /// <summary>Road centre lines around the car, for the map.</summary>
        private void CollectMapRoads(System.Collections.Generic.List<float4> lines)
        {
            const float Reach = 650f;
            const int Pieces = 6;
            lines.Clear();
            using var roads = m_Roads.ToEntityArray(Allocator.Temp);
            foreach (var road in roads)
            {
                var curve = EntityManager.GetComponentData<Game.Net.Curve>(road);
                if (math.distance(curve.m_Bezier.a.xz, m_Position.xz) > Reach + curve.m_Length)
                    continue;

                var from = curve.m_Bezier.a.xz;
                for (int i = 1; i <= Pieces; i++)
                {
                    var to = MathUtils.Position(curve.m_Bezier, i / (float)Pieces).xz;
                    lines.Add(new float4(from, to));
                    from = to;
                }
            }
        }

        private float TopSpeed() => math.min(m_PrefabMaxSpeed, Mod.Settings.TopSpeedKmh / 3.6f);

        private void NextView()
        {
            var settings = Mod.Settings;
            settings.CameraView = (settings.CameraView + 1) % 4;
            settings.ApplyAndSave();
        }

        /// <summary>Puts the car on the nearest road, upright and stopped.</summary>
        private void Recover()
        {
            if (!Driving)
                return;

            float best = float.MaxValue;
            var curve = default(Bezier4x3);
            float at = 0f;
            using (var roads = m_Roads.ToEntityArray(Allocator.Temp))
            {
                foreach (var road in roads)
                {
                    var candidate = EntityManager.GetComponentData<Game.Net.Curve>(road).m_Bezier;
                    float distance = MathUtils.Distance(candidate.xz, m_Position.xz, out float t);
                    if (distance < best)
                    {
                        best = distance;
                        curve = candidate;
                        at = t;
                    }
                }
            }
            if (best == float.MaxValue)
            {
                Show("There is no road to return to.", 3f);
                return;
            }

            var spot = MathUtils.Position(curve, at);
            var along = MathUtils.Tangent(curve, at);
            var forward = new float2(math.sin(m_Yaw), math.cos(m_Yaw));
            if (math.dot(along.xz, forward) < 0f)
                along = -along;

            m_Position = new float3(spot.x, spot.y + m_RideHeight, spot.z);
            m_Yaw = math.atan2(along.x, along.z);
            m_Pitch = 0f;
            m_Motor.Reset(0f);
            m_Fall.Reset();
            m_Rotation = quaternion.Euler(0f, m_Yaw, 0f);
            NativeCar.WritePose(EntityManager, m_Car, m_Position, m_Rotation, float3.zero);
            Mod.Log.Info($"Recovered to road, {best:F0} m away");
        }

        private void ChangeSteering(int change)
        {
            var settings = Mod.Settings;
            settings.SteeringSensitivity = math.clamp(settings.SteeringSensitivity + change,
                Settings.MinSteering, Settings.MaxSteering);
            settings.ApplyAndSave();
        }

        /// <summary>Sets the destination to the spot on the ground under the mouse pointer.</summary>
        private void Navigate()
        {
            var mouse = Mouse.current;
            var view = m_Camera.activeCamera;
            if (mouse == null || view == null || !TryPick(view.ScreenPointToRay(mouse.position.ReadValue()), out var spot))
            {
                Mod.Log.Info("Navigation: no ground under the mouse pointer");
                Show("Point the mouse at the ground, then press N.", 4f);
                return;
            }

            m_Navigator.SetDestination(spot);
            Mod.Log.Info($"Navigation: destination {spot}, driving={Driving}");
            Show(Driving ? "Destination set" : "Destination set. Take a car with Ctrl+Shift+D.", 4f);
        }

        /// <summary>Follows the ray from the camera until it goes below the terrain.</summary>
        private bool TryPick(UnityEngine.Ray ray, out float3 spot)
        {
            const float Step = 4f, Range = 12000f;
            for (float at = 0f; at < Range; at += Step)
            {
                float3 point = ray.GetPoint(at);
                float ground = m_Surface.TerrainHeight(point);
                if (point.y <= ground)
                {
                    spot = new float3(point.x, ground, point.z);
                    return true;
                }
            }
            spot = default;
            return false;
        }

        private void StopNavigation() => m_Navigator.Clear();

        private void Release(string why)
        {
            if (!Driving)
                return;
            var car = m_Car;
            m_Car = Entity.Null;
            m_Hud?.Hide();
            if (!EntityManager.Exists(car) || EntityManager.HasComponent<Deleted>(car))
                return;

            NativeCar.HandBack(EntityManager, car, math.max(0f, m_Motor.Speed));
            Mod.Log.Info($"Released car {car} ({why}) at {m_Position} speed={m_Motor.Speed:F1}");
            m_Released = car;
            m_ReleasePosition = m_Position;
            m_ReleasedAt = UnityEngine.Time.realtimeSinceStartup;
            m_ReleaseReports = 0;
        }

        /// <summary>Logs what the traffic AI did with the car 3, 10 and 30 seconds after release.</summary>
        private void ReportReleased()
        {
            var delays = new[] { 3f, 10f, 30f };
            if (m_Released == Entity.Null || m_ReleaseReports >= delays.Length
                || UnityEngine.Time.realtimeSinceStartup - m_ReleasedAt < delays[m_ReleaseReports])
                return;

            float delay = delays[m_ReleaseReports++];
            if (!EntityManager.Exists(m_Released) || EntityManager.HasComponent<Deleted>(m_Released))
            {
                Mod.Log.Info($"{delay:F0}s after release: car removed by the game");
                m_Released = Entity.Null;
                return;
            }
            var position = EntityManager.GetComponentData<Transform>(m_Released).m_Position;
            Mod.Log.Info($"{delay:F0}s after release: moved {math.distance(position, m_ReleasePosition):F1} m, "
                         + $"parked={EntityManager.HasComponent<ParkedCar>(m_Released)} "
                         + $"moving={EntityManager.HasComponent<Moving>(m_Released)} "
                         + $"gameSpeed={m_Simulation.selectedSpeed}"
                         + (EntityManager.HasComponent<Game.Pathfind.PathOwner>(m_Released)
                             ? $" path={EntityManager.GetComponentData<Game.Pathfind.PathOwner>(m_Released).m_State}"
                             : "")
                         + (EntityManager.HasComponent<Game.Common.Target>(m_Released)
                             ? $" target={EntityManager.GetComponentData<Game.Common.Target>(m_Released).m_Target}"
                             : ""));
        }

        /// <summary>Cars with trailers and bicycles are not handled yet.</summary>
        private bool CanDrive(Entity car, out string reason)
        {
            reason = null;
            if (car == Entity.Null || !EntityManager.Exists(car) || !EntityManager.HasComponent<Car>(car)
                || !EntityManager.HasComponent<Transform>(car) || !EntityManager.HasComponent<PrefabRef>(car))
                reason = "not a car";
            else if (EntityManager.HasComponent<Deleted>(car) || EntityManager.HasComponent<Destroyed>(car))
                reason = "destroyed";
            else if (EntityManager.HasComponent<CarTrailer>(car)
                     || (EntityManager.HasBuffer<LayoutElement>(car) && EntityManager.GetBuffer<LayoutElement>(car, true).Length > 1))
                reason = "has a trailer";
            else if (!EntityManager.HasComponent<ParkedCar>(car) && !EntityManager.HasComponent<CarCurrentLane>(car))
                reason = "not on a lane";
            else
            {
                var prefab = EntityManager.GetComponentData<PrefabRef>(car).m_Prefab;
                if (!EntityManager.HasComponent<CarData>(prefab) || !EntityManager.HasComponent<ObjectGeometryData>(prefab))
                    reason = "no vehicle data";
                else if (EntityManager.HasComponent<BicycleData>(prefab))
                    reason = "bicycle";
            }
            return reason == null;
        }

        private Entity NearestCar()
        {
            var controller = m_Camera.activeCameraController;
            if (controller == null)
                return Entity.Null;

            float3 origin = controller.pivot;
            var best = Entity.Null;
            float bestDistance = NearestCarRange;
            using var cars = m_Cars.ToEntityArray(Allocator.Temp);
            foreach (var car in cars)
            {
                float distance = math.distance(EntityManager.GetComponentData<Transform>(car).m_Position.xz, origin.xz);
                if (distance < bestDistance && CanDrive(car, out _))
                {
                    best = car;
                    bestDistance = distance;
                }
            }
            return best;
        }

        private void Show(string text, float seconds) => Panel().Show(text, seconds);

        private Hud Panel()
        {
            if (m_Hud == null)
            {
                m_Hud = new UnityEngine.GameObject("CityDriver.Hud").AddComponent<Hud>();
                m_Hud.StopClicked = StopNavigation;
                m_Hud.ViewClicked = NextView;
                m_Hud.RecoverClicked = Recover;
            }
            return m_Hud;
        }

        private static float Axis(bool positive, bool negative) => (positive ? 1f : 0f) - (negative ? 1f : 0f);
    }

    /// <summary>Runs after the game has written a save.</summary>
    public partial class AfterSaveSystem : GameSystemBase
    {
        protected override void OnUpdate() => World.GetExistingSystemManaged<DriveSystem>()?.AfterSave();
    }
}
