using UnityEngine;

namespace RAV.Scripts.Gameplay.Grass
{
    public sealed class TerrainGrassComputeFieldInteraction : MonoBehaviour
    {
        private static readonly int PreviousFieldId = Shader.PropertyToID("_PreviousField");
        private static readonly int ResultFieldId = Shader.PropertyToID("_ResultField");
        private static readonly int FieldSizeId = Shader.PropertyToID("_FieldSize");
        private static readonly int FieldBoundsId = Shader.PropertyToID("_FieldBounds");
        private static readonly int DeltaTimeId = Shader.PropertyToID("_DeltaTime");
        private static readonly int StampWorldToLocalRow0Id = Shader.PropertyToID("_StampWorldToLocalRow0");
        private static readonly int StampWorldToLocalRow1Id = Shader.PropertyToID("_StampWorldToLocalRow1");
        private static readonly int StampWorldToLocalRow2Id = Shader.PropertyToID("_StampWorldToLocalRow2");
        private static readonly int StampLocalCenterId = Shader.PropertyToID("_StampLocalCenter");
        private static readonly int StampHalfExtentsId = Shader.PropertyToID("_StampHalfExtents");
        private static readonly int StampPlaneYId = Shader.PropertyToID("_StampPlaneY");
        private static readonly int StampStrengthId = Shader.PropertyToID("_StampStrength");
        private static readonly int StampDirectionId = Shader.PropertyToID("_StampDirection");
        private static readonly int BendSpeedId = Shader.PropertyToID("_BendSpeed");
        private static readonly int RecoverySpeedId = Shader.PropertyToID("_RecoverySpeed");
        private static readonly int FieldId = Shader.PropertyToID("_RAV_CS_Field");
        private static readonly int BoundsId = Shader.PropertyToID("_RAV_CS_Bounds");

        [SerializeField] private GrassVariantContactSensor contactSource;
        [SerializeField] private ComputeShader fieldCompute;
        [SerializeField] private Vector4 fieldBounds = new Vector4(-4f, -4f, 8f, 8f);
        [SerializeField, Range(32, 512)] private int fieldResolution = 128;
        [SerializeField, Min(0.01f)] private float bendDuration = TerrainGrassVariantGlobals.DefaultBendDuration;
        [SerializeField, Min(0.01f)] private float recoveryDuration = 180f;
        [Tooltip("Fraction of grass color removed at full pressure. Set to zero to disable.")]
        [SerializeField, Range(0f, 1f)] private float darkeningStrength = 0.2f;
        [Tooltip("1 is linear. Higher values concentrate darkening on fully pressed grass.")]
        [SerializeField, Range(0.25f, 4f)] private float darkeningPower = 1f;

        private float CurrentBendSpeed => 1f / Mathf.Max(0.01f, bendDuration);
        private float CurrentRecoverySpeed => 1f / Mathf.Max(0.01f, recoveryDuration);

        private RenderTexture _readField;
        private RenderTexture _writeField;
        private int _kernel;
        private uint _threadsX;
        private uint _threadsY;
        private float _debugPressure;
        private float _pendingPeak;

        public void Configure(GrassVariantContactSensor source, ComputeShader compute, Vector4 bounds)
        {
            contactSource = source;
            fieldCompute = compute;
            fieldBounds = bounds;
        }

        private void OnEnable()
        {
            TerrainGrassVariantGlobals.Clear();
            TerrainGrassVariantGlobals.Activate(2);
            EnsureResources();
            PublishField();
        }

