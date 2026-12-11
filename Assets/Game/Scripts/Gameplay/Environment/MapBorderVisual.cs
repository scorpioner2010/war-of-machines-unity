using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

namespace RAV.Scripts.Gameplay.MapBoundary
{
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public sealed class MapBorderVisual : MonoBehaviour
    {
        private const float DefaultDashLength = 2.4f;
        private const float DefaultGapLength = 1.2f;
        private const float DefaultLineWidth = 0.2f;
        private const float DefaultSurfaceOffset = 0.05f;
        private const float DefaultTerrainSampleSpacing = 0.75f;
        private const float MinimumLength = 0.01f;
        private const string VisualObjectName = "Map Border Visual";
#if UNITY_EDITOR
        private const string MeshAssetPath = "Assets/Game/Content/Rendering/MapBorderDashes.asset";
        private const string MaterialAssetPath = "Assets/Game/Content/Rendering/Materials/MapBorderRed.mat";
#endif

        [SerializeField, Min(0.01f)] private float dashLength = DefaultDashLength;
        [SerializeField, Min(0f)] private float gapLength = DefaultGapLength;
        [SerializeField, Min(0.01f)] private float lineWidth = DefaultLineWidth;
        [SerializeField, Min(0f)] private float surfaceOffset = DefaultSurfaceOffset;
        [SerializeField, Min(0.05f)] private float terrainSampleSpacing = DefaultTerrainSampleSpacing;
        [SerializeField] private Color lineColor = new Color(1f, 0.02f, 0.02f, 1f);
        [SerializeField] private Material lineMaterial;
        [SerializeField] private GameObject sceneVisualObject;

        private readonly List<Vector3> _vertices = new List<Vector3>();
        private readonly List<Vector3> _normals = new List<Vector3>();
        private readonly List<int> _triangles = new List<int>();

        private GameObject _visualObject;
        private Mesh _mesh;
        private MeshRenderer _meshRenderer;
        private Material _runtimeMaterial;
#if UNITY_EDITOR
        private bool _editorRebuildQueued;
#endif

        private void OnEnable()
        {
#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                QueueEditorRebuild();
            }
#endif
        }

        private void Start()
        {
            if (IsHeadless())
            {
                return;
            }

            if (!TryBindExistingVisualObject())
            {
                Rebuild();
            }
        }

        private void OnValidate()
        {
            dashLength = Mathf.Max(0.01f, dashLength);
            gapLength = Mathf.Max(0f, gapLength);
            lineWidth = Mathf.Max(0.01f, lineWidth);
            surfaceOffset = Mathf.Max(0f, surfaceOffset);
            terrainSampleSpacing = Mathf.Max(0.05f, terrainSampleSpacing);

            if (Application.isPlaying && !IsHeadless())
            {
                Rebuild();
            }
#if UNITY_EDITOR
            else if (!Application.isPlaying)
            {
                QueueEditorRebuild();
            }
#endif
        }

        private void Rebuild()
        {
#if UNITY_EDITOR
            if (!Application.isPlaying && !IsEditorScene())
            {
                return;
            }

            if (!Application.isPlaying)
            {
                EnsurePersistentAssets();
            }
#endif
            EnsureVisualObject();
            _vertices.Clear();
            _normals.Clear();
            _triangles.Clear();

            BoxCollider[] borderColliders = GetComponentsInChildren<BoxCollider>(true);
            for (int index = 0; index < borderColliders.Length; index++)
            {
                AddColliderDashes(borderColliders[index]);
            }

            _mesh.Clear();
            if (_vertices.Count == 0)
            {
                _meshRenderer.enabled = false;
                return;
            }

            _mesh.SetVertices(_vertices);
            _mesh.SetNormals(_normals);
            _mesh.SetTriangles(_triangles, 0, true);
            _mesh.RecalculateBounds();
            _meshRenderer.enabled = true;
        }

        private void AddColliderDashes(BoxCollider borderCollider)
        {
            if (borderCollider == null || !borderCollider.enabled)
            {
                return;
            }

            Vector3 localX = borderCollider.transform.TransformVector(Vector3.right * borderCollider.size.x);
            Vector3 localZ = borderCollider.transform.TransformVector(Vector3.forward * borderCollider.size.z);
            Vector3 axisVector = localX.sqrMagnitude >= localZ.sqrMagnitude ? localX : localZ;
            if (axisVector.sqrMagnitude <= MinimumLength * MinimumLength)
            {
                return;
            }

            Vector3 center = borderCollider.transform.TransformPoint(borderCollider.center);
            float totalLength = axisVector.magnitude;
            Vector3 axis = axisVector / totalLength;
            float patternLength = Mathf.Max(MinimumLength, dashLength + gapLength);

            for (float startDistance = 0f; startDistance < totalLength; startDistance += patternLength)
            {
                float endDistance = Mathf.Min(startDistance + dashLength, totalLength);
                if (endDistance - startDistance <= MinimumLength)
                {
                    continue;
                }

                Vector3 dashStart = center - axisVector * 0.5f + axis * startDistance;
                Vector3 dashEnd = center - axisVector * 0.5f + axis * endDistance;
                AddTerrainRibbon(dashStart, dashEnd);
            }
        }

