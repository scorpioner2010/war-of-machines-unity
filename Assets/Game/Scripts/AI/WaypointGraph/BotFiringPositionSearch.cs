using System.Collections.Generic;
using RAV.Scripts.Gameplay.Robots;
using UnityEngine;

namespace RAV.Scripts.AI.WaypointGraph
{
    // Searches only connected nodes. BotNavigator still owns the actual route and steering.
    internal sealed class BotFiringPositionSearch
    {
        private const int NodeLimit = 128;
        private const int ProbeLimit = 24;
        private const float RetrySeconds = 0.85f;
        private const float ArrivalDistance = 3f;
        private readonly Queue<(int node, float cost)> _queue = new(NodeLimit);
        private readonly HashSet<int> _seen = new(NodeLimit);
        private VehicleRoot _target;
        private Vector3 _goal;
        private float _nextCheck;
        private bool _hasGoal;

        public void Reset()
        {
            _target = null;
            _hasGoal = false;
            _nextCheck = 0f;
        }

        public bool TryFind(BotCombatTacticContext context, Vector3 aimPoint, BotLineOfFireChecker fire, out Vector3 goal)
        {
            if (context.TargetRoot != _target)
            {
                Reset();
                _target = context.TargetRoot;
            }
            goal = _goal;
            if (_hasGoal && (!HasClearApproach(context, _goal) ||
                             BotCombatTacticSelector.ScorePositionOccupancy(context, _goal) > 0f))
            {
                _hasGoal = false;
            }
            if (context.Now < _nextCheck) return _hasGoal;
            _nextCheck = context.Now + RetrySeconds;
            var self = context.SelfRoot;
            var graph = WaypointGraphRuntime.FindOrCreateForScene(self.gameObject.scene);
            if (!graph || !graph.IsBuilt)
            {
                _hasGoal = false;
                return false;
            }

            var body = self.objectMover ? self.objectMover.controller : null;
            float radius = body ? body.radius * Mathf.Abs(body.transform.lossyScale.x) : 1f;
            float ground = body && body.enabled ? body.bounds.min.y : context.SelfPosition.y;
            float height = Mathf.Max(0.5f, BotCombatUtility.GetAimOrigin(self).y - ground);
            if (_hasGoal && CanShoot(context, fire, _goal, aimPoint, radius, height, out _)) return true;
            _hasGoal = false;

            if ((context.FriendlyBlocksFireLane || context.YieldSpace) && body && body.enabled &&
                TrySideStep(context, graph, fire, body, aimPoint, radius, height, out goal))
            {
                _goal = goal;
                _hasGoal = true;
                return true;
            }

            int start = graph.FindNearestNode(context.SelfPosition);
            if (start < 0) return false;
            _queue.Clear();
            _seen.Clear();
            _queue.Enqueue((start, 0f));
            _seen.Add(start);
            float best = float.PositiveInfinity;
            int probes = 0;
            while (_queue.Count > 0 && probes < ProbeLimit)
            {
                var (id, travel) = _queue.Dequeue();
                var edges = graph.GetNeighbors(id);
                for (int i = 0; i < edges.Count && _seen.Count < NodeLimit; i++)
                {
                    var edge = edges[i];
                    if (_seen.Add(edge.To)) _queue.Enqueue((edge.To, travel + edge.Cost));
                }

                Vector3 point = graph.GetNodePosition(id);
                Vector3 offset = Vector3.ProjectOnPlane(point - context.SelfPosition, Vector3.up);
                if (offset.sqrMagnitude <= ArrivalDistance * ArrivalDistance) continue;
                Vector3 bearing = Vector3.ProjectOnPlane(point - context.TargetPosition, Vector3.up);
                float range = bearing.magnitude;
                if (range < radius * 3f || !HasClearApproach(context, point)) continue;
                // Prefer short moves, little chassis rotation and a side/rear aspect.
                float score = travel + 6f * (1f - Vector3.Dot(offset.normalized, context.SelfForward))
                              + 8f * Mathf.Max(0f, Vector3.Dot(bearing.normalized, context.TargetForward))
                              + 0.35f * Mathf.Max(0f, 28f - range);
                if (score >= best) continue;
                probes++;
                if (!CanShoot(context, fire, point, aimPoint, radius, height, out bool penetrable)) continue;
                if (!penetrable) score += 30f;
                if (score >= best) continue;
                best = score;
                _goal = point;
                _hasGoal = true;
            }
            goal = _goal;
            return _hasGoal;
        }

        private static bool TrySideStep(BotCombatTacticContext context, WaypointGraphRuntime graph,
            BotLineOfFireChecker fire, CharacterController body, Vector3 aim, float radius, float height,
            out Vector3 goal)
        {
            goal = default;
            Vector3 side = Vector3.Cross(Vector3.up, context.TargetPosition - context.SelfPosition).normalized;
            if (Vector3.Dot(side, context.SelfForward) < 0f) side = -side;
            for (int i = 0; i < 4; i++)
            {
                float length = Mathf.Max(14f, 2f * radius + 6f) + (i / 2) * 6f;
                Vector3 direction = (i & 1) == 0 ? side : -side;
                if (!BotTrafficPlanner.CanPass(context.SelfRoot, context.Room, graph, body, direction, length, out var point) ||
                    !HasClearApproach(context, point) ||
                    !CanShoot(context, fire, point, aim, radius, height, out _)) continue;
                goal = point;
                return true;
            }
            return false;
        }

        private static bool HasClearApproach(BotCombatTacticContext context, Vector3 point)
        {
            if (context.Distance < BotCombatTacticSelector.MinimumFiringRange)
            {
                Vector3 away = Vector3.ProjectOnPlane(context.SelfPosition - context.TargetPosition, Vector3.up);
                // A connected side-step can be the only way out of point-blank cover.
                // It must increase range without crossing the enemy on the way.
                return Vector3.Dot(away, point - context.SelfPosition) >= 0f
                       && Vector3.ProjectOnPlane(point - context.TargetPosition, Vector3.up).sqrMagnitude > away.sqrMagnitude;
            }
            return BotCombatTacticSelector.KeepApproachDistance(context.SelfPosition, context.TargetPosition, point) == point;
        }

        private static bool CanShoot(BotCombatTacticContext context, BotLineOfFireChecker fire,
            Vector3 point, Vector3 aimPoint, float radius, float height, out bool penetrable)
        {
            penetrable = false;
            var delta = point - context.SelfPosition;
            delta.y = 0f;
            if (delta.sqrMagnitude <= ArrivalDistance * ArrivalDistance) return false;
            if (BotCombatTacticSelector.ScorePositionOccupancy(context, point) > 0f ||
                BotCombatTacticSelector.HasFriendlyFireLaneBlocker(context.Room, context.SelfRoot,
                    context.TargetRoot, point, context.TargetPosition)) return false;
            const int obstacleMask = 1 << 8;
            if (Physics.CheckSphere(point + Vector3.up * radius, radius, obstacleMask, QueryTriggerInteraction.Ignore))
                return false;
            Vector3 origin = point + Vector3.up * height;
            bool clear = fire.TryEvaluateLane(origin, context.SelfRoot, aimPoint, context.TargetRoot,
                context.Settings, out penetrable);
            // During reload, only give up an open lane for a better armor angle.
            return clear && (context.YieldSpace || penetrable || !context.HasLineOfFire || context.FriendlyBlocksFireLane);
        }
    }
}
