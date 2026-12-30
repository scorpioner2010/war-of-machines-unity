using UnityEngine;

namespace RAV.Scripts.Gameplay.Robots.t2
{
    [DisallowMultipleComponent]
    public sealed class WheelSuspensionController : MonoBehaviour
    {
        private sealed class WheelState
        {
            public Transform transform;
            public Vector3 initialLocalPosition;
            public Vector3 targetLocalPosition;
            public float nextRaycastTime;
            public bool initialized;
        }

        public VehicleRoot vehicleRoot;
        public Transform[] wheelTargets = System.Array.Empty<Transform>();
        [Min(0f)] public float wheelRadius = 0.2f;
        [Min(0f)] public float maxUpwardTravel = 0.08f;
        [Min(0f)] public float rayHeight = 0.5f;
        [Min(0f)] public float rayDistance = 1.5f;
        public LayerMask groundLayer;
        [Min(0f)] public float lerpSpeed = 10f;
        [Min(0.01f)] public float raycastInterval = 0.05f;

        private WheelState[] _wheelStates = System.Array.Empty<WheelState>();

        public static float CalculateTargetWorldY(
            float baselineWorldY,
            bool hasGroundContact,
            float groundPointY,
            float radius,
            float upwardTravel)
        {
            if (!hasGroundContact)
            {
                return baselineWorldY;
            }

            float contactCenterY = groundPointY + Mathf.Max(0f, radius);
            float maximumWorldY = baselineWorldY + Mathf.Max(0f, upwardTravel);
            return Mathf.Clamp(Mathf.Max(baselineWorldY, contactCenterY), baselineWorldY, maximumWorldY);
        }

        private void Awake()
        {
            InitializeWheelStates();
        }

        private void Update()
        {
            if (vehicleRoot == null
                || (vehicleRoot.health != null && vehicleRoot.health.IsDead)
                || _wheelStates == null)
            {
                return;
            }

            float now = Time.time;
            float interval = Mathf.Max(0.01f, raycastInterval);
            float interpolation = VehicleMotionSmoothing.Blend(lerpSpeed, Time.deltaTime);

            for (int i = 0; i < _wheelStates.Length; i++)
            {
                WheelState wheel = _wheelStates[i];
                if (wheel == null || wheel.transform == null || !wheel.initialized)
                {
                    continue;
                }

                if (now >= wheel.nextRaycastTime)
                {
                    RefreshTargetLocalPosition(wheel);
                    wheel.nextRaycastTime = now + interval;
                }

                wheel.transform.localPosition = VehicleMotionSmoothing.Suspension(
                    wheel.transform.localPosition,
                    wheel.targetLocalPosition,
                    interpolation, Time.deltaTime);
            }
        }

        private void InitializeWheelStates()
        {
            int targetCount = wheelTargets == null ? 0 : wheelTargets.Length;
            _wheelStates = new WheelState[targetCount];

            for (int i = 0; i < targetCount; i++)
            {
                Transform wheelTransform = wheelTargets[i];
                if (wheelTransform == null)
                {
                    continue;
                }

                Vector3 initialLocalPosition = wheelTransform.localPosition;
                _wheelStates[i] = new WheelState
                {
                    transform = wheelTransform,
                    initialLocalPosition = initialLocalPosition,
                    targetLocalPosition = initialLocalPosition,
                    nextRaycastTime = Time.time,
                    initialized = true
                };
            }
        }

        private void RefreshTargetLocalPosition(WheelState wheel)
        {
            Transform wheelTransform = wheel.transform;
            Transform parent = wheelTransform.parent;
            float scale = VehicleScaleUtility.GetUniformScale(vehicleRoot != null ? vehicleRoot.transform : transform);
            Vector3 baselineWorldPosition = parent != null
                ? parent.TransformPoint(wheel.initialLocalPosition)
                : wheel.initialLocalPosition;
            Vector3 rayOrigin = wheelTransform.position + Vector3.up * Mathf.Max(0f, rayHeight * scale);
            bool hasGroundContact = Physics.Raycast(
                rayOrigin,
                Vector3.down,
                out RaycastHit hit,
                Mathf.Max(0f, rayDistance * scale),
                groundLayer);
            float targetWorldY = CalculateTargetWorldY(
                baselineWorldPosition.y,
                hasGroundContact,
                hasGroundContact ? hit.point.y : baselineWorldPosition.y,
                wheelRadius * scale,
                maxUpwardTravel * scale);
            Vector3 targetWorldPosition = new Vector3(
                baselineWorldPosition.x,
                targetWorldY,
                baselineWorldPosition.z);
            wheel.targetLocalPosition = parent != null
                ? parent.InverseTransformPoint(targetWorldPosition)
                : targetWorldPosition;
        }
    }
}
