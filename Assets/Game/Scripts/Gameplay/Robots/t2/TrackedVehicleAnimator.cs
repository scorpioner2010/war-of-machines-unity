using UnityEngine;
using RAV.Scripts.Audio;

namespace RAV.Scripts.Gameplay.Robots.t2
{
    [DisallowMultipleComponent]
    public sealed class TrackedVehicleAnimator : MonoBehaviour, IVehicleRootAware
    {
        [System.Serializable]
        public sealed class Wheel
        {
            public Transform transform;
            public float rotationSpeed = 2500f;
            [HideInInspector] public float radius;
            [System.NonSerialized] public float rollSign;
        }

        private const float InputThreshold = 0.01f;
        private const float MovingInnerTrackMinSpeedRatio = 1f / 3f;

        public VehicleRoot vehicleRoot;
        public Renderer[] trackRenderers = System.Array.Empty<Renderer>();

        public float forwardBackwardSpeed = 1f;
        public float turnInPlaceSpeed = 0.7f;
        public float turnWhileMovingSpeed = 0.5f;

        public Wheel[] leftWheels = System.Array.Empty<Wheel>();
        public Wheel[] rightWheels = System.Array.Empty<Wheel>();

        private AudioPreset _movementAudio;
        private float _movementVolume;
        // Pitch in world metres at the authored vehicle scale.
        [SerializeField] private Vector2 linkPitch;
        private bool _hasPose;
        [SerializeField] private TrackRun[] runs = System.Array.Empty<TrackRun>();
        private Vector3 _previousPosition, _previousForward;
        private Vector2 _pendingTravel, _beltVelocity;

        public void SetVehicleRoot(VehicleRoot root)
        {
            vehicleRoot = root;
        }

        private void Update()
        {
            if (vehicleRoot == null
                || vehicleRoot.inputManager == null
                || (vehicleRoot.health != null && vehicleRoot.health.IsDead))
            {
                StopMovementAudio();
                return;
            }

            Vector2 movement = vehicleRoot.inputManager.AnimMove;
            UpdateMovementAudio(movement);
        }

        private void UpdateMovementAudio(Vector2 movement)
        {
            float targetVolume = Mathf.Clamp01(movement.magnitude);
            _movementVolume = Mathf.MoveTowards(_movementVolume, targetVolume, Time.deltaTime / 0.5f);

            if (_movementAudio == null && _movementVolume > 0.001f)
            {
                _movementAudio = SoundCaller.PlayLoopedSfx(
                    AudioEventNames.TrackedMovement,
                    GetMovementAudioTransform());
            }

            if (_movementAudio != null)
            {
                _movementAudio.SetPlaybackVolume(_movementVolume);
            }

            if (_movementAudio != null && _movementVolume <= 0.001f && targetVolume <= 0.001f)
            {
                StopMovementAudio();
            }
        }

        private void StopMovementAudio()
        {
            _movementAudio?.Stop();
            _movementAudio = null;
            _movementVolume = 0f;
        }

        private Transform GetMovementAudioTransform()
        {
            return vehicleRoot != null && vehicleRoot.objectMover != null
                ? vehicleRoot.objectMover.transform
                : transform;
        }

        private void OnDisable()
        {
            ResetTravel();
            StopMovementAudio();
        }

        private void ResolveTrackSpeeds(
            float forwardInput,
            float turnInput,
            out float leftSpeed,
            out float rightSpeed)
        {
            float forwardBackwardMagnitude = Mathf.Abs(forwardBackwardSpeed);
            float turnInPlaceMagnitude = Mathf.Abs(turnInPlaceSpeed);
            float turnWhileMovingMagnitude = Mathf.Abs(turnWhileMovingSpeed);

            leftSpeed = 0f;
            rightSpeed = 0f;

            if (Mathf.Abs(forwardInput) > InputThreshold && Mathf.Abs(turnInput) < InputThreshold)
            {
                leftSpeed = forwardInput * forwardBackwardMagnitude;
                rightSpeed = forwardInput * forwardBackwardMagnitude;
            }
            else if (Mathf.Abs(forwardInput) < InputThreshold && Mathf.Abs(turnInput) > InputThreshold)
            {
                leftSpeed = turnInput * turnInPlaceMagnitude;
                rightSpeed = -turnInput * turnInPlaceMagnitude;
            }
            else if (Mathf.Abs(forwardInput) > InputThreshold && Mathf.Abs(turnInput) > InputThreshold)
            {
                float boundedTurnInput = Mathf.Sign(turnInput)
                    * Mathf.Min(Mathf.Abs(turnInput), Mathf.Abs(forwardInput));
                leftSpeed = (forwardInput + boundedTurnInput) * turnWhileMovingMagnitude;
                rightSpeed = (forwardInput - boundedTurnInput) * turnWhileMovingMagnitude;
                EnsureMovingInnerTrackSpeed(forwardInput, ref leftSpeed, ref rightSpeed);
            }
        }

