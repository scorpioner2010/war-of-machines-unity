using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using RAV.Scripts.Gameplay.Robots;

namespace RAV.Scripts.Gameplay.TerrainTrees
{
    public readonly struct TerrainTreeImpact
    {
        public TerrainTreeImpact(string terrainDataName, int treeIndex, Vector3 fallDirection)
        {
            TerrainDataName = terrainDataName;
            TreeIndex = treeIndex;
            FallDirection = fallDirection;
        }

        public string TerrainDataName { get; }
        public int TreeIndex { get; }
        public Vector3 FallDirection { get; }
    }

    public static class TerrainTreeImpactMath
    {
        public const float SpeedRetention = 0.5f;

        public static float ReduceSpeed(float speed)
        {
            return speed * SpeedRetention;
        }

        public static Vector3 ResolveMovementDirection(Vector3 movementDirection, Vector3 fallbackForward)
        {
            movementDirection.y = 0f;
            if (movementDirection.sqrMagnitude > 0.0001f)
            {
                return movementDirection.normalized;
            }

            fallbackForward.y = 0f;
            return fallbackForward.sqrMagnitude > 0.0001f
                ? fallbackForward.normalized
                : Vector3.forward;
        }

        public static Vector3 ResolveFallDirection(Vector3 movementDirection, Vector3 fallbackForward)
        {
            return -ResolveMovementDirection(movementDirection, fallbackForward);
        }

        public static Vector3 ResolveFallDirectionFromImpact(
            Vector3 treePosition,
            Vector3 robotPosition,
            Vector3 movementDirection,
            Vector3 fallbackForward)
        {
            Vector3 awayFromRobot = treePosition - robotPosition;
            awayFromRobot.y = 0f;
            if (awayFromRobot.sqrMagnitude > 0.0001f)
            {
                return awayFromRobot.normalized;
            }

            return ResolveFallDirection(movementDirection, fallbackForward);
        }

        public static TreeInstance RemoveTreeCollision(TreeInstance treeInstance)
        {
            treeInstance.widthScale = 0f;
            treeInstance.heightScale = 0f;
            return treeInstance;
        }

        public static Vector3 ResolveFallAxis(Vector3 fallDirection)
        {
            Vector3 axis = Vector3.Cross(Vector3.up, fallDirection);
            return axis.sqrMagnitude > 0.0001f ? axis.normalized : Vector3.right;
        }

        public static float EvaluateFallProgress(float normalizedTime)
        {
            float progress = Mathf.Clamp01(normalizedTime);
            return progress * progress;
        }

        public static float EvaluateImpactRockAngle(float normalizedTime, float overshootAngle)
        {
            float progress = Mathf.Clamp01(normalizedTime);
            return overshootAngle * Mathf.Sin(progress * Mathf.PI * 3f) * Mathf.Exp(-4f * progress);
        }
    }

    public sealed class TerrainTreeImpactManager : MonoBehaviour
    {
        private const float TreeCellSize = 16f;
        private const float TreeImpactRadius = 2.5f;
        private const float TreeRotationRadiansToDegrees = 57.2957795f;

        private static TerrainTreeImpactManager _instance;

        private readonly Dictionary<Terrain, TerrainLookup> _terrainLookups =
            new Dictionary<Terrain, TerrainLookup>();
        private readonly Dictionary<string, TerrainLookup> _lookupsByDataName =
            new Dictionary<string, TerrainLookup>(StringComparer.Ordinal);
        private readonly List<PendingImpact> _pendingImpacts = new List<PendingImpact>();
        private readonly List<TerrainLookup> _staleLookups = new List<TerrainLookup>();
        private readonly List<Terrain> _staleTerrainKeys = new List<Terrain>();

        public static bool TryApplyServerImpact(
            ControllerColliderHit hit,
            Transform fallbackTransform,
            out TerrainTreeImpact impact)
        {
            impact = default;
            if (hit == null || hit.collider == null || hit.normal.y > 0.75f)
            {
                return false;
            }

            Terrain terrain = hit.collider.GetComponent<Terrain>();
            if (terrain == null || terrain.terrainData == null)
            {
                return false;
            }

            TerrainTreeImpactManager manager = GetOrCreate();
            TerrainLookup lookup = manager.GetOrCreateLookup(terrain);
            if (lookup == null)
            {
                return false;
            }

            if (!lookup.TryFindTreeIndex(hit.point, out int treeIndex))
            {
                return false;
            }

            Vector3 treePosition = lookup.GetWorldPosition(treeIndex);
            Vector3 robotPosition = fallbackTransform != null
                ? fallbackTransform.position
                : treePosition - hit.moveDirection;
            Vector3 fallDirection = TerrainTreeImpactMath.ResolveFallDirectionFromImpact(
                treePosition,
                robotPosition,
                hit.moveDirection,
                fallbackTransform != null ? fallbackTransform.forward : Vector3.forward);

            return manager.TryApplyImpact(lookup, treeIndex, fallDirection, out impact);
        }

