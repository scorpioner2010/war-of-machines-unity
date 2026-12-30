using RAV.Scripts.Server;
using RAV.Scripts.Audio;
using UnityEngine;

namespace RAV.Scripts.Gameplay.Robots.t1
{
    [DisallowMultipleComponent]
    public sealed class WalkerAnimationController : MonoBehaviour, IVehicleRootAware
    {
        // Extra travel in degrees per full gait cycle. At rest the inspector's
        // per-second limits alone govern the response to changes in support.
        private const float SwingDegreesPerCycle = 285f;
        private const float KneeDegreesPerCycle = 410f;
        private const float LoadedKneeBend = 39f;

        [System.Serializable]
        public sealed class Foot
        {
            public Transform transform;
            public Transform ankle;
            [System.NonSerialized] public Vector3 bindOffset;
            [System.NonSerialized] public Vector3 hip;
            [System.NonSerialized] public float squaredLengths, twiceProduct;
            [System.NonSerialized] public float bend, bendVelocity, swing;
            [System.NonSerialized] public bool hasPose;
            [System.NonSerialized] public Vector3 stoppedLocal;
            [System.NonSerialized] public bool planted;
            [System.NonSerialized] public Vector3 contact;
            [System.NonSerialized] public Vector3 releaseOffset;
            [System.NonSerialized] public float releaseBlend;
            [System.NonSerialized] public float groundOffset;
            [System.NonSerialized] public Transform parent;
            [System.NonSerialized] public Vector3 neutralLocalPosition;
            [System.NonSerialized] public bool initialized;
            [System.NonSerialized] public bool isGroundingWhileStopped;
        }

        public VehicleRoot vehicleRoot;
        public Foot leftFoot = new Foot();
        public Foot rightFoot = new Foot();

        [Header("Ground placement")]
        public LayerMask groundLayer;
        public float groundCheckDistance = 6f;
        public float footOffset;

        [Header("Leg motion limits")]
        [Min(.01f)] public float legResponseTime = .055f;
        [Min(1f)] public float maxKneeSpeed = 230f;
        [Min(1f)] public float maxSwingSpeed = 245f;

        [Header("Step")]
        public float inputThreshold = 0.01f;
        public float stepDistance = 1.1f;
        public float stepHeight = 0.5f;
        public float stepCycleDuration = 1f;
        public float turnLiftHeight = 0.2f;
        public float turnStepDuration = 0.5f;
        public float animTransitionSpeed = 5f;
        public float strideSpeedSmoothing = 12f;
        public float minStrideSpeed = 0.05f;

        [Header("Body bobbing")]
        public Transform bodyTransform;
        public float walkingBobbingAmplitude = 0.05f;
        public float walkingBobbingFrequency = 1f;
        public float turningBobbingAmplitude = 0.05f;
        public float turningBobbingFrequency = 3f;
        public float footSpreadReference = 1.1f;
        public float bodySmoothingSpeed = 8f;

        internal bool Walking { get; private set; }
        internal bool Turning { get; private set; }
        private float _walkPhase;
        private float _phaseTravel;
        private float _phaseRemainder;
        private float _travel;
        private float _compression;
        private float _bodyVelocity;
        private float _currentWalkWeight;
        private float _currentTurnWeight;
        private Vector3 _lastWorldPosition;
        private bool _hasLastWorldPosition;
        private float _smoothedHorizontalSpeed;
        private Vector3 _initialBodyLocalPosition;
        private AudioPreset _movementAudio;
        private AudioPreset _hydraulicsAudio;
        private float _movementVolume;

        public void SetVehicleRoot(VehicleRoot root)
        {
            vehicleRoot = root;
        }

        private void Start()
        {
            InitializeFoot(leftFoot);
            InitializeFoot(rightFoot);
            if (bodyTransform != null)
            {
                _initialBodyLocalPosition = bodyTransform.localPosition;
            }
        }

