using UnityEngine;

namespace RAV.Scripts.Gameplay.Robots
{
    // CharacterController treats shallow faces on every layer as walkable slopes.
    // Sweep the lower chassis before Move so an Obstacle acts like a wall, even on a ramp.
    public static class VehicleObstacleMotion
    {
        private const int ObstacleMask = 1 << 8;

        public static bool Constrain(CharacterController body, ref Vector3 displacement)
        {
            var horizontal = new Vector3(displacement.x, 0f, displacement.z);
            float distance = horizontal.magnitude;
            if (distance < .00001f) return false;

            var bounds = body.bounds;
            float radius = bounds.extents.x;
            if (radius <= 0f) return false;

            // Keep the cast inside the body so it can still detect a contact at the skin.
            float probeRadius = radius * .75f;
            float margin = radius - probeRadius + body.skinWidth + .04f;
            var origin = bounds.center;
            origin.y = bounds.min.y + probeRadius;
            var direction = horizontal / distance;
            if (!Physics.SphereCast(origin, probeRadius, direction, out var hit,
                    distance + margin, ObstacleMask, QueryTriggerInteraction.Ignore))
                return false;

            var normal = hit.normal;
            normal.y = 0f;
            normal.Normalize();
            float into = -Vector3.Dot(direction, normal);
            if (into <= 0f) return false;

            // Retain wall-parallel movement, gravity and the ability to reverse away.
            float blocked = distance - Mathf.Max(0f, hit.distance - margin);
            if (blocked <= 0f) return false;
            displacement += normal * (blocked * into);
            return true;
        }
    }
}
