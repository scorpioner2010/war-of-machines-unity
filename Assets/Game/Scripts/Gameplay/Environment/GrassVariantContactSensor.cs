using System;
using System.Collections.Generic;
using UnityEngine;

namespace RAV.Scripts.Gameplay.Grass
{
    public sealed class GrassVariantContactSensor : MonoBehaviour
    {
        [SerializeField] private BoxCollider[] groundContacts = Array.Empty<BoxCollider>();
        [SerializeField] private Transform contactTarget;
        [SerializeField, Range(0f, 1f)] private float standingPressure = 0.7f;
        [SerializeField, Min(0.01f)] private float directionSmoothingDuration = 0.18f;

        private const float ContactBoundaryEpsilon = 0.0001f;
        private Vector3[] _previousDirections = Array.Empty<Vector3>();
        private float _lastSampleTime = -1f;

        public BoxCollider[] GroundContacts => groundContacts;

        public void Configure(BoxCollider[] contacts)
        {
            groundContacts = contacts ?? Array.Empty<BoxCollider>();
            EnsureStateArrays();
        }

        public void Configure(BoxCollider[] contacts, Transform target)
        {
            Configure(contacts);
            contactTarget = target;
        }

        private void Awake()
        {
            RefreshGroundContactsIfNeeded();
            EnsureStateArrays();
        }

        private void OnEnable()
        {
            RefreshGroundContactsIfNeeded();
            EnsureStateArrays();
            _lastSampleTime = -1f;
        }

        public bool TryRead(out GrassVariantContactSample sample)
        {
            RefreshGroundContactsIfNeeded();
            EnsureStateArrays();

            float now = Time.unscaledTime;
            float deltaTime = _lastSampleTime < 0f
                ? Mathf.Max(Time.unscaledDeltaTime, 0.0001f)
                : Mathf.Max(now - _lastSampleTime, 0.0001f);
            _lastSampleTime = now;

            for (int index = 0; index < groundContacts.Length; index++)
            {
                BoxCollider contact = groundContacts[index];
                if (contact == null || !contact.enabled || !contact.gameObject.activeInHierarchy)
                {
                    continue;
                }

                Vector3 position = contact.transform.TransformPoint(contact.center);
                Vector3 targetPosition = contactTarget != null
                    ? contactTarget.position
                    : position;
                if (!IsInsideContactBox(contact, targetPosition))
                {
                    continue;
                }

                Vector3 direction = SmoothDirection(_previousDirections[index], transform.forward,
                    deltaTime, directionSmoothingDuration);
                _previousDirections[index] = direction;

                float pressure = Mathf.Clamp01(standingPressure);
                sample = new GrassVariantContactSample(
                    position,
                    direction,
                    pressure,
                    contact.transform.worldToLocalMatrix,
                    contact.center,
                    contact.size * 0.5f,
                    targetPosition.y);
                return true;
            }

            sample = default;
            return false;
        }

        internal static Vector3 SmoothDirection(Vector3 previousDirection, Vector3 forward,
            float deltaTime, float directionSmoothingDuration)
        {
            if (previousDirection.sqrMagnitude < 0.0001f)
            {
                previousDirection = forward;
            }

            Vector3 targetDirection = forward;
            targetDirection.y = 0f;
            if (targetDirection.sqrMagnitude < 0.0001f)
            {
                targetDirection = Vector3.forward;
            }

            float smoothing = Mathf.Clamp01(
                deltaTime / Mathf.Max(0.01f, directionSmoothingDuration));
            return Vector3.RotateTowards(
                previousDirection.normalized,
                targetDirection.normalized,
                Mathf.PI * smoothing,
                0f).normalized;
        }

        private static bool IsInsideContactBox(BoxCollider contact, Vector3 worldPosition)
        {
            Vector3 localPosition = contact.transform.InverseTransformPoint(worldPosition);
            Vector3 localDelta = localPosition - contact.center;
            Vector3 halfExtents = contact.size * 0.5f;
            return Mathf.Abs(localDelta.x) <= halfExtents.x + ContactBoundaryEpsilon
                   && Mathf.Abs(localDelta.y) <= halfExtents.y + ContactBoundaryEpsilon
                   && Mathf.Abs(localDelta.z) <= halfExtents.z + ContactBoundaryEpsilon;
        }

        private void RefreshGroundContactsIfNeeded()
        {
            if (HasUsableGroundContacts())
            {
                return;
            }

            BoxCollider[] allColliders = GetComponentsInChildren<BoxCollider>(true);
            List<BoxCollider> discovered = new List<BoxCollider>(allColliders.Length);
            for (int index = 0; index < allColliders.Length; index++)
            {
                BoxCollider collider = allColliders[index];
                if (collider != null && collider.gameObject.name.StartsWith("GroundContact", StringComparison.OrdinalIgnoreCase))
                {
                    discovered.Add(collider);
                }
            }

            groundContacts = discovered.ToArray();
        }

        private bool HasUsableGroundContacts()
        {
            if (groundContacts == null || groundContacts.Length == 0)
            {
                return false;
            }

            for (int index = 0; index < groundContacts.Length; index++)
            {
                if (groundContacts[index] != null)
                {
                    return true;
                }
            }

            return false;
        }

        private void EnsureStateArrays()
        {
            int count = groundContacts != null ? groundContacts.Length : 0;
            if (_previousDirections.Length == count)
            {
                return;
            }

            _previousDirections = new Vector3[count];
            for (int index = 0; index < count; index++)
            {
                _previousDirections[index] = transform.forward;
            }
        }

    }

    public readonly struct GrassVariantContactSample
    {
        public readonly Vector3 Position;
        public readonly Vector3 Direction;
        public readonly float Pressure;
        public readonly Matrix4x4 BoxWorldToLocal;
        public readonly Vector3 BoxLocalCenter;
        public readonly Vector3 BoxLocalHalfExtents;
        public readonly float ContactPlaneY;

        public GrassVariantContactSample(
            Vector3 position,
            Vector3 direction,
            float pressure,
            Matrix4x4 boxWorldToLocal,
            Vector3 boxLocalCenter,
            Vector3 boxLocalHalfExtents,
            float contactPlaneY)
        {
            Position = position;
            Direction = direction;
            Pressure = pressure;
            BoxWorldToLocal = boxWorldToLocal;
            BoxLocalCenter = boxLocalCenter;
            BoxLocalHalfExtents = boxLocalHalfExtents;
            ContactPlaneY = contactPlaneY;
        }
    }
}
