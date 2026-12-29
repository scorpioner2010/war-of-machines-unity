using UnityEngine;

namespace RAV.Scripts.Gameplay.Robots
{
    public struct VehicleAimInputResult
    {
        public bool HasState;
        public float YawDeg;
        public float PitchDeg;
        public Vector3 CameraAimPoint;
        public Vector3 CameraAimForward;
    }

    public static class VehicleAimInputSolver
    {
        public static VehicleAimInputResult Solve(
            VehicleRoot vehicleRoot,
            Transform cameraTransform,
            float currentTurretYawLocal,
            float currentGunPitchLocal)
        {
            VehicleAimInputResult result = new VehicleAimInputResult();

            if (vehicleRoot == null
                || vehicleRoot.objectMover == null
                || vehicleRoot.robotHullRotation == null
                || vehicleRoot.weaponAimAtCamera == null)
            {
                return result;
            }

            WeaponAimController weaponAim = vehicleRoot.weaponAimAtCamera;
            if (cameraTransform == null)
            {
                result.HasState = true;
                result.CameraAimPoint = weaponAim.CurrentAimPoint;
                return result;
            }

            weaponAim.ResolveCameraAim(cameraTransform, out Vector3 cameraAimPoint, out Vector3 cameraAimForward);
            return SolveForAimPoint(
                vehicleRoot,
                cameraAimPoint,
                cameraAimForward,
                currentTurretYawLocal,
                currentGunPitchLocal);
        }

        public static VehicleAimInputResult SolveForAimPoint(
            VehicleRoot vehicleRoot,
            Vector3 targetAimPoint,
            Vector3 targetAimForward,
            float currentTurretYawLocal,
            float currentGunPitchLocal)
        {
            VehicleAimInputResult result = new VehicleAimInputResult();

            if (vehicleRoot == null
                || vehicleRoot.objectMover == null
                || vehicleRoot.robotHullRotation == null
                || vehicleRoot.weaponAimAtCamera == null)
            {
                return result;
            }

            Transform chassis = vehicleRoot.objectMover.transform;
            Vector3 chassisFwd = chassis.forward;
            chassisFwd.y = 0f;

            float turretYawLocal = currentTurretYawLocal;
            Vector3 targetYawFlat = targetAimPoint - vehicleRoot.robotHullRotation.transform.position;
            targetYawFlat.y = 0f;
            if (targetYawFlat.sqrMagnitude <= 1e-6f)
            {
                targetYawFlat = targetAimForward;
                targetYawFlat.y = 0f;
            }

            if (chassisFwd.sqrMagnitude > 1e-6f && targetYawFlat.sqrMagnitude > 1e-6f)
            {
                chassisFwd.Normalize();
                targetYawFlat.Normalize();
                turretYawLocal = SignedPlanarAngle(chassisFwd, targetYawFlat, Vector3.up);

                float maxLocalYaw = vehicleRoot.robotHullRotation.maxLocalYaw;
                if (maxLocalYaw > 0f)
                {
                    float half = Mathf.Abs(maxLocalYaw);
                    turretYawLocal = Mathf.Clamp(turretYawLocal, -half, half);
                }
            }

            float gunPitchLocal = ComputeTargetGunPitch(
                vehicleRoot,
                targetAimPoint,
                targetAimForward,
                turretYawLocal,
                currentGunPitchLocal);

            result.HasState = true;
            result.YawDeg = turretYawLocal;
            result.PitchDeg = gunPitchLocal;
            result.CameraAimPoint = targetAimPoint;
            result.CameraAimForward = targetAimForward;
            return result;
        }

        // For nearly parallel directions the dot product alone rounds to 1.
        // Retain the signed sine so tiny changes at high zoom remain continuous.
        private static float SignedPlanarAngle(Vector3 from, Vector3 to, Vector3 axis)
        {
            float sine = Vector3.Dot(axis, Vector3.Cross(from, to));
            float cosine = Vector3.Dot(from, to);
            return Mathf.Atan2(sine, cosine) * Mathf.Rad2Deg;
        }

        private static float ComputeTargetGunPitch(
            VehicleRoot vehicleRoot,
            Vector3 cameraAimPoint,
            Vector3 cameraAimForward,
            float targetYawDeg,
            float currentGunPitchLocal)
        {
            WeaponAimController weaponAim = vehicleRoot.weaponAimAtCamera;
            Transform gun = weaponAim.gun;
            if (gun == null)
            {
                return 0f;
            }

            Transform turret = vehicleRoot.robotHullRotation.transform;
            Transform chassis = vehicleRoot.objectMover.transform;
            Quaternion targetTurretRotation = chassis.rotation * Quaternion.Euler(0f, targetYawDeg, 0f);
            Quaternion turretDelta = targetTurretRotation * Quaternion.Inverse(turret.rotation);

            Vector3 targetGunPosition = turret.position + turretDelta * (gun.position - turret.position);
            Quaternion targetParentRotation = gun.parent != null
                ? turretDelta * gun.parent.rotation
                : targetTurretRotation;

            Quaternion baseGunRotation = targetParentRotation * weaponAim.InitialLocalRotation;
            Vector3 pitchAxisWorld = baseGunRotation * WeaponAimController.AxisToVector(weaponAim.localPitchAxis);
            Vector3 forwardWorld = baseGunRotation * WeaponAimController.AxisToVector(weaponAim.localForwardAxis);

            if (pitchAxisWorld.sqrMagnitude <= 1e-6f || forwardWorld.sqrMagnitude <= 1e-6f)
            {
                return currentGunPitchLocal;
            }

            pitchAxisWorld.Normalize();
            forwardWorld.Normalize();

            Vector3 targetDirection = cameraAimPoint - targetGunPosition;
            if (targetDirection.sqrMagnitude <= 1e-6f)
            {
                targetDirection = cameraAimForward;
            }
            if (targetDirection.sqrMagnitude <= 1e-6f)
            {
                return currentGunPitchLocal;
            }

            targetDirection.Normalize();

            Vector3 forwardProjected = Vector3.ProjectOnPlane(forwardWorld, pitchAxisWorld);
            Vector3 targetProjected = Vector3.ProjectOnPlane(targetDirection, pitchAxisWorld);
            if (forwardProjected.sqrMagnitude <= 1e-6f || targetProjected.sqrMagnitude <= 1e-6f)
            {
                return currentGunPitchLocal;
            }

            forwardProjected.Normalize();
            targetProjected.Normalize();

            float pitch = SignedPlanarAngle(forwardProjected, targetProjected, pitchAxisWorld) + weaponAim.pitchOffset;
            return Mathf.Clamp(pitch, weaponAim.minPitch, weaponAim.maxPitch);
        }
    }
}