        public static bool TryApplyProjectileImpact(RaycastHit hit, Vector3 direction, out TerrainTreeImpact impact)
        {
            impact = default;
            if (!(hit.collider is TerrainCollider collider) || !collider.TryGetComponent(out Terrain terrain)
                || !terrain.terrainData || hit.point.y <= terrain.transform.position.y + terrain.SampleHeight(hit.point) + .05f)
                return false;

            var manager = GetOrCreate();
            var lookup = manager.GetOrCreateLookup(terrain);
            return lookup != null && lookup.TryFindTreeIndex(hit.point, out int index, true)
                && manager.TryApplyImpact(lookup, index, direction, out impact);
        }

        public static void ApplyObserverImpact(
            string terrainDataName,
            int treeIndex,
            Vector3 fallDirection,
            float elapsed = 0f)
        {
            if (string.IsNullOrWhiteSpace(terrainDataName) || treeIndex < 0)
            {
                return;
            }

            TerrainTreeImpactManager manager = GetOrCreate();
            float startTime = Time.time - elapsed;
            if (!manager.TryApplyImpactByKey(terrainDataName, treeIndex, fallDirection, startTime))
            {
                manager.QueuePendingImpact(terrainDataName, treeIndex, fallDirection, startTime);
            }
        }

        private static TerrainTreeImpactManager GetOrCreate()
        {
            if (_instance != null)
            {
                return _instance;
            }

            _instance = FindObjectOfType<TerrainTreeImpactManager>();
            if (_instance != null)
            {
                return _instance;
            }

            GameObject managerObject = new GameObject(nameof(TerrainTreeImpactManager));
            _instance = managerObject.AddComponent<TerrainTreeImpactManager>();
            return _instance;
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }

            _instance = this;
        }

        private void OnEnable()
        {
            SceneManager.sceneUnloaded += HandleSceneUnloaded;
        }

        private void OnDisable()
        {
            SceneManager.sceneUnloaded -= HandleSceneUnloaded;
        }

        private void OnDestroy()
        {
            foreach (var lookup in _terrainLookups.Values) lookup.Release();
            _terrainLookups.Clear();
            _lookupsByDataName.Clear();
            _pendingImpacts.Clear();

            if (_instance == this)
            {
                _instance = null;
            }
        }

        private void HandleSceneUnloaded(Scene scene)
        {
            _staleLookups.Clear();
            foreach (KeyValuePair<Terrain, TerrainLookup> pair in _terrainLookups)
            {
                Terrain terrain = pair.Key;
                if (terrain == null
                    || !terrain.gameObject.scene.IsValid()
                    || terrain.gameObject.scene.handle == scene.handle)
                {
                    _staleLookups.Add(pair.Value);
                }
            }

            for (int index = 0; index < _staleLookups.Count; index++)
            {
                RemoveLookup(_staleLookups[index]);
            }

            bool removedStaleLookup = _staleLookups.Count > 0;
            _staleLookups.Clear();
            if (removedStaleLookup)
            {
                _pendingImpacts.Clear();
            }
        }

        private void Update()
        {
            if (_pendingImpacts.Count == 0)
            {
                return;
            }

            for (int index = _pendingImpacts.Count - 1; index >= 0; index--)
            {
                PendingImpact pending = _pendingImpacts[index];
                if (!TryApplyImpactByKey(pending.TerrainDataName, pending.TreeIndex, pending.FallDirection, pending.StartTime))
                {
                    continue;
                }

                _pendingImpacts.RemoveAt(index);
            }
        }

        private void QueuePendingImpact(string terrainDataName, int treeIndex, Vector3 fallDirection, float startTime)
        {
            for (int index = 0; index < _pendingImpacts.Count; index++)
            {
                PendingImpact pending = _pendingImpacts[index];
                if (pending.TerrainDataName == terrainDataName && pending.TreeIndex == treeIndex)
                {
                    return;
                }
            }

            _pendingImpacts.Add(new PendingImpact(terrainDataName, treeIndex, fallDirection, startTime));
        }

