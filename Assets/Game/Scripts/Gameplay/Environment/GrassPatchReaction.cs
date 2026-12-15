using UnityEngine;

namespace RAV.Scripts.Gameplay.Grass
{
    [DisallowMultipleComponent]
    public sealed class GrassPatchReaction : MonoBehaviour
    {
        [SerializeField] private Transform visualRoot;
        [SerializeField, Min(0f)] private float maxLeanDegrees = 28f;
        [SerializeField, Min(0f)] private float pressureResponse = 18f;
        [SerializeField, Min(0f)] private float recoverySpeed = 5f;

        private Quaternion _restLocalRotation;
        private Vector3 _pressureDirection = Vector3.forward;
        private float _pressure;
        private bool _initialized;

        public Transform VisualRoot => visualRoot != null ? visualRoot : transform;
        public float CurrentPressure => _pressure;

        private void Awake()
        {
            Initialize();
        }

        private void OnEnable()
        {
            Initialize();
        }

        private void OnDisable()
        {
            if (!_initialized || VisualRoot == null)
            {
                return;
            }

            VisualRoot.localRotation = _restLocalRotation;
            _pressure = 0f;
        }

        private void Update()
        {
            if (!_initialized || VisualRoot == null)
            {
                return;
            }

            _pressure = Mathf.MoveTowards(_pressure, 0f, recoverySpeed * Time.deltaTime);
            Transform basis = VisualRoot.parent != null ? VisualRoot.parent : transform;
            Vector3 localDirection = basis.InverseTransformDirection(_pressureDirection);
            Vector3 lean = new Vector3(localDirection.z, 0f, -localDirection.x)
                           * (maxLeanDegrees * _pressure);
            Quaternion targetRotation = _restLocalRotation * Quaternion.Euler(lean);
            float blend = 1f - Mathf.Exp(-pressureResponse * Time.deltaTime);
            VisualRoot.localRotation = Quaternion.Slerp(VisualRoot.localRotation, targetRotation, blend);
        }

        public void ApplyPressure(Vector3 worldDirection, float pressure)
        {
            Initialize();

            if (worldDirection.sqrMagnitude > 0.0001f)
            {
                worldDirection.y = 0f;
                if (worldDirection.sqrMagnitude > 0.0001f)
                {
                    _pressureDirection = worldDirection.normalized;
                }
            }

            _pressure = Mathf.Max(_pressure, Mathf.Clamp01(pressure));
        }

        private void Initialize()
        {
            if (_initialized || VisualRoot == null)
            {
                return;
            }

            _restLocalRotation = VisualRoot.localRotation;
            _initialized = true;
        }
    }
}
