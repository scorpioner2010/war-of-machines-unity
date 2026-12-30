using System.Collections.Generic;
using RAV.Scripts.Diagnostics;
using RAV.Scripts.Gameplay.Robots;
using RAV.Scripts.Networking.Lobby;
using RAV.Scripts.Server;
using RAV.Scripts.World.Spawns;
using UnityEngine;

namespace RAV.Scripts.AI.WaypointGraph
{
    public sealed class BotNavigator : MonoBehaviour
    {
        private int _wreckRevision;
        private const float FailedRepathBackoffSeconds = 2f;
        private const float MinimumPivotProgressDegrees = 4f;
        private const int ProximityDirectionCount = 8;
        private const int ProximityVerticalRayCount = 3;
        private const int ProximityRaycastBufferSize = 32;
        private const string DeathDebrisLayerName = "Chassis";
        private static int _deathDebrisLayer = int.MinValue;
        private static readonly Vector3[] ProximityDirections =
        {
            Vector3.forward,
            Vector3.back,
            Vector3.right,
            Vector3.left,
            new Vector3(1f, 0f, 1f).normalized,
            new Vector3(-1f, 0f, 1f).normalized,
            new Vector3(1f, 0f, -1f).normalized,
            new Vector3(-1f, 0f, -1f).normalized
        };

        [SerializeField] private Transform target;
        [SerializeField] private bool drawDebugGizmos = true;

        private readonly List<int> _path = new List<int>(32);
        private readonly RaycastHit[] _proximityRaycastBuffer = new RaycastHit[ProximityRaycastBufferSize];
        private readonly BotTrafficPlanner _traffic = new();
        private VehicleRoot _vehicleRoot;
        private ServerRoom _room;
        private WaypointGraphRuntime _graph;
        private WaypointAStarPathfinder _pathfinder;
        private IBotInputReceiver _inputReceiver;
        private int _pathIndex;
        private int _destinationNodeId = -1;
        private Vector3 _targetPosition;
        private Vector3 _pathTargetPosition;
        private Vector3 _lastProgressPosition;
        private float _lastProgressYaw;
        private float _stationaryTurn;
        private float _nextTickTime;
        private float _nextRepathTime;
        private float _nextStuckCheckTime;
        private float _unstickUntilTime;
        private float _nextFallbackInputChangeTime;
        private float _nextProximityScanTime;
        private float _smoothedTurnInput;
        private float _lastTurnSign;
        private float _lastTurnTime;
        private float _lastSteeringSampleTime;
        private float _turnBias = 1f;
        private Vector3 _desiredTravelDirection;
        private Vector3 _proximityAvoidance;
        private int[] _nodeVisitCounts = System.Array.Empty<int>();
        private int _lastVisitedNodeId = -1;
        private float _lastDesiredTravelDirectionTime;
        private bool _hasExplicitTarget;
        private bool _hasExplicitPositionTarget;
        private bool _hasDesiredTravelDirection;
        private bool _isPivotTurning;
        private bool _isUnsticking;
        private bool _isInitialized;
        private bool _movementSuppressed;
        private bool _opening;
        private int _openingAttempts;
        private Vector3 _openingGoal;

        public Vector2 CurrentMovementInput { get; private set; }

        private void Awake()
        {
            _turnBias = Random.value < 0.5f ? -1f : 1f;
        }

        public void Initialize(VehicleRoot vehicleRoot, ServerRoom room, WaypointGraphRuntime graph)
        {
            _traffic.Reset();
            _vehicleRoot = vehicleRoot;
            _room = room;
            _graph = graph;
            _pathfinder = graph != null ? new WaypointAStarPathfinder(graph) : null;
            _inputReceiver = vehicleRoot != null ? vehicleRoot.inputManager as IBotInputReceiver : null;
            _isInitialized = true;
            enabled = true;
            _isUnsticking = false;
            ClearPath();
            ClearDesiredTravelDirection();

            float now = Time.time;
            BotWanderSettings settings = ServerSettings.GetBotWander();
            _nextTickTime = now + Random.Range(0f, settings.thinkInterval);
            _nextRepathTime = now + Random.Range(0f, settings.repathCooldown);
            _nextStuckCheckTime = now + Random.Range(0.1f, settings.stuckCheckInterval);
            _nextProximityScanTime = now + Random.Range(0f, settings.proximityScanInterval);
            ResetSteeringSmoothing();
            _proximityAvoidance = Vector3.zero;
            CurrentMovementInput = Vector2.zero;
            InitializeExplorationMemory();
            _lastProgressPosition = GetMovePosition();
            _opening = false;
            _openingAttempts = 0;
            if (_vehicleRoot && _graph && _graph.IsBuilt && settings.exploreUnvisitedNodes &&
                MatchSpawnOrientationResolver.TryGetMapCenter(_vehicleRoot.gameObject.scene, out var center))
            {
                // Spread both teams across the map's middle without reading enemy positions.
                Vector3 advance = Vector3.ProjectOnPlane(center - _lastProgressPosition, Vector3.up);
                if (advance.sqrMagnitude > 80f * 80f)
                {
                    _openingGoal = center;
                    _opening = true;
                }
            }
        }

        // Read the existing server navigation intent. No global table or stale reservations
        // after holding, changing targets, quitting a match or recycling a vehicle.
        internal bool TryGetDestination(out Vector3 destination)
        {
            destination = _targetPosition;
            if (!_isInitialized || !isActiveAndEnabled || _movementSuppressed) return false;
            if (_hasExplicitPositionTarget) return true;
            if (!_graph || !_graph.IsBuilt || _destinationNodeId < 0 || _path.Count == 0) return false;
            destination = _graph.GetNodePosition(_destinationNodeId);
            return true;
        }

        public void SetTarget(Transform newTarget)
        {
            target = newTarget;
            _hasExplicitPositionTarget = false;
            _hasExplicitTarget = target != null;
            ResetSteeringSmoothing();
            ResetProgressTracking();
            ClearPath();
            _nextRepathTime = 0f;
        }

        public void SetTargetPosition(Vector3 position)
        {
            _opening = false;
            target = null;
            _targetPosition = position;
            _hasExplicitPositionTarget = true;
            _hasExplicitTarget = true;
            ResetSteeringSmoothing();
            ResetProgressTracking();
            ClearPath();
            _nextRepathTime = 0f;
        }

