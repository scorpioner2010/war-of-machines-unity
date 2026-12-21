using RAV.Scripts.Gameplay.Robots;
using RAV.Scripts.Server;
using UnityEngine;

namespace RAV.Scripts.AI.WaypointGraph
{
    internal sealed class BotFireDecision
    {
        private readonly BotAimController _aimController;

        public BotFireDecision(BotAimController aimController)
        {
            _aimController = aimController;
        }

        public bool CanShootAtTarget(
            VehicleRoot vehicleRoot,
            BotCombatState state,
            VehicleAimInputResult aimResult,
            Vector3 aimPoint,
            BotCombatSettings settings,
            float now,
            bool movingTarget,
            float trackingSeconds,
            float requiredReadiness)
        {
            if (now - state.TargetAcquiredTime < settings.minTargetHoldBeforeFire || now < state.FireAllowedTime)
            {
                return false;
            }

            if (vehicleRoot.weaponReloadController == null || !vehicleRoot.weaponReloadController.ServerCanFire)
            {
                return false;
            }

            if (vehicleRoot.shooterNet == null)
            {
                return false;
            }

            if (!_aimController.IsAimAligned(vehicleRoot, aimResult, aimPoint, settings))
            {
                return false;
            }

            var shooter = vehicleRoot.shooterNet;
            if (IsFullyAimed(shooter.MinDispersionDeg, shooter.MaxDispersionDeg,
                shooter.ServerCurrentDispersionDeg, settings))
            {
                return true;
            }

            float range = Vector3.Distance(BotCombatUtility.GetAimOrigin(vehicleRoot), aimPoint);
            if (!movingTarget && CanTakeCloseShot(trackingSeconds, range, shooter.MinDispersionDeg,
                shooter.MaxDispersionDeg, shooter.ServerCurrentDispersionDeg))
            {
                return true;
            }
            return CanTakeTrackingShot(movingTarget, trackingSeconds, range,
                shooter.MinDispersionDeg, shooter.MaxDispersionDeg, shooter.ServerCurrentDispersionDeg, requiredReadiness);
        }

        internal static bool CanTakeCloseShot(float seconds, float range, float min, float max, float current)
        {
            // Only after settling and alignment. Limit the dispersion radius at the target to 35 cm.
            return seconds >= 0.6f && range > 0f && range <= 28f && max > min
                   && current <= min + (max - min) * 0.22f
                   && current <= Mathf.Atan2(0.35f, range) * Mathf.Rad2Deg;
        }

        internal static bool CanTakeTrackingShot(bool movingTarget, float seconds, float range,
            float min, float max, float current, float requiredReadiness)
        {
            if (!movingTarget || seconds < 0.45f || max <= min || range <= 0f)
            {
                return false;
            }

            // Start with a narrow shot cone. Allow more error up close, then
            // relax the tactic threshold as continuous tracking opens the circle.
            float span = max - min;
            float angularRadius = Mathf.Atan2(0.8f, range) * Mathf.Rad2Deg;
            float preferred = Mathf.Min(angularRadius / span, 1f - Mathf.Clamp01(requiredReadiness));
            float wait = Mathf.InverseLerp(0.45f, Mathf.Lerp(1.1f, 2.1f, Mathf.Clamp01(range / 120f)), seconds);
            // Turret traverse alone can sustain 50% bloom. Never force the gun
            // to minimum dispersion or relax reload, target or muzzle checks.
            float permitted = Mathf.Lerp(Mathf.Clamp(preferred, 0.025f, 0.25f), 0.51f, wait);
            return current <= min + span * permitted;
        }

        internal static bool IsFullyAimed(float minimum, float maximum, float current, BotCombatSettings settings)
        {
            // Dispersion settles exponentially. Require a rounded 100% even on
            // old server presets that allowed firing with significant bloom.
            float tolerance = Mathf.Max(minimum * (settings.maxFireDispersionMultiplier - 1f),
                settings.maxFireDispersionAddDeg);
            float fullAim = Mathf.Max(0f, maximum - minimum) * 0.005f;
            return current <= minimum + Mathf.Min(fullAim, Mathf.Max(0.0001f, tolerance));
        }
    }
}
