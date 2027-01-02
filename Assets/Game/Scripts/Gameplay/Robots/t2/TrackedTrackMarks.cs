using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace RAV.Scripts.Gameplay.Robots.t2
{
    [DefaultExecutionOrder(500)] // Sample the final client pose after PositionSync and the leg rig.
    [DisallowMultipleComponent]
    [RequireComponent(typeof(VehicleRoot))]
    public sealed class TrackedTrackMarks : MonoBehaviour, IVehicleRootAware
    {
        private const int TrackCount = 2;
        private const int VerticesPerSample = 4;
        private const int MinimumSampleCapacity = 8;
        private const int MaximumSampleCapacity = 2048;
        private const float DefaultMarkLifetime = 30f;
        private const float DefaultMinVertexDistance = 0.16f;
        private const float DefaultTrackWidth = 0.36f;
        private const int DefaultMaxSamples = 512;
        private const float DefaultRaycastHeight = 1f;
        private const float DefaultRaycastDistance = 2f;
        private const float DefaultSurfaceOffset = 0.015f;
        private const float DefaultTeleportDistance = 3f;
        private const float DefaultStripeHeight = 0.12f;
        private const float DefaultStripeGap = 0.07f;

        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");

        [SerializeField] private VehicleRoot vehicleRoot;
        [SerializeField] private TrackedVehicleAnimator trackedVehicleAnimator;
        [SerializeField, Min(0.1f)] private float markLifetime = DefaultMarkLifetime;
        [SerializeField, Min(0.01f)] private float minVertexDistance = DefaultMinVertexDistance;
        [Tooltip("Track mark ribbon width in metres.")]
        [SerializeField, Min(0.01f)] private float trackWidth = DefaultTrackWidth;
        [SerializeField, Min(MinimumSampleCapacity)] private int maxSamples = DefaultMaxSamples;
        [SerializeField, Min(0.01f)] private float raycastHeight = DefaultRaycastHeight;
        [SerializeField, Min(0.01f)] private float raycastDistance = DefaultRaycastDistance;
        [SerializeField, Min(0f)] private float surfaceOffset = DefaultSurfaceOffset;
        [SerializeField, Min(0.1f)] private float teleportDistance = DefaultTeleportDistance;
        [SerializeField] private LayerMask groundLayer = 264;

        [Header("Track Mark Texture")]
        [Tooltip("Length of one texture pattern along the track path in metres.")]
        [SerializeField, Min(0.001f)] private float stripeHeight = DefaultStripeHeight;
        [Tooltip("Gap between repeated texture patterns along the track path in metres.")]
        [SerializeField, Min(0f)] private float stripeGap = DefaultStripeGap;
        [Tooltip("Tileable texture containing the final track-mark appearance.")]
        [SerializeField] private Texture2D markTexture;
        [SerializeField] private Material markMaterial;

        private struct TrackSample
        {
            public bool startsSegment;
            public Vector3 leftCenter;
            public Vector3 rightCenter;
            public Vector3 leftNormal;
            public Vector3 rightNormal;
            public Vector3 leftLateral;
            public Vector3 rightLateral;
            public float leftDistance;
            public float rightDistance;
            public float time;
        }

        private TrackSample[] _samples;
        private int _oldestSampleIndex;
        private int _sampleCount;
        private bool _breakTrail;
        private Mesh _mesh;
        private GameObject _meshObject;
        private MeshRenderer _meshRenderer;
        private MaterialPropertyBlock _materialPropertyBlock;
        private bool _materialSettingsDirty;
        private List<Vector3> _vertices;
        private bool _geometryDirty;
        private List<Vector2> _timing;
        private List<Vector2> _uvs;
        private List<int> _indices;

        public void SetVehicleRoot(VehicleRoot root)
        {
            vehicleRoot = root;
        }

        public static bool ShouldAppendSample(
            Vector3 previousLeft,
            Vector3 previousRight,
            Vector3 currentLeft,
            Vector3 currentRight,
            float minimumDistance)
        {
            float threshold = Mathf.Max(0f, minimumDistance);
            float thresholdSqr = threshold * threshold;
            return (currentLeft - previousLeft).sqrMagnitude >= thresholdSqr
                || (currentRight - previousRight).sqrMagnitude >= thresholdSqr;
        }

        public static float EvaluateFadeAlpha(float age, float lifetime)
        {
            if (lifetime <= 0f || age >= lifetime)
            {
                return 0f;
            }

            if (age <= 0f)
            {
                return 1f;
            }

            return 1f - Mathf.SmoothStep(0f, 1f, age / lifetime);
        }

        public static float CalculateTexturePeriod(float stripeHeight, float stripeGap)
        {
            return Mathf.Max(
                0.001f,
                Mathf.Max(0f, stripeHeight) + Mathf.Max(0f, stripeGap));
        }

        public static int GetPreviousRibbonVertexOffset(int currentOffset, int verticesPerSample)
        {
            return currentOffset - Mathf.Max(0, verticesPerSample);
        }

        public static Vector3 GetStableRibbonLateral(
            Vector3 tangent,
            Vector3 groundNormal,
            Vector3 referenceLateral)
        {
            Vector3 normal = groundNormal.sqrMagnitude > 0.0001f
                ? groundNormal.normalized
                : Vector3.up;
            Vector3 projectedTangent = Vector3.ProjectOnPlane(tangent, normal);
            Vector3 projectedReference = Vector3.ProjectOnPlane(referenceLateral, normal);

            if (projectedTangent.sqrMagnitude <= 0.0001f)
            {
                if (projectedReference.sqrMagnitude <= 0.0001f)
                {
                    projectedReference = Vector3.Cross(normal, Vector3.forward);
                }

                if (projectedReference.sqrMagnitude <= 0.0001f)
                {
                    projectedReference = Vector3.Cross(normal, Vector3.right);
                }

                return projectedReference.normalized;
            }

            Vector3 lateral = Vector3.Cross(normal, projectedTangent).normalized;
            if (projectedReference.sqrMagnitude > 0.0001f
                && Vector3.Dot(lateral, projectedReference) < 0f)
            {
                lateral = -lateral;
            }

            return lateral;
        }

        private void Awake()
        {
            if (vehicleRoot == null)
            {
                vehicleRoot = GetComponent<VehicleRoot>();
            }

            if (trackedVehicleAnimator == null && vehicleRoot != null)
            {
                trackedVehicleAnimator = vehicleRoot.trackedVehicleAnimator;
            }

            if (trackedVehicleAnimator == null)
            {
                trackedVehicleAnimator = GetComponent<TrackedVehicleAnimator>();
            }

            markLifetime = Mathf.Max(0.1f, markLifetime);
            minVertexDistance = Mathf.Max(0.01f, minVertexDistance);
            trackWidth = Mathf.Max(0.01f, trackWidth);
            maxSamples = Mathf.Clamp(maxSamples, MinimumSampleCapacity, MaximumSampleCapacity);
            raycastHeight = Mathf.Max(0.01f, raycastHeight);
            raycastDistance = Mathf.Max(0.01f, raycastDistance);
            surfaceOffset = Mathf.Max(0f, surfaceOffset);
            teleportDistance = Mathf.Max(0.1f, teleportDistance);
            stripeHeight = Mathf.Max(0.001f, stripeHeight);
            stripeGap = Mathf.Max(0f, stripeGap);

            _samples = new TrackSample[maxSamples];
            _vertices = new List<Vector3>(maxSamples * VerticesPerSample);
            _timing = new List<Vector2>(maxSamples * VerticesPerSample);
            _uvs = new List<Vector2>(maxSamples * VerticesPerSample);
            _indices = new List<int>(Mathf.Max(0, (maxSamples - 1) * TrackCount * 6));
            CreateMesh();
            ApplyMaterialSettings();
        }

        private void OnValidate()
        {
            markLifetime = Mathf.Max(0.1f, markLifetime);
            minVertexDistance = Mathf.Max(0.01f, minVertexDistance);
            trackWidth = Mathf.Max(0.01f, trackWidth);
            maxSamples = Mathf.Clamp(maxSamples, MinimumSampleCapacity, MaximumSampleCapacity);
            raycastHeight = Mathf.Max(0.01f, raycastHeight);
            raycastDistance = Mathf.Max(0.01f, raycastDistance);
            surfaceOffset = Mathf.Max(0f, surfaceOffset);
            teleportDistance = Mathf.Max(0.1f, teleportDistance);
            stripeHeight = Mathf.Max(0.001f, stripeHeight);
            stripeGap = Mathf.Max(0f, stripeGap);
            _materialSettingsDirty = true;
            _geometryDirty = true;

            if (Application.isPlaying)
            {
                ApplyMaterialSettings();
            }
        }

        private void LateUpdate()
        {
            if (_materialSettingsDirty)
            {
                ApplyMaterialSettings();
            }

            float now = Time.time;
            RemoveExpiredSamples(now);

            if (vehicleRoot && vehicleRoot.clientVisibility && !vehicleRoot.clientVisibility.CanShowGroundEffects)
            {
                _breakTrail = true;
            }
            else if (CanSampleTrails())
            {
                if (TryGetTrackSample(out TrackSample sample))
                {
                    if (_breakTrail)
                    {
                        sample.startsSegment = true;
                        AddSample(sample, now);
                        _breakTrail = false;
                    }
                    else if (_sampleCount == 0 || !IsTeleport(sample))
                    {
                        if (_sampleCount == 0 || ShouldAppendCurrentSample(sample))
                        {
                            AddSample(sample, now);
                        }
                    }
                    else
                    {
                        ClearSamples();
                        AddSample(sample, now);
                    }
                }
                else
                {
                    _breakTrail = true;
                }
            }

            if (_geometryDirty)
            {
                RebuildMesh();
                _geometryDirty = false;
            }

        }

        private bool CanSampleTrails()
        {
            return vehicleRoot != null
                && vehicleRoot.IsClientInitialized
                && trackedVehicleAnimator != null
                && trackedVehicleAnimator.trackRenderers != null
                && trackedVehicleAnimator.trackRenderers.Length >= TrackCount
                && (vehicleRoot.health == null || !vehicleRoot.health.IsDead);
        }

        private bool TryGetTrackSample(out TrackSample sample)
        {
            sample = default;
            Renderer leftRenderer = trackedVehicleAnimator.trackRenderers[0];
            Renderer rightRenderer = trackedVehicleAnimator.trackRenderers[1];
            if (leftRenderer == null || rightRenderer == null
                || !TryGetGroundPose(leftRenderer, out Vector3 leftCenter, out Vector3 leftNormal)
                || !TryGetGroundPose(rightRenderer, out Vector3 rightCenter, out Vector3 rightNormal))
            {
                return false;
            }

            sample.leftCenter = leftCenter;
            sample.rightCenter = rightCenter;
            sample.leftNormal = leftNormal;
            sample.rightNormal = rightNormal;
            sample.leftLateral = GetLateralDirection(leftNormal);
            sample.rightLateral = GetLateralDirection(rightNormal);
            return true;
        }

        private Vector3 GetLateralDirection(Vector3 groundNormal)
        {
            Vector3 lateral = Vector3.ProjectOnPlane(transform.right, groundNormal);
            if (lateral.sqrMagnitude <= 0.0001f)
            {
                lateral = Vector3.Cross(groundNormal, transform.forward);
            }

            if (lateral.sqrMagnitude <= 0.0001f)
            {
                lateral = Vector3.Cross(groundNormal, Vector3.forward);
            }

            return lateral.normalized;
        }

        private bool TryGetGroundPose(Renderer trackRenderer, out Vector3 position, out Vector3 normal)
        {
            float scale = VehicleScaleUtility.GetUniformScale(vehicleRoot != null ? vehicleRoot.transform : transform);
            Bounds bounds = trackRenderer.bounds;
            Vector3 samplePoint = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            Vector3 rayOrigin = samplePoint + Vector3.up * (raycastHeight * scale);
            float rayLength = (raycastHeight + raycastDistance) * scale;
            if (!Physics.Raycast(
                    rayOrigin,
                    Vector3.down,
                    out RaycastHit hit,
                    rayLength,
                    groundLayer,
                    QueryTriggerInteraction.Ignore))
            {
                position = default;
                normal = default;
                return false;
            }

            if (samplePoint.y - hit.point.y > .18f * scale)
            {
                position = normal = default;
                return false;
            }

            normal = hit.normal;
            position = hit.point + hit.normal * (surfaceOffset * scale);
            return true;
        }

        private bool ShouldAppendCurrentSample(TrackSample sample)
        {
            TrackSample previous = GetNewestSample();
            float scale = VehicleScaleUtility.GetUniformScale(vehicleRoot != null ? vehicleRoot.transform : transform);
            return ShouldAppendSample(
                previous.leftCenter,
                previous.rightCenter,
                sample.leftCenter,
                sample.rightCenter,
                minVertexDistance * scale);
        }

        private bool IsTeleport(TrackSample sample)
        {
            TrackSample previous = GetNewestSample();
            float scaledTeleportDistance = teleportDistance
                                           * VehicleScaleUtility.GetUniformScale(vehicleRoot != null ? vehicleRoot.transform : transform);
            float thresholdSqr = scaledTeleportDistance * scaledTeleportDistance;
            return (sample.leftCenter - previous.leftCenter).sqrMagnitude > thresholdSqr
                || (sample.rightCenter - previous.rightCenter).sqrMagnitude > thresholdSqr;
        }

        private readonly GroundDust _leftDust = new GroundDust();
        private readonly GroundDust _rightDust = new GroundDust();

        private void AddSample(TrackSample sample, float time)
        {
            if (_sampleCount == _samples.Length)
            {
                _oldestSampleIndex = (_oldestSampleIndex + 1) % _samples.Length;
                _sampleCount--;
            }

            if (_sampleCount > 0 && !sample.startsSegment)
            {
                TrackSample previous = GetNewestSample();
                float width = trackWidth * VehicleScaleUtility.GetUniformScale(transform);
                if ((sample.leftCenter - previous.leftCenter).sqrMagnitude > .01f)
                    _leftDust.Kick(transform, sample.leftCenter, sample.leftNormal, width, false);
                if ((sample.rightCenter - previous.rightCenter).sqrMagnitude > .01f)
                    _rightDust.Kick(transform, sample.rightCenter, sample.rightNormal, width, false);
                sample.leftDistance = previous.leftDistance + Vector3.Distance(previous.leftCenter, sample.leftCenter);
                sample.rightDistance = previous.rightDistance + Vector3.Distance(previous.rightCenter, sample.rightCenter);
            }

            sample.time = time;
            int writeIndex = (_oldestSampleIndex + _sampleCount) % _samples.Length;
            _samples[writeIndex] = sample;
            _sampleCount++;
            _geometryDirty = true;
        }

        private TrackSample GetNewestSample()
        {
            int newestIndex = (_oldestSampleIndex + _sampleCount - 1) % _samples.Length;
            return _samples[newestIndex];
        }

        private void RemoveExpiredSamples(float now)
        {
            while (_sampleCount > 0)
            {
                TrackSample oldest = _samples[_oldestSampleIndex];
                if (now - oldest.time < markLifetime)
                {
                    break;
                }

                _oldestSampleIndex = (_oldestSampleIndex + 1) % _samples.Length;
                _sampleCount--;
                _geometryDirty = true;
            }
        }

        private void RebuildMesh()
        {
            _vertices.Clear();
            _timing.Clear();
            _uvs.Clear();
            _indices.Clear();

            Vector3 previousLeftLateral = Vector3.zero;
            Vector3 previousRightLateral = Vector3.zero;

            for (int i = 0; i < _sampleCount; i++)
            {
                TrackSample sample = GetSampleAt(i);
                Vector2 timing = new Vector2(sample.time, markLifetime);
                if (sample.startsSegment)
                {
                    previousLeftLateral = previousRightLateral = Vector3.zero;
                }
                Vector3 leftLateral = GetRibbonLateral(i, false, previousLeftLateral);
                Vector3 rightLateral = GetRibbonLateral(i, true, previousRightLateral);
                bool connect = i > 0 && !sample.startsSegment;
                AddRibbon(sample.leftCenter, leftLateral, sample.leftDistance, timing, connect);
                AddRibbon(sample.rightCenter, rightLateral, sample.rightDistance, timing, connect);
                previousLeftLateral = leftLateral;
                previousRightLateral = rightLateral;
            }

            if (_sampleCount < 2)
            {
                _mesh.Clear();
                _meshRenderer.enabled = false;
                return;
            }

            _mesh.Clear();
            _mesh.SetVertices(_vertices);
            _mesh.SetUVs(1, _timing);
            _mesh.SetUVs(0, _uvs);
            _mesh.SetIndices(_indices, MeshTopology.Triangles, 0, false);
            _mesh.RecalculateBounds();
            _meshRenderer.enabled = true;
        }

        private TrackSample GetSampleAt(int sampleIndex)
        {
            return _samples[(_oldestSampleIndex + sampleIndex) % _samples.Length];
        }

        private Vector3 GetRibbonLateral(int sampleIndex, bool rightTrack, Vector3 previousLateral)
        {
            TrackSample sample = GetSampleAt(sampleIndex);
            Vector3 center = rightTrack ? sample.rightCenter : sample.leftCenter;
            Vector3 previousCenter = center;
            Vector3 nextCenter = center;

            if (sampleIndex > 0 && !sample.startsSegment)
            {
                TrackSample previous = GetSampleAt(sampleIndex - 1);
                previousCenter = rightTrack ? previous.rightCenter : previous.leftCenter;
            }

            if (sampleIndex + 1 < _sampleCount && !GetSampleAt(sampleIndex + 1).startsSegment)
            {
                TrackSample next = GetSampleAt(sampleIndex + 1);
                nextCenter = rightTrack ? next.rightCenter : next.leftCenter;
            }

            Vector3 normal = rightTrack ? sample.rightNormal : sample.leftNormal;
            Vector3 fallback = previousLateral.sqrMagnitude > 0.0001f
                ? previousLateral
                : rightTrack ? sample.rightLateral : sample.leftLateral;
            return GetStableRibbonLateral(nextCenter - previousCenter, normal, fallback);
        }

        private void AddRibbon(
            Vector3 center,
            Vector3 lateral,
            float distance,
            Vector2 timing,
            bool connectToPrevious)
        {
            int currentOffset = _vertices.Count;
            float scale = VehicleScaleUtility.GetUniformScale(vehicleRoot != null ? vehicleRoot.transform : transform);
            Vector3 halfWidth = lateral * (trackWidth * scale * 0.5f);
            _vertices.Add(center - halfWidth);
            _vertices.Add(center + halfWidth);
            _timing.Add(timing);
            _timing.Add(timing);
            float u = distance / CalculateTexturePeriod(stripeHeight * scale, stripeGap * scale);
            _uvs.Add(new Vector2(u, 0f));
            _uvs.Add(new Vector2(u, 1f));

            if (!connectToPrevious)
            {
                return;
            }

            int previousOffset = GetPreviousRibbonVertexOffset(currentOffset, VerticesPerSample);

            _indices.Add(previousOffset);
            _indices.Add(currentOffset);
            _indices.Add(currentOffset + 1);
            _indices.Add(previousOffset);
            _indices.Add(currentOffset + 1);
            _indices.Add(previousOffset + 1);
        }

        private void CreateMesh()
        {
            _meshObject = new GameObject("Tracked Track Ribbons")
            {
                hideFlags = HideFlags.DontSave
            };
            _meshObject.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

            MeshFilter meshFilter = _meshObject.AddComponent<MeshFilter>();
            _meshRenderer = _meshObject.AddComponent<MeshRenderer>();
            _mesh = new Mesh
            {
                name = "Tracked Track Ribbons (Runtime)",
                hideFlags = HideFlags.DontSave
            };
            _mesh.MarkDynamic();
            meshFilter.sharedMesh = _mesh;

            _meshRenderer.sharedMaterial = markMaterial;
            _meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
            _meshRenderer.receiveShadows = false;
            _meshRenderer.lightProbeUsage = LightProbeUsage.Off;
            _meshRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            _meshRenderer.enabled = false;
        }

        private void ApplyMaterialSettings()
        {
            if (_meshRenderer == null)
            {
                return;
            }

            if (_materialPropertyBlock == null)
            {
                _materialPropertyBlock = new MaterialPropertyBlock();
            }

            _materialPropertyBlock.Clear();
            _materialPropertyBlock.SetTexture(MainTexId, markTexture);
            _meshRenderer.SetPropertyBlock(_materialPropertyBlock);
            _materialSettingsDirty = false;
        }

        private void ClearSamples()
        {
            _oldestSampleIndex = 0;
            _sampleCount = 0;
        }

        private void OnDisable()
        {
            _leftDust.Clear();
            _rightDust.Clear();
            ClearSamples();
            if (_meshRenderer != null)
            {
                _meshRenderer.enabled = false;
            }
        }

        private void OnDestroy()
        {
            ClearSamples();
            DestroyRuntimeObject(_meshObject);
            DestroyRuntimeObject(_mesh);
            _meshObject = null;
            _mesh = null;
            _materialPropertyBlock = null;
        }

        private static void DestroyRuntimeObject(Object runtimeObject)
        {
            if (runtimeObject == null)
            {
                return;
            }

            if (Application.isPlaying)
            {
                Destroy(runtimeObject);
            }
            else
            {
                DestroyImmediate(runtimeObject);
            }
        }
    }
}