        public void UpdateTargetPosition(Vector3 position)
        {
            target = null;
            _targetPosition = position;
            _hasExplicitPositionTarget = true;
            _hasExplicitTarget = true;
            // Moving targets can be updated every combat tick. Keep following the
            // current route until the goal has actually moved out of its corridor.
            if (_path.Count > 0 && HasTargetMovedEnough(ServerSettings.GetBotWander()))
            {
                ClearPath();
                _nextRepathTime = 0f;
            }
        }

        public void SetMovementSuppressed(bool suppressed)
        {
            if (_movementSuppressed == suppressed)
            {
                return;
            }

            _traffic.Reset();
            _movementSuppressed = suppressed;
            ResetProgressTracking();
            if (_movementSuppressed)
            {
                _isPivotTurning = false;
                ResetSteeringSmoothing();
                ClearDesiredTravelDirection();
                ApplyInput(0f, 0f);
            }
        }

        public bool TryGetDesiredTravelDirection(out Vector3 direction, float maxAgeSeconds)
        {
            direction = _desiredTravelDirection;
            if (!_hasDesiredTravelDirection)
            {
                return false;
            }

            if (maxAgeSeconds > 0f && Time.time - _lastDesiredTravelDirectionTime > maxAgeSeconds)
            {
                return false;
            }

            direction.y = 0f;
            if (direction.sqrMagnitude <= 0.0001f)
            {
                return false;
            }

            direction.Normalize();
            return true;
        }

        public void Stop()
        {
            _traffic.Reset();
            _isInitialized = false;
            _movementSuppressed = false;
            _isPivotTurning = false;
            ResetSteeringSmoothing();
            ClearDesiredTravelDirection();
            ApplyInput(0f, 0f);
            ClearPath();
            enabled = false;
        }

        private void FixedUpdate()
        {
            if (!_isInitialized || !IsServerReady())
            {
                return;
            }

            using (ProfileScope.Measure("Server.BotNavigator.FixedUpdate", DiagnosticsCategories.Ai))
            {
                if (_vehicleRoot.health != null && _vehicleRoot.health.IsDead)
                {
                    Stop();
                    return;
                }

                float now = Time.time;
                BotWanderSettings settings = ServerSettings.GetBotWander();
                if (_movementSuppressed)
                {
                    // A firing hold must not be broken by a passing robot or debris.
                    ApplyInput(0f, 0f);
                    return;
                }

                if (now < _nextTickTime)
                {
                    return;
                }

                _nextTickTime = now + settings.thinkInterval;
                TrackVisitedNode();
                if (_wreckRevision != WreckObstacle.Revision)
                {
                    _wreckRevision = WreckObstacle.Revision;
                    if (PathHitsWreck())
                    {
                        ClearPath();
                        _nextRepathTime = now;
                    }
                }

                if (_graph == null || !_graph.IsBuilt || _pathfinder == null)
                {
                    TickFallbackWander(settings, now);
                    return;
                }

                if (_isUnsticking)
                {
                    if (now < _unstickUntilTime)
                    {
                        return;
                    }

                    _isUnsticking = false;
                    ClearPath();
                }

                if (_path.Count > 0 && now >= _nextStuckCheckTime && TryStartUnstick(settings, now))
                {
                    return;
                }

                if (target != null)
                {
                    _targetPosition = target.position;
                    _hasExplicitTarget = true;
                }
                else if (!_hasExplicitPositionTarget)
                {
                    _hasExplicitTarget = false;
                }

                if (_hasExplicitTarget && _path.Count > 0 && HasTargetMovedEnough(settings))
                {
                    ClearPath();
                }

                if (_path.Count == 0 || (!_hasExplicitTarget && _pathIndex >= _path.Count))
                {
                    using (ProfileScope.Measure("Server.BotNavigator.Repath", DiagnosticsCategories.Ai))
                    {
                        Repath(settings, now);
                    }
                }

                FollowPath(settings, now);
            }
        }

        private bool IsServerReady()
        {
            return _vehicleRoot != null
                   && _vehicleRoot.IsServerInitialized
                   && _vehicleRoot.inputManager != null
                   && _inputReceiver != null;
        }

        private int NearestFreeNode(Vector3 position, int original, float radius)
        {
            int nearest = -1;
            float best = float.PositiveInfinity;
            for (int i = 0; i < _graph.NodeCount; i++)
            {
                Vector3 node = _graph.GetNodePosition(i);
                float distance = (position - node).sqrMagnitude;
                if (distance >= best || !_graph.AreConnected(original, i) ||
                    WreckObstacle.Blocks(gameObject.scene.handle, node, node, radius)) continue;
                nearest = i;
                best = distance;
            }
            return nearest;
        }

        private bool PathHitsWreck()
        {
            if (!_graph || !_graph.IsBuilt) return false;
            var from = GetMovePosition();
            float radius = BotTrafficPlanner.Radius(_vehicleRoot);
            for (int i = Mathf.Max(0, _pathIndex); i < _path.Count; i++)
            {
                var to = _graph.GetNodePosition(_path[i]);
                if (WreckObstacle.Blocks(gameObject.scene.handle, from, to, radius)) return true;
                from = to;
            }
            return false;
        }

        private void Repath(BotWanderSettings settings, float now)
        {
            if (now < _nextRepathTime)
            {
                return;
            }

            _nextRepathTime = now + settings.repathCooldown;

            var body = _vehicleRoot.objectMover ? _vehicleRoot.objectMover.controller : null;
            bool recover = body && body.enabled && _graph.BelowDriveableSurface(body.bounds.min.y);
            int startNodeId = recover
                ? _graph.FindBankEntry(body.bounds.center - Vector3.up * body.bounds.extents.y, body.bounds.extents.x)
                : _graph.FindNearestNode(GetMovePosition());
            if (recover && startNodeId < 0)
                startNodeId = _graph.FindNearestNode(GetMovePosition());
            int goalNodeId = _hasExplicitTarget
                ? _graph.FindNearestReachableNode(_targetPosition, startNodeId)
                : PickRandomDestinationNode(startNodeId, settings);

            if (startNodeId < 0 || goalNodeId < 0)
            {
                ClearPath();
                _nextRepathTime = now + Mathf.Max(settings.repathCooldown, FailedRepathBackoffSeconds);
                return;
            }

            float clearance = BotTrafficPlanner.Radius(_vehicleRoot);
            int scene = _graph.gameObject.scene.handle;
            if (WreckObstacle.Blocks(scene, _graph.GetNodePosition(startNodeId), _graph.GetNodePosition(startNodeId), clearance))
                startNodeId = NearestFreeNode(GetMovePosition(), startNodeId, clearance);
            if (WreckObstacle.Blocks(scene, _graph.GetNodePosition(goalNodeId), _graph.GetNodePosition(goalNodeId), clearance))
                goalNodeId = NearestFreeNode(_graph.GetNodePosition(goalNodeId), goalNodeId, clearance);
            if (!_pathfinder.FindPath(startNodeId, goalNodeId, _path, clearance))
            {
                ClearPath();
                _nextRepathTime = now + Mathf.Max(settings.repathCooldown, FailedRepathBackoffSeconds);
                return;
            }

            _destinationNodeId = goalNodeId;
            _pathTargetPosition = _hasExplicitTarget ? _targetPosition : _graph.GetNodePosition(goalNodeId);
            // Drive to the bank first. Skipping it can steer directly into the bridge wall.
            _pathIndex = !recover && (_path.Count > 1 || _hasExplicitTarget) ? 1 : 0;
            // A detour may leave us on the far side of a corner from the next node.
            if (_pathIndex == 1 && _path.Count > 1 && !CanEnterEdge(_path[1])) _pathIndex = 0;
        }

