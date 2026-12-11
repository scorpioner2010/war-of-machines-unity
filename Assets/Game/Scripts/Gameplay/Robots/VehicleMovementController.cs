using FishNet.Managing.Timing;
using FishNet.Component.Transforming;
using UnityEngine;
using RAV.Scripts.Diagnostics;
using RAV.Scripts.Gameplay.TerrainTrees;
using RAV.Scripts.Gameplay.Battle;
using RAV.Scripts.Server;

namespace RAV.Scripts.Gameplay.Robots
{
    public class VehicleMovementController : MonoBehaviour, IVehicleRootAware, IVehicleInitializable, IVehicleStatsConsumer
    {
        private const float ReverseSpeedMultiplier = 0.5f;
        private const float TraverseAccelerationMultiplier = 2f;

        public VehicleRoot vehicleRoot;
        public CharacterController controller;

        public float rotateSpeed = 2f;
        public float acceleration = 30f;
        public float maxSpeed = 10f;

        private float _forwardSpeed;
        private float _traverseSpeedDegPerSecond;
        private float _vVel;
        private RobotFaction _faction = RobotFaction.IronAlliance;
        private float _enginePower = VehicleRuntimeStats.DefaultEnginePower;
        private bool _useRuntimeTraverseAcceleration;
        private float _runtimeTraverseAccelerationDegPerSecondSquared;
        private bool _useRuntimeTraverseSpeed;
        private float _runtimeTraverseSpeedDegPerSecond;
        private TimeManager _timeManager;
        private NetworkTransform _networkTransform;
        private TerrainTreeImpactController _terrainTreeImpactController;

        public float CurrentForwardSpeed => _forwardSpeed;
        public float CurrentTraverseSpeedDegPerSecond => _traverseSpeedDegPerSecond;
        public Transform MovementTransform => controller != null ? controller.transform : transform;

        private Transform VehicleRotationTransform => vehicleRoot != null ? vehicleRoot.transform : transform;

        private void Awake()
        {
            _terrainTreeImpactController = GetComponent<TerrainTreeImpactController>();
            if (_terrainTreeImpactController == null)
            {
                _terrainTreeImpactController = gameObject.AddComponent<TerrainTreeImpactController>();
            }

            _terrainTreeImpactController.Configure(this, vehicleRoot);
        }

        public void SetVehicleRoot(VehicleRoot root)
        {
            vehicleRoot = root;
            _terrainTreeImpactController?.Configure(this, root);
        }

        public void ApplyTerrainTreeImpactSpeedLoss()
        {
            _forwardSpeed = TerrainTreeImpactMath.ReduceSpeed(_forwardSpeed);
        }

        public bool SnapMenuVehicleToGround()
        {
            if (vehicleRoot == null || !vehicleRoot.IsMenu || !CanMoveController())
            {
                return false;
            }

            Bounds controllerBounds = controller.bounds;
            float scale = VehicleScaleUtility.GetUniformScale(vehicleRoot.transform);
            Vector3 rayOrigin = controllerBounds.center
                                + Vector3.up * (Mathf.Max(controllerBounds.extents.y, scale) + scale * 0.5f);
            float rayDistance = Mathf.Max(controllerBounds.size.y + scale * 2f, scale * 12f);
            int groundMask = LayerMask.GetMask("Ground");
            if (groundMask == 0)
            {
                groundMask = 1 << 3;
            }

            RaycastHit[] hits = Physics.RaycastAll(
                rayOrigin,
                Vector3.down,
                rayDistance,
                groundMask,
                QueryTriggerInteraction.Ignore);
            float closestDistance = float.MaxValue;
            RaycastHit groundHit = default;
            bool hasGroundHit = false;
            for (int i = 0; i < hits.Length; i++)
            {
                RaycastHit hit = hits[i];
                if (hit.collider == null
                    || hit.collider.transform == controller.transform
                    || hit.collider.transform.IsChildOf(vehicleRoot.transform))
                {
                    continue;
                }

                if (hit.distance < closestDistance)
                {
                    closestDistance = hit.distance;
                    groundHit = hit;
                    hasGroundHit = true;
                }
            }

            if (!hasGroundHit)
            {
                return false;
            }

            float verticalOffset = groundHit.point.y - controllerBounds.min.y;
            if (Mathf.Abs(verticalOffset) > 0.0001f)
            {
                controller.transform.position += Vector3.up * verticalOffset;
            }

            _vVel = 0f;
            return true;
        }