        private void Update()
        {
            if (vehicleRoot == null || vehicleRoot.IsMenu
                || vehicleRoot.inputManager == null
                || (vehicleRoot.health != null && vehicleRoot.health.IsDead))
            {
                StopMovementAudio();
                return;
            }

            RobotMovementGlobalSettings settings = GetMovementSettings();
            SampleHorizontalSpeed();
            Vector2 movementInput = vehicleRoot.inputManager.AnimMove;
            bool isWalking = Mathf.Abs(movementInput.y) > inputThreshold &&
                             (_smoothedHorizontalSpeed > minStrideSpeed || Mathf.Abs(_travel) > .001f);
            bool isTurning = !isWalking && Mathf.Abs(movementInput.x) > inputThreshold;
            bool wasMoving = Walking || Turning;
            Walking = isWalking;
            Turning = isTurning;
            float previousWalkPhase = _walkPhase;
            UpdateAnimationWeights(settings, isWalking, isTurning);
            // Move the pelvis before solving feet, so loading the suspension cannot move a planted sole.
            ApplyBodyBobbing(isWalking, isTurning);
            if (isWalking || isTurning)
            {
                ApplyFootAnimation(settings);
            }
            else
            {
                PlaceStoppedFeetOnGround();
            }

            FinishStep(leftFoot, Time.deltaTime);
            FinishStep(rightFoot, Time.deltaTime);
            UpdateMovementAudio(isWalking || isTurning);
            if (wasMoving) PlayMovementStepAudio(previousWalkPhase);
        }

        private void UpdateMovementAudio(bool isMoving)
        {
            if (vehicleRoot == null || !vehicleRoot.IsClientInitialized)
            {
                StopMovementAudio();
                return;
            }

            float targetVolume = isMoving ? 1f : 0f;
            _movementVolume = Mathf.MoveTowards(_movementVolume, targetVolume, Time.deltaTime / 0.5f);

            if (_movementAudio == null && _movementVolume > 0.001f)
            {
                _movementAudio = SoundCaller.PlayLoopedSfxForRobot(
                    AudioEventNames.WalkerMovement,
                    GetMovementAudioTransform(),
                    default,
                    vehicleRoot?.RuntimeStats?.Code);
            }

            if (_hydraulicsAudio == null && _movementVolume > 0.001f)
            {
                _hydraulicsAudio = SoundCaller.PlayLoopedSfxForRobot(
                    AudioEventNames.WalkerHydraulics,
                    GetMovementAudioTransform(),
                    default,
                    vehicleRoot?.RuntimeStats?.Code);
            }

            _movementAudio?.SetPlaybackVolume(_movementVolume);
            _hydraulicsAudio?.SetPlaybackVolume(_movementVolume);

            if (_movementVolume <= 0.001f && !isMoving)
            {
                StopMovementAudio();
            }
        }

        private void PlayMovementStepAudio(float previousWalkPhase)
        {
            if (vehicleRoot == null || !vehicleRoot.IsClientInitialized || (!Walking && !Turning)
                || (previousWalkPhase < .5f) == (_walkPhase < .5f))
            {
                return;
            }

            SoundCaller.PlaySfxForRobot(
                Turning ? AudioEventSelector.GetWalkerTurnEvent(vehicleRoot)
                        : AudioEventSelector.GetWalkerStepEvent(vehicleRoot),
                GetMovementAudioTransform().position,
                vehicleRoot?.RuntimeStats?.Code);
        }

        private Transform GetMovementAudioTransform()
        {
            return vehicleRoot != null && vehicleRoot.objectMover != null
                ? vehicleRoot.objectMover.transform
                : transform;
        }

        private void StopMovementAudio()
        {
            _movementAudio?.Stop();
            _hydraulicsAudio?.Stop();
            _movementAudio = null;
            _hydraulicsAudio = null;
            _movementVolume = 0f;
        }

        private void OnDisable()
        {
            StopMovementAudio();
            _hasLastWorldPosition = false;
            _smoothedHorizontalSpeed = _travel = 0f;
            _compression = _bodyVelocity = 0f;
            Walking = Turning = false;
            _walkPhase = _currentWalkWeight = _currentTurnWeight = _phaseTravel = _phaseRemainder = 0f;
            ResetPose(leftFoot);
            ResetPose(rightFoot);
        }

        private static void ResetPose(Foot foot)
        {
            if (foot == null) return;
            ResetContact(foot);
            foot.hasPose = foot.isGroundingWhileStopped = false;
            foot.bendVelocity = foot.groundOffset = 0f;
        }

        private static void ResetContact(Foot foot)
        {
            if (foot == null) return;
            foot.planted = false;
            foot.releaseOffset = Vector3.zero;
        }