        private void AddTerrainRibbon(Vector3 start, Vector3 end)
        {
            float length = Vector3.Distance(start, end);
            int segmentCount = Mathf.Max(1, Mathf.CeilToInt(length / terrainSampleSpacing));
            bool hasPrevious = TryGetTerrainPose(start, out Vector3 previousPosition, out Vector3 previousNormal);

            for (int segmentIndex = 1; segmentIndex <= segmentCount; segmentIndex++)
            {
                float progress = segmentIndex / (float)segmentCount;
                Vector3 sample = Vector3.Lerp(start, end, progress);
                bool hasCurrent = TryGetTerrainPose(sample, out Vector3 currentPosition, out Vector3 currentNormal);
                if (hasPrevious && hasCurrent)
                {
                    AddRibbonSegment(previousPosition, previousNormal, currentPosition, currentNormal);
                }

                hasPrevious = hasCurrent;
                previousPosition = currentPosition;
                previousNormal = currentNormal;
            }
        }

        private void AddRibbonSegment(
            Vector3 start,
            Vector3 startNormal,
            Vector3 end,
            Vector3 endNormal)
        {
            Vector3 normal = (startNormal + endNormal).normalized;
            if (normal.sqrMagnitude <= MinimumLength * MinimumLength)
            {
                normal = Vector3.up;
            }

            Vector3 tangent = Vector3.ProjectOnPlane(end - start, normal);
            if (tangent.sqrMagnitude <= MinimumLength * MinimumLength)
            {
                return;
            }

            tangent.Normalize();
            Vector3 startSide = Vector3.Cross(startNormal, tangent).normalized;
            Vector3 endSide = Vector3.Cross(endNormal, tangent).normalized;
            if (startSide.sqrMagnitude <= MinimumLength * MinimumLength
                || endSide.sqrMagnitude <= MinimumLength * MinimumLength)
            {
                return;
            }

            if (Vector3.Dot(startSide, endSide) < 0f)
            {
                endSide = -endSide;
            }

            float halfWidth = lineWidth * 0.5f;
            int vertexOffset = _vertices.Count;
            _vertices.Add(ToVisualLocalPoint(start + startNormal * surfaceOffset - startSide * halfWidth));
            _vertices.Add(ToVisualLocalPoint(start + startNormal * surfaceOffset + startSide * halfWidth));
            _vertices.Add(ToVisualLocalPoint(end + endNormal * surfaceOffset + endSide * halfWidth));
            _vertices.Add(ToVisualLocalPoint(end + endNormal * surfaceOffset - endSide * halfWidth));
            _normals.Add(ToVisualLocalDirection(startNormal));
            _normals.Add(ToVisualLocalDirection(startNormal));
            _normals.Add(ToVisualLocalDirection(endNormal));
            _normals.Add(ToVisualLocalDirection(endNormal));

            _triangles.Add(vertexOffset);
            _triangles.Add(vertexOffset + 1);
            _triangles.Add(vertexOffset + 2);
            _triangles.Add(vertexOffset);
            _triangles.Add(vertexOffset + 2);
            _triangles.Add(vertexOffset + 3);
            _triangles.Add(vertexOffset + 2);
            _triangles.Add(vertexOffset + 1);
            _triangles.Add(vertexOffset);
            _triangles.Add(vertexOffset + 3);
            _triangles.Add(vertexOffset + 2);
            _triangles.Add(vertexOffset);
        }

        private bool TryGetTerrainPose(Vector3 worldPoint, out Vector3 position, out Vector3 normal)
        {
            Terrain[] terrains = Terrain.activeTerrains;
            for (int index = 0; index < terrains.Length; index++)
            {
                Terrain terrain = terrains[index];
                TerrainData terrainData = terrain != null ? terrain.terrainData : null;
                if (terrain == null || !terrain.isActiveAndEnabled || terrainData == null)
                {
                    continue;
                }

                Vector3 localPoint = terrain.transform.InverseTransformPoint(worldPoint);
                Vector3 size = terrainData.size;
                if (localPoint.x < 0f || localPoint.z < 0f
                    || localPoint.x > size.x || localPoint.z > size.z)
                {
                    continue;
                }

                float normalizedX = Mathf.Clamp01(localPoint.x / size.x);
                float normalizedZ = Mathf.Clamp01(localPoint.z / size.z);
                localPoint.y = terrainData.GetInterpolatedHeight(normalizedX, normalizedZ);
                normal = terrain.transform.TransformDirection(
                    terrainData.GetInterpolatedNormal(normalizedX, normalizedZ)).normalized;
                position = terrain.transform.TransformPoint(localPoint);
                return true;
            }

            position = default;
            normal = default;
            return false;
        }

