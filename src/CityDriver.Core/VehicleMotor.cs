using System;

namespace CityDriver.Core
{
    /// <summary>Limits of one vehicle, in metres and seconds.</summary>
    public struct VehicleSpec
    {
        public float MaxSpeed;
        public float Acceleration;
        public float Braking;
        public float Length;
    }

    /// <summary>
    /// Kinematic car model, with no game types so that it can be tested on its own.
    /// Speed is signed (negative is reverse); yaw is in radians, positive turns right.
    /// </summary>
    public sealed class VehicleMotor
    {
        public const float MaxReverseSpeed = 8f;
        private const float MaxSteerAngle = 0.55f;
        private const float MaxLateralAcceleration = 7f;
        private const float CoastDeceleration = 1.2f;
        private const float SteerResponse = 2.5f;

        private float m_Steer;

        public float Speed { get; private set; }

        /// <summary>Throws the car back from something it ran into, keeping part of the speed.</summary>
        public void Bounce(float keep) => Speed = -Speed * keep;

        /// <summary>Where the steering is now, from -1 (left) to 1 (right).</summary>
        public float Steer => m_Steer;

        /// <summary>1 is normal; lower turns the wheel more slowly and less far.</summary>
        public float Sensitivity { get; set; } = 1f;

        public void Reset(float speed)
        {
            Speed = speed;
            m_Steer = 0f;
        }

        /// <summary>
        /// Advances one step and returns the change in yaw.
        /// throttle: +1 accelerates forward (brakes while reversing), -1 brakes (reverses once stopped).
        /// </summary>
        public float Step(VehicleSpec spec, float throttle, float steer, float dt)
        {
            if (dt <= 0f)
                return 0f;

            throttle = Clamp(throttle, -1f, 1f);
            steer = Clamp(steer, -1f, 1f);

            if (throttle > 0f)
            {
                // Pull fades towards the top speed.
                float ratio = Clamp(Speed / spec.MaxSpeed, 0f, 1f);
                Speed = Speed < 0f
                    ? Math.Min(0f, Speed + spec.Braking * throttle * dt)
                    : Math.Min(spec.MaxSpeed, Speed + spec.Acceleration * (1f - 0.85f * ratio * ratio) * throttle * dt);
            }
            else if (throttle < 0f)
                Speed = Speed > 0f
                    ? Math.Max(0f, Speed + spec.Braking * throttle * dt)
                    : Math.Max(-MaxReverseSpeed, Speed + spec.Acceleration * throttle * dt);
            else
                Speed = Speed > 0f
                    ? Math.Max(0f, Speed - CoastDeceleration * dt)
                    : Math.Min(0f, Speed + CoastDeceleration * dt);

            // Above the limit (taken over while fast, or the limit was lowered): slow down to it.
            if (Speed > spec.MaxSpeed)
                Speed = Math.Max(spec.MaxSpeed, Speed - spec.Braking * dt);

            float response = SteerResponse * Sensitivity * dt;
            m_Steer += Clamp(steer - m_Steer, -response, response);

            // Bicycle model, with the turn rate limited by what the tyres can hold at this speed.
            float wheelbase = Math.Max(1.5f, spec.Length * 0.6f);
            float yawRate = Speed / wheelbase * (float)Math.Tan(m_Steer * MaxSteerAngle * Sensitivity);
            float limit = MaxLateralAcceleration * Sensitivity / Math.Max(1f, Math.Abs(Speed));
            return Clamp(yawRate, -limit, limit) * dt;
        }

        private static float Clamp(float value, float min, float max) => Math.Max(min, Math.Min(max, value));
    }
}
