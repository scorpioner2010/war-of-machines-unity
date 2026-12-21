using RAV.Scripts.Gameplay.Robots;
using RAV.Scripts.Server;
using UnityEngine;

namespace RAV.Scripts.AI.WaypointGraph
{
    internal sealed class BotIdleAimController
    {
        private readonly BotAimController _aimController;
        private readonly BotCombatInputWriter _inputWriter;
        private Vector3 _lastTravelAim;
        private float _lastTravelAimTime = float.NegativeInfinity;

        public BotIdleAimController(BotAimController aimController, BotCombatInputWriter inputWriter)
        {
            _aimController = aimController;
            _inputWriter = inputWriter;
        }

        public void ApplyNoTargetTravelAim(VehicleRoot vehicleRoot, BotNavigator navigator, BotCombatSettings settings)
        {
            if (!settings.aimAlongTravelDirectionWhenNoTarget)
            {
                _inputWriter.ClearCombatInput(vehicleRoot);
                return;
            }

            if (!TryResolveNoTargetAimDirection(vehicleRoot, navigator, settings, out Vector3 aimDirection))
            {
                _inputWriter.ClearCombatInput(vehicleRoot);
                return;
            }

            aimDirection = SmoothTravelAim(_lastTravelAim, aimDirection, Time.time - _lastTravelAimTime);
            _lastTravelAim = aimDirection;
            _lastTravelAimTime = Time.time;
            Vector3 aimPoint = BotCombatUtility.GetAimOrigin(vehicleRoot) + aimDirection * settings.noTargetTravelAimDistance;
            VehicleAimInputResult aimResult = _aimController.SolveAim(vehicleRoot, aimPoint, aimDirection);
            if (!aimResult.HasState)
            {
                _inputWriter.ClearCombatInput(vehicleRoot);
                return;
            }

            _inputWriter.ApplyCombatInput(vehicleRoot, aimResult, false, vehicleRoot.inputManager.Move);
        }

        private static Vector3 SmoothTravelAim(Vector3 previous, Vector3 requested, float elapsed)
        {
            // Ignore tiny path corrections. Bound changes in world heading without
            // slowing the actual turret controller or limiting combat acquisition.
            if (elapsed > 0.8f || elapsed < 0f || previous.sqrMagnitude < 0.0001f)
                return requested;

            float angle = Vector3.SignedAngle(previous, requested, Vector3.up);
            if (Mathf.Abs(angle) <= 3f)
                return previous;

            float step = elapsed * 100f;
            return Quaternion.AngleAxis(Mathf.Clamp(angle, -step, step), Vector3.up) * previous;
        }

        private static bool TryResolveNoTargetAimDirection(
            VehicleRoot vehicleRoot,
            BotNavigator navigator,
            BotCombatSettings settings,
            out Vector3 direction)
        {
            direction = Vector3.zero;
            if (navigator != null
                && navigator.TryGetDesiredTravelDirection(out direction, settings.noTargetTravelDirectionMaxAgeSeconds))
            {
                return true;
            }

            if (vehicleRoot == null || vehicleRoot.inputManager == null)
            {
                return false;
            }

            Transform moveTransform = BotCombatUtility.GetMoveTransform(vehicleRoot);
            if (moveTransform == null)
            {
                return false;
            }

            Vector2 move = vehicleRoot.inputManager.Move;
            if (move.sqrMagnitude <= 0.025f * 0.025f && !settings.aimForwardWhenNoTargetIdle)
                return false;

            // A recovery reverse or an isolated steering input is not a new route.
            direction = moveTransform.forward + moveTransform.right * move.x * 0.35f;

            direction.y = 0f;
            if (!BotCombatUtility.IsFinite(direction) || direction.sqrMagnitude <= 0.0001f)
            {
                return false;
            }

            direction.Normalize();
            return true;
        }
    }
}