        private void EnsureVisualObject()
        {
            if (_visualObject == null)
            {
                Transform existingChild = transform.Find(VisualObjectName);
                if (existingChild != null)
                {
                    _visualObject = existingChild.gameObject;
                }
            }

            if (_visualObject == null)
            {
                _visualObject = new GameObject(VisualObjectName);
                _visualObject.transform.SetParent(transform, false);
#if UNITY_EDITOR
                if (!Application.isPlaying)
                {
                    _visualObject.hideFlags = HideFlags.None;
                }
                else
#endif
                {
                    _visualObject.hideFlags = HideFlags.DontSave;
                }
            }
            else if (_visualObject.transform.parent != transform)
            {
                _visualObject.transform.SetParent(transform, false);
            }

            MeshFilter meshFilter = _visualObject.GetComponent<MeshFilter>();
            if (meshFilter == null)
            {
                meshFilter = _visualObject.AddComponent<MeshFilter>();
            }

            _meshRenderer = _visualObject.GetComponent<MeshRenderer>();
            if (_meshRenderer == null)
            {
                _meshRenderer = _visualObject.AddComponent<MeshRenderer>();
            }

            if (_mesh == null)
            {
                _mesh = meshFilter.sharedMesh;
            }

            if (_mesh == null)
            {
                _mesh = CreateMesh();
            }

            meshFilter.sharedMesh = _mesh;
            _meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
            _meshRenderer.receiveShadows = false;
            _meshRenderer.lightProbeUsage = LightProbeUsage.Off;
            _meshRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            Material material = GetLineMaterial();
            if (material != null)
            {
                _meshRenderer.sharedMaterial = material;
            }

            sceneVisualObject = _visualObject;
        }

        private Material GetLineMaterial()
        {
            if (lineMaterial != null)
            {
                return lineMaterial;
            }

#if UNITY_EDITOR
            if (!Application.isPlaying && IsEditorScene())
            {
                EnsurePersistentMaterial();
                if (lineMaterial != null)
                {
                    return lineMaterial;
                }
            }
#endif

            if (_runtimeMaterial != null)
            {
                return _runtimeMaterial;
            }

            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null)
            {
                shader = Shader.Find("Unlit/Color");
            }

            if (shader == null)
            {
                return null;
            }

            _runtimeMaterial = new Material(shader)
            {
                name = "Map Border Red (Runtime)",
                hideFlags = HideFlags.DontSave,
                renderQueue = 2000
            };
            ApplyMaterialSettings(_runtimeMaterial);
            return _runtimeMaterial;
        }

        private Mesh CreateMesh()
        {
#if UNITY_EDITOR
            if (!Application.isPlaying && IsEditorScene())
            {
                Mesh asset = AssetDatabase.LoadAssetAtPath<Mesh>(MeshAssetPath);
                if (asset == null)
                {
                    asset = new Mesh
                    {
                        name = "Map Border Dashes"
                    };
                    AssetDatabase.CreateAsset(asset, MeshAssetPath);
                }

                return asset;
            }
#endif

            Mesh runtimeMesh = new Mesh
            {
                name = "Map Border Dashes (Runtime)",
                hideFlags = HideFlags.DontSave
            };
            runtimeMesh.MarkDynamic();
            return runtimeMesh;
        }

        private Vector3 ToVisualLocalPoint(Vector3 worldPoint)
        {
            return _visualObject.transform.InverseTransformPoint(worldPoint);
        }

        private Vector3 ToVisualLocalDirection(Vector3 worldDirection)
        {
            return _visualObject.transform.InverseTransformDirection(worldDirection).normalized;
        }

        private bool TryBindExistingVisualObject()
        {
            if (_visualObject == null)
            {
                _visualObject = sceneVisualObject;
            }

            if (_visualObject == null)
            {
                Transform existingChild = transform.Find(VisualObjectName);
                if (existingChild != null)
                {
                    _visualObject = existingChild.gameObject;
                }
            }

            if (_visualObject == null)
            {
                return false;
            }

            MeshFilter meshFilter = _visualObject.GetComponent<MeshFilter>();
            _meshRenderer = _visualObject.GetComponent<MeshRenderer>();
            _mesh = meshFilter != null ? meshFilter.sharedMesh : null;
            if (_mesh == null || _meshRenderer == null)
            {
                return false;
            }

            if (lineMaterial != null)
            {
                _meshRenderer.sharedMaterial = lineMaterial;
            }

            return true;
        }

