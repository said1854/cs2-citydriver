namespace CityDriver.Core
{
    /// <summary>Vertical motion: the car follows the ground, falls when it drops away, and lands.</summary>
    public sealed class Fall
    {
        private const float Gravity = 9.81f;

        private float m_Velocity;

        public bool Airborne { get; private set; }

        public void Reset()
        {
            Airborne = false;
            m_Velocity = 0f;
        }

        /// <summary>
        /// Returns the new height. reach is how far the ground may drop in one step and still hold the car.
        /// impact is the downward speed on the step the car lands, else 0.
        /// </summary>
        public float Step(float height, float ground, float reach, float dt, out float impact)
        {
            impact = 0f;
            if (!Airborne && ground >= height - reach)
                return ground;

            Airborne = true;
            m_Velocity -= Gravity * dt;
            float next = height + m_Velocity * dt;
            if (next > ground)
                return next;

            impact = -m_Velocity;
            Reset();
            return ground;
        }
    }
}
