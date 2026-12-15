using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace RAV.Scripts.Gameplay.Grass
{
    public sealed class TerrainGrassCpuGridInteraction : MonoBehaviour
    {
        private static readonly int FieldId = Shader.PropertyToID("_RAV_CPU_Field");
        private static readonly int BoundsId = Shader.PropertyToID("_RAV_CPU_Bounds");

        [SerializeField] private GrassVariantContactSensor contactSource;
        [SerializeField] private Vector4 fieldBounds = new Vector4(-4f, -4f, 8f, 8f);
        [SerializeField, Range(16, 256)] private int fieldResolution = 64;
        [SerializeField, Min(0.01f)] private float recoveryDuration = TerrainGrassVariantGlobals.DefaultRecoveryDuration;

        private float CurrentRecoverySpeed => 1f / Mathf.Max(0.01f, recoveryDuration);

        private NativeArray<Vector4> _readGrid;
        private NativeArray<Vector4> _writeGrid;
        private Texture2D _fieldTexture;
        private float _debugPressure;

        public void Configure(GrassVariantContactSensor source, Vector4 bounds)
        {
            contactSource = source;
            fieldBounds = bounds;
        }

        private void OnEnable()
        {
            TerrainGrassVariantGlobals.Clear();
            TerrainGrassVariantGlobals.Activate(4);
            EnsureResources();
            PublishField();
        }

        private void Update()
        {
            EnsureResources();
            if (!_readGrid.IsCreated || _fieldTexture == null)
            {
                return;
            }

            GrassVariantContactSample sample = default;
            bool hasSample = contactSource != null
                             && contactSource.TryRead(out sample);
            Vector3 direction = hasSample ? sample.Direction : Vector3.forward;
            _debugPressure = hasSample
                ? Mathf.Max(_debugPressure, sample.Pressure)
                : Mathf.MoveTowards(_debugPressure, 0f, CurrentRecoverySpeed * Mathf.Max(Time.unscaledDeltaTime, 0f));

            UpdateGridJob job = new UpdateGridJob
            {
                ReadGrid = _readGrid,
                WriteGrid = _writeGrid,
                Resolution = fieldResolution,
                DeltaTime = Mathf.Max(Time.unscaledDeltaTime, 0f),
                RecoverySpeed = CurrentRecoverySpeed,
                FieldBounds = fieldBounds,
                StampPlaneY = hasSample ? sample.ContactPlaneY : 0f,
                StampLocalCenter = hasSample
                    ? new Vector4(sample.BoxLocalCenter.x, sample.BoxLocalCenter.y, sample.BoxLocalCenter.z, 0f)
                    : Vector4.zero,
                StampHalfExtents = hasSample
                    ? new Vector4(sample.BoxLocalHalfExtents.x, sample.BoxLocalHalfExtents.y, sample.BoxLocalHalfExtents.z, 0f)
                    : Vector4.zero,
                WorldToLocalRow0 = hasSample ? GetMatrixRow(sample.BoxWorldToLocal, 0) : Vector4.zero,
                WorldToLocalRow1 = hasSample ? GetMatrixRow(sample.BoxWorldToLocal, 1) : Vector4.zero,
                WorldToLocalRow2 = hasSample ? GetMatrixRow(sample.BoxWorldToLocal, 2) : Vector4.zero,
                WorldToLocalRow3 = hasSample ? GetMatrixRow(sample.BoxWorldToLocal, 3) : Vector4.zero,
                StampStrength = hasSample ? sample.Pressure : 0f,
                StampDirection = new Vector2(direction.x, direction.z)
            };
            JobHandle handle = job.Schedule(_readGrid.Length, 64);
            handle.Complete();

            NativeArray<Vector4> temporary = _readGrid;
            _readGrid = _writeGrid;
            _writeGrid = temporary;
            _fieldTexture.SetPixelData(_readGrid, 0);
            _fieldTexture.Apply(false, false);
            PublishField();
            Shader.SetGlobalFloat("_RAV_CPU_DebugPressure", _debugPressure);
        }

        private void OnDisable()
        {
            if (_readGrid.IsCreated)
            {
                _readGrid.Dispose();
            }

            if (_writeGrid.IsCreated)
            {
                _writeGrid.Dispose();
            }

            if (_fieldTexture != null)
            {
                Destroy(_fieldTexture);
                _fieldTexture = null;
            }

            TerrainGrassVariantGlobals.Clear();
        }

        private void EnsureResources()
        {
            if (_readGrid.IsCreated && _fieldTexture != null)
            {
                return;
            }

            int cellCount = fieldResolution * fieldResolution;
            _readGrid = new NativeArray<Vector4>(cellCount, Allocator.Persistent, NativeArrayOptions.ClearMemory);
            _writeGrid = new NativeArray<Vector4>(cellCount, Allocator.Persistent, NativeArrayOptions.ClearMemory);
            _fieldTexture = new Texture2D(
                fieldResolution,
                fieldResolution,
                TextureFormat.RGBAFloat,
                false,
                true)
            {
                name = "RAV_CPU_GrassField",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            _fieldTexture.SetPixelData(_readGrid, 0);
            _fieldTexture.Apply(false, false);
        }

        private void PublishField()
        {
            if (_fieldTexture == null)
            {
                return;
            }

            Shader.SetGlobalTexture(FieldId, _fieldTexture);
            Shader.SetGlobalVector(BoundsId, fieldBounds);
        }

        [BurstCompile]
        private struct UpdateGridJob : IJobParallelFor
        {
            [ReadOnly] public NativeArray<Vector4> ReadGrid;
            [WriteOnly] public NativeArray<Vector4> WriteGrid;
            public int Resolution;
            public float DeltaTime;
            public float RecoverySpeed;
            public Vector4 FieldBounds;
            public float StampPlaneY;
            public Vector4 StampLocalCenter;
            public Vector4 StampHalfExtents;
            public Vector4 WorldToLocalRow0;
            public Vector4 WorldToLocalRow1;
            public Vector4 WorldToLocalRow2;
            public Vector4 WorldToLocalRow3;
            public float StampStrength;
            public Vector2 StampDirection;

            public void Execute(int index)
            {
                float2 cell = new float2(index % Resolution, index / Resolution);
                float2 uv = (cell + 0.5f) / Resolution;
                Vector4 previous = ReadGrid[index];
                float pressure = math.max(0f, previous.x - RecoverySpeed * DeltaTime);
                float2 direction = new float2(previous.y * 2f - 1f, previous.z * 2f - 1f);
                float2 worldXZ = new float2(
                    FieldBounds.x + uv.x * FieldBounds.z,
                    FieldBounds.y + uv.y * FieldBounds.w);
                float4 worldPosition = new float4(worldXZ.x, StampPlaneY, worldXZ.y, 1f);
                float3 localPosition = new float3(
                    math.dot(worldPosition, ToFloat4(WorldToLocalRow0)),
                    math.dot(worldPosition, ToFloat4(WorldToLocalRow1)),
                    math.dot(worldPosition, ToFloat4(WorldToLocalRow2)));
                float3 localCenter = new float3(StampLocalCenter.x, StampLocalCenter.y, StampLocalCenter.z);
                float3 halfExtents = new float3(StampHalfExtents.x, StampHalfExtents.y, StampHalfExtents.z);
                float3 localDelta = math.abs(localPosition - localCenter);
                float influence = localDelta.x <= halfExtents.x
                                  && localDelta.y <= halfExtents.y
                                  && localDelta.z <= halfExtents.z
                    ? 1f
                    : 0f;
                float stampedPressure = StampStrength * influence;
                if (stampedPressure > pressure)
                {
                    pressure = stampedPressure;
                    direction = math.normalizesafe(math.lerp(direction, StampDirection, influence), new float2(0f, 1f));
                }

                WriteGrid[index] = new Vector4(
                    pressure,
                    direction.x * 0.5f + 0.5f,
                    direction.y * 0.5f + 0.5f,
                    1f);
            }

            private static float4 ToFloat4(Vector4 value)
            {
                return new float4(value.x, value.y, value.z, value.w);
            }
        }

        private static Vector4 GetMatrixRow(Matrix4x4 matrix, int row)
        {
            return row switch
            {
                0 => new Vector4(matrix.m00, matrix.m01, matrix.m02, matrix.m03),
                1 => new Vector4(matrix.m10, matrix.m11, matrix.m12, matrix.m13),
                2 => new Vector4(matrix.m20, matrix.m21, matrix.m22, matrix.m23),
                _ => new Vector4(matrix.m30, matrix.m31, matrix.m32, matrix.m33)
            };
        }
    }
}