        private bool TryApplyImpactByKey(string terrainDataName, int treeIndex, Vector3 fallDirection, float startTime)
        {
            TerrainLookup lookup = GetLookupByDataName(terrainDataName);
            if (lookup == null || !lookup.IsValid)
            {
                RemoveLookup(lookup);
                return false;
            }

            TryApplyImpact(lookup, treeIndex, fallDirection, out _, startTime);
            return true;
        }

        private bool TryApplyImpact(
            TerrainLookup lookup,
            int treeIndex,
            Vector3 fallDirection,
            out TerrainTreeImpact impact,
            float? startTime = null)
        {
            impact = default;
            if (lookup == null || !lookup.IsValid || !lookup.TryMarkFallen(treeIndex))
            {
                return false;
            }

            TreeInstance treeInstance = lookup.TreeInstances[treeIndex];
            TreePrototype[] prototypes = lookup.TerrainData.treePrototypes;
            if (treeInstance.prototypeIndex < 0 || treeInstance.prototypeIndex >= prototypes.Length)
            {
                lookup.UnmarkFallen(treeIndex);
                return false;
            }

            GameObject treePrefab = prototypes[treeInstance.prototypeIndex].prefab;
            if (treePrefab == null)
            {
                lookup.UnmarkFallen(treeIndex);
                return false;
            }

            Vector3 worldPosition = lookup.GetWorldPosition(treeIndex);
            Quaternion worldRotation = lookup.GetWorldRotation(treeInstance);
            Vector3 resolvedFallDirection = TerrainTreeImpactMath.ResolveMovementDirection(
                fallDirection,
                worldRotation * Vector3.forward);

            try
            {
                TreeInstance hiddenTree = TerrainTreeImpactMath.RemoveTreeCollision(treeInstance);
                lookup.EnsureBattleData();
                lookup.TerrainData.SetTreeInstance(treeIndex, hiddenTree);
                lookup.Terrain.Flush();
                RefreshTerrainTreeCollider(lookup.Terrain);
                Physics.SyncTransforms();
            }
            catch (Exception exception)
            {
                lookup.UnmarkFallen(treeIndex);
                Debug.LogException(exception, lookup.Terrain);
                return false;
            }

            CreateFallingVisual(
                treePrefab,
                worldPosition,
                worldRotation,
                treeInstance,
                resolvedFallDirection,
                lookup.TerrainData.name,
                treeIndex,
                lookup.Terrain.gameObject.scene,
                startTime ?? Time.time);

            impact = new TerrainTreeImpact(
                lookup.TerrainData.name,
                treeIndex,
                resolvedFallDirection);
            return true;
        }

        private static void RefreshTerrainTreeCollider(Terrain terrain)
        {
            if (terrain == null)
            {
                return;
            }

            TerrainCollider terrainCollider = terrain.GetComponent<TerrainCollider>();
            if (terrainCollider == null || !terrainCollider.enabled)
            {
                return;
            }

            bool wasEnabled = terrainCollider.enabled;
            terrainCollider.enabled = false;
            Physics.SyncTransforms();
            terrainCollider.enabled = wasEnabled;
        }

        private void CreateFallingVisual(
            GameObject treePrefab,
            Vector3 worldPosition,
            Quaternion worldRotation,
            TreeInstance treeInstance,
            Vector3 fallDirection,
            string terrainDataName,
            int treeIndex,
            Scene scene,
            float startTime)
        {
            GameObject pivot = new GameObject($"FallenTerrainTree_{terrainDataName}_{treeIndex}");
            SceneManager.MoveGameObjectToScene(pivot, scene);
            pivot.transform.SetPositionAndRotation(worldPosition, worldRotation);

            GameObject visual = Instantiate(treePrefab, pivot.transform);
            visual.name = $"{treePrefab.name}_Fallen";
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.identity;
            visual.transform.localScale = Vector3.Scale(
                treePrefab.transform.localScale,
                new Vector3(treeInstance.widthScale, treeInstance.heightScale, treeInstance.widthScale));

            FallingTerrainTreeVisual fallingVisual = pivot.AddComponent<FallingTerrainTreeVisual>();
            fallingVisual.Begin(fallDirection, startTime);
        }

