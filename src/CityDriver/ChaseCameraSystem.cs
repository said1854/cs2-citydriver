// Camera takeover adapted from Drive the City II (MIT License). See NOTICE.md.
using Game;
using Game.Rendering;
using Unity.Mathematics;
using UnityEngine;

namespace CityDriver
{
    /// <summary>
    /// Follows the driven car with the game's cinematic camera controller, and gives the previous camera back
    /// exactly as it was.
    /// </summary>
    public partial class ChaseCameraSystem : GameSystemBase
    {
        private DriveSystem m_Drive;
        private CameraUpdateSystem m_Cameras;
        private IGameCameraController m_Previous;
        private Behaviour m_TerrainClamp;
        private bool m_Owned;
        private bool m_SavedClamp;
        private bool m_SavedInput;
        private bool m_SavedCollisions;
        private float m_Yaw;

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

            // Swing round behind the car smoothly.
            float carYaw = math.degrees(m_Drive.CarYaw);
            m_Yaw = Mathf.LerpAngle(m_Yaw, carYaw, 1f - math.exp(-5f * UnityEngine.Time.unscaledDeltaTime));
            var rotation = Quaternion.Euler(14f, m_Yaw, 0f);
            float distance = 9f + math.abs(m_Drive.CarSpeed) * 0.08f;

            m_Cameras.activeCameraController = camera;
            camera.inputEnabled = false;
            camera.position = (Vector3)m_Drive.CarPosition + Vector3.up * 1.5f - rotation * Vector3.forward * distance;
            camera.rotation = new Vector3(14f, m_Yaw, 0f);
            camera.SnapToTarget();
        }

        protected override void OnDestroy()
        {
            Release();
            base.OnDestroy();
        }

        private bool Take(CinematicCameraController camera)
        {
            m_Previous = m_Cameras.activeCameraController;
            if (m_Previous == null)
                return false;

            m_SavedInput = camera.inputEnabled;
            m_SavedCollisions = camera.collisionsEnabled;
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
            }
            if (m_TerrainClamp != null)
                m_TerrainClamp.enabled = m_SavedClamp;
            m_Cameras.activeCameraController = m_Previous ?? m_Cameras.gamePlayController;
            Mod.Log.Info("Camera returned");
        }
    }
}