        private void Update()
        {
            EnsureResources();
            if (_readField == null || fieldCompute == null)
            {
                return;
            }

            GrassVariantContactSample sample = default;
            bool hasSample = contactSource != null
                             && contactSource.TryRead(out sample);
            float deltaTime = Mathf.Max(Time.unscaledDeltaTime, 0f);
            Vector3 direction = hasSample ? sample.Direction : Vector3.forward;
            float pressure = hasSample ? sample.Pressure : 0f;
            _pendingPeak = Mathf.Max(_pendingPeak, pressure);
            float speed = _pendingPeak > _debugPressure ? CurrentBendSpeed : CurrentRecoverySpeed;
            _debugPressure = Mathf.MoveTowards(_debugPressure, _pendingPeak, speed * deltaTime);
            if (_debugPressure >= _pendingPeak)
                _pendingPeak = 0f;

            fieldCompute.SetTexture(_kernel, PreviousFieldId, _readField);
            fieldCompute.SetTexture(_kernel, ResultFieldId, _writeField);
            fieldCompute.SetInts(FieldSizeId, fieldResolution, fieldResolution);
            fieldCompute.SetVector(FieldBoundsId, fieldBounds);
            fieldCompute.SetFloat(DeltaTimeId, deltaTime);
            fieldCompute.SetFloat(BendSpeedId, CurrentBendSpeed);
            fieldCompute.SetFloat(RecoverySpeedId, CurrentRecoverySpeed);
            fieldCompute.SetVector(
                StampWorldToLocalRow0Id,
                hasSample ? GetMatrixRow(sample.BoxWorldToLocal, 0) : Vector4.zero);
            fieldCompute.SetVector(
                StampWorldToLocalRow1Id,
                hasSample ? GetMatrixRow(sample.BoxWorldToLocal, 1) : Vector4.zero);
            fieldCompute.SetVector(
                StampWorldToLocalRow2Id,
                hasSample ? GetMatrixRow(sample.BoxWorldToLocal, 2) : Vector4.zero);
            fieldCompute.SetVector(
                StampLocalCenterId,
                hasSample ? new Vector4(sample.BoxLocalCenter.x, sample.BoxLocalCenter.y, sample.BoxLocalCenter.z, 0f) : Vector4.zero);
            fieldCompute.SetVector(
                StampHalfExtentsId,
                hasSample ? new Vector4(sample.BoxLocalHalfExtents.x, sample.BoxLocalHalfExtents.y, sample.BoxLocalHalfExtents.z, 0f) : Vector4.zero);
            fieldCompute.SetFloat(StampPlaneYId, hasSample ? sample.ContactPlaneY : 0f);
            fieldCompute.SetFloat(StampStrengthId, pressure);
            fieldCompute.SetVector(StampDirectionId, new Vector4(direction.x, direction.z, 0f, 0f));
            int groupsX = Mathf.CeilToInt(fieldResolution / (float)Mathf.Max(1, (int)_threadsX));
            int groupsY = Mathf.CeilToInt(fieldResolution / (float)Mathf.Max(1, (int)_threadsY));
            fieldCompute.Dispatch(_kernel, groupsX, groupsY, 1);
            SwapFields();
            PublishField();
            Shader.SetGlobalFloat("_RAV_CS_DebugPressure", _debugPressure);
        }

        private void OnDisable()
        {
            ReleaseResources();
            Shader.SetGlobalVector("_RAV_CS_Darkening", Vector4.zero);
            TerrainGrassVariantGlobals.Clear();
        }

        private void EnsureResources()
        {
            if (_readField != null && _readField.IsCreated() && fieldCompute != null)
            {
                return;
            }

            if (_readField != null || _writeField != null)
            {
                ReleaseResources();
            }

            if (!SystemInfo.supportsComputeShaders)
            {
                Debug.LogError("Compute Shader grass interaction is not supported by this graphics device.", this);
                return;
            }

            if (fieldCompute == null)
            {
                fieldCompute = Resources.Load<ComputeShader>("RAV/TerrainGrassComputeField");
            }

            if (fieldCompute == null)
            {
                Debug.LogError("Compute Shader grass interaction asset is missing.", this);
                return;
            }

            _kernel = fieldCompute.FindKernel("CSMain");
            fieldCompute.GetKernelThreadGroupSizes(_kernel, out _threadsX, out _threadsY, out _);
            _readField = CreateField("RAV_CS_Read");
            _writeField = CreateField("RAV_CS_Write");
            _debugPressure = _pendingPeak = 0f;
            ClearField(_readField);
            ClearField(_writeField);
        }

        private RenderTexture CreateField(string fieldName)
        {
            const RenderTextureFormat fieldFormat = RenderTextureFormat.ARGBFloat;
            if (!SystemInfo.SupportsRandomWriteOnRenderTextureFormat(fieldFormat))
            {
                Debug.LogError("ARGBFloat random-write RenderTexture is not supported by this graphics device.", this);
                return null;
            }

            RenderTexture field = new RenderTexture(fieldResolution, fieldResolution, 0, fieldFormat, RenderTextureReadWrite.Linear)
            {
                name = fieldName,
                enableRandomWrite = true,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            field.Create();
            return field;
        }

        private static void ClearField(RenderTexture field)
        {
            if (field == null)
            {
                return;
            }

            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = field;
            GL.Clear(false, true, Color.clear);
            RenderTexture.active = previous;
        }

        private void PublishField()
        {
            if (_readField == null)
            {
                return;
            }

            Shader.SetGlobalVector("_RAV_CS_Darkening", new Vector4(darkeningStrength, darkeningPower, 0f, 0f));
            Shader.SetGlobalTexture(FieldId, _readField);
            Shader.SetGlobalVector(BoundsId, fieldBounds);
            Shader.SetGlobalFloat("_RAV_CS_Count", 1f);
        }

        private void SwapFields()
        {
            RenderTexture temporary = _readField;
            _readField = _writeField;
            _writeField = temporary;
        }

        private void ReleaseResources()
        {
            if (_readField != null)
            {
                _readField.Release();
                Destroy(_readField);
                _readField = null;
            }

            if (_writeField != null)
            {
                _writeField.Release();
                Destroy(_writeField);
                _writeField = null;
            }
        }

        private static Vector4 GetMatrixRow(Matrix4x4 matrix, int row)
        {
            return row switch
            {
                0 => new Vector4(matrix.m00, matrix.m01, matrix.m02, matrix.m03),
                1 => new Vector4(matrix.m10, matrix.m11, matrix.m12, matrix.m13),
                _ => new Vector4(matrix.m20, matrix.m21, matrix.m22, matrix.m23)
            };
        }
    }
}