        private TerrainLookup GetLookupByDataName(string terrainDataName)
        {
            if (_lookupsByDataName.TryGetValue(terrainDataName, out TerrainLookup cachedLookup))
            {
                if (cachedLookup != null
                    && cachedLookup.IsValid
                    && cachedLookup.TerrainData.name == terrainDataName)
                {
                    return cachedLookup;
                }

                RemoveLookup(cachedLookup);
            }

            Terrain[] terrains = Terrain.activeTerrains;
            for (int index = 0; index < terrains.Length; index++)
            {
                Terrain terrain = terrains[index];
                if (terrain == null || terrain.terrainData == null || terrain.terrainData.name != terrainDataName)
                {
                    continue;
                }

                return GetOrCreateLookup(terrain);
            }

            return null;
        }

        private TerrainLookup GetOrCreateLookup(Terrain terrain)
        {
            if (terrain == null || terrain.terrainData == null)
            {
                return null;
            }

            if (_terrainLookups.TryGetValue(terrain, out TerrainLookup lookup))
            {
                if (lookup != null && lookup.IsValid)
                {
                    return lookup;
                }

                RemoveLookup(lookup);
            }

            lookup = new TerrainLookup(terrain, TreeCellSize);
            _terrainLookups.Add(terrain, lookup);
            _lookupsByDataName[terrain.terrainData.name] = lookup;
            return lookup;
        }

        private void RemoveLookup(TerrainLookup lookup)
        {
            if (lookup == null)
            {
                return;
            }

            lookup.Release();
            Terrain terrain = lookup.Terrain;
            if (terrain != null)
            {
                _terrainLookups.Remove(terrain);
            }
            else
            {
                _staleTerrainKeys.Clear();
                foreach (KeyValuePair<Terrain, TerrainLookup> pair in _terrainLookups)
                {
                    if (ReferenceEquals(pair.Value, lookup))
                    {
                        _staleTerrainKeys.Add(pair.Key);
                    }
                }

                for (int index = 0; index < _staleTerrainKeys.Count; index++)
                {
                    _terrainLookups.Remove(_staleTerrainKeys[index]);
                }

                _staleTerrainKeys.Clear();
            }

            string dataName = lookup.TerrainData != null ? lookup.TerrainData.name : string.Empty;
            if (!string.IsNullOrEmpty(dataName)
                && _lookupsByDataName.TryGetValue(dataName, out TerrainLookup cachedLookup)
                && ReferenceEquals(cachedLookup, lookup))
            {
                _lookupsByDataName.Remove(dataName);
            }
        }

        private readonly struct PendingImpact
        {
            public PendingImpact(string terrainDataName, int treeIndex, Vector3 fallDirection, float startTime)
            {
                TerrainDataName = terrainDataName;
                TreeIndex = treeIndex;
                FallDirection = fallDirection;
                StartTime = startTime;
            }

            public string TerrainDataName { get; }
            public int TreeIndex { get; }
            public Vector3 FallDirection { get; }
            public float StartTime { get; }
        }

        private sealed class TerrainLookup
        {
            private readonly float _cellSize;
            private readonly Dictionary<Vector2Int, List<int>> _treeIndicesByCell =
                new Dictionary<Vector2Int, List<int>>();
            private readonly HashSet<int> _fallenTreeIndices = new HashSet<int>();

            public TerrainLookup(Terrain terrain, float cellSize)
            {
                Terrain = terrain;
                TerrainData = terrain.terrainData;
                TreeInstances = TerrainData.treeInstances;
                _cellSize = cellSize;

                for (int index = 0; index < TreeInstances.Length; index++)
                {
                    Vector3 localPosition = Vector3.Scale(TreeInstances[index].position, TerrainData.size);
                    Vector2Int cell = ToCell(localPosition.x, localPosition.z);
                    if (!_treeIndicesByCell.TryGetValue(cell, out List<int> indices))
                    {
                        indices = new List<int>();
                        _treeIndicesByCell.Add(cell, indices);
                    }

                    indices.Add(index);
                }
            }

            public Terrain Terrain { get; }
            public TerrainData TerrainData { get; private set; }
            private TerrainData _source;

            // Additive matches share the imported TerrainData. Copy only at the first fall.
            public void EnsureBattleData()
            {
                if (!Application.isPlaying || _source) return;
                _source = TerrainData;
                TerrainData = UnityEngine.Object.Instantiate(_source);
                TerrainData.name = _source.name;
                Terrain.terrainData = TerrainData;
                if (Terrain.TryGetComponent(out TerrainCollider collider)) collider.terrainData = TerrainData;
            }

