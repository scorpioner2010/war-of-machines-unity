using RAV.Scripts.Gameplay.Robots;
using RAV.Scripts.Server;
using UnityEngine;

namespace RAV.Scripts.AI.WaypointGraph
{
    internal sealed class BotLineOfFireChecker
    {
        private static readonly RaycastHit[] RaycastBuffer = new RaycastHit[64];
        private const float RescoreInterval = 0.35f;
        private VehicleRoot _trackedTarget;
        private Vector3 _localAimPoint;
        private float _nextRescore;
        internal bool FacingStrongArmor { get; private set; }

        public bool TryGetFirstVisiblePoint(VehicleRoot shooterRoot, Vector3 targetPoint,
            VehicleRoot expectedTarget, BotCombatSettings settings, out Vector3 point)
        {
            return SelectPoint(shooterRoot, targetPoint, expectedTarget, settings, null, true, out point);
        }

        public bool TryGetBestAimPoint(VehicleRoot shooterRoot, Vector3 targetPoint,
            VehicleRoot expectedTarget, BotCombatSettings settings, out Vector3 bestAimPoint)
        {
            return SelectPoint(shooterRoot, targetPoint, expectedTarget, settings, null, false, out bestAimPoint);
        }

        internal bool TryGetTrackedAimPoint(VehicleRoot shooterRoot, Vector3 targetPoint,
            VehicleRoot expectedTarget, BotCombatSettings settings, BotTargetMotionTracker motion,
            out Vector3 bestAimPoint)
        {
            return SelectPoint(shooterRoot, targetPoint, expectedTarget, settings, motion, false, out bestAimPoint);
        }

        internal bool TryEvaluateLane(Vector3 origin, VehicleRoot self, Vector3 point, VehicleRoot target,
            BotCombatSettings settings, out bool penetrable)
        {
            penetrable = false;
            if (!self || !target || !Trace(origin, self, point, target, settings, true, out var hit))
                return false;
            if (self.shooterNet && VehicleColliderRegistry.TryGetArmor(hit.collider, out var armor, out var zone, out _)
                && armor.TryGetArmorLoS(hit, zone, point - origin, self.shooterNet.normalizationDeg, out _, out float mm))
                penetrable = mm <= self.shooterNet.shellPenetrationMm;
            return true;
        }