        private bool HasTargetMovedEnough(BotWanderSettings settings)
        {
            Vector3 moved = _targetPosition - _pathTargetPosition;
            moved.y = 0f;
            float targetRepathDistance = settings.targetRepathDistance;
            return moved.sqrMagnitude >= targetRepathDistance * targetRepathDistance;
        }

        private Vector3 OpeningGoal(Vector3 center)
        {
            // Sort the completed roster by spawn side, not object id. Parallel lanes
            // avoid sending vehicles on opposite sides across one another at spawn.
            Vector3 origin = GetMovePosition();
            Vector3 advance = Vector3.ProjectOnPlane(center - origin, Vector3.up);
            Vector3 flank = Mathf.Abs(advance.z) >= Mathf.Abs(advance.x) ? Vector3.right : Vector3.forward;
            int rank = 0, count = 1;
            if (_room != null)
            {
                foreach (var player in _room.GetPlayers())
                {
                    var other = player?.playerRoot;
                    if (!other || other == _vehicleRoot || !other.objectMover ||
                        !BotCombatTacticSelector.IsFriendly(_vehicleRoot, other, player)) continue;
                    float side = Vector3.Dot(BotCombatUtility.GetMovePosition(other) - origin, flank);
                    if (side < 0f || (side == 0f && other.GetInstanceID() < _vehicleRoot.GetInstanceID())) rank++;
                    count++;
                }
            }
            float width = Mathf.Min(95f, advance.magnitude * .42f);
            float lane = count == 1 ? 0f : 2f * rank / (count - 1) - 1f;
            return center + flank * (lane * width) + advance.normalized * 18f;
        }

        private int PickRandomDestinationNode(int startNodeId, BotWanderSettings settings)
        {
            if (_opening && startNodeId >= 0)
            {
                if (_openingAttempts == 0) _openingGoal = OpeningGoal(_openingGoal);
                // A short reverse at spawn should not discard the opening objective.
                var advance = Vector3.ProjectOnPlane(_openingGoal - GetMovePosition(), Vector3.up);
                if (advance.sqrMagnitude > 25f * 25f && _openingAttempts < 4)
                {
                    float lateral = _openingAttempts == 0 ? 0f : _turnBias * (12f + 8f * _openingAttempts);
                    _openingAttempts++;
                    var goal = _openingGoal + Vector3.Cross(Vector3.up, advance.normalized) * lateral;
                    int destination = _graph.FindNearestReachableNode(goal, startNodeId);
                    if (destination >= 0 && destination != startNodeId) return destination;
                }
                _opening = false;
            }
            int fallbackNodeId = _graph.GetRandomNodeId();
            if (!_graph.AreConnected(startNodeId, fallbackNodeId))
                fallbackNodeId = _graph.FindNearestReachableNode(_graph.GetNodePosition(fallbackNodeId), startNodeId);
            if (startNodeId < 0 || !settings.exploreUnvisitedNodes || _nodeVisitCounts.Length != _graph.NodeCount)
            {
                return fallbackNodeId;
            }

            Vector3 startPosition = _graph.GetNodePosition(startNodeId);
            float minDestinationDistance = GetScaledWorldDistance(settings.minDestinationDistance);
            float minDistanceSqr = minDestinationDistance * minDestinationDistance;

            int destinationNodeId = FindExplorationDestination(
                startNodeId,
                startPosition,
                minDistanceSqr,
                settings,
                onlyUnvisited: true,
                requireMinimumDistance: true);
            if (destinationNodeId >= 0)
            {
                return destinationNodeId;
            }

            destinationNodeId = FindExplorationDestination(
                startNodeId,
                startPosition,
                minDistanceSqr,
                settings,
                onlyUnvisited: false,
                requireMinimumDistance: true);
            if (destinationNodeId >= 0)
            {
                return destinationNodeId;
            }

            destinationNodeId = FindExplorationDestination(
                startNodeId,
                startPosition,
                minDistanceSqr,
                settings,
                onlyUnvisited: true,
                requireMinimumDistance: false);
            return destinationNodeId >= 0 ? destinationNodeId : fallbackNodeId;
        }

        private int FindExplorationDestination(
            int startNodeId,
            Vector3 startPosition,
            float minDistanceSqr,
            BotWanderSettings settings,
            bool onlyUnvisited,
            bool requireMinimumDistance)
        {
            int bestNodeId = -1;
            float bestScore = float.PositiveInfinity;
            for (int nodeId = 0; nodeId < _graph.NodeCount; nodeId++)
            {
                if (nodeId == startNodeId || !_graph.AreConnected(startNodeId, nodeId))
                {
                    continue;
                }

                int visitCount = _nodeVisitCounts[nodeId];
                if (onlyUnvisited && visitCount > 0)
                {
                    continue;
                }

                Vector3 delta = _graph.GetNodePosition(nodeId) - startPosition;
                delta.y = 0f;
                bool isFarEnough = delta.sqrMagnitude >= minDistanceSqr;
                if (requireMinimumDistance && !isFarEnough)
                {
                    continue;
                }

                float score = visitCount * settings.explorationVisitedPenalty;
                if (!isFarEnough)
                {
                    score += settings.explorationVisitedPenalty;
                }

                score += Random.value * Mathf.Max(1f, settings.destinationPickAttempts);
                if (score < bestScore)
                {
                    bestScore = score;
                    bestNodeId = nodeId;
                }
            }

            return bestNodeId;
        }

