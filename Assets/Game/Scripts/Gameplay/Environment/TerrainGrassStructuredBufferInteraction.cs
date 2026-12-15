using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;

namespace RAV.Scripts.Gameplay.Grass
{
    public sealed class TerrainGrassStructuredBufferInteraction : MonoBehaviour
    {
        private const int MaxZones = 32;
        private static readonly int ZonesId = Shader.PropertyToID("_RAV_SB_Zones");
        private static readonly int CountId = Shader.PropertyToID("_RAV_SB_Count");

        [SerializeField] private GrassVariantContactSensor contactSource;
        [SerializeField, Min(0.01f)] private float recoveryDuration = TerrainGrassVariantGlobals.DefaultRecoveryDuration;

        private float CurrentRecoverySpeed => 1f / Mathf.Max(0.01f, recoveryDuration);

        private readonly ZoneData[] _zones = new ZoneData[MaxZones];
        private GraphicsBuffer _zoneBuffer;
        private Vector3 _lastDirection = Vector3.forward;
        private float _activePressure;
        private Matrix4x4 _activeBoxWorldToLocal = Matrix4x4.identity;
        private Vector3 _activeBoxLocalCenter;
        private Vector3 _activeBoxLocalHalfExtents;
        private float _activeContactPlaneY;
        private bool _hasShape;

        public void Configure(GrassVariantContactSensor source)
        {
            contactSource = source;
        }

        private void OnEnable()
        {
            TerrainGrassVariantGlobals.Clear();
            TerrainGrassVariantGlobals.Activate(3);
            _zoneBuffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, MaxZones, Marshal.SizeOf<ZoneData>());
            ClearZones();
            PublishZones();
        }

        private void Update()
        {
            GrassVariantContactSample sample = default;
            bool hasSample = contactSource != null
                             && contactSource.TryRead(out sample);
            float deltaTime = Mathf.Max(Time.unscaledDeltaTime, 0.0001f);
            if (hasSample)
            {
                _lastDirection = sample.Direction.sqrMagnitude > 0.0001f
                    ? sample.Direction.normalized
                    : _lastDirection;
                _activePressure = sample.Pressure;
                _activeBoxWorldToLocal = sample.BoxWorldToLocal;
                _activeBoxLocalCenter = sample.BoxLocalCenter;
                _activeBoxLocalHalfExtents = sample.BoxLocalHalfExtents;
                _activeContactPlaneY = sample.ContactPlaneY;
                _hasShape = true;
            }
            else
            {
                _activePressure = Mathf.MoveTowards(_activePressure, 0f, CurrentRecoverySpeed * deltaTime);
            }

            ClearZones();
            if (_hasShape && _activePressure > 0.0001f)
            {
                _zones[0] = new ZoneData(
                    GetMatrixRow(_activeBoxWorldToLocal, 0),
                    GetMatrixRow(_activeBoxWorldToLocal, 1),
                    GetMatrixRow(_activeBoxWorldToLocal, 2),
                    GetMatrixRow(_activeBoxWorldToLocal, 3),
                    new Vector4(
                        _activeBoxLocalCenter.x,
                        _activeBoxLocalCenter.y,
                        _activeBoxLocalCenter.z,
                        _activeContactPlaneY),
                    new Vector4(
                        _activeBoxLocalHalfExtents.x,
                        _activeBoxLocalHalfExtents.y,
                        _activeBoxLocalHalfExtents.z,
                        0f),
                    new Vector4(_lastDirection.x, 0f, _lastDirection.z, _activePressure));
            }

            PublishZones();
            Shader.SetGlobalFloat("_RAV_SB_DebugPressure", _activePressure);
        }

        private void OnDisable()
        {
            if (_zoneBuffer != null)
            {
                _zoneBuffer.Release();
                _zoneBuffer = null;
            }

            Shader.SetGlobalFloat(CountId, 0f);
            TerrainGrassVariantGlobals.Clear();
        }

        private void ClearZones()
        {
            Array.Clear(_zones, 0, _zones.Length);
        }

        private void PublishZones()
        {
            if (_zoneBuffer == null)
            {
                return;
            }

            _zoneBuffer.SetData(_zones);
            Shader.SetGlobalBuffer(ZonesId, _zoneBuffer);
            Shader.SetGlobalFloat(CountId, _zones[0].DirectionPressure.w > 0f ? 1f : 0f);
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

        [StructLayout(LayoutKind.Sequential)]
        private struct ZoneData
        {
            public Vector4 WorldToLocalRow0;
            public Vector4 WorldToLocalRow1;
            public Vector4 WorldToLocalRow2;
            public Vector4 WorldToLocalRow3;
            public Vector4 BoxLocalCenterPlaneY;
            public Vector4 BoxLocalHalfExtents;
            public Vector4 DirectionPressure;

            public ZoneData(
                Vector4 worldToLocalRow0,
                Vector4 worldToLocalRow1,
                Vector4 worldToLocalRow2,
                Vector4 worldToLocalRow3,
                Vector4 boxLocalCenterPlaneY,
                Vector4 boxLocalHalfExtents,
                Vector4 directionPressure)
            {
                WorldToLocalRow0 = worldToLocalRow0;
                WorldToLocalRow1 = worldToLocalRow1;
                WorldToLocalRow2 = worldToLocalRow2;
                WorldToLocalRow3 = worldToLocalRow3;
                BoxLocalCenterPlaneY = boxLocalCenterPlaneY;
                BoxLocalHalfExtents = boxLocalHalfExtents;
                DirectionPressure = directionPressure;
            }
        }
    }
}