        private bool SelectPoint(VehicleRoot self, Vector3 center, VehicleRoot target, BotCombatSettings settings,
            BotTargetMotionTracker motion, bool firstVisible, out Vector3 bestPoint)
        {
            bestPoint = center;
            if (self == null || target == null) return false;
            Vector3 origin = BotCombatUtility.GetAimOrigin(self);
            var armor = target.armorController;
            Bounds hull = default, turret = default;
            bool hasHull = armor && BotAimPointResolver.TryGetBoundsFromColliders(armor.hullColliders, out hull);
            bool hasTurret = armor && BotAimPointResolver.TryGetBoundsFromColliders(armor.turretColliders, out turret);
            bool needsArmorHit = hasHull || hasTurret;
            Transform reference = BotCombatUtility.GetMoveTransform(target);
            bool keepPrevious = motion != null && target == _trackedTarget;
            Vector3 previous = keepPrevious ? reference.TransformPoint(_localAimPoint) : default;
            bool locked = keepPrevious && Time.time < _nextRescore;

            // Probe across the target silhouette rather than along its own right axis,
            // which becomes parallel to the line of fire on a broadside target.
            Vector3 right = Vector3.Cross(Vector3.up, center - origin).normalized;
            if (right.sqrMagnitude < 0.5f) right = reference.right;
            Vector3 absRight = new Vector3(Mathf.Abs(right.x), 0f, Mathf.Abs(right.z));
            float scale = VehicleScaleUtility.GetUniformScale(target.transform);
            float bestScore = float.PositiveInfinity;
            Vector3 chosen = default;
            bool strong = false;
            int hullSamples = hasHull ? Mathf.Min(6, armor.hullColliders.Length) : 0;
            for (int i = keepPrevious ? -1 : 0; i < 9 + hullSamples; i++)
            {
                Vector3 point;
                if (i == -1) point = previous;
                else if (i == 0) point = center;
                else if (i >= 9)
                {
                    // The bounds center of a multi-part hull may be a gap between the tracks.
                    Collider plate = armor.hullColliders[i - 9];
                    if (!plate || !plate.enabled || !plate.gameObject.activeInHierarchy) continue;
                    point = plate.bounds.center;
                    if ((point - center).sqrMagnitude < 0.0001f) continue;
                }
                else if (i >= 6)
                {
                    if (!hasTurret) continue;
                    float width = Vector3.Dot(absRight, turret.extents) * 0.5f;
                    point = turret.center + right * (i == 6 ? 0f : i == 7 ? width : -width);
                }
                else
                {
                    Vector3 middle = hasHull ? hull.center : center;
                    float width = hasHull ? Vector3.Dot(absRight, hull.extents) * 0.55f : 0.65f * scale;
                    float height = hasHull ? hull.extents.y * 0.5f : 0.45f * scale;
                    if (i == 1 || i == 2) point = middle + right * (i == 1 ? width : -width);
                    else if (i == 3 || i == 4) point = middle + Vector3.up * (i == 3 ? height : -height);
                    else if (hasHull && (middle - center).sqrMagnitude > 0.0001f) point = middle;
                    else continue;
                }

                if (!Trace(origin, self, point, target, settings, needsArmorHit, out var hit)) continue;
                Vector3 led = motion != null ? motion.ApplyTargetLead(self, point, settings) : point;
                // The predicted point can legitimately be in empty space. The current
                // aim sample must still hit the expected target's actual armor first.
                if ((point - led).sqrMagnitude > 0.0001f &&
                    !Trace(origin, self, led, target, settings, false, out _)) continue;
                if (firstVisible || !needsArmorHit || (i == -1 && locked))
                {
                    bestPoint = led;
                    return true;
                }

                if (!VehicleColliderRegistry.TryGetArmor(hit.collider, out var surface, out var zone, out _))
                    continue;
                float normalization = self.shooterNet ? self.shooterNet.normalizationDeg : 0f;
                if (!surface.TryGetArmorLoS(hit, zone, point - origin, normalization, out _, out float effective))
                    continue;
                float penetration = self.shooterNet ? self.shooterNet.shellPenetrationMm : 0f;
                bool preferred = (zone == VehicleArmorController.ArmorZone.Turret) == settings.preferTurretAimPoint;
                float score = effective * (preferred ? 1f : 1.25f);
                if (i == -1) score *= 0.9f;
                bool blockedByArmor = penetration > 0f && effective > penetration;
                if (blockedByArmor) score += 10000f;
                if (score >= bestScore) continue;
                strong = blockedByArmor;
                bestScore = score;
                bestPoint = led;
                chosen = point;
            }

            bool found = bestScore < float.PositiveInfinity;
            if (motion != null)
            {
                FacingStrongArmor = found && strong;
                _trackedTarget = found ? target : null;
                _localAimPoint = reference.InverseTransformPoint(chosen);
                _nextRescore = Time.time + RescoreInterval;
            }
            return found;
        }

        private static bool Trace(Vector3 origin, VehicleRoot self, Vector3 point, VehicleRoot target,
            BotCombatSettings settings, bool requireArmor, out RaycastHit hit)
        {
            hit = default;
            Vector3 delta = point - origin;
            float distance = delta.magnitude;
            if (!BotCombatUtility.IsFinite(delta) || float.IsInfinity(distance) || distance <= 0.001f) return false;
            int count = Physics.RaycastNonAlloc(origin, delta / distance, RaycastBuffer, distance + 0.25f,
                settings.lineOfSightMask, QueryTriggerInteraction.Ignore);
            if (count == RaycastBuffer.Length) return false;

            float nearest = float.PositiveInfinity;
            bool clear = !requireArmor;
            for (int i = 0; i < count; i++)
            {
                RaycastHit candidate = RaycastBuffer[i];
                if (candidate.distance >= nearest) continue;
                Collider collider = candidate.collider;
                if (!collider || BotCombatUtility.IsUnderRoot(collider.transform, self.transform)) continue;
                bool registered = VehicleColliderRegistry.TryGetData(collider, out var data);
                // Match projectile resolution: character controllers and rig proxies
                // are not shell impacts, but allied armor and scenery always block.
                if (registered && !data.IsArmor) continue;
                if (!registered && BotCombatUtility.IsUnderRoot(collider.transform, target.transform)) continue;
                nearest = candidate.distance;
                hit = candidate;
                clear = registered && data.IsArmor && data.Root == target;
            }
            return clear;
        }
    }
}