        private void FollowPath(BotWanderSettings settings, float now)
        {
            // A short firing sidestep can lie between graph nodes. Routing through
            // the nearest node first can turn a clear lateral move back into traffic.
            Vector3 position = GetMovePosition();
            if (_hasExplicitPositionTarget &&
                Vector3.ProjectOnPlane(_targetPosition - position, Vector3.up).sqrMagnitude <= 18f * 18f &&
                TryFollowExplicitTargetPosition(position, settings, true)) return;

            if (_path.Count == 0)
            {
                ClearDesiredTravelDirection();
                ApplyInput(0f, 0f);
                return;
            }

            if (_pathIndex >= _path.Count)
            {
                if (TryFollowExplicitTargetPosition(position, settings))
                {
                    return;
                }

                ClearDesiredTravelDirection();
                ApplyInput(0f, 0f);
                return;
            }

            AdvancePathIndex(position, settings);

            if (_pathIndex >= _path.Count)
            {
                if (TryFollowExplicitTargetPosition(position, settings))
                {
                    return;
                }

                ClearPath();
                Repath(settings, now);
                return;
            }

            AdvanceAlongClearCorridor(position);
            Vector3 waypointPosition = _graph.GetNodePosition(_path[_pathIndex]);
            Vector3 toWaypoint = waypointPosition - position;
            toWaypoint.y = 0f;
            float waypointDistance = toWaypoint.magnitude;
            if (waypointDistance <= 0.001f)
            {
                ClearDesiredTravelDirection();
                ApplyInput(0f, 0f);
                return;
            }

            Vector3 direction = toWaypoint / waypointDistance;
            // Look into the next edge on gentle bends without cutting blind corners.
            if (_pathIndex + 1 < _path.Count && waypointDistance < settings.waypointApproachSlowDistance)
            {
                Vector3 next = _graph.GetNodePosition(_path[_pathIndex + 1]) - waypointPosition;
                next.y = 0f;
                next.Normalize();
                if (Vector3.Dot(direction, next) > 0.5f)
                {
                    float blend = Mathf.InverseLerp(settings.waypointApproachSlowDistance,
                        settings.waypointReachDistance, waypointDistance);
                    direction = Vector3.Lerp(direction, next, blend * 0.5f).normalized;
                    // Preserve cruising speed between closely spaced nodes on the same run.
                    waypointDistance += Vector3.Distance(waypointPosition, _graph.GetNodePosition(_path[_pathIndex + 1]));
                }
            }

            FollowRoute(position, direction, waypointDistance, settings);
        }

        private void AdvanceAlongClearCorridor(Vector3 position)
        {
            var mover = _vehicleRoot.objectMover;
            if (!mover || !mover.controller || !mover.controller.enabled) return;
            var body = mover.controller;
            float radius = body.radius * Mathf.Abs(body.transform.lossyScale.x);
            position.y = body.bounds.min.y;
            // Never shortcut across a ridge or through a corner narrower than the chassis.
            int last = Mathf.Min(_path.Count - 1, _pathIndex + 6);
            for (int i = last; i > _pathIndex; i--)
            {
                Vector3 goal = _graph.GetNodePosition(_path[i]);
                Vector3 delta = goal - position;
                if (delta.sqrMagnitude > 26f * 26f || delta.sqrMagnitude < 4f) continue;
                bool followsGround = true;
                for (int j = _pathIndex; j < i; j++)
                {
                    Vector3 node = _graph.GetNodePosition(_path[j]);
                    float t = Mathf.Clamp01(Vector3.Dot(node - position, delta) / delta.sqrMagnitude);
                    Vector3 error = node - (position + delta * t);
                    if (Mathf.Abs(error.y) > 1.6f || error.sqrMagnitude > 6f * 6f)
                    {
                        followsGround = false;
                        break;
                    }
                }
                if (!followsGround) continue;
                var lift = Vector3.up * radius;
                if (Physics.CheckCapsule(position + lift, goal + lift, radius, 1 << 8, QueryTriggerInteraction.Ignore))
                    continue;
                if (!_graph.HasGroundAlong(position, goal)) continue;
                _pathIndex = i;
                return;
            }
        }

        private bool TryFollowExplicitTargetPosition(Vector3 position, BotWanderSettings settings, bool shortcut = false)
        {
            if (!_hasExplicitTarget)
            {
                return false;
            }

            Vector3 toTarget = _targetPosition - position;
            toTarget.y = 0f;
            float targetDistance = toTarget.magnitude;
            float waypointReachDistance = settings.waypointReachDistance;
            if (targetDistance <= Mathf.Max(waypointReachDistance, 0.05f))
            {
                ClearDesiredTravelDirection();
                ApplyInput(0f, 0f);
                return true;
            }

            // A tactical goal may be across water or inside a building beyond the last node.
            // Remain on the reachable side until combat supplies a new destination.
            var mover = _vehicleRoot.objectMover;
            if (mover && mover.controller && mover.controller.enabled)
            {
                var body = mover.controller;
                position.y = body.bounds.min.y;
                float radius = body.bounds.extents.x;
                Vector3 goal = _targetPosition;
                if (shortcut && _graph.BelowDriveableSurface(position.y)) return false;
                if (targetDistance > 26f
                    || !Physics.Raycast(goal + Vector3.up * 2f, Vector3.down, out var ground,
                        body.bounds.size.y + 4f, 1 << 3, QueryTriggerInteraction.Ignore)
                    || !_graph.HasGroundAlong(position, ground.point)
                    || Physics.CheckCapsule(position + Vector3.up * radius,
                        ground.point + Vector3.up * radius, radius, 1 << 8, QueryTriggerInteraction.Ignore))
                {
                    if (shortcut) return false;
                    ClearDesiredTravelDirection();
                    ApplyInput(0f, 0f);
                    return true;
                }
            }

            FollowRoute(position, toTarget / targetDistance, targetDistance, settings);
            return true;
        }

        private void FollowRoute(Vector3 position, Vector3 route, float distance, BotWanderSettings settings)
        {
            // The turret follows the route, not short-lived collision corrections.
            SetDesiredTravelDirection(route);
            RefreshProximityAvoidance(position, settings, Time.time);
            Vector3 desired = SteerAroundObstacles(route, _proximityAvoidance * settings.proximityAvoidanceWeight);
            // Tune anticipation without ever shrinking a chassis footprint.
            float lookahead = GetScaledWorldDistance(settings.dynamicAvoidanceRadius)
                              * Mathf.Clamp(settings.dynamicAvoidanceWeight / .65f, 0f, 2f);
            desired = _traffic.Steer(_vehicleRoot, _room, _graph, desired, lookahead, Time.time, out float throttle);
            ApplyDirectionInput(desired, distance, settings, throttle);
        }

