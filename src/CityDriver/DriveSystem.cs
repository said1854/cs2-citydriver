using System;
using System.Linq;
using Colossal.Serialization.Entities;
using CityDriver.Core;
using Colossal.Mathematics;
using Game;
using Game.Common;
using Game.Input;
using Game.Objects;
using Game.Prefabs;
using Game.Rendering;
using Game.SceneFlow;
using Game.Serialization;
using Game.Simulation;
using Game.Tools;
using Game.UI;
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
        private readonly VehicleMotor m_Motor = new VehicleMotor();
        private readonly Fall m_Fall = new Fall();
        private readonly Navigator m_Navigator = new Navigator();
        private RoadSurface m_Surface;
        private EntityQuery m_Roads;
        private SimulationSystem m_Simulation;
        private float m_PrefabMaxSpeed;
        private float m_Pitch;
        private CameraUpdateSystem m_Camera;
        private PrefabSystem m_Prefabs;
        private EntityQuery m_Cars;
        private Hud m_Hud;
        private NameSystem m_Names;
        private ClimateSystem m_Climate;
        private TimeSystem m_Time;
        private float m_NextInfo;
        private string m_LastStreet;
        private int m_Signal;
        private bool m_SignalTurned;
        private readonly Obstacles m_Obstacles = new Obstacles();
        private EntityQuery m_Vehicles;
        private EntityQuery m_Buildings;
        private float m_NextCrashReport;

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
        private float m_MaxRenderOffset;
        private float m_LastRise;
        private float m_MaxJitter;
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
        /// <summary>True while the player is choosing a destination.</summary>
        public bool Picking { get; private set; }
        /// <summary>The ground under the mouse pointer while picking.</summary>
        public float3? PickSpot { get; private set; }
        /// <summary>The car under the mouse pointer while choosing one to drive.</summary>
        public float3? HoverSpot { get; private set; }
        private bool m_Choosing;
        public float3 CarSize { get; private set; }

        protected override void OnCreate()
        {
            base.OnCreate();
            m_Surface = new RoadSurface(World);
            m_Names = World.GetOrCreateSystemManaged<NameSystem>();
            m_Navigator.StreetName = StreetName;
            m_Climate = World.GetOrCreateSystemManaged<ClimateSystem>();
            m_Time = World.GetOrCreateSystemManaged<TimeSystem>();
            m_Simulation = World.GetOrCreateSystemManaged<SimulationSystem>();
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
            // For solid mode: trailers count here, though they cannot be driven.
            m_Vehicles = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Car>(), ComponentType.ReadOnly<Transform>() },
                None = new[] { ComponentType.ReadOnly<Deleted>(), ComponentType.ReadOnly<Game.Tools.Temp>() },
            });
            m_Buildings = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Game.Buildings.Building>(), ComponentType.ReadOnly<Transform>() },
                None = new[] { ComponentType.ReadOnly<Deleted>(), ComponentType.ReadOnly<Game.Tools.Temp>() },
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
                {
                    if (m_Hud != null)
                        m_Hud.InCity = false;
                    return;
                }
                Panel().InCity = true;
                if (keyboard.hKey.wasPressedThisFrame && !keyboard.ctrlKey.isPressed)
                    Panel().ToggleHelp();
                if (keyboard.pKey.wasPressedThisFrame && !keyboard.ctrlKey.isPressed && Driving)
                    Panel().TogglePanel();

                if (!m_Choosing)
                    Pick(keyboard);

                // A key combination, to stay clear of other mods' shortcuts.
                if (keyboard.ctrlKey.isPressed && keyboard.shiftKey.isPressed && keyboard.dKey.wasPressedThisFrame)
                {
                    if (Driving)
                        Release("key");
                    else
                        ToggleChoosing();
                }
                else if (m_Choosing)
                {
                    ChooseCar(keyboard);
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
                EndChoosing();
            }
        }

        protected override void OnGamePreload(Purpose purpose, GameMode mode)
        {
            base.OnGamePreload(purpose, mode);
            // The city is being replaced, so the entities are gone: only forget them.
            m_Car = Entity.Null;
            m_Released = Entity.Null;
            StopNavigation();
            EndChoosing();
            if (m_Hud != null)
                m_Hud.InCity = false;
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

        /// <summary>Starts or gives up choosing a car: the next click on one takes it over.</summary>
        private void ToggleChoosing()
        {
            if (Driving)
                return;
            bool choose = !m_Choosing;
            EndPick();
            EndChoosing();
            m_Choosing = choose;
            if (choose)
                Mod.Log.Info("Choosing a car");
        }

        private void EndChoosing()
        {
            m_Choosing = false;
            HoverSpot = null;
            if (m_Hud != null)
                m_Hud.Hover = null;
        }

        private void ChooseCar(Keyboard keyboard)
        {
            if (keyboard.backspaceKey.wasPressedThisFrame || keyboard.escapeKey.wasPressedThisFrame)
            {
                EndChoosing();
                return;
            }

            var mouse = Mouse.current;
            var view = m_Camera.activeCamera;
            if (mouse == null || view == null)
                return;

            var pointer = mouse.position.ReadValue();
            bool overUi = InputManager.instance.mouseOverUI || Panel().Covers(pointer);
            var car = overUi ? Entity.Null : CarAt(view, pointer);
            Show("Click the car you want to drive. Space pauses traffic. Backspace cancels.", 0.5f);

            string label = null, reason = null;
            HoverSpot = null;
            if (car != Entity.Null)
            {
                HoverSpot = EntityManager.GetComponentData<Transform>(car).m_Position;
                var prefab = EntityManager.GetComponentData<PrefabRef>(car).m_Prefab;
                label = CanDrive(car, out reason)
                    ? $"Click to drive: {m_Prefabs.GetPrefabName(prefab)}"
                    : $"Cannot be driven yet: {reason}";
            }
            var hud = Panel();
            hud.Hover = label;
            hud.HoverPosition = HoverSpot ?? float3.zero;

            if (car != Entity.Null && reason == null && mouse.leftButton.wasPressedThisFrame)
            {
                EndChoosing();
                TakeOver(car);
            }
        }

        /// <summary>The car drawn nearest to this point of the screen, if one is close to it.</summary>
        private Entity CarAt(UnityEngine.Camera view, UnityEngine.Vector2 pointer)
        {
            const float Reach = 60f;
            var best = Entity.Null;
            float bestDistance = Reach * math.max(0.75f, UnityEngine.Screen.height / 1080f);
            using var cars = m_Cars.ToEntityArray(Allocator.Temp);
            foreach (var car in cars)
            {
                if (!EntityManager.HasComponent<PrefabRef>(car))
                    continue;
                UnityEngine.Vector3 middle = EntityManager.GetComponentData<Transform>(car).m_Position;
                middle.y += 1f;
                var screen = view.WorldToViewportPoint(middle);
                if (screen.z <= 1f)
                    continue;
                float distance = UnityEngine.Vector2.Distance(pointer,
                    new UnityEngine.Vector2(screen.x * UnityEngine.Screen.width, screen.y * UnityEngine.Screen.height));
                if (distance < bestDistance)
                {
                    best = car;
                    bestDistance = distance;
                }
            }
            return best;
        }

        private void TakeOver(Entity car)
        {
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
                Mod.Log.Info($"Take over car {car} \"{m_Prefabs.GetPrefabName(prefab)}\" parked={parked} "
                             + $"max={m_Spec.MaxSpeed:F1} accel={m_Spec.Acceleration:F1} brake={m_Spec.Braking:F1} "
                             + $"length={m_Spec.Length:F1} components: "
                             + string.Join(", ", types.ToArray().Select(t => t.GetManagedType()?.Name)));

            float speed = EntityManager.HasComponent<Moving>(car)
                ? math.length(EntityManager.GetComponentData<Moving>(car).m_Velocity)
                : 0f;
            var transform = EntityManager.GetComponentData<Transform>(car);
            NativeCar.Take(EntityManager, car);

            m_Car = car;
            m_Obstacles.Clear();
            SetSignal(0);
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
            m_MaxRenderOffset = 0f;
            m_LastRise = 0f;
            m_MaxJitter = 0f;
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

            // Where the car was actually drawn last frame, compared with where it was put.
            if (EntityManager.HasComponent<InterpolatedTransform>(m_Car))
                m_MaxRenderOffset = math.max(m_MaxRenderOffset,
                    math.distance(EntityManager.GetComponentData<InterpolatedTransform>(m_Car).m_Position, m_Position));

            float dt = math.min(UnityEngine.Time.deltaTime, 0.05f);
            float throttle = Axis(keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed,
                keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed);
            float steer = Axis(keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed,
                keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed);
            if (keyboard.leftBracketKey.wasPressedThisFrame)
                ChangeSteering(-Settings.SteeringStep);
            if (keyboard.rightBracketKey.wasPressedThisFrame)
                ChangeSteering(Settings.SteeringStep);

            if (keyboard.qKey.wasPressedThisFrame)
                SetSignal(m_Signal == -1 ? 0 : -1);
            if (keyboard.eKey.wasPressedThisFrame)
                SetSignal(m_Signal == 1 ? 0 : 1);
            // Like a real indicator: off once the wheel has turned that way and come back.
            if (m_Signal != 0 && m_Motor.Steer * m_Signal > 0.45f)
                m_SignalTurned = true;
            else if (m_SignalTurned && math.abs(m_Motor.Steer) < 0.08f)
                SetSignal(0);

            if (keyboard.gKey.wasPressedThisFrame)
                ToggleSolid();
            if (keyboard.cKey.wasPressedThisFrame)
                NextView();
            if (keyboard.rKey.wasPressedThisFrame)
                Recover();

            // While a destination is chosen the same keys move the map, so the car brakes to a stop by itself.
            if (Picking)
            {
                steer = 0f;
                throttle = m_Motor.Speed > 1f ? -1f : m_Motor.Speed < -1f ? 1f : 0f;
            }

            // Wheels in the air can neither push nor steer.
            if (m_Fall.Airborne)
                throttle = steer = 0f;

            m_Spec.MaxSpeed = TopSpeed();
            m_Motor.Sensitivity = Mod.Settings.SteeringSensitivity / 100f;
            float yawBefore = m_Yaw;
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

            if (Mod.Settings.Solid && Blocked(next, onRoad, yawBefore))
            {
                m_Yaw = yawBefore;
                next = m_Position;
                ground = m_Position.y;
                forward = new float3(math.sin(m_Yaw), 0f, math.cos(m_Yaw));
                m_Motor.Bounce(0.25f);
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

            // A sudden change in how fast the car rises or sinks is what is seen as a hop.
            float rise = next.y - m_Position.y;
            m_MaxJitter = math.max(m_MaxJitter, math.abs(rise - m_LastRise));
            m_LastRise = rise;

            m_Position = next;
            m_Rotation = rotation;
            NativeCar.Exclude(EntityManager, m_Car);
            NativeCar.WritePose(EntityManager, m_Car, m_Position, m_Rotation, velocity);
            NativeCar.Signal(EntityManager, m_Car, m_Signal);

            m_Navigator.Update(EntityManager, m_Roads, m_Position, m_Yaw, UnityEngine.Time.realtimeSinceStartup);
            var hud = Panel();
            hud.Driving = true;
            hud.SpeedKmh = math.abs(m_Motor.Speed) * 3.6f;
            hud.Gear = m_Motor.Speed < -0.1f ? "R" : m_Motor.Speed > 0.1f || throttle != 0f ? "D" : "P";
            hud.Navigation = m_Navigator.Guidance;
            hud.CarPosition = m_Position;
            hud.CarYaw = m_Yaw;
            hud.Steer = m_Motor.Steer;
            hud.Signal = m_Signal;
            hud.Turns = m_Navigator.Active ? m_Navigator.Turns : null;
            hud.Route = m_Navigator.Active ? m_Navigator.Points : null;
            hud.Destination = m_Navigator.Active ? m_Navigator.Destination : (float3?)null;
            hud.MapMetres = 180f + math.abs(m_Motor.Speed) * 4f;
            if (UnityEngine.Time.realtimeSinceStartup >= m_NextInfo)
            {
                m_NextInfo = UnityEngine.Time.realtimeSinceStartup + 0.5f;
                hud.Info = ReadInfo();
            }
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
                             + $"rendered={m_MaxRenderOffset:F3} jitter={m_MaxJitter:F3} "
                             + $"steering={Mod.Settings.SteeringSensitivity} top={Mod.Settings.TopSpeedKmh}");
                m_MaxDrift = 0f;
                m_MaxRenderOffset = 0f;
                m_MaxJitter = 0f;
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

        /// <summary>Street, district, speed limit, time and weather at the car.</summary>
        private DriveInfo ReadInfo()
        {
            float temperature = m_Climate.temperature;
            var info = new DriveInfo
            {
                Time = m_Time.GetCurrentDateTime(),
                Celsius = temperature,
                Weather = m_Climate.isSnowing ? "Snow" : m_Climate.isRaining ? "Rain" : "Dry",
            };

            var road = Entity.Null;
            float best = 30f;
            using (var roads = m_Roads.ToEntityArray(Allocator.Temp))
            {
                foreach (var candidate in roads)
                {
                    var curve = EntityManager.GetComponentData<Game.Net.Curve>(candidate).m_Bezier;
                    float distance = MathUtils.Distance(curve.xz, m_Position.xz, out float t);
                    // Height counts, to tell a bridge from the road under it.
                    distance += math.abs(MathUtils.Position(curve, t).y - m_Position.y) * 2f;
                    if (distance < best)
                    {
                        best = distance;
                        road = candidate;
                    }
                }
            }
            if (road == Entity.Null)
                return info;

            info.Street = StreetName(road);
            if (EntityManager.HasComponent<Game.Areas.CurrentDistrict>(road))
            {
                var district = EntityManager.GetComponentData<Game.Areas.CurrentDistrict>(road).m_District;
                if (district != Entity.Null && EntityManager.Exists(district))
                    info.District = m_Names.GetRenderedLabelName(district);
            }

            // The limit of the nearest driving lane of this road.
            float nearest = float.MaxValue, limit = 0f;
            if (EntityManager.HasBuffer<Game.Net.SubLane>(road))
            {
                foreach (var sub in EntityManager.GetBuffer<Game.Net.SubLane>(road, true))
                {
                    var lane = sub.m_SubLane;
                    if (!EntityManager.HasComponent<Game.Net.CarLane>(lane) || !EntityManager.HasComponent<Game.Net.Curve>(lane))
                        continue;
                    float distance = MathUtils.Distance(EntityManager.GetComponentData<Game.Net.Curve>(lane).m_Bezier.xz,
                        m_Position.xz, out _);
                    if (distance < nearest)
                    {
                        nearest = distance;
                        limit = EntityManager.GetComponentData<Game.Net.CarLane>(lane).m_SpeedLimit;
                    }
                }
            }
            info.LimitKmh = limit * 3.6f;

            if (info.Street != m_LastStreet)
            {
                m_LastStreet = info.Street;
                Mod.Log.Info($"Now on \"{info.Street}\" district=\"{info.District}\" laneLimit={limit:F2} shown={info.LimitKmh:F0} km/h "
                             + $"temperature={temperature:F1} weather={info.Weather} time={info.Time:HH:mm}");
            }
            return info;
        }

        private string StreetName(Entity road)
        {
            if (!EntityManager.HasComponent<Game.Net.Aggregated>(road))
                return null;
            var street = EntityManager.GetComponentData<Game.Net.Aggregated>(road).m_Aggregate;
            if (street == Entity.Null || !EntityManager.Exists(street))
                return null;
            var name = m_Names.GetRenderedLabelName(street);
            return string.IsNullOrEmpty(name) ? null : name;
        }

        private float TopSpeed() => math.min(m_PrefabMaxSpeed, Mod.Settings.TopSpeedKmh / 3.6f);

        /// <summary>
        /// Whether moving there would push the car further into something. Moving out of an overlap is always
        /// allowed, so that traffic driving into the car cannot trap it.
        /// </summary>
        private bool Blocked(float3 next, bool onRoad, float yawBefore)
        {
            float now = UnityEngine.Time.realtimeSinceStartup;
            m_Obstacles.Collect(EntityManager, m_Vehicles, m_Buildings, m_Car, m_Position, now);
            float halfWidth = math.max(0.4f, CarSize.x / 2f - 0.15f), halfLength = math.max(0.8f, CarSize.z / 2f - 0.15f);
            var here = new Box(m_Position.x, m_Position.z, yawBefore, halfWidth, halfLength);
            var there = new Box(next.x, next.z, m_Yaw, halfWidth, halfLength);
            float after = m_Obstacles.Depth(there, m_Position.y, onRoad, out var hit);
            if (after <= 0f || after <= m_Obstacles.Depth(here, m_Position.y, onRoad, out _) + 0.001f)
                return false;

            if (math.abs(m_Motor.Speed) > 3f && now >= m_NextCrashReport)
            {
                m_NextCrashReport = now + 1f;
                Show("Crash!", 1.5f);
                var prefab = EntityManager.GetComponentData<PrefabRef>(hit).m_Prefab;
                Mod.Log.Info($"Crash at {m_Motor.Speed:F1} m/s into {hit} \"{m_Prefabs.GetPrefabName(prefab)}\" at {m_Position}");
            }
            return true;
        }

        private void ToggleSolid()
        {
            var settings = Mod.Settings;
            settings.Solid = !settings.Solid;
            settings.ApplyAndSave();
            m_Obstacles.Clear();
            Show(settings.Solid ? "Solid mode: you can crash" : "Ghost mode: you pass through everything", 3f);
            Mod.Log.Info($"Solid mode: {settings.Solid}");
        }

        private void SetSignal(int signal)
        {
            m_Signal = signal;
            m_SignalTurned = false;
        }

        private void NextView()
        {
            var order = new[]
            {
                CameraView.InCar, CameraView.Hood, CameraView.Close, CameraView.Near, CameraView.Far, CameraView.Top,
            };
            var settings = Mod.Settings;
            settings.CameraView = (int)order[(Array.IndexOf(order, (CameraView)settings.CameraView) + 1) % order.Length];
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

        /// <summary>
        /// N starts choosing: a marker follows the mouse pointer until a click (or N) sets the destination
        /// there, or Backspace or Escape gives up.
        /// </summary>
        private void Pick(Keyboard keyboard)
        {
            bool n = keyboard.nKey.wasPressedThisFrame && !keyboard.ctrlKey.isPressed;
            if (!Picking)
            {
                if (n)
                {
                    Picking = true;
                    PickSpot = null;
                    Panel().Picking = true;
                    Mod.Log.Info($"Navigation: choosing a destination, driving={Driving}");
                }
                return;
            }

            if (keyboard.backspaceKey.wasPressedThisFrame || keyboard.escapeKey.wasPressedThisFrame)
            {
                EndPick();
                Show("No destination set", 2f);
                return;
            }

            var mouse = Mouse.current;
            var view = m_Camera.activeCamera;
            if (mouse == null || view == null)
                return;

            var pointer = mouse.position.ReadValue();
            // Over a button or a menu there is no spot, so that a click there does only what the button does.
            bool overUi = InputManager.instance.mouseOverUI || Panel().Covers(pointer);
            PickSpot = !overUi && TryPick(view.ScreenPointToRay(pointer), out var spot) ? spot : (float3?)null;
            string distance = PickSpot.HasValue && Driving
                ? $" {math.distance(PickSpot.Value.xz, m_Position.xz):F0} m away."
                : "";
            Show($"Click to set the destination.{distance}{(Driving ? " WASD or right-drag moves the map." : "")} Backspace cancels.", 0.5f);

            if (PickSpot.HasValue && (n || mouse.leftButton.wasPressedThisFrame))
            {
                var destination = PickSpot.Value;
                m_Navigator.SetDestination(destination);
                Mod.Log.Info($"Navigation: destination {destination}, driving={Driving}");
                EndPick();
                Show(Driving ? "Destination set" : "Destination set. Take a car with Ctrl+Shift+D.", 4f);
            }
        }

        private void EndPick()
        {
            Picking = false;
            PickSpot = null;
            if (m_Hud != null)
                m_Hud.Picking = false;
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

        private void StopNavigation()
        {
            EndPick();
            m_Navigator.Clear();
        }

        private void Release(string why)
        {
            if (!Driving)
                return;
            var car = m_Car;
            m_Car = Entity.Null;
            m_Hud?.Hide();
            if (!EntityManager.Exists(car) || EntityManager.HasComponent<Deleted>(car))
                return;

            NativeCar.Signal(EntityManager, car, 0);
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

        private void Show(string text, float seconds) => Panel().Show(text, seconds);

        private Hud Panel()
        {
            if (m_Hud == null)
            {
                m_Hud = new UnityEngine.GameObject("CityDriver.Hud").AddComponent<Hud>();
                m_Hud.StopClicked = StopNavigation;
                m_Hud.ChooseClicked = ToggleChoosing;
                m_Hud.ViewClicked = NextView;
                m_Hud.RecoverClicked = Recover;
                m_Hud.SolidClicked = ToggleSolid;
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
