using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace RAV.Scripts.Gameplay.Robots.t1
{
    [DefaultExecutionOrder(500)] // Sample the final client pose after PositionSync and the leg rig.
    [DisallowMultipleComponent]
    [RequireComponent(typeof(VehicleRoot))]
    public sealed class WalkerFootMarks : MonoBehaviour, IVehicleRootAware
    {
        private const int VerticesPerMark = 4;
        private const int MinimumMarkCapacity = 8;
        private const int MaximumMarkCapacity = 1024;
        private const float DefaultMarkLifetime = 30f;
        private const float DefaultForwardBackwardContactTime = 0.06f;
        private const float DefaultTurnContactTime = 0.06f;
        private const float DefaultMarkWidth = 0.3f;
        private const float DefaultMarkLength = 0.42f;
        private const float DefaultMarkSize = 1f;
        private const int DefaultMaxMarks = 256;
        private const float DefaultRaycastHeight = 0.5f;
        private const float DefaultRaycastDistance = 2f;
        private const float DefaultSurfaceOffset = 0.012f;
        private const float DefaultContactThreshold = 0.16f;
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");

        [SerializeField] private VehicleRoot vehicleRoot;
        [SerializeField] private WalkerAnimationController walkerAnimationController;
        [Tooltip("Contact boxes on the rendered feet, after leg IK. Local Z is the sole thickness.")]
        [SerializeField] private BoxCollider leftSole;
        [SerializeField] private BoxCollider rightSole;
        [Tooltip("Visible foot centers can be offset from the grass contact boxes.")]
        [SerializeField] private MeshRenderer leftFootMesh;
        [SerializeField] private MeshRenderer rightFootMesh;
        [SerializeField] private Vector3 leftContactLocal;
        [SerializeField] private Vector3 rightContactLocal;
        [SerializeField, Min(0.1f)] private float markLifetime = DefaultMarkLifetime;
        [Header("Contact Timing")]
        [Tooltip("Time a foot must remain grounded while the robot moves forward or backward before creating one footprint.")]
        [SerializeField, Min(0f)] private float forwardBackwardContactTime = DefaultForwardBackwardContactTime;
        [Tooltip("Time a foot must remain grounded while the robot turns before creating one footprint.")]
        [SerializeField, Min(0f)] private float turnContactTime = DefaultTurnContactTime;
        [Tooltip("Footprint width in metres.")]
        [SerializeField, Min(0.01f)] private float markWidth = DefaultMarkWidth;
        [Tooltip("Footprint length in metres.")]
        [SerializeField, Min(0.01f)] private float markLength = DefaultMarkLength;
        [Tooltip("Uniform multiplier applied to the configured footprint width and length.")]
        [SerializeField, Min(0.01f)] private float markSize = DefaultMarkSize;
        [Header("Footprint Placement")]
        [Tooltip("Local X/Z spawn offset. Vector2 X is robot local X; Vector2 Y is robot local Z.")]
        [SerializeField] private Vector2 markSpawnOffsetXZ;
        [SerializeField, Min(MinimumMarkCapacity)] private int maxMarks = DefaultMaxMarks;
        [SerializeField, Min(0.01f)] private float raycastHeight = DefaultRaycastHeight;
        [SerializeField, Min(0.01f)] private float raycastDistance = DefaultRaycastDistance;
        [SerializeField, Min(0f)] private float surfaceOffset = DefaultSurfaceOffset;
        [SerializeField, Min(0f)] private float contactThreshold = DefaultContactThreshold;
        [SerializeField] private LayerMask groundLayer = 264;

        [Header("Footprint Texture")]
        [Tooltip("Single cross-shaped footprint texture.")]
        [SerializeField] private Texture2D markTexture;
        [SerializeField] private Material markMaterial;

        private struct FootPose
        {
            public Vector3 position;
            public Vector3 normal;
            public Vector3 forward;
            public bool grounded;
            public bool lifted;
        }

        public struct FootContact
        {
            private bool _pending;
            private float _contactTime;
            private float _groundedTime;
            private bool _hasPrint;
            private Vector3 _lastPrint;

            // Only a planned lift confirmed by the animated sole can arm another print.
            public bool TryStamp(bool lifting, bool grounded, float dt, float contactTime,
                Vector3 position, float minSpacing)
            {
                if (lifting || !grounded)
                {
                    _groundedTime = 0f;
                    if (lifting && !grounded)
                    {
                        _pending = true;
                        _contactTime = contactTime;
                    }
                    return false;
                }

                if (!_pending) return false;
                _groundedTime += Mathf.Max(0f, dt);
                if (_groundedTime < _contactTime) return false;
                _pending = false;
                if (_hasPrint && (position - _lastPrint).sqrMagnitude < minSpacing * minSpacing)
                    return false;

                _hasPrint = true;
                _lastPrint = position;
                return true;
            }
        }

        private struct MarkSample
        {
            public Vector3 position;
            public Vector3 normal;
            public Vector3 forward;
            public float time;
        }

        private MarkSample[] _marks;
        private int _oldestMarkIndex;
        private int _markCount;
        private FootContact _leftFootState;
        private FootContact _rightFootState;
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

        public static float ResolveContactTime(
            bool turning,
            float forwardBackwardContactTime,
            float turnContactTime)
        {
            return Mathf.Max(0f, turning ? turnContactTime : forwardBackwardContactTime);
        }

        private void Awake()
        {
            if (vehicleRoot == null)
            {
                vehicleRoot = GetComponent<VehicleRoot>();
            }

            if (walkerAnimationController == null && vehicleRoot != null)
            {
                walkerAnimationController = vehicleRoot.walkerAnimationController;
            }

            if (walkerAnimationController == null)
            {
                walkerAnimationController = GetComponent<WalkerAnimationController>();
            }

            NormalizeSettings();
            _marks = new MarkSample[maxMarks];
            _vertices = new List<Vector3>(maxMarks * VerticesPerMark);
            _timing = new List<Vector2>(maxMarks * VerticesPerMark);
            _uvs = new List<Vector2>(maxMarks * VerticesPerMark);
            _indices = new List<int>(maxMarks * 6);
            CreateMesh();
            ApplyMaterialSettings();
        }

        private void OnValidate()
        {
            NormalizeSettings();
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
            RemoveExpiredMarks(now);

            if (vehicleRoot && vehicleRoot.clientVisibility && !vehicleRoot.clientVisibility.CanShowGroundEffects)
            {
                _leftFootState = default;
                _rightFootState = default;
            }
            else if (CanSampleFootMarks())
            {
                float scale = VehicleScaleUtility.GetUniformScale(vehicleRoot.transform);
                float spacing = markWidth * markSize * scale * .35f;
                float delay = ResolveContactTime(walkerAnimationController.Turning, forwardBackwardContactTime, turnContactTime);
                ProcessFoot(walkerAnimationController.leftFoot, leftSole, leftFootMesh, ref _leftFootState, now, delay, spacing);
                ProcessFoot(walkerAnimationController.rightFoot, rightSole, rightFootMesh, ref _rightFootState, now, delay, spacing);
            }

            if (_geometryDirty)
            {
                RebuildMesh();
                _geometryDirty = false;
            }
        }

        private bool CanSampleFootMarks()
        {
            return vehicleRoot != null
                && vehicleRoot.IsClientInitialized
                && walkerAnimationController != null
                && walkerAnimationController.leftFoot != null
                && walkerAnimationController.rightFoot != null
                && walkerAnimationController.leftFoot.transform != null
                && walkerAnimationController.rightFoot.transform != null
                && (vehicleRoot.health == null || !vehicleRoot.health.IsDead);
        }

        private readonly GroundDust _dust = new GroundDust();

        private void ProcessFoot(
            WalkerAnimationController.Foot foot,
            BoxCollider sole,
            MeshRenderer footMesh,
            ref FootContact state,
            float now,
            float delay,
            float spacing)
        {
            bool hit = TryGetFootPose(foot.transform, sole, footMesh, out FootPose pose);
            // Keep the landing tolerance for uneven terrain, but detect shallow uphill swings.
            bool inContact = hit && (foot.lifting ? !pose.lifted : pose.grounded);
            if (state.TryStamp(foot.lifting, inContact, Time.deltaTime, delay, pose.position, spacing))
            {
                AddMark(pose, now);
                _dust.Kick(transform, pose.position, pose.normal, markWidth * markSize * VehicleScaleUtility.GetUniformScale(transform), true);
            }
        }

        private Transform GetMovementTransform()
        {
            return vehicleRoot != null && vehicleRoot.objectMover != null
                ? vehicleRoot.objectMover.transform
                : transform;
        }

        private bool TryGetFootPose(Transform foot, BoxCollider sole, MeshRenderer footMesh, out FootPose pose)
        {
            pose = default;
            float scale = VehicleScaleUtility.GetUniformScale(vehicleRoot != null ? vehicleRoot.transform : transform);
            // The animated target is a goal. The solved leg can fall short at full extension.
            // Read the transform directly so this also works with physics auto-sync disabled.
            Vector3 center = sole ? sole.transform.TransformPoint(sole.center) : foot.position;
            if (footMesh)
            {
                // Stored in each boot's own coordinates, so yaw, pitch and IK all apply.
                Vector3 point = footMesh == leftFootMesh ? leftContactLocal : rightContactLocal;
                center = footMesh.transform.TransformPoint(point);
            }
            Vector3 rayOrigin = center + Vector3.up * (raycastHeight * scale);
            float rayLength = (raycastHeight + raycastDistance) * scale;
            if (!Physics.Raycast(
                    rayOrigin,
                    Vector3.down,
                    out RaycastHit hit,
                    rayLength,
                    groundLayer,
                    QueryTriggerInteraction.Ignore))
            {
                return false;
            }

            // The authored contact boxes use local X along the toes and Z through the sole.
            Vector3 forward = Vector3.ProjectOnPlane(sole ? sole.transform.right : foot.forward, hit.normal);
            if (forward.sqrMagnitude <= 0.0001f)
            {
                forward = Vector3.ProjectOnPlane(transform.forward, hit.normal);
            }

            if (forward.sqrMagnitude <= 0.0001f)
            {
                forward = Vector3.Cross(hit.normal, Vector3.right);
            }

            Vector3 worldSpawnOffset = GetMovementTransform().TransformDirection(
                new Vector3(markSpawnOffsetXZ.x * scale, 0f, markSpawnOffsetXZ.y * scale));
            worldSpawnOffset = Vector3.ProjectOnPlane(worldSpawnOffset, hit.normal);
            pose.position = hit.point + worldSpawnOffset + Vector3.up * (surfaceOffset * scale);
            pose.normal = hit.normal;
            pose.forward = forward.normalized;
            float halfThickness = !footMesh && sole
                ? Mathf.Abs(Vector3.Dot(sole.transform.TransformVector(Vector3.forward * (sole.size.z * .5f)), hit.normal))
                : 0f;
            float clearance = Vector3.Dot(center - hit.point, hit.normal) - halfThickness;
            pose.grounded = clearance <= contactThreshold * scale;
            pose.lifted = clearance > contactThreshold * scale * .5f;
            return true;
        }

        private void AddMark(FootPose pose, float time)
        {
            if (_markCount == _marks.Length)
            {
                _oldestMarkIndex = (_oldestMarkIndex + 1) % _marks.Length;
                _markCount--;
            }

            int writeIndex = (_oldestMarkIndex + _markCount) % _marks.Length;
            _marks[writeIndex] = new MarkSample
            {
                position = pose.position,
                normal = pose.normal,
                forward = pose.forward,
                time = time
            };
            _markCount++;
            _geometryDirty = true;
        }

        private void RemoveExpiredMarks(float now)
        {
            while (_markCount > 0)
            {
                MarkSample oldest = _marks[_oldestMarkIndex];
                if (now - oldest.time < markLifetime)
                {
                    break;
                }

                _oldestMarkIndex = (_oldestMarkIndex + 1) % _marks.Length;
                _markCount--;
                _geometryDirty = true;
            }
        }

        private void RebuildMesh()
        {
            _vertices.Clear();
            _timing.Clear();
            _uvs.Clear();
            _indices.Clear();

            for (int i = 0; i < _markCount; i++)
            {
                MarkSample mark = _marks[(_oldestMarkIndex + i) % _marks.Length];
                AddMarkQuad(mark);
            }

            if (_markCount == 0)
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

        private void AddMarkQuad(MarkSample mark)
        {
            int currentOffset = _vertices.Count;
            float scale = VehicleScaleUtility.GetUniformScale(vehicleRoot != null ? vehicleRoot.transform : transform);
            Vector3 lateral = Vector3.Cross(mark.normal, mark.forward).normalized;
            Vector3 halfLength = mark.forward * (markLength * markSize * scale * 0.5f);
            Vector3 halfWidth = lateral * (markWidth * markSize * scale * 0.5f);
            _vertices.Add(mark.position - halfLength - halfWidth);
            _vertices.Add(mark.position - halfLength + halfWidth);
            _vertices.Add(mark.position + halfLength + halfWidth);
            _vertices.Add(mark.position + halfLength - halfWidth);
            for (int i = 0; i < VerticesPerMark; i++)
            {
                _timing.Add(new Vector2(mark.time, markLifetime));
            }

            _uvs.Add(new Vector2(0f, 0f));
            _uvs.Add(new Vector2(1f, 0f));
            _uvs.Add(new Vector2(1f, 1f));
            _uvs.Add(new Vector2(0f, 1f));
            _indices.Add(currentOffset);
            _indices.Add(currentOffset + 1);
            _indices.Add(currentOffset + 2);
            _indices.Add(currentOffset);
            _indices.Add(currentOffset + 2);
            _indices.Add(currentOffset + 3);
        }

        private void CreateMesh()
        {
            _meshObject = new GameObject("Walker Foot Marks")
            {
                hideFlags = HideFlags.DontSave
            };
            _meshObject.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

            MeshFilter meshFilter = _meshObject.AddComponent<MeshFilter>();
            _meshRenderer = _meshObject.AddComponent<MeshRenderer>();
            _mesh = new Mesh
            {
                name = "Walker Foot Marks (Runtime)",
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

        private void NormalizeSettings()
        {
            markLifetime = Mathf.Max(0.1f, markLifetime);
            forwardBackwardContactTime = Mathf.Max(0f, forwardBackwardContactTime);
            turnContactTime = Mathf.Max(0f, turnContactTime);
            markWidth = Mathf.Max(0.01f, markWidth);
            markLength = Mathf.Max(0.01f, markLength);
            markSize = Mathf.Max(0.01f, markSize);
            maxMarks = Mathf.Clamp(maxMarks, MinimumMarkCapacity, MaximumMarkCapacity);
            raycastHeight = Mathf.Max(0.01f, raycastHeight);
            raycastDistance = Mathf.Max(0.01f, raycastDistance);
            surfaceOffset = Mathf.Max(0f, surfaceOffset);
            contactThreshold = Mathf.Max(0f, contactThreshold);
        }

        private void ClearMarks()
        {
            _oldestMarkIndex = 0;
            _markCount = 0;
            _leftFootState = default;
            _rightFootState = default;
        }

        private void OnDisable()
        {
            _dust.Clear();
            ClearMarks();
            if (_meshRenderer != null)
            {
                _meshRenderer.enabled = false;
            }
        }

        private void OnDestroy()
        {
            ClearMarks();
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