        private static Vector3 SteerAroundObstacles(Vector3 route, Vector3 avoidance)
        {
            // A local obstacle must never reverse the destination or force a U-turn.
            Vector3 lateral = avoidance - route * Vector3.Dot(route, avoidance);
            return (route + Vector3.ClampMagnitude(lateral, 0.8f)).normalized;
        }

        private bool CanEnterEdge(int node)
        {
            var mover = _vehicleRoot.objectMover;
            if (!mover || !mover.controller || !mover.controller.enabled) return true;
            var bounds = mover.controller.bounds;
            float radius = bounds.extents.x;
            var start = bounds.center - Vector3.up * bounds.extents.y;
            var goal = _graph.GetNodePosition(node);
            var lift = Vector3.up * radius;
            return !Physics.CheckCapsule(start + lift, goal + lift, radius * .98f, 1 << 8,
                QueryTriggerInteraction.Ignore) && _graph.HasGroundAlong(start, goal);
        }

        private void AdvancePathIndex(Vector3 position, BotWanderSettings settings)
        {
            // Graph distances are authored in world metres, independent of vehicle scale.
            float waypointReachDistance = settings.waypointReachDistance;
            float waypointPassDistance = settings.waypointPassDistance;
            if (_vehicleRoot != null && _vehicleRoot.objectMover != null)
            {
                float step = Mathf.Abs(_vehicleRoot.objectMover.CurrentForwardSpeed) * settings.thinkInterval;
                waypointPassDistance = Mathf.Max(waypointPassDistance, step);
            }
            float reachDistanceSqr = waypointReachDistance * waypointReachDistance;
            float passDistance = Mathf.Max(waypointReachDistance, waypointPassDistance);
            float passDistanceSqr = passDistance * passDistance;

            while (_pathIndex < _path.Count)
            {
                Vector3 waypointPosition = _graph.GetNodePosition(_path[_pathIndex]);
                if (!ShouldAdvanceWaypoint(position, waypointPosition, reachDistanceSqr, passDistanceSqr, settings))
                {
                    return;
                }

                if (_pathIndex + 1 < _path.Count && Vector3.ProjectOnPlane(position - waypointPosition, Vector3.up).sqrMagnitude > 1f &&
                    !CanEnterEdge(_path[_pathIndex + 1])) return;
                _pathIndex++;
                _isPivotTurning = false;
            }
        }

        private bool ShouldAdvanceWaypoint(
            Vector3 position,
            Vector3 waypointPosition,
            float reachDistanceSqr,
            float passDistanceSqr,
            BotWanderSettings settings)
        {
            Vector3 delta = waypointPosition - position;
            delta.y = 0f;
            float distanceSqr = delta.sqrMagnitude;
            if (distanceSqr <= reachDistanceSqr)
            {
                return true;
            }

            if (distanceSqr > passDistanceSqr)
            {
                return false;
            }

            if (HasMovedPastPathSegment(position, waypointPosition))
            {
                return true;
            }

            Transform moveTransform = GetMoveTransform();
            if (moveTransform == null || delta.sqrMagnitude <= 0.0001f)
            {
                return false;
            }

            Vector3 forward = moveTransform.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude <= 0.0001f)
            {
                return false;
            }

            float angle = Mathf.Abs(Vector3.SignedAngle(forward.normalized, delta.normalized, Vector3.up));
            return angle >= settings.waypointPassedAngle;
        }

        private bool HasMovedPastPathSegment(Vector3 position, Vector3 waypointPosition)
        {
            if (_pathIndex <= 0 || _pathIndex >= _path.Count)
            {
                return false;
            }

            Vector3 previousPosition = _graph.GetNodePosition(_path[_pathIndex - 1]);
            Vector3 segment = waypointPosition - previousPosition;
            segment.y = 0f;
            float segmentSqr = segment.sqrMagnitude;
            if (segmentSqr <= 0.0001f)
            {
                return false;
            }

            Vector3 fromPrevious = position - previousPosition;
            fromPrevious.y = 0f;
            return Vector3.Dot(fromPrevious, segment) > segmentSqr;
        }

        private bool TryStartUnstick(BotWanderSettings settings, float now)
        {
            _nextStuckCheckTime = now + settings.stuckCheckInterval;

            if (!_hasDesiredTravelDirection || _traffic.Waiting(now))
            {
                ResetProgressTracking();
                return false;
            }

            Vector3 position = GetMovePosition();
            Vector3 moved = position - _lastProgressPosition;
            moved.y = 0f;
            float currentYaw = GetMoveYaw();
            float yawDelta = Mathf.Abs(Mathf.DeltaAngle(_lastProgressYaw, currentYaw));
            _lastProgressPosition = position;
            _lastProgressYaw = currentYaw;

            float stuckDistance = settings.stuckDistance;
            float stuckDistanceSqr = stuckDistance * stuckDistance;
            if (moved.sqrMagnitude >= stuckDistanceSqr)
            {
                _stationaryTurn = 0f;
                return false;
            }

            // Allow a U-turn plus steering correction, not repeated circles
            // or alternating turns while boxed in beside another vehicle.
            _stationaryTurn += yawDelta;
            if (_stationaryTurn <= 205f && HasTurnProgress(yawDelta, MinimumPivotProgressDegrees))
                return false;

            _stationaryTurn = 0f;
            _traffic.Reset();
            ResetSteeringSmoothing();
            _isUnsticking = true;
            _unstickUntilTime = now + settings.unstickDuration;
            _turnBias = -_turnBias;
            ClearPath();
            // Keep the route heading during a short reverse instead of swinging the turret aft.
            var body = _vehicleRoot.objectMover ? _vehicleRoot.objectMover.controller : null;
            bool canReverse = !body || !body.enabled || _room == null ||
                BotTrafficPlanner.CanPass(_vehicleRoot, _room, _graph, body, -body.transform.forward,
                    Mathf.Max(3f, body.bounds.extents.x));
            ApplyInput(canReverse ? settings.unstickReverseInput : 0f, _turnBias * settings.unstickTurnInput);
            return true;
        }

        private static bool HasTurnProgress(float yawDelta, float minimumProgressDegrees)
        {
            return yawDelta >= Mathf.Max(0f, minimumProgressDegrees);
        }

        private void ResetProgressTracking()
        {
            _lastProgressPosition = GetMovePosition();
            _lastProgressYaw = GetMoveYaw();
            _stationaryTurn = 0f;
            _nextStuckCheckTime = Time.time + Mathf.Max(0.1f, ServerSettings.GetBotWander().stuckCheckInterval);
            _isUnsticking = false;
        }

