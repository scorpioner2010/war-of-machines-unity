using RAV.Scripts.Gameplay.Robots;
using RAV.Scripts.Networking.Lobby;
using UnityEngine;

namespace RAV.Scripts.AI.WaypointGraph
{
    // Per navigator. The shared waypoint graph never contains transient robot positions.
    internal sealed class BotTrafficPlanner
    {
        private const float Buffer = 1.65f;
        private const float Horizon = 1.15f;
        private VehicleRoot _passing;
        private Vector3 _passSide;
        private float _commitUntil;
        private float _waitingSince = -1f;

        public void Reset()
        {
            _passing = null;
            _commitUntil = 0f;
            _waitingSince = -1f;
        }

        internal static float Radius(VehicleRoot root)
        {
            var body = root && root.objectMover ? root.objectMover.controller : null;
            return body && body.enabled ? body.bounds.extents.x : 1f;
        }

        private static Vector3 Velocity(VehicleRoot root)
        {
            var mover = root.objectMover;
            return mover ? mover.transform.forward * mover.CurrentForwardSpeed : Vector3.zero;
        }

        // Closest approach over the reaction window. Reject vehicles already separating.
        internal static bool Conflict(Vector3 offset, Vector3 relativeVelocity, float clearance, out float time)
        {
            offset.y = relativeVelocity.y = 0f;
            float closing = -Vector3.Dot(offset, relativeVelocity);
            time = Mathf.Min(Horizon, closing / Mathf.Max(.001f, relativeVelocity.sqrMagnitude));
            return closing > 0f && (offset + relativeVelocity * time).sqrMagnitude < clearance * clearance;
        }

        public Vector3 Steer(VehicleRoot self, ServerRoom room, WaypointGraphRuntime graph,
            Vector3 route, float lookahead, float now, out float throttle)
        {
            throttle = 1f;
            var body = self.objectMover ? self.objectMover.controller : null;
            if (!body || !body.enabled || room == null || lookahead <= 0f) return route;

            var position = body.bounds.center;
            float radius = body.bounds.extents.x;
            Vector3 forward = body.transform.forward;
            forward.y = 0f;
            forward.Normalize();
            float speed = Mathf.Max(0f, self.objectMover.CurrentForwardSpeed);
            float cruise = Mathf.Max(6f, speed);
            float nearest = float.PositiveInfinity;
            VehicleRoot blocker = null;
            Vector3 offset = default;
            float clearance = 0f;
            float leaderSpeed = 0f;
            var players = room.GetPlayers();
            for (int i = 0; i < players.Count; i++)
            {
                var other = players[i]?.playerRoot;
                if (!LiveNeighbor(self, other)) continue;
                var otherBody = other.objectMover.controller;
                var delta = otherBody.bounds.center - position;
                if (Mathf.Abs(delta.y) >= body.bounds.extents.y + otherBody.bounds.extents.y) continue;
                delta.y = 0f;
                float safe = radius + otherBody.bounds.extents.x + Buffer;
                float scan = safe + lookahead + cruise * Horizon;
                if (delta.sqrMagnitude > scan * scan) continue;
                Vector3 velocity = Velocity(other);
                float ahead = Vector3.Dot(delta, route);
                float gap = delta.magnitude - safe;
                // Brake along the actual chassis heading even while pivoting onto a new route.
                if (Vector3.Dot(delta, forward) > 0f &&
                    Conflict(delta, velocity - forward * cruise, safe, out _))
                {
                    float closing = Mathf.Max(0f, speed - Vector3.Dot(velocity, forward));
                    // Slow early enough for the chassis to brake at its current speed.
                    float limit = Mathf.InverseLerp(.6f + closing * .3f, 5f + closing * .8f, gap);
                    throttle = Mathf.Min(throttle, limit);
                }
                if (ahead <= 0f || ahead > scan) continue;
                bool conflict = Conflict(delta, velocity - route * cruise, safe, out float time);
                bool inLane = delta.sqrMagnitude - ahead * ahead < safe * safe;
                if (!conflict && (!inLane || gap > lookahead)) continue;
                float priority = gap + (conflict ? time * 2f : 3f);
                if (other == _passing && now < _commitUntil) priority -= 2f;
                if (priority >= nearest) continue;
                nearest = priority;
                blocker = other;
                offset = delta;
                clearance = safe;
                leaderSpeed = Vector3.Dot(velocity, route);
            }

            if (!blocker)
            {
                Reset();
                return route;
            }

            float roomAhead = offset.magnitude - clearance;
            bool following = leaderSpeed > 1f && Vector3.Dot(Velocity(blocker).normalized, route) > .8f;
            if (following && roomAhead > -.5f)
            {
                // Match a moving column instead of darting around every slower vehicle.
                // Match world speed. Identical inputs on a scout and a heavy chassis
                // produce very different velocities, especially with scaled vehicles.
                float desiredSpeed = leaderSpeed + (roomAhead - 2f) / Horizon;
                float speedLimit = Mathf.Max(.01f, self.objectMover.ForwardSpeedLimit);
                throttle = Mathf.Min(throttle, Mathf.Clamp01(desiredSpeed / speedLimit));
                _waitingSince = -1f;
                return route;
            }

            var right = Vector3.Cross(Vector3.up, route);
            float lateral = Vector3.Dot(offset, right);
            float sign = lateral > .6f ? -1f : 1f;
            if (blocker == _passing && now < _commitUntil)
                sign = Vector3.Dot(_passSide, right) >= 0f ? 1f : -1f;

            // Steer tangent to the clearance circle. Even bumper-to-bumper the
            // first move can be a pivot into a clear lane alongside the blocker.
            Vector3 radial = offset.normalized;
            Vector3 across = Vector3.Cross(Vector3.up, radial);
            float sine = Mathf.Clamp01((clearance + .25f) / offset.magnitude);
            float cosine = Mathf.Sqrt(1f - sine * sine);
            float travel = Mathf.Clamp(offset.magnitude * cosine + radius, radius + 1f, 13f);
            for (int side = 0; side < 2; side++, sign = -sign)
            {
                Vector3 heading = radial * cosine + across * (sign * sine);
                if (Vector3.Dot(route, heading) < -.1f) continue;
                if (!CanPass(self, room, graph, body, heading, travel)) continue;
                if (_passing != blocker || now >= _commitUntil || side != 0)
                {
                    _passing = blocker;
                    _passSide = right * sign;
                    _commitUntil = now + 1.35f;
                }
                _waitingSince = -1f;
                return heading;
            }

            // Yield in a bottleneck. Allow the navigator to replan if the queue stops moving.
            if (_waitingSince < 0f) _waitingSince = now;
            throttle = Mathf.Min(throttle, Mathf.InverseLerp(1.5f, 6f, roomAhead));
            return route;
        }