        public void OnVehicleInitialized(VehicleInitializationContext context)
        {
            if (!context.IsServer)
            {
                return;
            }

            _networkTransform ??= GetComponent<NetworkTransform>();
            SubscribeToNetworkTicks(context.Root);
        }

        public void ApplyVehicleStats(VehicleRuntimeStats stats)
        {
            if (stats == null)
            {
                return;
            }

            if (stats.Speed > 0f)
            {
                maxSpeed = stats.Speed;
            }

            if (stats.Acceleration > 0f)
            {
                acceleration = stats.Acceleration;
            }

            _faction = stats.Faction;
            _enginePower = VehicleRuntimeStats.ResolveEnginePower(stats.EnginePower);

            if (stats.TraverseSpeed > 0f)
            {
                _runtimeTraverseSpeedDegPerSecond = stats.TraverseSpeed;
                _useRuntimeTraverseSpeed = true;
            }

            _useRuntimeTraverseAcceleration = stats.Faction != RobotFaction.NovaSyndicate
                && stats.TraverseAcceleration > 0f;
            _runtimeTraverseAccelerationDegPerSecondSquared = _useRuntimeTraverseAcceleration
                ? stats.TraverseAcceleration
                : 0f;

            if (_useRuntimeTraverseAcceleration == false)
            {
                _traverseSpeedDegPerSecond = 0f;
            }
        }

        private void OnEnable()
        {
            if (vehicleRoot == null || vehicleRoot.IsMenu || !vehicleRoot.IsServerInitialized)
            {
                return;
            }

            _networkTransform ??= GetComponent<NetworkTransform>();
            SubscribeToNetworkTicks(vehicleRoot);
        }

        private void OnDisable()
        {
            UnsubscribeFromNetworkTicks();
            ResetMotionState();
        }

        private void OnDestroy()
        {
            UnsubscribeFromNetworkTicks();
        }

        private void Update()
        {
            if (vehicleRoot == null || !vehicleRoot.IsMenu)
            {
                return;
            }

            SimulateMovement(Mathf.Max(0f, Time.deltaTime));
        }

        private void SubscribeToNetworkTicks(VehicleRoot root)
        {
            TimeManager nextTimeManager = root != null && root.networkObject != null
                ? root.networkObject.TimeManager
                : null;

            if (_timeManager == nextTimeManager)
            {
                return;
            }

            UnsubscribeFromNetworkTicks();
            _timeManager = nextTimeManager;
            if (_timeManager == null)
            {
                Debug.LogError($"{nameof(VehicleMovementController)} requires a configured FishNet TimeManager.", this);
                return;
            }

            _timeManager.OnTick += TimeManager_OnTick;
        }

        private void UnsubscribeFromNetworkTicks()
        {
            if (_timeManager == null)
            {
                return;
            }

            _timeManager.OnTick -= TimeManager_OnTick;
            _timeManager = null;
        }

        private void TimeManager_OnTick()
        {
            SimulateMovement((float)_timeManager.TickDelta);
        }