        private float GetMoveYaw()
        {
            Transform moveTransform = GetMoveTransform();
            return moveTransform != null ? moveTransform.eulerAngles.y : 0f;
        }

        private void ApplyDirectionInput(Vector3 desiredDirection, float waypointDistance, BotWanderSettings settings, float throttle = 1f)
        {
            Transform moveTransform = GetMoveTransform();
            if (moveTransform == null)
            {
                ApplyInput(0f, 0f);
                return;
            }

            Vector3 forwardDirection = moveTransform.forward;
            forwardDirection.y = 0f;
            float angle = Vector3.SignedAngle(forwardDirection, desiredDirection, Vector3.up);
            float absAngle = Mathf.Abs(angle);
            float yawRate = _vehicleRoot != null && _vehicleRoot.objectMover != null
                ? _vehicleRoot.objectMover.CurrentTraverseSpeedDegPerSecond
                : 0f;
            float steeringAngle = StabilizeTurn(angle, yawRate, settings, Time.time);
            // A slow chassis needs full steering earlier than a fast walker.
            float traverse = _vehicleRoot.RuntimeStats?.TraverseSpeed ?? 0f;
            float fullTurn = Mathf.Min(settings.turnFullInputAngle, Mathf.Max(20f, traverse * .6f));
            float desiredTurn = ResolveSteeringTurn(
                steeringAngle,
                fullTurn,
                settings.turnDeadZoneAngle);
            float turn = SmoothSteeringTurn(
                _smoothedTurnInput,
                desiredTurn,
                settings.turnInputSmoothing,
                GetSteeringDeltaTime(settings));
            _smoothedTurnInput = turn;
            float forward = settings.forwardInput;

            if (_isPivotTurning)
            {
                if (absAngle <= settings.turnInPlaceExitAngle)
                {
                    _isPivotTurning = false;
                }
            }
            else if (absAngle >= settings.turnInPlaceEnterAngle)
            {
                _isPivotTurning = true;
            }

            if (_isPivotTurning || absAngle >= settings.stopTurnAngle)
            {
                forward = 0f;
            }
            else if (absAngle >= settings.slowTurnAngle)
            {
                forward = settings.slowForwardInput;
            }

            float waypointApproachSlowDistance = settings.waypointApproachSlowDistance;
            float waypointReachDistance = settings.waypointReachDistance;
            if (forward > 0f
                && waypointApproachSlowDistance > waypointReachDistance
                && waypointDistance <= waypointApproachSlowDistance)
            {
                float span = waypointApproachSlowDistance - waypointReachDistance;
                float t = Mathf.Clamp01((waypointDistance - waypointReachDistance) / span);
                float approachForward = Mathf.Lerp(settings.slowForwardInput, settings.forwardInput, t);
                forward = Mathf.Min(forward, approachForward);
            }

            // At full speed a heavy chassis can cover a waypoint spacing in a single
            // think interval. Line up before entering a bend instead of overshooting it.
            if (forward > 0f && absAngle > settings.turnDeadZoneAngle)
            {
                float alignment = 1f - Mathf.InverseLerp(6f, 32f, absAngle);
                forward = Mathf.Min(forward, settings.forwardInput * alignment * alignment);
            }

            ApplyInput(Mathf.Min(forward, throttle), turn);
        }

        private float StabilizeTurn(float angle, float yawRate, BotWanderSettings settings, float now)
        {
            // Keep the selected side across the signed-angle seam at +/-180 degrees.
            float sinceTurn = now - _lastTurnTime;
            if (_lastTurnSign != 0f && Mathf.Abs(angle) >= 155f && sinceTurn < 0.75f)
                angle = _lastTurnSign * Mathf.Abs(angle);

            // Release the steering key before inertia takes the chassis past the aim.
            if (yawRate * angle > 0f)
                angle = Mathf.MoveTowards(angle, 0f, Mathf.Min(12f, Mathf.Abs(yawRate) * settings.thinkInterval * 0.5f));

            if (Mathf.Abs(angle) <= settings.turnDeadZoneAngle)
                return 0f;

            // Briefly coast through a sign change instead of immediately counter-steering.
            if (_lastTurnSign * angle < 0f && sinceTurn < (_isPivotTurning ? 0.65f : 0.35f))
                return 0f;

            _lastTurnSign = Mathf.Sign(angle);
            _lastTurnTime = now;
            return angle;
        }

        private float GetSteeringDeltaTime(BotWanderSettings settings)
        {
            float now = Time.time;
            float deltaTime = _lastSteeringSampleTime > 0f
                ? now - _lastSteeringSampleTime
                : settings.thinkInterval;
            _lastSteeringSampleTime = now;
            return Mathf.Clamp(deltaTime, 0.01f, 0.5f);
        }

        private static float ResolveSteeringTurn(float angle, float fullInputAngle, float deadZoneAngle)
        {
            float absoluteAngle = Mathf.Abs(angle);
            if (absoluteAngle <= Mathf.Max(0f, deadZoneAngle))
            {
                return 0f;
            }

            return Mathf.Clamp(angle / Mathf.Max(1f, fullInputAngle), -1f, 1f);
        }

        private static float SmoothSteeringTurn(
            float currentInput,
            float desiredInput,
            float smoothingSpeed,
            float deltaTime)
        {
            if (smoothingSpeed <= 0f || deltaTime <= 0f)
            {
                return desiredInput;
            }

            float blend = 1f - Mathf.Exp(-smoothingSpeed * deltaTime);
            float smoothedInput = Mathf.Lerp(currentInput, desiredInput, blend);
            return Mathf.Abs(smoothedInput) < 0.025f ? 0f : smoothedInput;
        }

        private void ResetSteeringSmoothing()
        {
            _smoothedTurnInput = 0f;
            _lastTurnSign = 0f;
            _lastTurnTime = 0f;
            _lastSteeringSampleTime = 0f;
        }