            public void Release()
            {
                if (!_source) return;
                if (Terrain && Terrain.terrainData == TerrainData)
                {
                    Terrain.terrainData = _source;
                    if (Terrain.TryGetComponent(out TerrainCollider collider)) collider.terrainData = _source;
                }
                UnityEngine.Object.Destroy(TerrainData);
            }

            public TreeInstance[] TreeInstances { get; }
            public bool IsValid => Terrain != null
                                   && TerrainData != null
                                   && Terrain.gameObject != null
                                   && Terrain.gameObject.scene.IsValid()
                                   && Terrain.gameObject.scene.isLoaded;

            public bool TryFindTreeIndex(Vector3 worldPoint, out int treeIndex, bool requireTrunk = false)
            {
                treeIndex = -1;
                if (!IsValid)
                {
                    return false;
                }

                Vector3 localPoint = Terrain.transform.InverseTransformPoint(worldPoint);
                Vector2Int centerCell = ToCell(localPoint.x, localPoint.z);
                float nearestDistance = float.MaxValue;

                for (int x = -2; x <= 2; x++)
                {
                    for (int z = -2; z <= 2; z++)
                    {
                        Vector2Int cell = new Vector2Int(centerCell.x + x, centerCell.y + z);
                        if (!_treeIndicesByCell.TryGetValue(cell, out List<int> indices))
                        {
                            continue;
                        }

                        for (int index = 0; index < indices.Count; index++)
                        {
                            int candidateIndex = indices[index];
                            if (_fallenTreeIndices.Contains(candidateIndex))
                            {
                                continue;
                            }

                            Vector3 treePosition = GetWorldPosition(candidateIndex);
                            Vector3 offset = worldPoint - treePosition;
                            offset.y = 0f;
                            float distance = offset.sqrMagnitude;
                            float radius = TreeImpactRadius * Mathf.Max(
                                0.5f,
                                Mathf.Abs(TreeInstances[candidateIndex].widthScale));
                            if (distance > radius * radius || distance >= nearestDistance)
                            {
                                continue;
                            }

                            if (requireTrunk && !ContainsTrunkPoint(candidateIndex, worldPoint - treePosition))
                                continue;

                            nearestDistance = distance;
                            treeIndex = candidateIndex;
                        }
                    }
                }

                return treeIndex >= 0;
            }

            // Map stores rocks and bushes in the same Terrain tree array. Only the
            // tree prefabs have an upright trunk box on the prototype root.
            private bool ContainsTrunkPoint(int index, Vector3 offset)
            {
                var tree = TreeInstances[index];
                var prefab = TerrainData.treePrototypes[tree.prototypeIndex].prefab;
                if (!prefab || !prefab.TryGetComponent(out BoxCollider box) || !box.enabled
                    || box.size.y <= Mathf.Max(box.size.x, box.size.z)) return false;

                var scale = Vector3.Scale(prefab.transform.localScale,
                    new Vector3(tree.widthScale, tree.heightScale, tree.widthScale));
                var bounds = new Bounds(Vector3.Scale(box.center, scale), Vector3.Scale(box.size, scale));
                bounds.Expand(.2f);
                return bounds.Contains(Quaternion.Inverse(GetWorldRotation(tree)) * offset);
            }

            public bool TryMarkFallen(int treeIndex)
            {
                if (treeIndex < 0 || treeIndex >= TreeInstances.Length)
                {
                    return false;
                }

                return _fallenTreeIndices.Add(treeIndex);
            }

            public void UnmarkFallen(int treeIndex)
            {
                _fallenTreeIndices.Remove(treeIndex);
            }

            public Vector3 GetWorldPosition(int treeIndex)
            {
                if (!IsValid || treeIndex < 0 || treeIndex >= TreeInstances.Length)
                {
                    return Vector3.zero;
                }

                Vector3 localPosition = Vector3.Scale(TreeInstances[treeIndex].position, TerrainData.size);
                return Terrain.transform.TransformPoint(localPosition);
            }

            public Quaternion GetWorldRotation(TreeInstance treeInstance)
            {
                if (!IsValid)
                {
                    return Quaternion.identity;
                }

                return Terrain.transform.rotation
                    * Quaternion.Euler(0f, treeInstance.rotation * TreeRotationRadiansToDegrees, 0f);
            }

            private Vector2Int ToCell(float x, float z)
            {
                return new Vector2Int(
                    Mathf.FloorToInt(x / _cellSize),
                    Mathf.FloorToInt(z / _cellSize));
            }
        }
    }
}