        private void SimulateMovement(float dt)
        {
            bool isMenuSimulation = vehicleRoot != null && vehicleRoot.IsMenu;
            if (vehicleRoot == null
                || (!vehicleRoot.IsServerInitialized && !isMenuSimulation)
                || vehicleRoot.inputManager == null
                || !CanMoveController())
            {
                ResetMotionState();
                return;
            }

            if (BattleCountdownGate.IsServerMovementAndFiringBlocked(vehicleRoot))
            {
                SimulateLockedLanding(dt);
                return;
            }

            using (ProfileScope.Measure("Server.VehicleMovement.Tick", DiagnosticsCategories.Physics))
            {
                Vector2 mi = vehicleRoot.inputManager.Move;
                bool wasMoving = Mathf.Abs(_forwardSpeed) > 0.0001f;
                RobotMovementGlobalSettings settings = ServerSettings.GetRobotMovement();
                Rotate(mi, settings, dt);

                bool isLegged = vehicleRoot.walkerAnimationController != null;
                float speedLimit = GetMaxSpeed(settings);
                float reverseSpeedLimit = GetReverseSpeedLimit(speedLimit);
                float baseAcceleration = GetAcceleration(settings) * settings.GetAccelerationMultiplier(isLegged);

                float desiredSpeed = GetDesiredForwardSpeed(mi.y, speedLimit);
                float accelerationRate = IsAccelerating(desiredSpeed)
                    ? VehicleRuntimeStats.ScaleAccelerationByEnginePower(baseAcceleration, _enginePower)
                    : baseAcceleration;
                if (IsCoasting(desiredSpeed))
                {
                    accelerationRate *= GetStoppingAccelerationMultiplier(settings, isLegged);
                }
                else if (IsBraking(desiredSpeed))
                {
                    if (IsDirectionReversal(desiredSpeed))
                    {
                        accelerationRate *= settings.GetDirectionReversalBrakingMultiplier();
                        accelerationRate *= GetStoppingAccelerationMultiplier(settings, isLegged);
                    }
                    else
                    {
                        accelerationRate *= settings.GetBrakingMultiplier(isLegged);
                    }
                }

                _forwardSpeed = isLegged && IsCoasting(desiredSpeed)
                    ? 0f
                    : Mathf.MoveTowards(_forwardSpeed, desiredSpeed, accelerationRate * dt);
                _forwardSpeed = Mathf.Clamp(_forwardSpeed, -reverseSpeedLimit, speedLimit);

                bool grounded = controller.isGrounded;
                if (isMenuSimulation)
                {
                    _vVel = 0f;
                }
                else
                {
                    _vVel = grounded ? -GetGroundedSnap(settings) : _vVel - GetGravity(settings) * dt;
                }

                Vector3 horizontalVelocity = VehicleRotationTransform.forward * _forwardSpeed;
                horizontalVelocity.y = 0f;

                Vector3 positionBeforeMove = controller.transform.position;
                Vector3 move = new Vector3(horizontalVelocity.x, _vVel, horizontalVelocity.z) * dt;
                CollisionFlags collisionFlags = controller.Move(move);
                if ((collisionFlags & CollisionFlags.Sides) != 0)
                {
                    ReconcileForwardSpeedAfterSideCollision(positionBeforeMove, horizontalVelocity, dt);
                }

                if (isLegged && wasMoving && Mathf.Abs(_forwardSpeed) <= 0.0001f)
                {
                    if (_networkTransform != null)
                    {
                        _networkTransform.Teleport();
                        _networkTransform.ForceSend();
                    }
                }
            }
        }

        private void SimulateLockedLanding(float dt)
        {
            RobotMovementGlobalSettings settings = ServerSettings.GetRobotMovement();
            bool grounded = controller.isGrounded;

            _forwardSpeed = 0f;
            _traverseSpeedDegPerSecond = 0f;
            _vVel = grounded ? -GetGroundedSnap(settings) : _vVel - GetGravity(settings) * dt;
            controller.Move(Vector3.up * _vVel * dt);
        }

        private bool CanMoveController()
        {
            return controller != null && controller.enabled && controller.gameObject.activeInHierarchy;
        }

        private void ResetMotionState()
        {
            _forwardSpeed = 0f;
            _traverseSpeedDegPerSecond = 0f;
            _vVel = 0f;
        }

        private void Rotate(Vector2 mi, RobotMovementGlobalSettings settings, float dt)
        {
            float turnInput = mi.y < 0f ? -mi.x : mi.x;
            float traverseSpeed = _useRuntimeTraverseSpeed
                ? _runtimeTraverseSpeedDegPerSecond
                : GetFallbackTraverseSpeed(settings);
            Transform rotationTransform = VehicleRotationTransform;

            if (_useRuntimeTraverseAcceleration)
            {
                float desiredTraverseSpeed = Mathf.Clamp(turnInput, -1f, 1f) * traverseSpeed;
                _traverseSpeedDegPerSecond = Mathf.MoveTowards(
                    _traverseSpeedDegPerSecond,
                    desiredTraverseSpeed,
                    _runtimeTraverseAccelerationDegPerSecondSquared * TraverseAccelerationMultiplier * dt);

                if (Mathf.Abs(_traverseSpeedDegPerSecond) > 0.0001f)
                {
                    rotationTransform.Rotate(Vector3.up * _traverseSpeedDegPerSecond * dt);
                }

                return;
            }

            if (turnInput != 0f)
            {
                rotationTransform.Rotate(Vector3.up * turnInput * traverseSpeed * dt);
            }
        }

        private float GetMaxSpeed(RobotMovementGlobalSettings settings)
        {
            float baseSpeed = maxSpeed > 0f
                ? maxSpeed
                : Mathf.Max(0f, settings.fallbackMaxSpeed);
            return VehicleScaleUtility.ScaleWorldLength(
                vehicleRoot != null ? vehicleRoot.transform : transform,
                baseSpeed);
        }