        private void TickFallbackWander(BotWanderSettings settings, float now)
        {
            RefreshProximityAvoidance(GetMovePosition(), settings, now);
            if (_proximityAvoidance.sqrMagnitude > 0.0001f)
            {
                Transform moveTransform = GetMoveTransform();
                if (moveTransform != null)
                {
                    Vector3 route = Vector3.ProjectOnPlane(moveTransform.forward, Vector3.up).normalized;
                    if (route.sqrMagnitude > 0.0001f)
                    {
                        Vector3 desiredDirection = SteerAroundObstacles(route, _proximityAvoidance * settings.proximityAvoidanceWeight);
                        SetDesiredTravelDirection(route);
                        ApplyDirectionInput(desiredDirection, GetScaledWorldDistance(settings.proximityRayDistance), settings);
                        _nextFallbackInputChangeTime = now + Mathf.Min(0.35f, settings.proximityScanInterval);
                        return;
                    }
                }
            }

            if (now < _nextFallbackInputChangeTime)
            {
                return;
            }

            float forward = settings.forwardInput;
            if (Random.value < settings.idleChance)
            {
                forward = 0f;
            }

            float turn = Random.Range(-settings.maxGentleTurnInput, settings.maxGentleTurnInput);
            if (Random.value < settings.strongTurnChance)
            {
                turn = (Random.value < 0.5f ? -1f : 1f) * settings.strongTurnInput;
            }

            SetDesiredTravelDirection(BuildInputTravelDirection(turn));
            ApplyInput(forward, turn);
            _nextFallbackInputChangeTime = now + Random.Range(settings.minMoveDuration, settings.maxMoveDuration);
        }

        private void ApplyInput(float forward, float turn)
        {
            if (_inputReceiver == null)
            {
                return;
            }

            forward = ClampInput(forward);
            turn = ClampInput(turn);
            CurrentMovementInput = new Vector2(turn, forward);
            _inputReceiver.ApplyBotInput(forward, turn);
        }

        private Vector3 GetMovePosition()
        {
            return GetRootPosition(_vehicleRoot);
        }

        private float GetScaledWorldDistance(float value)
        {
            return VehicleScaleUtility.ScaleWorldLength(
                _vehicleRoot != null ? _vehicleRoot.transform : transform,
                value);
        }

        private static Vector3 GetRootPosition(VehicleRoot root)
        {
            if (root != null && root.objectMover != null)
            {
                return root.objectMover.transform.position;
            }

            if (root != null)
            {
                return root.transform.position;
            }

            return Vector3.zero;
        }

        private Transform GetMoveTransform()
        {
            if (_vehicleRoot != null && _vehicleRoot.objectMover != null)
            {
                return _vehicleRoot.objectMover.transform;
            }

            return _vehicleRoot != null ? _vehicleRoot.transform : transform;
        }

        private Vector3 BuildInputTravelDirection(float turn)
        {
            Transform moveTransform = GetMoveTransform();
            if (moveTransform == null)
            {
                return Vector3.zero;
            }

            Vector3 direction = moveTransform.forward + moveTransform.right * turn * 0.35f;

            direction.y = 0f;
            if (direction.sqrMagnitude <= 0.0001f)
            {
                return Vector3.zero;
            }

            return direction.normalized;
        }

        private void SetDesiredTravelDirection(Vector3 direction)
        {
            direction.y = 0f;
            if (direction.sqrMagnitude <= 0.0001f)
            {
                ClearDesiredTravelDirection();
                return;
            }

            _desiredTravelDirection = direction.normalized;
            _lastDesiredTravelDirectionTime = Time.time;
            _hasDesiredTravelDirection = true;
        }

        private void ClearDesiredTravelDirection()
        {
            _desiredTravelDirection = Vector3.zero;
            _lastDesiredTravelDirectionTime = 0f;
            _hasDesiredTravelDirection = false;
        }

        private float ClampInput(float value)
        {
            value = Mathf.Clamp(value, -1f, 1f);
            if (Mathf.Abs(value) < 0.025f)
            {
                return 0f;
            }

            return value;
        }

        private void ClearPath()
        {
            _path.Clear();
            _pathIndex = 0;
            _destinationNodeId = -1;
            _isPivotTurning = false;
        }

        private void InitializeExplorationMemory()
        {
            _lastVisitedNodeId = -1;
            if (_graph == null || !_graph.IsBuilt || _graph.NodeCount <= 0)
            {
                _nodeVisitCounts = System.Array.Empty<int>();
                return;
            }

            _nodeVisitCounts = new int[_graph.NodeCount];
            TrackVisitedNode();
        }

        private void TrackVisitedNode()
        {
            if (_graph == null || !_graph.IsBuilt || _nodeVisitCounts.Length != _graph.NodeCount)
            {
                return;
            }

            int nodeId = _graph.FindNearestNode(GetMovePosition());
            if (nodeId < 0 || nodeId == _lastVisitedNodeId)
            {
                return;
            }

            _nodeVisitCounts[nodeId]++;
            _lastVisitedNodeId = nodeId;
        }

        private void RefreshProximityAvoidance(Vector3 position, BotWanderSettings settings, float now)
        {
            if (now < _nextProximityScanTime)
            {
                return;
            }

            _nextProximityScanTime = now + Mathf.Max(0.1f, settings.proximityScanInterval);
            _proximityAvoidance = Vector3.zero;
            float rayDistance = GetScaledWorldDistance(settings.proximityRayDistance);
            // React inside a few vehicle widths. Distant movers must not steer a local bend.
            if (_vehicleRoot && _vehicleRoot.objectMover && _vehicleRoot.objectMover.controller)
            {
                var body = _vehicleRoot.objectMover.controller;
                float radius = body.radius * Mathf.Abs(body.transform.lossyScale.x);
                float reaction = Mathf.Abs(_vehicleRoot.objectMover.CurrentForwardSpeed) * settings.proximityScanInterval;
                rayDistance = Mathf.Min(rayDistance, 4f * radius + reaction);
            }
            float rayHeight = GetScaledWorldDistance(settings.proximityRayHeight);
            float rayVerticalSpacing = GetScaledWorldDistance(settings.proximityRayVerticalSpacing);
            if (_vehicleRoot == null
                || rayDistance <= 0f
                || settings.proximityAvoidanceWeight <= 0f)
            {
                return;
            }

            Transform moveTransform = GetMoveTransform();
            if (moveTransform == null)
            {
                return;
            }

            Vector3 forward = moveTransform.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude <= 0.0001f)
            {
                forward = Vector3.forward;
            }
            else
            {
                forward.Normalize();
            }

