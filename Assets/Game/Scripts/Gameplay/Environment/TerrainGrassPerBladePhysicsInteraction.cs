using UnityEngine;

namespace RAV.Scripts.Gameplay.Grass
{
    public sealed class TerrainGrassPerBladePhysicsInteraction : MonoBehaviour
    {
        [SerializeField] private GrassVariantContactSensor contactSource;
        [SerializeField] private Transform grassBlade;
        [SerializeField, Range(0f, 80f)] private float maximumBendAngle = 52f;
        [SerializeField, Min(0.01f)] private float springStrength = 8f;
        [SerializeField, Min(0.01f)] private float damping = 3.5f;
        [SerializeField, Min(0.01f)] private float recoveryDuration = TerrainGrassVariantGlobals.DefaultRecoveryDuration;

        private float CurrentRecoverySpeed => 1f / Mathf.Max(0.01f, recoveryDuration);

        private Quaternion _restRotation;
        private Vector3 _angularVelocity;
        private bool _initialized;
        private float _debugPressure;

        public void Configure(GrassVariantContactSensor source, Transform blade)
        {
            contactSource = source;
            grassBlade = blade;
        }

        private void OnEnable()
        {
            TerrainGrassVariantGlobals.Clear();
            if (grassBlade != null)
            {
                _restRotation = grassBlade.localRotation;
                _initialized = true;
            }
        }

        private void Update()
        {
            if (grassBlade == null)
            {
                return;
            }

            if (!_initialized)
            {
                _restRotation = grassBlade.localRotation;
                _initialized = true;
            }

            GrassVariantContactSample sample = default;
            bool hasSample = contactSource != null
                             && contactSource.TryRead(out sample);
            _debugPressure = hasSample
                ? Mathf.Max(_debugPressure, sample.Pressure)
                : Mathf.MoveTowards(_debugPressure, 0f, CurrentRecoverySpeed * Mathf.Max(Time.unscaledDeltaTime, 0f));
            Quaternion targetRotation = _restRotation;
            if (hasSample)
            {
                Vector3 direction = sample.Direction;
                direction.y = 0f;
                if (direction.sqrMagnitude > 0.0001f)
                {
                    direction.Normalize();
                    Vector3 rotationAxis = Vector3.Cross(Vector3.up, direction).normalized;
                    targetRotation = Quaternion.AngleAxis(
                        maximumBendAngle * sample.Pressure,
                        rotationAxis) * _restRotation;
                }
            }

            float deltaTime = Mathf.Max(Time.unscaledDeltaTime, 0.0001f);
            Quaternion currentOffset = Quaternion.Inverse(_restRotation) * grassBlade.localRotation;
            Quaternion desiredOffset = Quaternion.Inverse(_restRotation) * targetRotation;
            desiredOffset.ToAngleAxis(out float desiredAngle, out Vector3 desiredAxis);
            currentOffset.ToAngleAxis(out float currentAngle, out Vector3 currentAxis);
            if (desiredAngle > 180f)
            {
                desiredAngle -= 360f;
            }

            if (currentAngle > 180f)
            {
                currentAngle -= 360f;
            }

            if (desiredAxis.sqrMagnitude < 0.0001f)
            {
                desiredAxis = Vector3.right;
            }

            if (currentAxis.sqrMagnitude < 0.0001f)
            {
                currentAxis = desiredAxis;
            }

            float angleVelocity = Vector3.Dot(_angularVelocity, currentAxis);
            float acceleration = (desiredAngle - currentAngle) * springStrength - angleVelocity * damping;
            angleVelocity += acceleration * deltaTime;
            currentAngle += angleVelocity * deltaTime;
            _angularVelocity = currentAxis * angleVelocity;
            grassBlade.localRotation = _restRotation * Quaternion.AngleAxis(currentAngle, currentAxis);
            Shader.SetGlobalFloat("_RAV_BLADE_DebugPressure", _debugPressure);
        }

        private void OnDisable()
        {
            if (grassBlade != null && _initialized)
            {
                grassBlade.localRotation = _restRotation;
            }

            TerrainGrassVariantGlobals.Clear();
        }
    }
}