        private void UpdateAnimationWeights(
            RobotMovementGlobalSettings settings,
            bool isWalking,
            bool isTurning)
        {
            float dt = VehicleMotionSmoothing.Step(Time.deltaTime);
            if (!isWalking) _phaseRemainder = 0f;
            if (!isWalking && !isTurning)
            {
                _walkPhase = _phaseTravel = _currentWalkWeight = _currentTurnWeight = 0f;
                return;
            }

            float transitionSpeed = animTransitionSpeed * Mathf.Max(.01f, settings.leggedTransitionSpeedMultiplier);
            float blend = VehicleMotionSmoothing.Blend(transitionSpeed, dt);
            _currentWalkWeight = Mathf.Lerp(_currentWalkWeight, isWalking ? 1f : 0f, blend);
            _currentTurnWeight = Mathf.Lerp(_currentTurnWeight, isTurning ? 1f : 0f, blend);
            // One alternating pair of steps, even when switching between walking and pivoting.
            float step;
            if (isWalking)
            {
                // Integrate the signed distance, including reverse and braking. Filtered
                // speed alone makes the support leg slide on acceleration and network ticks.
                float spacing = stepDistance * Mathf.Max(.01f, settings.leggedStepDistanceMultiplier);
                float scale = leftFoot.initialized ? Mathf.Abs(leftFoot.parent.lossyScale.z)
                    : VehicleScaleUtility.GetUniformScale(vehicleRoot.transform);
                float cycle = Mathf.Max(.001f, 2f * spacing * scale);
                float phaseLimit = Mathf.Max(.01f, settings.leggedAnimationMaxSpeedMultiplier)
                                   / Mathf.Max(.01f, stepCycleDuration);
                // Distribute a bundled movement tick across rendered frames.
                _phaseRemainder = Mathf.Clamp(_phaseRemainder + _travel / cycle, -.2f, .2f);
                float limit = Mathf.Min(.1f, phaseLimit * 1.5f * dt);
                step = Mathf.Clamp(_phaseRemainder * VehicleMotionSmoothing.Blend(60f, dt), -limit, limit);
                _phaseRemainder -= step;
            }
            else
            {
                step = Mathf.Min(.1f, dt / (2f * GetTurnStepDuration(settings)));
            }
            _walkPhase = Mathf.Repeat(_walkPhase + step, 1f);
            _phaseTravel = Mathf.Abs(step);
        }

        private void ApplyFootAnimation(RobotMovementGlobalSettings settings)
        {
            Vector3 leftWalkOffset = ComputeWalkOffset(_walkPhase, settings);
            Vector3 rightWalkOffset = ComputeWalkOffset((_walkPhase + 0.5f) % 1f, settings);
            SetFootTarget(leftFoot, leftWalkOffset, SupportWeight(leftWalkOffset.y));
            SetFootTarget(rightFoot, rightWalkOffset, SupportWeight(rightWalkOffset.y));
        }

        private float SupportWeight(float lift)
        {
            return 1f - Mathf.SmoothStep(0f, 1f, lift / Mathf.Max(.001f, stepHeight * .5f));
        }

        private void ApplyBodyBobbing(bool isWalking, bool isTurning)
        {
            if (bodyTransform == null)
            {
                return;
            }

            float targetY = _initialBodyLocalPosition.y;
            float phase = _walkPhase * Mathf.PI * 2f;
            float load = isWalking ? _currentWalkWeight *
                Mathf.Clamp01(_smoothedHorizontalSpeed / Mathf.Max(.1f, minStrideSpeed * 10f)) : 0f;
            // Two delayed compression pulses per stride.
            float pulse = Mathf.Cos(2f * phase);
            _compression = Mathf.SmoothDamp(_compression, load * pulse, ref _bodyVelocity, .075f);
            if (leftFoot.initialized && rightFoot.initialized)
            {
                if (isWalking)
                {
                    targetY -= walkingBobbingAmplitude * (_compression + .18f * load);
                }
                else if (isTurning)
                {
                    float leftLift = Mathf.Max(0f, leftFoot.transform.localPosition.y - leftFoot.neutralLocalPosition.y);
                    float rightLift = Mathf.Max(0f, rightFoot.transform.localPosition.y - rightFoot.neutralLocalPosition.y);
                    float lift01 = Mathf.Clamp01(Mathf.Max(leftLift, rightLift) / Mathf.Max(0.0001f, turnLiftHeight));
                    targetY += Mathf.Lerp(-turningBobbingAmplitude, turningBobbingAmplitude, lift01);
                }
            }
            else if (isWalking)
            {
                targetY += Mathf.Sin(Time.time * walkingBobbingFrequency * 2f * Mathf.PI) * walkingBobbingAmplitude;
            }
            else if (isTurning)
            {
                targetY += Mathf.Sin(Time.time * turningBobbingFrequency * 2f * Mathf.PI) * turningBobbingAmplitude;
            }

            Vector3 targetPosition = new Vector3(
                _initialBodyLocalPosition.x,
                targetY,
                _initialBodyLocalPosition.z);
            bodyTransform.localPosition = Vector3.Lerp(
                bodyTransform.localPosition,
                targetPosition,
                1f - Mathf.Exp(-Time.deltaTime * Mathf.Max(.01f, bodySmoothingSpeed) * (isWalking ? 2f : 1f)));
        }