            Vector3 totalAvoidance = Vector3.zero;
            bool plannerActive = _room != null && _graph && _graph.IsBuilt &&
                                 settings.dynamicAvoidanceWeight > 0f && settings.dynamicAvoidanceRadius > 0f;
            LayerMask proximityMask = GetProximityMask(settings.proximityMask);
            for (int directionIndex = 0; directionIndex < ProximityDirectionCount; directionIndex++)
            {
                Vector3 direction = moveTransform.TransformDirection(ProximityDirections[directionIndex]);
                direction.y = 0f;
                if (direction.sqrMagnitude <= 0.0001f)
                {
                    continue;
                }

                direction.Normalize();
                // Three heights cover one lane. Count the closest contact only.
                float nearest = float.PositiveInfinity;
                Vector3 laneAvoidance = Vector3.zero;
                for (int heightIndex = 0; heightIndex < ProximityVerticalRayCount; heightIndex++)
                {
                    float heightOffset = rayHeight
                                         + (heightIndex - 1) * rayVerticalSpacing;
                    Vector3 origin = position + Vector3.up * Mathf.Max(0.05f, heightOffset);
                    if (!TryGetNearestRobotAlongRay(
                            origin,
                            direction,
                            rayDistance,
                            proximityMask,
                            plannerActive,
                            out _,
                            out Vector3 obstaclePosition,
                            out float hitDistance))
                    {
                        continue;
                    }

                    if (hitDistance >= nearest) continue;
                    nearest = hitDistance;
                    Vector3 away = position - obstaclePosition;
                    away.y = 0f;
                    if (away.sqrMagnitude <= 0.0001f)
                    {
                        away = -direction;
                    }
                    else
                    {
                        away.Normalize();
                    }

                    float strength = 1f - Mathf.Clamp01(hitDistance / rayDistance);
                    strength *= strength;
                    float forwardDot = Vector3.Dot(forward, direction);
                    if (forwardDot > 0.25f)
                    {
                        Vector3 side = Vector3.Cross(Vector3.up, direction);
                        side.y = 0f;
                        if (side.sqrMagnitude > 0.0001f)
                        {
                            side.Normalize();
                            laneAvoidance = (side * _turnBias + away * 0.35f) * strength * (0.75f + forwardDot);
                        }
                    }
                    else
                    {
                        laneAvoidance = away * strength;
                    }
                }
                totalAvoidance += laneAvoidance;
            }

            totalAvoidance.y = 0f;
            if (totalAvoidance.sqrMagnitude > 0.0001f)
            {
                _proximityAvoidance = Vector3.ClampMagnitude(totalAvoidance, 1f);
            }
        }

        private bool TryGetNearestRobotAlongRay(
            Vector3 origin,
            Vector3 direction,
            float distance,
            LayerMask mask,
            bool plannerActive,
            out VehicleRoot otherRoot,
            out Vector3 obstaclePosition,
            out float hitDistance)
        {
            otherRoot = null;
            obstaclePosition = default;
            hitDistance = float.PositiveInfinity;
            int hitCount = Physics.RaycastNonAlloc(
                origin,
                direction,
                _proximityRaycastBuffer,
                distance,
                mask,
                QueryTriggerInteraction.Ignore);

            float nearestColliderDistance = float.PositiveInfinity;
            for (int i = 0; i < hitCount; i++)
            {
                Collider collider = _proximityRaycastBuffer[i].collider;
                if (collider == null || BotCombatUtility.IsUnderRoot(collider.transform, _vehicleRoot.transform))
                {
                    continue;
                }

                float currentDistance = _proximityRaycastBuffer[i].distance;
                if (currentDistance < nearestColliderDistance)
                {
                    nearestColliderDistance = currentDistance;
                }

                if (VehicleColliderRegistry.TryGetRoot(collider, out VehicleRoot candidateRoot))
                {
                    if (candidateRoot == null || candidateRoot == _vehicleRoot)
                    {
                        continue;
                    }

                    // The room-based sweep owns live vehicles on the graph. Keep ray-based
                    // avoidance for detached wrecks and the graphless fallback.
                    if (plannerActive && candidateRoot.objectMover &&
                        candidateRoot.objectMover.controller && candidateRoot.objectMover.controller.enabled)
                        continue;
                    Vector3 candidatePosition = BotCombatUtility.GetMovePosition(candidateRoot);
                    if (currentDistance < hitDistance)
                    {
                        otherRoot = candidateRoot;
                        obstaclePosition = candidatePosition;
                        hitDistance = currentDistance;
                    }

                    continue;
                }

                if (!IsDeathDebrisCollider(collider))
                {
                    continue;
                }

                Vector3 debrisPosition = _proximityRaycastBuffer[i].point;
                if ((debrisPosition - origin).sqrMagnitude <= 0.0001f)
                {
                    debrisPosition = collider.bounds.center;
                }

                if (currentDistance < hitDistance)
                {
                    otherRoot = null;
                    obstaclePosition = debrisPosition;
                    hitDistance = currentDistance;
                }
            }

            if (hitDistance == float.PositiveInfinity || hitDistance > nearestColliderDistance + 0.05f)
            {
                otherRoot = null;
                obstaclePosition = default;
                hitDistance = 0f;
                return false;
            }

            return true;
        }

        private static LayerMask GetProximityMask(LayerMask configuredMask)
        {
            if (_deathDebrisLayer == int.MinValue)
            {
                _deathDebrisLayer = LayerMask.NameToLayer(DeathDebrisLayerName);
            }

            if (_deathDebrisLayer < 0)
            {
                return configuredMask;
            }

            configuredMask.value |= 1 << _deathDebrisLayer;
            return configuredMask;
        }

        private static bool IsDeathDebrisCollider(Collider collider)
        {
            if (collider == null)
            {
                return false;
            }

            if (_deathDebrisLayer == int.MinValue)
            {
                _deathDebrisLayer = LayerMask.NameToLayer(DeathDebrisLayerName);
            }

            return _deathDebrisLayer >= 0
                   && collider.gameObject.layer == _deathDebrisLayer
                   && collider.attachedRigidbody != null
                   && collider.transform.parent == null;
        }

        private void OnDrawGizmosSelected()
        {
            using (ProfileScope.Measure("Gizmos.BotNavigator.OnDrawGizmosSelected", DiagnosticsCategories.Editor))
            {
                if (!drawDebugGizmos || _graph == null || _path.Count == 0)
                {
                    return;
                }

                Gizmos.color = Color.blue;
                for (int i = 0; i < _path.Count - 1; i++)
                {
                    Gizmos.DrawLine(_graph.GetNodePosition(_path[i]), _graph.GetNodePosition(_path[i + 1]));
                }

                if (_pathIndex >= 0 && _pathIndex < _path.Count)
                {
                    Gizmos.color = Color.yellow;
                    Gizmos.DrawSphere(_graph.GetNodePosition(_path[_pathIndex]), 0.6f);
                }

                if (_destinationNodeId >= 0)
                {
                    Gizmos.color = Color.green;
                    Gizmos.DrawSphere(_graph.GetNodePosition(_destinationNodeId), 0.75f);
                }
            }
        }
    }
}
