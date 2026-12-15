using UnityEngine;

namespace RAV.Scripts.Gameplay.Grass
{
    public sealed class TerrainGrassRenderTextureInteraction : MonoBehaviour
    {
        private static readonly int MainTextureId = Shader.PropertyToID("_MainTex");
        private static readonly int StampFieldBoundsId = Shader.PropertyToID("_StampFieldBounds");
        private static readonly int StampWorldToLocalRow0Id = Shader.PropertyToID("_StampWorldToLocalRow0");
        private static readonly int StampWorldToLocalRow1Id = Shader.PropertyToID("_StampWorldToLocalRow1");
        private static readonly int StampWorldToLocalRow2Id = Shader.PropertyToID("_StampWorldToLocalRow2");
        private static readonly int StampLocalCenterId = Shader.PropertyToID("_StampLocalCenter");
        private static readonly int StampHalfExtentsId = Shader.PropertyToID("_StampHalfExtents");
        private static readonly int StampPlaneYId = Shader.PropertyToID("_StampPlaneY");
        private static readonly int StampStrengthId = Shader.PropertyToID("_StampStrength");
        private static readonly int StampDirectionId = Shader.PropertyToID("_StampDirection");
        private static readonly int DecayId = Shader.PropertyToID("_Decay");
        private static readonly int FieldId = Shader.PropertyToID("_RAV_RT_Field");
        private static readonly int BoundsId = Shader.PropertyToID("_RAV_RT_Bounds");

        [SerializeField] private GrassVariantContactSensor contactSource;
        [SerializeField] private Shader stampShader;
        [SerializeField] private Vector4 fieldBounds = new Vector4(-4f, -4f, 8f, 8f);
        [SerializeField, Range(32, 512)] private int fieldResolution = 128;
        [SerializeField, Min(0.01f)] private float recoveryDuration = TerrainGrassVariantGlobals.DefaultRecoveryDuration;

        private float CurrentRecoverySpeed => 1f / Mathf.Max(0.01f, recoveryDuration);

        private RenderTexture _readField;
        private RenderTexture _writeField;
        private Material _stampMaterial;
        private float _debugPressure;

        public void Configure(GrassVariantContactSensor source, Shader stamp, Vector4 bounds)
        {
            contactSource = source;
            stampShader = stamp;
            fieldBounds = bounds;
        }

        private void OnEnable()
        {
            TerrainGrassVariantGlobals.Clear();
            TerrainGrassVariantGlobals.Activate(1);
            EnsureResources();
            PublishField();
        }

        private void Update()
        {
            EnsureResources();
            if (_readField == null || _stampMaterial == null)
            {
                return;
            }

            GrassVariantContactSample sample = default;
            bool hasSample = contactSource != null
                             && contactSource.TryRead(out sample);
            Vector3 direction = hasSample ? sample.Direction : Vector3.forward;
            float pressure = hasSample ? sample.Pressure : 0f;
            _debugPressure = hasSample
                ? Mathf.Max(_debugPressure, pressure)
                : Mathf.MoveTowards(_debugPressure, 0f, CurrentRecoverySpeed * Mathf.Max(Time.unscaledDeltaTime, 0f));

            _stampMaterial.SetTexture(MainTextureId, _readField);
            _stampMaterial.SetVector(StampFieldBoundsId, fieldBounds);
            Matrix4x4 worldToLocal = hasSample ? sample.BoxWorldToLocal : Matrix4x4.identity;
            _stampMaterial.SetVector(
                StampWorldToLocalRow0Id,
                new Vector4(worldToLocal.m00, worldToLocal.m01, worldToLocal.m02, worldToLocal.m03));
            _stampMaterial.SetVector(
                StampWorldToLocalRow1Id,
                new Vector4(worldToLocal.m10, worldToLocal.m11, worldToLocal.m12, worldToLocal.m13));
            _stampMaterial.SetVector(
                StampWorldToLocalRow2Id,
                new Vector4(worldToLocal.m20, worldToLocal.m21, worldToLocal.m22, worldToLocal.m23));
            _stampMaterial.SetVector(
                StampLocalCenterId,
                hasSample ? new Vector4(sample.BoxLocalCenter.x, sample.BoxLocalCenter.y, sample.BoxLocalCenter.z, 0f) : Vector4.zero);
            _stampMaterial.SetVector(
                StampHalfExtentsId,
                hasSample ? new Vector4(sample.BoxLocalHalfExtents.x, sample.BoxLocalHalfExtents.y, sample.BoxLocalHalfExtents.z, 0f) : Vector4.zero);
            _stampMaterial.SetFloat(StampPlaneYId, hasSample ? sample.ContactPlaneY : 0f);
            _stampMaterial.SetFloat(StampStrengthId, pressure);
            _stampMaterial.SetVector(StampDirectionId, new Vector4(direction.x, direction.z, 0f, 0f));
            _stampMaterial.SetFloat(DecayId, CurrentRecoverySpeed * Mathf.Max(Time.unscaledDeltaTime, 0f));
            Graphics.Blit(_readField, _writeField, _stampMaterial, 0);
            SwapFields();
            PublishField();
            Shader.SetGlobalFloat("_RAV_RT_DebugPressure", _debugPressure);
        }

        private void OnDisable()
        {
            ReleaseResources();
            TerrainGrassVariantGlobals.Clear();
        }

        private void EnsureResources()
        {
            if (_readField != null && _readField.IsCreated() && _stampMaterial != null)
            {
                return;
            }

            if (_readField != null || _writeField != null || _stampMaterial != null)
            {
                ReleaseResources();
            }

            if (stampShader == null)
            {
                stampShader = Shader.Find("Hidden/RAV/GrassInteractionStamp");
            }

            if (stampShader == null)
            {
                Debug.LogError("RenderTexture grass interaction stamp shader is missing.", this);
                return;
            }

            _stampMaterial = new Material(stampShader) { name = "RAV_RT_GrassStamp" };
            _readField = CreateField("RAV_RT_Read");
            _writeField = CreateField("RAV_RT_Write");
            ClearField(_readField);
            ClearField(_writeField);
        }

        private RenderTexture CreateField(string fieldName)
        {
            RenderTexture field = new RenderTexture(fieldResolution, fieldResolution, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear)
            {
                name = fieldName,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            field.Create();
            return field;
        }

        private static void ClearField(RenderTexture field)
        {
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

            Shader.SetGlobalTexture(FieldId, _readField);
            Shader.SetGlobalVector(BoundsId, fieldBounds);
            Shader.SetGlobalFloat("_RAV_RT_Count", 1f);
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

            if (_stampMaterial != null)
            {
                Destroy(_stampMaterial);
                _stampMaterial = null;
            }
        }
    }
}
