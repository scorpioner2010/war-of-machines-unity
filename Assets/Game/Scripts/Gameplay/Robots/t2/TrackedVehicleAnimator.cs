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
        private Vector2 _trackSpeeds;
        private Vector2 _wheelSpeeds;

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
            float forwardInput = movement.y;
            float turnInput = forwardInput < 0f ? -movement.x : movement.x;
            float trackForwardInput = -forwardInput;

            ResolveTrackSpeeds(trackForwardInput, turnInput, out float leftTrackSpeed, out float rightTrackSpeed);
            ResolveTrackSpeeds(forwardInput, turnInput, out float leftWheelSpeed, out float rightWheelSpeed);

            // Blend the resolved sides so braking, reversing and pivoting cannot
            // switch belt and wheel direction in one network update.
            float blend = VehicleMotionSmoothing.Blend(16f, Time.deltaTime);
            _trackSpeeds = Vector2.Lerp(_trackSpeeds, new Vector2(leftTrackSpeed, rightTrackSpeed), blend);
            _wheelSpeeds = Vector2.Lerp(_wheelSpeeds, new Vector2(leftWheelSpeed, rightWheelSpeed), blend);
            AnimateTrackTextures(_trackSpeeds.x, _trackSpeeds.y);
            RotateWheels(leftWheels, _wheelSpeeds.x);
            RotateWheels(rightWheels, _wheelSpeeds.y);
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
            _trackSpeeds = _wheelSpeeds = Vector2.zero;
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

        private void AnimateTrackTextures(float leftSpeed, float rightSpeed)
        {
            if (trackRenderers != null && trackRenderers.Length > 0 && trackRenderers[0] != null)
            {
                Material leftMaterial = trackRenderers[0].material;
                Vector2 offset = leftMaterial.mainTextureOffset;
                offset.y -= leftSpeed * VehicleMotionSmoothing.Step(Time.deltaTime);
                leftMaterial.mainTextureOffset = offset;
            }

            if (trackRenderers != null && trackRenderers.Length > 1 && trackRenderers[1] != null)
            {
                Material rightMaterial = trackRenderers[1].material;
                Vector2 offset = rightMaterial.mainTextureOffset;
                offset.y -= rightSpeed * VehicleMotionSmoothing.Step(Time.deltaTime);
                rightMaterial.mainTextureOffset = offset;
            }
        }

        private static void RotateWheels(Wheel[] wheels, float inputSpeed)
        {
            if (wheels == null || Mathf.Abs(inputSpeed) <= 0.001f)
            {
                return;
            }

            float deltaTime = VehicleMotionSmoothing.Step(Time.deltaTime);
            for (int i = 0; i < wheels.Length; i++)
            {
                Wheel wheel = wheels[i];
                if (wheel == null || wheel.transform == null || wheel.transform.parent == null)
                {
                    continue;
                }

                wheel.transform.Rotate(Vector3.back * inputSpeed * deltaTime * wheel.rotationSpeed);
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
