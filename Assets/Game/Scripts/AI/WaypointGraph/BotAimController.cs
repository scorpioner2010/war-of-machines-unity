using RAV.Scripts.Gameplay.Robots;
using RAV.Scripts.Server;
using UnityEngine;

namespace RAV.Scripts.AI.WaypointGraph
{
    internal sealed class BotAimController
    {
        internal void StabilizeSettledYaw(VehicleRoot self, Vector3 point, ref VehicleAimInputResult aim)
        {
            // Repeated sub-pixel adjustments continually reopen the dispersion circle.
            // Bound the dead band by both angle and world-space error at the target.
            float distance = Vector3.Distance(BotCombatUtility.GetAimOrigin(self), point);
            float tolerance = Mathf.Min(0.18f, Mathf.Atan2(0.12f, distance) * Mathf.Rad2Deg);
            float current = self.robotHullRotation.CurrentLocalYaw;
            if (Mathf.Abs(Mathf.DeltaAngle(current, aim.YawDeg)) <= tolerance)
                aim.YawDeg = current;
        }

        internal bool IsReachable(VehicleRoot self, Vector3 targetPoint, VehicleAimInputResult aim)
        {
            if (self == null || self.objectMover == null || self.robotHullRotation == null ||
                self.weaponAimAtCamera == null || self.weaponAimAtCamera.gun == null)
                return false;

            if (!aim.HasState) return false;

            // The solver clamps the commanded angles. Only a solution on a stop
            // needs a further check against the gun's predicted forward vector.
            var weapon = self.weaponAimAtCamera;
            float yawLimit = self.robotHullRotation.maxLocalYaw;
            if (aim.PitchDeg > weapon.minPitch && aim.PitchDeg < weapon.maxPitch &&
                (yawLimit <= 0f || Mathf.Abs(aim.YawDeg) < yawLimit))
                return true;

            Transform turret = self.robotHullRotation.transform;
            Transform gun = weapon.gun;
            Quaternion delta = self.objectMover.transform.rotation * Quaternion.Euler(0f, aim.YawDeg, 0f)
                               * Quaternion.Inverse(turret.rotation);
            Quaternion parent = gun.parent != null ? delta * gun.parent.rotation : delta * turret.rotation;
            Quaternion pitch = Quaternion.AngleAxis(aim.PitchDeg - weapon.pitchOffset,
                WeaponAimController.AxisToVector(weapon.localPitchAxis));
            Vector3 forward = parent * weapon.InitialLocalRotation * pitch
                              * WeaponAimController.AxisToVector(weapon.localForwardAxis);
            Vector3 gunPosition = turret.position + delta * (gun.position - turret.position);
            return Vector3.Angle(forward, targetPoint - gunPosition) <= 1f;
        }

        public VehicleAimInputResult SolveAim(VehicleRoot vehicleRoot, Vector3 aimPoint, Vector3 aimForward)
        {
            if (vehicleRoot == null || vehicleRoot.robotHullRotation == null || vehicleRoot.weaponAimAtCamera == null)
            {
                return default;
            }

            return VehicleAimInputSolver.SolveForAimPoint(
                vehicleRoot,
                aimPoint,
                aimForward,
                vehicleRoot.robotHullRotation.CurrentLocalYaw,
                vehicleRoot.weaponAimAtCamera.CurrentLocalPitch);
        }

        public Vector3 ResolveAimForward(VehicleRoot vehicleRoot, Vector3 aimPoint)
        {
            Vector3 origin = BotCombatUtility.GetAimOrigin(vehicleRoot);
            Vector3 forward = aimPoint - origin;
            if (!BotCombatUtility.IsFinite(forward) || forward.sqrMagnitude <= 0.000001f)
            {
                forward = vehicleRoot != null ? vehicleRoot.transform.forward : Vector3.forward;
            }

            if (!BotCombatUtility.IsFinite(forward) || forward.sqrMagnitude <= 0.000001f)
            {
                return Vector3.forward;
            }

            return forward.normalized;
        }

        public bool IsAimAligned(
            VehicleRoot vehicleRoot,
            VehicleAimInputResult aimResult,
            Vector3 aimPoint,
            BotCombatSettings settings)
        {
            if (vehicleRoot == null || vehicleRoot.robotHullRotation == null || vehicleRoot.weaponAimAtCamera == null)
            {
                return false;
            }

            VehicleTurretRotationController turret = vehicleRoot.robotHullRotation;
            WeaponAimController weaponAim = vehicleRoot.weaponAimAtCamera;

            float yawError = Mathf.Abs(Mathf.DeltaAngle(turret.CurrentLocalYaw, aimResult.YawDeg));
            if (yawError > settings.maxAimYawErrorDeg)
            {
                return false;
            }

            float pitchError = Mathf.Abs(Mathf.DeltaAngle(weaponAim.CurrentLocalPitch, aimResult.PitchDeg));
            if (pitchError > settings.maxAimPitchErrorDeg)
            {
                return false;
            }

            return GetMuzzleAimErrorDeg(vehicleRoot, aimPoint) <= settings.maxMuzzleAimErrorDeg;
        }

        public float EstimateAimErrorDeg(VehicleRoot vehicleRoot, VehicleAimInputResult aimResult, Vector3 aimPoint)
        {
            if (vehicleRoot == null || vehicleRoot.robotHullRotation == null || vehicleRoot.weaponAimAtCamera == null)
            {
                return float.PositiveInfinity;
            }

            float yawError = Mathf.Abs(Mathf.DeltaAngle(vehicleRoot.robotHullRotation.CurrentLocalYaw, aimResult.YawDeg));
            float pitchError = Mathf.Abs(Mathf.DeltaAngle(vehicleRoot.weaponAimAtCamera.CurrentLocalPitch, aimResult.PitchDeg));
            float muzzleError = GetMuzzleAimErrorDeg(vehicleRoot, aimPoint);
            return yawError + pitchError + muzzleError;
        }

        private static float GetMuzzleAimErrorDeg(VehicleRoot vehicleRoot, Vector3 aimPoint)
        {
            if (vehicleRoot == null || vehicleRoot.weaponAimAtCamera == null)
            {
                return float.PositiveInfinity;
            }

            Vector3 origin = BotCombatUtility.GetAimOrigin(vehicleRoot);
            Vector3 desiredDirection = aimPoint - origin;
            if (!BotCombatUtility.IsFinite(desiredDirection) || desiredDirection.sqrMagnitude <= 0.000001f)
            {
                return float.PositiveInfinity;
            }

            desiredDirection.Normalize();
            Vector3 muzzleForward = vehicleRoot.weaponAimAtCamera.GetCurrentAimForwardWorld();
            if (!BotCombatUtility.IsFinite(muzzleForward) || muzzleForward.sqrMagnitude <= 0.000001f)
            {
                return float.PositiveInfinity;
            }

            muzzleForward.Normalize();
            return Vector3.Angle(muzzleForward, desiredDirection);
        }
    }
}