        private void SetFootTarget(Foot foot, Vector3 offset, float groundBlend)
        {
            if (foot == null || !foot.initialized)
            {
                return;
            }

            if (foot.isGroundingWhileStopped)
            {
                foot.isGroundingWhileStopped = false;
                foot.contact = foot.transform.position;
                foot.planted = true;
                foot.groundOffset = foot.contact.y - foot.parent.TransformPoint(foot.neutralLocalPosition).y;
            }

            float lift = offset.y * Mathf.Abs(foot.parent.lossyScale.y);
            offset.y = 0f;
            Vector3 targetWorldPosition = foot.parent.TransformPoint(foot.neutralLocalPosition + offset);
            if (groundBlend >= .999f)
            {
                // Keep a world-space stance, including turns. Drop the lock on a
                // large correction rather than stretching the IK chain across the map.
                float reach = Mathf.Max(.1f, stepDistance * Mathf.Abs(foot.parent.lossyScale.z));
                if (!foot.planted || (foot.contact - targetWorldPosition).sqrMagnitude > reach * reach)
                {
                    foot.contact = targetWorldPosition;
                    foot.planted = true;
                }
                foot.releaseOffset = foot.contact - targetWorldPosition;
                foot.releaseOffset.y = 0f;
                foot.releaseBlend = 1f;
            }
            else
            {
                // Blend the last stance correction out once at lift-off. Never
                // reapply it on the approach to the next contact.
                foot.planted = false;
                foot.releaseBlend = Mathf.Min(foot.releaseBlend, groundBlend);
            }
            targetWorldPosition += foot.releaseOffset * foot.releaseBlend;
            // Follow the surface underneath the arc. Only filter the terrain correction:
            // delaying the lift itself can keep the sole underground for an entire stride.
            Vector3 ground = ResolveFootGroundPosition(foot, targetWorldPosition);
            float adjustment = ground.y - targetWorldPosition.y;
            float correction = Mathf.Abs(foot.parent.lossyScale.y) *
                               (3f * VehicleMotionSmoothing.Step(Time.deltaTime) + (foot.planted ? 0f : _phaseTravel * 1.5f));
            foot.groundOffset = Mathf.MoveTowards(foot.groundOffset, adjustment, correction);
            targetWorldPosition.y += foot.groundOffset + lift;
            foot.transform.localPosition = foot.parent.InverseTransformPoint(targetWorldPosition);
        }

        private void PlaceStoppedFeetOnGround()
        {
            PlaceFootOnGround(leftFoot);
            PlaceFootOnGround(rightFoot);
        }

        private void PlaceFootOnGround(Foot foot)
        {
            if (foot == null || !foot.initialized)
            {
                return;
            }

            ResetContact(foot);
            // Do not feed the smoothed output back into the support ray on a ledge.
            if (!foot.isGroundingWhileStopped) foot.stoppedLocal = foot.transform.localPosition;
            Vector3 targetWorldPosition = foot.parent.TransformPoint(foot.stoppedLocal);
            foot.isGroundingWhileStopped = true;
            // FinishStep already damps the return to rest, including abrupt ledge changes.
            foot.transform.position = ResolveFootGroundPosition(foot, targetWorldPosition);
        }

        // The flat hangar pad supports both soles. Move the whole preview once,
        // before enabling the rig, so the legs stay in their authored pose.
        internal float PreviewHeightCorrection()
        {
            if (leftFoot == null || !leftFoot.transform || !leftFoot.transform.parent)
            {
                return 0f;
            }

            Vector3 sole = leftFoot.transform.position;
            return ResolveFootGroundPosition(leftFoot, sole).y - sole.y;
        }

