using UnityEngine;

namespace RAV.Scripts.Gameplay.Robots
{
    // Shared bounds for articulated motion only. Vehicle movement and network ticks
    // must continue to consume their full simulation time.
    internal static class VehicleMotionSmoothing
    {
        internal static float Step(float dt) => Mathf.Clamp(dt, 0f, .05f);

        internal static float Blend(float response, float dt) =>
            1f - Mathf.Exp(-Mathf.Max(0f, response) * Step(dt));

        internal static float Angle(float current, float target, float response, float degreesPerSecond, float dt)
        {
            float error = Mathf.DeltaAngle(current, target);
            float travel = Mathf.Max(0f, degreesPerSecond) * Step(dt);
            float fraction = Mathf.Abs(error) < .01f ? 1f : Blend(response, dt);
            return current + Mathf.Clamp(error * fraction, -travel, travel);
        }

        internal static Quaternion GroundRotation(Quaternion current, Quaternion target, float response, float dt)
        {
            float angle = Quaternion.Angle(current, target);
            if (angle < .001f) return Quaternion.Slerp(current, target, Blend(response, dt));
            float fraction = Mathf.Min(Blend(response, dt), 95f * Step(dt) / angle);
            return Quaternion.Slerp(current, target, fraction);
        }

        internal static Vector3 Suspension(Vector3 current, Vector3 target, float blend, float dt)
        {
            // Local travel scales with the authored model, including the larger chassis.
            return Vector3.MoveTowards(current, Vector3.Lerp(current, target, blend), 1.2f * Step(dt));
        }
    }
}
