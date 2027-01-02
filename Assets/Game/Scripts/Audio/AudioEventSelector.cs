using RAV.Scripts.Gameplay.Robots;

namespace RAV.Scripts.Audio
{
    public static class AudioEventSelector
    {
        public static string GetShotEvent(VehicleRoot vehicleRoot)
        {
            var stats = vehicleRoot?.RuntimeStats;
            if (UsesTierFourCannon(stats))
                return AudioEventNames.TierFourShot;
            return IsHeavyRobot(vehicleRoot)
                ? AudioEventNames.HeavyShot
                : AudioEventNames.StandardShot;
        }

        public static bool UsesTierFourCannon(VehicleRuntimeStats stats)
        {
            if (stats == null || string.IsNullOrEmpty(stats.Code)) return false;
            bool known = stats.Code.StartsWith("ia_", System.StringComparison.OrdinalIgnoreCase)
                      || stats.Code.StartsWith("nv_", System.StringComparison.OrdinalIgnoreCase);
            return known && (stats.Level == 4 || (stats.Level <= 0 &&
                stats.Code.IndexOf("_l4_", System.StringComparison.OrdinalIgnoreCase) == 2));
        }

        public static string GetWalkerStepEvent(VehicleRoot vehicleRoot)
        {
            return IsHeavyRobot(vehicleRoot)
                ? AudioEventNames.HeavyWalkerStep
                : AudioEventNames.WalkerStep;
        }

        public static string GetWalkerTurnEvent(VehicleRoot vehicleRoot)
        {
            return IsHeavyRobot(vehicleRoot)
                ? AudioEventNames.HeavyWalkerTurn
                : AudioEventNames.WalkerTurn;
        }

        public static string GetReloadReadyEvent(VehicleRoot vehicleRoot)
        {
            if (vehicleRoot != null && vehicleRoot.trackedVehicleAnimator != null)
            {
                return AudioEventNames.TrackedReloadReady;
            }

            return AudioEventNames.WalkerReloadReady;
        }

        public static string GetArmorImpactEvent(
            VehicleRoot targetRoot,
            VehicleArmorController.ArmorZone armorZone,
            UnityEngine.Vector3 hitNormal)
        {
            bool isRear = IsRearHit(targetRoot, armorZone, hitNormal);
            if (armorZone == VehicleArmorController.ArmorZone.Turret)
            {
                return AudioEventNames.PenetrationTurret;
            }

            return isRear
                ? AudioEventNames.PenetrationRear
                : AudioEventNames.PenetrationHull;
        }

        public static string LocalBlockSound(int quarter)
        {
            return quarter switch
            {
                2 => AudioEventNames.NoPenetrationHull,
                3 => AudioEventNames.NoPenetrationTurret,
                _ => AudioEventNames.NoPenetrationRear
            };
        }

        public static string GetNoPenetrationEvent(
            VehicleRoot targetRoot,
            VehicleArmorController.ArmorZone armorZone,
            UnityEngine.Vector3 hitNormal)
        {
            bool isRear = IsRearHit(targetRoot, armorZone, hitNormal);
            if (armorZone == VehicleArmorController.ArmorZone.Turret)
            {
                return AudioEventNames.NoPenetrationTurret;
            }

            return isRear
                ? AudioEventNames.NoPenetrationRear
                : AudioEventNames.NoPenetrationHull;
        }

        public static bool IsHeavyRobot(VehicleRoot vehicleRoot)
        {
            if (vehicleRoot == null || vehicleRoot.RuntimeStats == null)
            {
                return false;
            }

            string code = vehicleRoot.RuntimeStats.Code ?? string.Empty;
            string name = vehicleRoot.RuntimeStats.Name ?? string.Empty;
            string identity = (code + " " + name).ToLowerInvariant();
            return identity.Contains("colossus") || identity.Contains("heavy");
        }

        private static bool IsRearHit(
            VehicleRoot targetRoot,
            VehicleArmorController.ArmorZone armorZone,
            UnityEngine.Vector3 hitNormal)
        {
            UnityEngine.Transform reference = armorZone == VehicleArmorController.ArmorZone.Turret
                ? targetRoot != null && targetRoot.robotHullRotation != null
                    ? targetRoot.robotHullRotation.transform
                    : null
                : targetRoot != null && targetRoot.objectMover != null
                    ? targetRoot.objectMover.transform
                    : null;

            return reference != null
                   && UnityEngine.Vector3.Dot(hitNormal.normalized, reference.forward) < -0.35f;
        }
    }
}
