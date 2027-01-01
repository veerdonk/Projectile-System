using UnityEngine;

namespace Veerdonk.ProjectileSystem
{
    /// <summary>
    /// Fire-time launch direction so a given speed and gravity pass through a point.
    /// Uses world down (0,-1,0). <see cref="TrySolve"/> always gives the shorter-time (flatter) root: extra speed
    /// flattens toward the line of sight; a level shot at minimum speed leaves at about 45°.
    /// <see cref="Homing"/> steers a falling Arc with the same solve, but takes the root nearer to travel.
    /// Does not simulate. <see cref="Delivery.Arc"/> calls this from <see cref="IProjectileWorld.Spawn"/>
    /// when <see cref="SpawnRequest.HomingAcquirePointSet"/> is true. Games may still call it to pitch a barrel.
    /// Arc flight still uses the Burst integrate. Straight ignores gravity.
    /// </summary>
    public static class BallisticAim
    {
        const float Epsilon = 1e-6f;

        /// <summary>
        /// Computes the launch direction from <paramref name="origin"/> through <paramref name="target"/>
        /// at <paramref name="speed"/> with downward <paramref name="gravity"/>.
        /// </summary>
        /// <returns>
        /// <c>false</c> if the point is unreachable (too far, non-positive speed, or
        /// gravity 0 with a target that is not on the horizontal ray).
        /// </returns>
        public static bool TrySolve(
            Vector3 origin,
            Vector3 target,
            float speed,
            float gravity,
            out Vector3 direction)
        {
            direction = default;
            if (speed <= Epsilon)
                return false;

            Vector3 delta = target - origin;
            float distanceSq = delta.sqrMagnitude;
            if (distanceSq <= Epsilon)
                return false;

            if (gravity <= 0f)
                return TrySolveStraight(delta, out direction);

            return TrySolveArcs(delta, speed, gravity, out direction);
        }

        static bool TrySolveStraight(Vector3 delta, out Vector3 direction)
        {
            direction = default;
            if (Mathf.Abs(delta.y) > Epsilon)
                return false;

            Vector3 horizontal = new Vector3(delta.x, 0f, delta.z);
            if (horizontal.sqrMagnitude <= Epsilon)
                return false;

            direction = horizontal.normalized;
            return true;
        }

        /// <summary>
        /// Of the two launch directions whose fall passes through the point at <paramref name="delta"/> from the shot,
        /// the one nearer to <paramref name="travel"/> (unit), so a shot on the steeper one keeps it. The steeper one only
        /// when its flight fits in <paramref name="remainingLifetime"/>.
        /// A point out of reach by no more than ticks of <paramref name="deltaTime"/> lose over the flight to it gives the
        /// direction of the longest reach: a lob passes the edge of reach in mid-flight.
        /// </summary>
        /// <returns>
        /// <c>false</c> if the point is unreachable, the shot does not fall, or the fall is too small to solve for
        /// (almost no gravity, or a point under a millisecond away).
        /// </returns>
        internal static bool TrySolveNearest(
            Vector3 delta,
            float speed,
            float gravity,
            Vector3 travel,
            float deltaTime,
            float remainingLifetime,
            out Vector3 direction)
        {
            direction = default;
            if (speed <= Epsilon || gravity <= 0f || delta.sqrMagnitude <= Epsilon)
                return false;

            if (!TrySolveTimes(delta, speed, gravity, deltaTime, out double flatTime, out double steepTime)
                || flatTime <= 0.0
                || !TryLaunch(delta, speed, gravity, flatTime, out Vector3 flat)
                || !IsUnit(flat))
                return false;

            direction = flat;
            if (steepTime <= remainingLifetime
                && TryLaunch(delta, speed, gravity, steepTime, out Vector3 steep)
                && IsUnit(steep)
                && Vector3.Dot(steep, travel) > Vector3.Dot(flat, travel))
                direction = steep;

            return true;
        }

        static bool TrySolveArcs(
            Vector3 delta,
            float speed,
            float gravity,
            out Vector3 direction)
        {
            direction = default;
            return TrySolveTimes(delta, speed, gravity, 0f, out double flatTime, out double steepTime)
                && TryLaunch(delta, speed, gravity, flatTime > 0.0 ? flatTime : steepTime, out direction);
        }

        /// <summary>
        /// Flight times of the two arcs. <paramref name="flatTime"/> is 0 when it is too short to use. With a
        /// <paramref name="deltaTime"/> above 0, a point that only the ticks' own error puts out of reach counts as on the
        /// edge of reach, where the two times are equal.
        /// </summary>
        static bool TrySolveTimes(
            Vector3 delta,
            float speed,
            float gravity,
            float deltaTime,
            out double flatTime,
            out double steepTime)
        {
            flatTime = 0.0;
            steepTime = 0.0;

            double g = gravity;
            double vx = speed;
            double dx = delta.x;
            double dy = delta.y;
            double dz = delta.z;
            double a = 0.25 * g * g;
            double b = g * dy - vx * vx;
            double c = dx * dx + dy * dy + dz * dz;
            double disc = b * b - 4.0 * a * c;
            if (disc < 0.0)
            {
                if (disc > -1e-8 || (deltaTime > 0f && b < 0.0 && IsLostByTicks(b, g * System.Math.Sqrt(c), g, deltaTime)))
                    disc = 0.0;
                else
                    return false;
            }

            double sqrtDisc = System.Math.Sqrt(disc);
            double inv2A = 0.5 / a;
            if (!TryPositiveTime((-b + sqrtDisc) * inv2A, out steepTime))
                return false;

            TryPositiveTime((-b - sqrtDisc) * inv2A, out flatTime);
            return true;
        }

        /// <summary>
        /// A point at distance d is in reach while v² - g·dy >= g·d. Each tick moves the shot g·dt²/2 below the parabola its
        /// velocity describes, which takes up to g²·dt² off that margin, so up to g²·dt·t over a flight of t seconds;
        /// t is the flight time at the edge of reach.
        /// </summary>
        static bool IsLostByTicks(double b, double gravityDistance, double g, double deltaTime)
        {
            double flightTime = System.Math.Sqrt(-2.0 * b) / g;
            return gravityDistance + b <= g * g * deltaTime * flightTime;
        }

        static bool IsUnit(Vector3 direction)
        {
            float square = direction.sqrMagnitude;
            return square > 0.99f && square < 1.01f;
        }

        static bool TryLaunch(
            Vector3 delta,
            float speed,
            float gravity,
            double time,
            out Vector3 direction)
        {
            direction = default;
            Vector3 launch = new Vector3(
                delta.x,
                delta.y + 0.5f * gravity * (float)(time * time),
                delta.z);
            float denom = speed * (float)time;
            if (denom <= Epsilon || launch.sqrMagnitude <= Epsilon)
                return false;

            Vector3 scaled = launch / denom;
            float mag = scaled.magnitude;
            if (mag <= Epsilon)
                return false;

            direction = scaled / mag;
            return true;
        }

        static bool TryPositiveTime(double u, out double t)
        {
            t = 0.0;
            if (u <= Epsilon)
                return false;

            t = System.Math.Sqrt(u);
            return t > Epsilon;
        }
    }
}
