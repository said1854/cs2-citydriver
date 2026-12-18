// Camera takeover adapted from Drive the City II (MIT License). See NOTICE.md.
using Game;
using Game.Rendering;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace CityDriver
{
    public enum CameraView
    {
        Near,
        Far,
        Hood,
        Top,
        // Added later; the numbers are saved in the settings, so new views go at the end.
        Close,
        InCar,
    }

    /// <summary>
    /// Follows the driven car with the game's cinematic camera controller, and gives the previous camera back
    /// exactly as it was.
    /// </summary>
    public partial class ChaseCameraSystem : GameSystemBase
    {
        private const float LookSensitivity = 0.2f;

        private DriveSystem m_Drive;
        private CameraUpdateSystem m_Cameras;
        private IGameCameraController m_Previous;
        private Behaviour m_TerrainClamp;
        private bool m_Owned;
        private bool m_SavedClamp;
        private bool m_SavedInput;
        private bool m_SavedCollisions;
        private float m_SavedFov;
        private float m_SavedNear;
        private float m_Yaw;
        private float2 m_Look;
        private float m_Overhead = 350f;
        /// <summary>How far the map has been moved from the car while choosing a destination.</summary>
        private Vector3 m_Pan;

        protected override void OnCreate()
        {
            base.OnCreate();
            m_Drive = World.GetOrCreateSystemManaged<DriveSystem>();
            m_Cameras = World.GetOrCreateSystemManaged<CameraUpdateSystem>();
        }

        protected override void OnUpdate()
        {
            if (!m_Drive.Driving)
            {
                Release();
                return;
            }

            var camera = m_Cameras.cinematicCameraController;
            if (camera == null || (!m_Owned && !Take(camera)))
                return;

            float dt = UnityEngine.Time.unscaledDeltaTime;
            UpdateLook(dt);

            // Swing round behind the car smoothly.
            float carYaw = math.degrees(m_Drive.CarYaw);
            m_Yaw = Mathf.LerpAngle(m_Yaw, carYaw, 1f - math.exp(-5f * dt));

            var car = (Vector3)m_Drive.CarPosition;
            var size = m_Drive.CarSize;
            float speedPull = math.abs(m_Drive.CarSpeed) * 0.08f;
            var view = (CameraView)Mod.Settings.CameraView;
            Vector3 position;
            Vector3 angles;
            float fov = 60f;

            if (!m_Drive.Picking)
                m_Pan = Vector3.zero;

            var body = Quaternion.Euler(-math.degrees(m_Drive.CarPitch), carYaw, 0f);

            if (m_Drive.Picking)
            {
                // High above the car, to choose a destination far away. The wheel zooms.
                float wheel = Mouse.current?.scroll.ReadValue().y ?? 0f;
                if (wheel != 0f)
                    m_Overhead = math.clamp(m_Overhead * (wheel > 0f ? 0.8f : 1.25f), 100f, 2000f);
                Pan(dt, fov);
                angles = new Vector3(80f, m_Yaw, 0f);
                position = car + m_Pan - Quaternion.Euler(angles) * Vector3.forward * m_Overhead;
            }
            else if (view == CameraView.InCar)
            {
                // At windscreen height just ahead of the car: the game's cars have no interiors, and a camera
                // inside one shows the body and wheels from the wrong side.
                position = car + body * new Vector3(-size.x * 0.15f, math.clamp(size.y * 0.7f, 1.25f, 2.3f),
                    size.z * 0.5f + 0.2f);
                angles = new Vector3(-math.degrees(m_Drive.CarPitch) + 4f + m_Look.y, carYaw + m_Look.x, 0f);
                fov = 72f;
            }
            else if (view == CameraView.Hood)
            {
                // Fixed to the car, so that bumps and slopes are felt.
                position = car + body * new Vector3(0f, size.y * 0.75f + 0.35f, size.z * 0.2f);
                angles = new Vector3(-math.degrees(m_Drive.CarPitch) + 3f + m_Look.y, carYaw + m_Look.x, 0f);
                fov = 70f;
            }
            else
            {
                float pitch = view == CameraView.Top ? 75f : view == CameraView.Far ? 18f
                    : view == CameraView.Close ? 11f : 13f;
                float distance = view == CameraView.Top ? 45f
                    : view == CameraView.Far ? size.z * 2f + 9f + speedPull
                    : view == CameraView.Close ? size.z * 0.6f + 2.5f + speedPull * 0.4f
                    : size.z + 4f + speedPull;
                angles = new Vector3(math.clamp(pitch + m_Look.y, -5f, 85f), m_Yaw + m_Look.x, 0f);
                position = car + Vector3.up * (size.y * 0.8f) - Quaternion.Euler(angles) * Vector3.forward * distance;
            }

            m_Cameras.activeCameraController = camera;
            camera.inputEnabled = false;
            camera.fov = fov;
            camera.lens.NearClipPlane = 0.15f;
            camera.position = position;
            camera.rotation = angles;
            camera.SnapToTarget();
        }

        protected override void OnDestroy()
        {
            Release();
            base.OnDestroy();
        }

        /// <summary>WASD or the arrow keys move the map, as does dragging with the right mouse button.</summary>
        private void Pan(float dt, float fov)
        {
            var flat = Quaternion.Euler(0f, m_Yaw, 0f);
            var keyboard = Keyboard.current;
            if (keyboard != null)
            {
                float ahead = (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed ? 1f : 0f)
                              - (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed ? 1f : 0f);
                float across = (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed ? 1f : 0f)
                               - (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed ? 1f : 0f);
                // Faster from higher up, so that it crosses the screen in about the same time.
                m_Pan += flat * new Vector3(across, 0f, ahead) * (m_Overhead * dt);
            }

            var mouse = Mouse.current;
            if (mouse != null && mouse.rightButton.isPressed)
            {
                // The ground follows the pointer.
                var delta = mouse.delta.ReadValue();
                float metres = 2f * m_Overhead * math.tan(math.radians(fov) / 2f) / Screen.height;
                m_Pan -= flat * new Vector3(delta.x, 0f, delta.y) * metres;
            }
        }

        /// <summary>Holding the right mouse button looks around; letting go swings back.</summary>
        private void UpdateLook(float dt)
        {
            var mouse = Mouse.current;
            if (mouse != null && mouse.rightButton.isPressed)
            {
                var delta = mouse.delta.ReadValue();
                m_Look.x = (m_Look.x + delta.x * LookSensitivity) % 360f;
                m_Look.y = math.clamp(m_Look.y - delta.y * LookSensitivity, -30f, 60f);
                return;
            }

            float keep = math.exp(-4f * dt);
            m_Look.x = Mathf.DeltaAngle(0f, m_Look.x) * keep;
            m_Look.y *= keep;
        }

        private bool Take(CinematicCameraController camera)
        {
            m_Previous = m_Cameras.activeCameraController;
            if (m_Previous == null)
                return false;

            m_SavedInput = camera.inputEnabled;
            m_SavedCollisions = camera.collisionsEnabled;
            m_SavedFov = camera.fov;
            m_SavedNear = camera.lens.NearClipPlane;
            camera.collisionsEnabled = false;
            camera.TryMatchPosition(m_Previous);
            m_TerrainClamp = camera.GetComponent<CinemachineRestrictToTerrain>();
            if (m_TerrainClamp != null)
            {
                // Without this the camera cannot follow into tunnels.
                m_SavedClamp = m_TerrainClamp.enabled;
                m_TerrainClamp.enabled = false;
            }
            m_Yaw = math.degrees(m_Drive.CarYaw);
            m_Look = float2.zero;
            m_Owned = true;
            Mod.Log.Info("Camera taken");
            return true;
        }

        private void Release()
        {
            if (!m_Owned)
                return;
            m_Owned = false;

            var camera = m_Cameras.cinematicCameraController;
            if (camera != null)
            {
                camera.inputEnabled = m_SavedInput;
                camera.collisionsEnabled = m_SavedCollisions;
                camera.fov = m_SavedFov;
                camera.lens.NearClipPlane = m_SavedNear;
            }
            if (m_TerrainClamp != null)
                m_TerrainClamp.enabled = m_SavedClamp;
            m_Cameras.activeCameraController = m_Previous ?? m_Cameras.gamePlayController;
            Mod.Log.Info("Camera returned");
        }
    }
}