        private float GetAcceleration(RobotMovementGlobalSettings settings)
        {
            float baseAcceleration = acceleration > 0f
                ? acceleration
                : Mathf.Max(0.01f, settings.fallbackAcceleration);
            return VehicleScaleUtility.ScaleWorldLength(
                vehicleRoot != null ? vehicleRoot.transform : transform,
                baseAcceleration);
        }

        private float GetFallbackTraverseSpeed(RobotMovementGlobalSettings settings)
        {
            if (settings.fallbackTraverseSpeedDegPerSecond > 0f)
            {
                return settings.fallbackTraverseSpeedDegPerSecond;
            }

            return rotateSpeed / Mathf.Max(Time.fixedDeltaTime, 0.0001f);
        }

        private static float GetDesiredForwardSpeed(float forwardInput, float speedLimit)
        {
            forwardInput = Mathf.Clamp(forwardInput, -1f, 1f);
            if (forwardInput < 0f)
            {
                return forwardInput * GetReverseSpeedLimit(speedLimit);
            }

            return forwardInput * speedLimit;
        }

        private static float GetReverseSpeedLimit(float speedLimit)
        {
            return Mathf.Max(0f, speedLimit) * ReverseSpeedMultiplier;
        }

        private float GetGravity(RobotMovementGlobalSettings settings)
        {
            float baseGravity = settings.gravity > 0f ? settings.gravity : RobotMovementGlobalSettings.Default.gravity;
            return VehicleScaleUtility.ScaleWorldLength(
                vehicleRoot != null ? vehicleRoot.transform : transform,
                baseGravity);
        }

        private float GetGroundedSnap(RobotMovementGlobalSettings settings)
        {
            float baseSnap = settings.groundedSnap > 0f ? settings.groundedSnap : RobotMovementGlobalSettings.Default.groundedSnap;
            return VehicleScaleUtility.ScaleWorldLength(
                vehicleRoot != null ? vehicleRoot.transform : transform,
                baseSnap);
        }

        private float GetStoppingAccelerationMultiplier(RobotMovementGlobalSettings settings, bool isLegged)
        {
            if (isLegged)
            {
                return Mathf.Max(0.01f, settings.leggedStoppingAccelerationMultiplier);
            }

            if (_faction == RobotFaction.NovaSyndicate)
            {
                return Mathf.Max(0.01f, settings.nvStoppingAccelerationMultiplier);
            }

            return Mathf.Max(0.01f, settings.iaStoppingAccelerationMultiplier);
        }

        private void ReconcileForwardSpeedAfterSideCollision(
            Vector3 positionBeforeMove,
            Vector3 horizontalVelocity,
            float dt)
        {
            float intendedHorizontalSpeed = horizontalVelocity.magnitude;
            if (intendedHorizontalSpeed <= 0.0001f || dt <= 0.0001f)
            {
                return;
            }

            Vector3 horizontalDisplacement = controller.transform.position - positionBeforeMove;
            horizontalDisplacement.y = 0f;

            Vector3 movementDirection = horizontalVelocity / intendedHorizontalSpeed;
            float actualHorizontalSpeed = Vector3.Dot(horizontalDisplacement, movementDirection) / dt;
            if (actualHorizontalSpeed >= intendedHorizontalSpeed)
            {
                return;
            }

            float retainedSpeedRatio = Mathf.Clamp01(actualHorizontalSpeed / intendedHorizontalSpeed);
            _forwardSpeed *= retainedSpeedRatio;
        }

        private bool IsCoasting(float desiredSpeed)
        {
            return Mathf.Abs(_forwardSpeed) > 0.0001f
                   && Mathf.Abs(desiredSpeed) <= 0.0001f;
        }

        private bool IsAccelerating(float desiredSpeed)
        {
            if (Mathf.Abs(desiredSpeed) <= 0.0001f)
            {
                return false;
            }

            if (Mathf.Abs(_forwardSpeed) <= 0.0001f)
            {
                return true;
            }

            return _forwardSpeed * desiredSpeed > 0f
                   && Mathf.Abs(desiredSpeed) > Mathf.Abs(_forwardSpeed);
        }

        private bool IsBraking(float desiredSpeed)
        {
            if (Mathf.Abs(_forwardSpeed) <= 0.0001f)
            {
                return false;
            }

            return _forwardSpeed * desiredSpeed <= 0f || Mathf.Abs(desiredSpeed) < Mathf.Abs(_forwardSpeed);
        }

        private bool IsDirectionReversal(float desiredSpeed)
        {
            return _forwardSpeed * desiredSpeed < 0f;
        }
    }
}
