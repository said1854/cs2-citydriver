using System;

namespace CityDriver.Core
{
    /// <summary>A rectangle on the ground (x east, z north), turned by a yaw measured from north towards east.</summary>
    public struct Box
    {
        public float X, Z, Yaw, HalfWidth, HalfLength;

        public Box(float x, float z, float yaw, float halfWidth, float halfLength)
        {
            X = x;
            Z = z;
            Yaw = yaw;
            HalfWidth = halfWidth;
            HalfLength = halfLength;
        }

        /// <summary>How far two boxes reach into each other, in metres; zero when they are apart.</summary>
        public static float Depth(in Box a, in Box b)
        {
            // Separating axes: two rectangles are apart if any of their four side directions shows a gap.
            float depth = float.MaxValue;
            for (int i = 0; i < 4; i++)
            {
                double angle = (i < 2 ? a.Yaw : b.Yaw) + (i % 2) * Math.PI / 2;
                double x = Math.Sin(angle), z = Math.Cos(angle);
                double apart = Math.Abs((b.X - a.X) * x + (b.Z - a.Z) * z);
                float overlap = (float)(a.Reach(x, z) + b.Reach(x, z) - apart);
                if (overlap <= 0f)
                    return 0f;
                depth = Math.Min(depth, overlap);
            }
            return depth;
        }

        /// <summary>Half the length of the box's shadow on a direction.</summary>
        private double Reach(double x, double z)
        {
            double sin = Math.Sin(Yaw), cos = Math.Cos(Yaw);
            return HalfLength * Math.Abs(sin * x + cos * z) + HalfWidth * Math.Abs(cos * x - sin * z);
        }
    }
}