        private void ResetTravel()
        {
            _hasPose = false;
            _pendingTravel = _beltVelocity = Vector2.zero;
        }

        // Critically damped step response. Spread a position packet over render frames
        // while preserving every metre of travel, including a short move followed by a stop.
        private float TakeTravel(int side, float distance, float dt)
        {
            const float response = 36f;
            float due = _pendingTravel[side] + distance;
            float speed = _beltVelocity[side];
            if (Mathf.Abs(due) < .00005f && Mathf.Abs(speed) < .002f)
            {
                _pendingTravel[side] = _beltVelocity[side] = 0f;
                return due;
            }

            float decay = Mathf.Exp(-response * dt);
            float change = (response * due - speed) * dt;
            _pendingTravel[side] = (due + change) * decay;
            _beltVelocity[side] = (speed + response * change) * decay;
            return due - _pendingTravel[side];
        }

        private void LateUpdate()
        {
            if (vehicleRoot == null || (vehicleRoot.health != null && vehicleRoot.health.IsDead)
                || runs == null || runs.Length != 2 || trackRenderers == null || trackRenderers.Length < 2 || !trackRenderers[0] || !trackRenderers[1])
            {
                ResetTravel();
                return;
            }

            Transform chassis = GetMovementAudioTransform();
            Vector3 forward = Vector3.ProjectOnPlane(chassis.forward, Vector3.up).normalized;
            Vector3 position = chassis.position;
            Vector3 delta = position - _previousPosition;
            float jumpLimit = Mathf.Max(5f, 85f * Time.deltaTime);
            if (_hasPose && (delta.sqrMagnitude > jumpLimit * jumpLimit || Vector3.Dot(forward, _previousForward) < .5f))
                ResetTravel();

            if (_hasPose)
            {
                // A changing suspension pose or renderer AABB must not drive either sprocket.
                Vector3 heading = (forward + _previousForward).normalized;
                float travel = Vector3.Dot(delta, heading);
                if (Mathf.Abs(travel) > .00001f)
                {
                    float grade = Mathf.Clamp(delta.y, -Mathf.Abs(travel), Mathf.Abs(travel));
                    travel = Mathf.Sign(travel) * Mathf.Sqrt(travel * travel + grade * grade);
                }
                float yaw = Vector3.SignedAngle(_previousForward, forward, Vector3.up) * Mathf.Deg2Rad;
                for (int side = 0; side < 2; ++side)
                {
                    float offset = runs[side].lateralOffset;
                    float step = TakeTravel(side, travel - yaw * offset, Time.deltaTime);
                    Advance(side, step, side == 0 ? leftWheels : rightWheels);
                }
            }
            _previousPosition = position;
            _previousForward = forward;
            _hasPose = true;
        }

        private void Advance(int side, float distance, Wheel[] wheels)
        {
            if (linkPitch[side] > 0f && trackRenderers[side] is SkinnedMeshRenderer skin)
                runs[side].Move(skin, distance / linkPitch[side]);

            if (wheels == null || distance == 0f) return;
            foreach (Wheel wheel in wheels)
            {
                if (wheel == null || !wheel.transform || wheel.radius <= .01f) continue;
                // Axles are mirrored on some prefabs. Rotate about the hub's own bearing,
                // even when the visual chassis rolls independently of the movement root.
                if (wheel.rollSign == 0f)
                    wheel.rollSign = Mathf.Sign(Vector3.Dot(wheel.transform.forward, GetMovementAudioTransform().right));
                wheel.transform.Rotate(0f, 0f, wheel.rollSign * distance * Mathf.Rad2Deg / wheel.radius, Space.Self);
            }
        }

        private void EnsureMovingInnerTrackSpeed(
            float forwardInput,
            ref float leftInputSpeed,
            ref float rightInputSpeed)
        {
            float leftMagnitude = Mathf.Abs(leftInputSpeed);
            float rightMagnitude = Mathf.Abs(rightInputSpeed);

            if (leftMagnitude >= rightMagnitude)
            {
                rightInputSpeed = GetMovingInnerTrackSpeed(forwardInput, rightInputSpeed, leftMagnitude);
                return;
            }

            leftInputSpeed = GetMovingInnerTrackSpeed(forwardInput, leftInputSpeed, rightMagnitude);
        }

        private static float GetMovingInnerTrackSpeed(
            float forwardInput,
            float innerTrackSpeed,
            float outerTrackMagnitude)
        {
            float minInnerTrackMagnitude = outerTrackMagnitude * MovingInnerTrackMinSpeedRatio;
            if (Mathf.Abs(innerTrackSpeed) >= minInnerTrackMagnitude)
            {
                return innerTrackSpeed;
            }

            return Mathf.Sign(forwardInput) * minInnerTrackMagnitude;
        }
    }
}