        private Vector3 ResolveFootGroundPosition(Foot foot, Vector3 targetWorldPosition)
        {
            float scale = VehicleScaleUtility.GetUniformScale(vehicleRoot != null ? vehicleRoot.transform : transform);
            Vector3 rayOrigin = targetWorldPosition;
            rayOrigin.y = Mathf.Max(rayOrigin.y + .5f * scale, foot.transform.parent.position.y);
            if (Physics.Raycast(
                    rayOrigin,
                    Vector3.down,
                    out RaycastHit hit,
                    groundCheckDistance * scale,
                    groundLayer,
                    QueryTriggerInteraction.Ignore))
            {
                targetWorldPosition.y = hit.point.y + footOffset * scale;
            }

            return targetWorldPosition;
        }

        // TwoBoneIK adds its bind offset in world space. A vertical ground
        // correction on a bank otherwise twists the femur out of its socket.
        // Keep the planted height and fore/aft travel, correcting only sideways.
        private void FinishStep(Foot foot, float deltaTime)
        {
            if (foot == null || !foot.initialized || !foot.ankle)
            {
                return;
            }

            Vector3 axis = foot.parent.right;
            Vector3 lateral = Vector3.ProjectOnPlane(axis, Vector3.up);
            if (lateral.sqrMagnitude < .01f)
            {
                return;
            }

            Vector3 rest = foot.parent.TransformPoint(foot.neutralLocalPosition);
            Vector3 tip = foot.transform.position + foot.bindOffset;
            float error = Vector3.Dot(tip - rest, axis);
            tip -= lateral * (error / lateral.sqrMagnitude);
            Vector3 goal = foot.parent.InverseTransformPoint(tip) - foot.hip;

            // Limit the IK target in the hinge plane. A linear target speed limit alone
            // still snaps the knee near full extension. Keep the rig as sole bone writer.
            if (foot.twiceProduct <= .00001f) return;
            if (!foot.hasPose)
            {
                Vector3 initial = foot.parent.InverseTransformPoint(foot.ankle.position) - foot.hip;
                foot.bend = Mathf.Acos(Mathf.Clamp((initial.sqrMagnitude - foot.squaredLengths) /
                    foot.twiceProduct, -1f, 1f)) * Mathf.Rad2Deg;
                foot.swing = Mathf.Atan2(initial.z, -initial.y) * Mathf.Rad2Deg;
                foot.hasPose = true;
            }

            float dt = VehicleMotionSmoothing.Step(deltaTime);
            if (dt <= 0f) return;
            // Plan the swing first. During lift, solve the length from the height at
            // the current swing angle to preserve clearance as the leg moves forward.
            float swingStep = maxSwingSpeed * dt + SwingDegreesPerCycle * _phaseTravel;
            float swing = Mathf.Atan2(goal.z, -goal.y) * Mathf.Rad2Deg;
            bool lifting = (Walking || Turning) && !foot.planted;
            float lengthSquared = goal.sqrMagnitude;
            if (lifting)
            {
                foot.swing = Mathf.MoveTowards(foot.swing, Mathf.Clamp(swing, -65f, 65f), swingStep);
                float length = -goal.y / Mathf.Cos(foot.swing * Mathf.Deg2Rad);
                lengthSquared = length * length;
            }

            float cosine = (lengthSquared - foot.squaredLengths) / foot.twiceProduct;
            float bend = Mathf.Acos(Mathf.Clamp(cosine, -1f, 1f)) * Mathf.Rad2Deg;
            if (Walking || Turning)
            {
                foot.bendVelocity = 0f;
                foot.bend = Mathf.MoveTowards(foot.bend, Mathf.Clamp(bend, LoadedKneeBend, 145f),
                    maxKneeSpeed * dt + KneeDegreesPerCycle * _phaseTravel);
            }
            else
            {
                foot.bend = DampJoint(foot.bend, Mathf.Clamp(bend, 4f, 145f), ref foot.bendVelocity, maxKneeSpeed, dt);
            }

            float reach = Mathf.Sqrt(foot.squaredLengths + foot.twiceProduct * Mathf.Cos(foot.bend * Mathf.Deg2Rad));
            if (!lifting)
            {
                Vector3 forward = foot.parent.InverseTransformDirection(Vector3.Cross(axis, Vector3.up).normalized);
                float distance = Vector3.Dot(goal, forward);
                swing = Mathf.Asin(Mathf.Clamp(distance / reach, -1f, 1f)) + Mathf.Atan2(forward.y, forward.z);
                foot.swing = Mathf.MoveTowards(foot.swing, Mathf.Clamp(swing * Mathf.Rad2Deg, -65f, 65f), swingStep);
            }
            float angle = foot.swing * Mathf.Deg2Rad;
            Vector3 offset = new Vector3(0f, -Mathf.Cos(angle), Mathf.Sin(angle)) * reach;
            foot.transform.position = foot.parent.TransformPoint(foot.hip + offset) - foot.bindOffset;
        }

