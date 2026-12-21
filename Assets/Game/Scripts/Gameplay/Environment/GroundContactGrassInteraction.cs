using System;
using System.Collections.Generic;
using UnityEngine;

namespace RAV.Scripts.Gameplay.Grass
{
    [DisallowMultipleComponent]
    public sealed class GroundContactGrassInteraction : MonoBehaviour
    {
        private const string GroundContactPrefix = "GroundContact";
        private const string GrassInteractionLayerName = "GrassInteraction";
        private const int MaxOverlapResults = 32;
        private const float MinimumMovementSpeed = 0.05f;

        [SerializeField] private BoxCollider[] groundContacts = Array.Empty<BoxCollider>();
        [SerializeField, Min(0.01f)] private float scanInterval = 0.05f;
        [SerializeField, Range(0f, 1f)] private float standingPressure = 0.7f;
        [SerializeField, Range(0f, 1f)] private float movementPressure = 0.3f;
        [SerializeField, Min(0f)] private float interactionRadiusPadding = 0.5f;
        [SerializeField, Min(0.01f)] private float directionSmoothingDuration = TerrainGrassInteractionEmitter.ContactDirectionDuration;
        [SerializeField] private LayerMask grassInteractionMask;
        [SerializeField] private bool enableLegacyPatchReactions;

        private readonly Collider[] _overlapResults = new Collider[MaxOverlapResults];
        private readonly HashSet<GrassPatchReaction> _patchesSeen = new HashSet<GrassPatchReaction>();
        private Vector3[] _previousContactPositions = Array.Empty<Vector3>();
        private Vector3[] _previousPressureDirections = Array.Empty<Vector3>();
        private int _grassInteractionMaskValue;
        private float _nextScanTime;
        private float _lastScanTime = -1f;
        private bool _hasPreviousSamples;

        internal static readonly HashSet<GroundContactGrassInteraction> ActiveSources = new();
        private bool _legacyRegistered;

        public BoxCollider[] GroundContacts => groundContacts;
        private Robots.VehicleClientVisibility _visibility;
        internal bool CanStamp => !_visibility || _visibility.CanShowGroundEffects;

        private Vector3 _mapDirection;
        internal Vector3 MapDirection(float smoothingDuration)
        {
            _mapDirection = GrassVariantContactSensor.SmoothDirection(_mapDirection, transform.forward,
                Mathf.Max(Time.unscaledDeltaTime, 0.0001f), smoothingDuration);
            return _mapDirection;
        }

        private void Awake()
        {
            RefreshGroundContactsIfNeeded();
            ResolveGrassInteractionMask();
            EnsurePreviousContactPositions();
        }

        private void OnEnable()
        {
            _visibility = GetComponentInParent<Robots.VehicleClientVisibility>();
            RefreshGroundContactsIfNeeded();
            ResolveGrassInteractionMask();
            EnsurePreviousContactPositions();
            _mapDirection = transform.forward;
            ActiveSources.Add(this);
            UpdateRegistration();
            _nextScanTime = 0f;
            _lastScanTime = -1f;
            _hasPreviousSamples = false;
        }

        private void OnDisable()
        {
            ActiveSources.Remove(this);
            if (_legacyRegistered)
                TerrainGrassInteractionEmitter.Unregister(this);
            _legacyRegistered = false;
        }

        private void UpdateRegistration()
        {
            bool legacy = CanStamp && TerrainGrassMapComputeFieldInteraction.Resolve(gameObject.scene) == null;
            if (_legacyRegistered == legacy)
                return;
            _legacyRegistered = legacy;
            _hasPreviousSamples = false;
            if (legacy)
                TerrainGrassInteractionEmitter.Register(this);
            else
                TerrainGrassInteractionEmitter.Unregister(this);
        }

        private void Update()
        {
            UpdateRegistration();
            if (!_legacyRegistered)
                return;

            if (Time.unscaledTime < _nextScanTime)
            {
                TerrainGrassInteractionEmitter.Tick();
                return;
            }

            _nextScanTime = Time.unscaledTime + Mathf.Max(0.01f, scanInterval);
            ScanForGrassContacts();
        }