        public bool Waiting(float now) => _waitingSince >= 0f && now - _waitingSince < 1.5f;

        private static bool LiveNeighbor(VehicleRoot self, VehicleRoot other)
        {
            return other && other != self && other.objectMover && other.objectMover.controller &&
                   other.objectMover.controller.enabled && (!other.health || !other.health.IsDead);
        }

        internal static bool CanPass(VehicleRoot self, ServerRoom room, WaypointGraphRuntime graph,
            CharacterController body, Vector3 direction, float length) =>
            CanPass(self, room, graph, body, direction, length, out _);

        internal static bool CanPass(VehicleRoot self, ServerRoom room, WaypointGraphRuntime graph,
            CharacterController body, Vector3 direction, float length, out Vector3 destination)
        {
            destination = default;
            var bounds = body.bounds;
            Vector3 origin = bounds.center;
            origin.y = bounds.min.y;
            Vector3 goal = origin + direction * length;
            float radius = bounds.extents.x;
            if (!Physics.Raycast(goal + Vector3.up * (length + 2f), Vector3.down, out var hit,
                    length * 2f + 4f, 1 << 3, QueryTriggerInteraction.Ignore)) return false;
            Vector3 lift = Vector3.up * radius;
            if (Physics.CheckCapsule(origin + lift, hit.point + lift, radius * .98f, 1 << 8,
                    QueryTriggerInteraction.Ignore) || !graph.HasGroundAlong(origin, hit.point)) return false;

            var players = room.GetPlayers();
            for (int i = 0; i < players.Count; i++)
            {
                var other = players[i]?.playerRoot;
                if (!LiveNeighbor(self, other)) continue;
                Vector3 delta = other.objectMover.controller.bounds.center - bounds.center;
                delta.y = 0f;
                float along = Vector3.Dot(delta, direction);
                if (along <= 0f) continue;
                float clearance = radius + Radius(other) + .25f;
                if ((delta - direction * Mathf.Min(length, along)).sqrMagnitude < clearance * clearance)
                    return false;
            }
            destination = hit.point;
            return true;
        }
    }
}