        private float DampJoint(float current, float target, ref float velocity, float speed, float dt)
        {
            float next = Mathf.SmoothDamp(current, target, ref velocity, legResponseTime, speed, dt);
            return Mathf.MoveTowards(current, next, speed * dt);
        }

        private static void InitializeFoot(Foot foot)
        {
            if (foot == null || foot.transform == null || foot.transform.parent == null)
            {
                return;
            }

            foot.parent = foot.transform.parent;
            foot.neutralLocalPosition = foot.transform.localPosition;
            if (foot.ankle)
            {
                foot.bindOffset = foot.ankle.position - foot.transform.position;
                Transform knee = foot.ankle.parent;
                Transform hip = knee.parent;
                foot.hip = foot.parent.InverseTransformPoint(hip.position);
                Vector3 joint = foot.parent.InverseTransformPoint(knee.position);
                float upper = Vector3.Distance(foot.hip, joint);
                float lower = Vector3.Distance(joint, foot.parent.InverseTransformPoint(foot.ankle.position));
                foot.squaredLengths = upper * upper + lower * lower;
                foot.twiceProduct = 2f * upper * lower;
            }
            foot.initialized = true;
        }

        private Vector3 ComputeWalkOffset(float phase, RobotMovementGlobalSettings settings)
        {
            float halfStep = stepDistance * Mathf.Max(0.01f, settings.leggedStepDistanceMultiplier) * 0.5f;
            float horizontal;
            float vertical = 0f;

            if (phase < 0.5f)
            {
                horizontal = Mathf.Lerp(halfStep, -halfStep, phase / 0.5f);
            }
            else
            {
                float t = (phase - 0.5f) / 0.5f;
                horizontal = Mathf.Lerp(-halfStep, halfStep, Mathf.SmoothStep(0f, 1f, t));
                float arc = Mathf.Sin(Mathf.PI * t);
                float height = stepHeight * Mathf.Max(.01f, settings.leggedStepHeightMultiplier) * _currentWalkWeight
                               + turnLiftHeight * _currentTurnWeight;
                vertical = arc * arc * (2f - arc) * height;
            }

            return new Vector3(0f, vertical, horizontal * _currentWalkWeight);
        }

        private float GetTurnStepDuration(RobotMovementGlobalSettings settings)
        {
            return Mathf.Max(
                0.0001f,
                turnStepDuration * Mathf.Max(0.01f, settings.leggedTurnStepDurationMultiplier));
        }

        private void SampleHorizontalSpeed()
        {
            Transform speedTransform = vehicleRoot.objectMover != null
                ? vehicleRoot.objectMover.transform
                : transform;
            Vector3 currentPosition = speedTransform.position;
            if (!_hasLastWorldPosition)
            {
                _lastWorldPosition = currentPosition;
                _hasLastWorldPosition = true;
                _travel = 0f;
                return;
            }

            Vector3 delta = currentPosition - _lastWorldPosition;
            _lastWorldPosition = currentPosition;
            delta.y = 0f;
            _travel = Vector3.Dot(delta, speedTransform.forward);
            float rawSpeed = delta.magnitude / Mathf.Max(Time.deltaTime, 0.0001f);
            float t = 1f - Mathf.Exp(-Mathf.Max(0.01f, strideSpeedSmoothing) * Time.deltaTime);
            _smoothedHorizontalSpeed = Mathf.Lerp(_smoothedHorizontalSpeed, rawSpeed, t);
        }

        private RobotMovementGlobalSettings GetMovementSettings()
        {
            return vehicleRoot.IsServerInitialized
                ? ServerSettings.GetRobotMovement()
                : RemoteServerSettings.RobotMovement;
        }
    }
}