        private void RefreshGroundContactsIfNeeded()
        {
            if (HasUsableGroundContacts())
            {
                return;
            }

            BoxCollider[] allColliders = GetComponentsInChildren<BoxCollider>(true);
            List<BoxCollider> discovered = new List<BoxCollider>(allColliders.Length);
            for (int i = 0; i < allColliders.Length; i++)
            {
                BoxCollider collider = allColliders[i];
                if (collider != null && IsGroundContactName(collider.gameObject.name))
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

            for (int i = 0; i < groundContacts.Length; i++)
            {
                if (groundContacts[i] != null)
                {
                    return true;
                }
            }

            return false;
        }

        private void ResolveGrassInteractionMask()
        {
            _grassInteractionMaskValue = grassInteractionMask.value;
            if (_grassInteractionMaskValue != 0)
            {
                return;
            }

            int grassLayer = LayerMask.NameToLayer(GrassInteractionLayerName);
            _grassInteractionMaskValue = grassLayer >= 0 ? 1 << grassLayer : 0;
        }

        private void EnsurePreviousContactPositions()
        {
            int count = groundContacts != null ? groundContacts.Length : 0;
            if (_previousContactPositions.Length != count || _previousPressureDirections.Length != count)
            {
                _previousContactPositions = new Vector3[count];
                _previousPressureDirections = new Vector3[count];
                for (int index = 0; index < count; index++)
                {
                    _previousPressureDirections[index] = transform.forward;
                }

                _hasPreviousSamples = false;
            }
        }

        private void ScanForGrassContacts()
        {
            TerrainGrassInteractionEmitter.BeginSourceFrame(this);
            if (groundContacts == null)
            {
                TerrainGrassInteractionEmitter.EndSourceFrame();
                return;
            }

            EnsurePreviousContactPositions();
            float currentScanTime = Time.unscaledTime;
            float deltaTime = _lastScanTime < 0f
                ? Mathf.Max(Time.unscaledDeltaTime, 0.0001f)
                : Mathf.Max(currentScanTime - _lastScanTime, 0.0001f);
            _lastScanTime = currentScanTime;

            for (int i = 0; i < groundContacts.Length; i++)
            {
                BoxCollider contact = groundContacts[i];
                if (contact == null || !contact.enabled || !contact.gameObject.activeInHierarchy)
                {
                    continue;
                }

                Vector3 contactPosition = contact.transform.TransformPoint(contact.center);
                Vector3 velocity = _hasPreviousSamples
                    ? (contactPosition - _previousContactPositions[i]) / deltaTime
                    : transform.forward;
                _previousContactPositions[i] = contactPosition;

                float speed = velocity.magnitude;
                Vector3 previousDirection = _previousPressureDirections[i];
                if (previousDirection.sqrMagnitude < 0.0001f)
                {
                    previousDirection = transform.forward;
                }

                Vector3 targetDirection = speed > MinimumMovementSpeed
                    ? velocity.normalized
                    : transform.forward;
                float directionSmoothing = Mathf.Clamp01(
                    deltaTime / Mathf.Max(0.01f, directionSmoothingDuration));
                Vector3 pressureDirection = Vector3.RotateTowards(
                    previousDirection.normalized,
                    targetDirection.normalized,
                    Mathf.PI * directionSmoothing,
                    0f).normalized;
                _previousPressureDirections[i] = pressureDirection;

                float pressure = Mathf.Clamp01(standingPressure + Mathf.Clamp01(speed / 8f) * movementPressure);
                Vector3 halfExtents = Vector3.Scale(contact.size * 0.5f, Abs(contact.transform.lossyScale));
                float interactionRadius = Mathf.Max(
                    0.35f,
                    Mathf.Max(halfExtents.x, halfExtents.z) + Mathf.Max(0f, interactionRadiusPadding));
                TerrainGrassInteractionEmitter.SubmitSample(
                    this,
                    contactPosition,
                    pressureDirection,
                    pressure,
                    interactionRadius);

                if (!enableLegacyPatchReactions || _grassInteractionMaskValue == 0)
                {
                    continue;
                }

                int hitCount = Physics.OverlapBoxNonAlloc(
                    contactPosition,
                    halfExtents,
                    _overlapResults,
                    contact.transform.rotation,
                    _grassInteractionMaskValue,
                    QueryTriggerInteraction.Collide);

                _patchesSeen.Clear();
                for (int hitIndex = 0; hitIndex < hitCount; hitIndex++)
                {
                    Collider hit = _overlapResults[hitIndex];
                    if (hit == null || hit.transform.IsChildOf(transform))
                    {
                        continue;
                    }

                    GrassPatchReaction patch = hit.GetComponentInParent<GrassPatchReaction>();
                    if (patch == null || !_patchesSeen.Add(patch))
                    {
                        continue;
                    }

                    patch.ApplyPressure(pressureDirection, pressure);
                }
            }

            _hasPreviousSamples = true;
            TerrainGrassInteractionEmitter.EndSourceFrame();
        }

        private static bool IsGroundContactName(string objectName)
        {
            return !string.IsNullOrEmpty(objectName)
                   && objectName.StartsWith(GroundContactPrefix, StringComparison.OrdinalIgnoreCase);
        }

        private static Vector3 Abs(Vector3 value)
        {
            return new Vector3(Mathf.Abs(value.x), Mathf.Abs(value.y), Mathf.Abs(value.z));
        }
    }
}