#if UNITY_EDITOR
        public void GeneratePersistentSceneVisual(bool saveScene)
        {
            if (Application.isPlaying || !IsEditorScene())
            {
                return;
            }

            Rebuild();
            AssetDatabase.SaveAssets();
            EditorUtility.SetDirty(this);
            EditorSceneManager.MarkSceneDirty(gameObject.scene);
            if (saveScene)
            {
                EditorSceneManager.SaveScene(gameObject.scene);
            }
        }

        [ContextMenu("Generate and Save Map Border Visual")]
        private void GeneratePersistentSceneVisualFromContextMenu()
        {
            GeneratePersistentSceneVisual(true);
        }

        private void QueueEditorRebuild()
        {
            if (_editorRebuildQueued || !IsEditorScene())
            {
                return;
            }

            _editorRebuildQueued = true;
            EditorApplication.delayCall += RebuildFromEditor;
        }

        private void RebuildFromEditor()
        {
            _editorRebuildQueued = false;
            if (this == null || Application.isPlaying || !IsEditorScene())
            {
                return;
            }

            bool saveScene = !gameObject.scene.isDirty;
            GeneratePersistentSceneVisual(saveScene);
        }

        private void EnsurePersistentAssets()
        {
            EnsureAssetFolder("Assets/Game/Content/Rendering");
            EnsureAssetFolder("Assets/Game/Content/Rendering/Materials");
            EnsurePersistentMaterial();
        }

        private void EnsurePersistentMaterial()
        {
            if (lineMaterial == null)
            {
                lineMaterial = AssetDatabase.LoadAssetAtPath<Material>(MaterialAssetPath);
            }

            if (lineMaterial == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
                if (shader == null)
                {
                    shader = Shader.Find("Unlit/Color");
                }

                if (shader == null)
                {
                    return;
                }

                lineMaterial = new Material(shader)
                {
                    name = "Map Border Red",
                    renderQueue = 2000
                };
                AssetDatabase.CreateAsset(lineMaterial, MaterialAssetPath);
            }

            if (AssetDatabase.GetAssetPath(lineMaterial) == MaterialAssetPath)
            {
                ApplyMaterialSettings(lineMaterial);
                EditorUtility.SetDirty(lineMaterial);
            }
        }

        private static void EnsureAssetFolder(string assetFolder)
        {
            if (AssetDatabase.IsValidFolder(assetFolder))
            {
                return;
            }

            int separatorIndex = assetFolder.LastIndexOf('/');
            string parentFolder = assetFolder.Substring(0, separatorIndex);
            string folderName = assetFolder.Substring(separatorIndex + 1);
            EnsureAssetFolder(parentFolder);
            AssetDatabase.CreateFolder(parentFolder, folderName);
        }

        private bool IsEditorScene()
        {
            return gameObject.scene.IsValid()
                && gameObject.scene.isLoaded;
        }
#endif

        private void ApplyMaterialSettings(Material material)
        {
            if (material == null)
            {
                return;
            }

            if (material.HasProperty("_BaseColor"))
            {
                material.SetColor("_BaseColor", lineColor);
            }

            if (material.HasProperty("_Color"))
            {
                material.SetColor("_Color", lineColor);
            }

            if (material.HasProperty("_Cull"))
            {
                material.SetInt("_Cull", (int)CullMode.Off);
            }
        }

        private static bool IsHeadless()
        {
            return Application.isBatchMode || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null;
        }

        private void OnDestroy()
        {
#if UNITY_EDITOR
            if (_editorRebuildQueued)
            {
                EditorApplication.delayCall -= RebuildFromEditor;
                _editorRebuildQueued = false;
            }
#endif
            if (IsRuntimeOnly(_visualObject))
            {
                DestroyRuntimeObject(_visualObject);
            }

            if (IsRuntimeOnly(_mesh))
            {
                DestroyRuntimeObject(_mesh);
            }

            DestroyRuntimeObject(_runtimeMaterial);
            _visualObject = null;
            _mesh = null;
            _meshRenderer = null;
            _runtimeMaterial = null;
        }

        private static bool IsRuntimeOnly(Object target)
        {
            return target != null && (target.hideFlags & HideFlags.DontSave) != 0;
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
