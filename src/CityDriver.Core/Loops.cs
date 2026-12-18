using System;
using System.Collections.Generic;

namespace CityDriver.Core
{
    /// <summary>A stretch of a route that circles round, such as a motorway's loop ramp.</summary>
    public struct Loop
    {
        /// <summary>The route points where the circling begins and ends.</summary>
        public int Start;
        public int End;
        /// <summary>Circling to the right (clockwise seen from above).</summary>
        public bool Right;
    }

    /// <summary>
    /// Finds loops in a route. They need their own advice: a driver who has to go left may first have to leave
    /// on the right and circle round.
    /// </summary>
    public static class Loops
    {
        /// <summary>A loop turns at least this far (radians); a hairpin bend does not.</summary>
        private const float Enough = 4f;
        private const float Noise = 0.02f;
        private const float AgainstLimit = 0.35f;
        private const float StraightLimit = 60f;
        private const float LongestLoop = 700f;
        private const float ShortestLoop = 50f;
        /// <summary>Points closer together than this are passed over, so that small kinks at junctions do not count.</summary>
        private const float ShortestStep = 6f;
        /// <summary>A sharper bend than this in one step is a corner, not part of a loop.</summary>
        private const float Corner = 1.3f;

        /// <summary>x is east and z is north.</summary>
        public static List<Loop> Find(IReadOnlyList<float> x, IReadOnlyList<float> z)
        {
            var loops = new List<Loop>();
            int sign = 0, start = 0, end = 0, previous = 0;
            float total = 0f, against = 0f, straight = 0f, length = 0f, turned = 0f;
            double heading = double.NaN;

            void Close()
            {
                if (sign != 0 && total >= Enough && length >= ShortestLoop && length <= LongestLoop)
                    loops.Add(new Loop { Start = start, End = end, Right = sign > 0 });
                sign = 0;
                total = against = straight = length = turned = 0f;
            }

            for (int i = 1; i < x.Count; i++)
            {
                float east = x[i] - x[previous], north = z[i] - z[previous];
                float step = (float)Math.Sqrt(east * east + north * north);
                if (step < ShortestStep)
                    continue;

                double now = Math.Atan2(east, north);
                if (!double.IsNaN(heading))
                {
                    float change = (float)Math.IEEERemainder(now - heading, 2 * Math.PI);
                    if (Math.Abs(change) > Corner)
                    {
                        Close();
                        heading = now;
                        previous = i;
                        continue;
                    }

                    int way = change > Noise ? 1 : change < -Noise ? -1 : 0;
                    if (sign == 0 && way != 0)
                    {
                        sign = way;
                        start = previous;
                    }

                    if (sign != 0)
                    {
                        length += step;
                        turned += change * sign;
                        if (way == sign)
                        {
                            total = Math.Max(total, turned);
                            end = previous;
                            against = straight = 0f;
                        }
                        else if (way == 0)
                            straight += step;
                        else
                            against += Math.Abs(change);

                        if (against > AgainstLimit || straight > StraightLimit)
                        {
                            Close();
                            // A bend the other way may be the start of the next loop.
                            if (way != 0)
                            {
                                sign = way;
                                start = end = previous;
                                total = turned = Math.Abs(change);
                                length = step;
                            }
                        }
                    }
                }
                heading = now;
                previous = i;
            }
            Close();
            return loops;
        }
    }
}
