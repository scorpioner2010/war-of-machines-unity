using FishNet.Object;
using RAV.Scripts.Audio;
using RAV.Scripts.Diagnostics;
using UnityEngine;

namespace RAV.Scripts.Gameplay.Robots
{
    [DefaultExecutionOrder(-20)]
    public class VehicleTurretRotationController : NetworkBehaviour, IVehicleRootAware, IVehicleInitializable, IVehicleStatsConsumer
    {
        public VehicleRoot vehicleRoot;

        [Range(0f, 1f)] public float chassisTiltFraction = .5f;
        private Quaternion _lean = Quaternion.identity;

        public float rotationSpeed = 30f;
        public float maxLocalYaw = 0f;
        public bool startAlignedToChassis = true;

        private float _localYaw;
        private float _targetYawServer;
        private Transform _chassisTransform;
        private AudioPreset _rotationAudio;
        private bool _wasRotatingForAudio;

        public float CurrentLocalYaw => _localYaw;

        public void SetVehicleRoot(VehicleRoot root)
        {
            vehicleRoot = root;
        }

        public void ApplyVehicleStats(VehicleRuntimeStats stats)
        {
            if (stats != null && stats.TurretTraverseSpeed > 0f)
            {
                rotationSpeed = stats.TurretTraverseSpeed;
            }
        }

        public void OnVehicleInitialized(VehicleInitializationContext context)
        {
            if (context.IsServer || (context.IsOwner && !context.IsMenu))
            {
                Init();
            }
        }

        public void Init()
        {
            if (vehicleRoot == null || vehicleRoot.objectMover == null)
            {
                return;
            }

            _chassisTransform = vehicleRoot.objectMover.transform;

            if (startAlignedToChassis)
            {
                _localYaw = 0f;
            }
            else
            {
                Vector3 chassisFwd = _chassisTransform.forward;
                chassisFwd.y = 0f;
                if (chassisFwd.sqrMagnitude > 1e-6f)
                {
                    chassisFwd.Normalize();
                }

                Vector3 turretFwd = transform.forward;
                turretFwd.y = 0f;
                if (turretFwd.sqrMagnitude > 1e-6f)
                {
                    turretFwd.Normalize();
                }

                _localYaw = Vector3.SignedAngle(chassisFwd, turretFwd, Vector3.up);
            }

            _targetYawServer = _localYaw;
            ApplyPose();
        }

        private void ApplyPose()
        {
            // Sample the aligned hull, never the yaw-only movement controller or the feet.
            var alignment = vehicleRoot.groundAlignmentController;
            var walker = vehicleRoot.walkerAnimationController;
            Transform hull = walker ? walker.bodyTransform : null;
            if (!hull && alignment && alignment.targets != null && alignment.targets.Length > 0)
            {
                hull = alignment.targets[0]?.transform;
            }
            _lean = hull && hull.up.y > 0f
                ? Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(Vector3.up, hull.up), chassisTiltFraction)
                : Quaternion.identity;

            transform.rotation = _lean * _chassisTransform.rotation * Quaternion.Euler(0f, _localYaw, 0f);
        }

        internal Quaternion StabilizedParent(Transform parent)
        {
            return Quaternion.Inverse(_lean) * parent.rotation;
        }

        // The pivot follows the leaning armor but the gun axes stay horizon-stabilized.
        internal void PredictGunFrame(Transform gun, Quaternion heading, out Vector3 pivot, out Quaternion axes)
        {
            Quaternion delta = heading * Quaternion.Inverse(transform.rotation);
            pivot = transform.position + _lean * delta * (gun.position - transform.position);
            axes = gun.parent ? delta * gun.parent.rotation : heading;
        }

        [Server]
        public void SetTargetYawServer(float targetLocalYaw)
        {
            SetTargetYaw(targetLocalYaw);
        }

        public void SetTargetYaw(float targetLocalYaw)
        {
            if (maxLocalYaw > 0f)
            {
                float half = Mathf.Abs(maxLocalYaw);
                targetLocalYaw = Mathf.Clamp(targetLocalYaw, -half, half);
            }

            _targetYawServer = targetLocalYaw;
        }

        private void LateUpdate()
        {
            using (ProfileScope.Measure(IsServerInitialized ? "Server.VehicleTurret.LateUpdate" : "Client.VehicleTurret.LateUpdate", IsServerInitialized ? DiagnosticsCategories.Server : DiagnosticsCategories.Client))
            {
                if (!ShouldDriveRotation())
                {
                    StopRotationAudio();
                    return;
                }

                // A remote observer may start receiving replicated aim after spawn.
                if (!_chassisTransform)
                {
                    if (!vehicleRoot || !vehicleRoot.objectMover)
                    {
                        return;
                    }
                    _chassisTransform = vehicleRoot.objectMover.transform;
                }

                bool wasRotating = _wasRotatingForAudio;
                _localYaw = VehicleMotionSmoothing.Angle(_localYaw, _targetYawServer, 32f, rotationSpeed, Time.deltaTime);

                ApplyPose();
                bool isRotating = HasTargetYawError(_localYaw, _targetYawServer);
                UpdateRotationAudio(isRotating, wasRotating);
            }
        }

        private void UpdateRotationAudio(bool isRotating, bool wasRotating)
        {
            if (!IsClientInitialized)
            {
                return;
            }

            if (isRotating)
            {
                if (_rotationAudio == null)
                {
                    _rotationAudio = SoundCaller.PlayLoopedSfx(AudioEventNames.TurretRotation, transform);
                }

                _rotationAudio?.SetPlaybackVolume(1f);
            }
            else
            {
                StopRotationAudio();
                if (wasRotating)
                {
                    SoundCaller.PlaySfx(AudioEventNames.TurretRotationFinished, transform.position);
                }
            }

            _wasRotatingForAudio = isRotating;
        }

        private void StopRotationAudio()
        {
            _rotationAudio?.Stop();
            _rotationAudio = null;
            _wasRotatingForAudio = false;
        }

        private void OnDisable()
        {
            StopRotationAudio();
        }

        private static bool HasTargetYawError(float currentYaw, float targetYaw)
        {
            return Mathf.DeltaAngle(currentYaw, targetYaw) != 0f;
        }

        private bool ShouldDriveRotation()
        {
            if (IsServerInitialized)
            {
                return true;
            }

            return vehicleRoot != null
                   && !vehicleRoot.IsMenu
                   && (IsOwner
                       || (vehicleRoot.inputManager != null
                           && vehicleRoot.inputManager.HasReplicatedAim));
        }
    }
}
