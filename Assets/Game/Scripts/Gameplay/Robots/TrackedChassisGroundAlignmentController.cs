using System;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace RAV.Scripts.Gameplay.Robots
{
    [DisallowMultipleComponent]
    public sealed class TrackedChassisGroundAlignmentController : MonoBehaviour
    {
        private const double MinimumPlaneDeterminant = 0.000001d;
        private static readonly UTF8Encoding Utf8WithoutBom = new UTF8Encoding(false);

        [Serializable]
        private sealed class SupportPointDiagnostic
        {
            public int index;
            public bool configured;
            public bool hit;
            public Vector3 origin;
            public Vector3 point;
            public Vector3 normal;
            public float distance;
        }

        [Serializable]
        private sealed class DiagnosticRecord
        {
            public string eventName;
            public string objectName;
            public string filePath;
            public int sequence;
            public int frame;
            public float time;
            public float deltaTime;
            public bool poseValid;
            public string failureReason;
            public int hitCount;
            public int requiredHitCount;
            public bool planeFitSucceeded;
            public bool projectedForwardValid;
            public int surfaceLayer;
            public bool applyVerticalCorrection;
            public float averageGroundDistance;
            public float candidateVerticalCorrection;
            public Vector3 groundNormal;
            public Vector3 currentPosition;
            public Vector3 desiredPosition;
            public Vector3 appliedPosition;
            public Quaternion currentRotation;
            public Quaternion desiredRotation;
            public Quaternion appliedRotation;
            public float desiredAngleFromCurrent;
            public float appliedAngle;
            public float desiredAngleDelta;
            public float groundNormalDelta;
            public float averageGroundDistanceDelta;
            public bool hitCountChanged;
            public bool jerkDetected;
            public string jerkReason;
            public SupportPointDiagnostic[] supportPoints;
        }

        [Header("References")]
        public VehicleRoot vehicleRoot;
        public Transform alignmentTarget;
        public VehicleBodySwayController bodySwayController;

        [Header("Ground support")]
        public Transform[] supportPoints = System.Array.Empty<Transform>();

        [Min(3)]
        public int minimumValidPoints = 3;

        [Min(0f)]
        public float raycastLength = 4f;

        public LayerMask surfaceLayer;

        [Min(0f)]
        public float groundOffset;

        [Min(0f)]
        public float maxVerticalCorrection = 0.5f;

        [Tooltip("Requires a shared visual pivot above the full chassis. Keep disabled when alignmentTarget is only the Root visual branch.")]
        public bool applyVerticalCorrection;

        [Header("Smoothing")]
        [Min(0f)]
        public float positionLerpSpeed = 10f;

        [Min(0f)]
        public float rotationLerpSpeed = 10f;

        [Min(0.0001f)]
        public float maximumSimulationStep = 0.05f;

        [Header("Alignment diagnostics")]
        public bool enableFileDiagnostics = false;

        [Min(0f)]
        public float diagnosticSampleInterval;

        [Min(0f)]
        public float diagnosticJerkAngleThreshold = 2f;

        [Min(0f)]
        public float diagnosticJerkNormalThreshold = 2f;

        [Min(0f)]
        public float diagnosticJerkGroundDistanceThreshold = 0.05f;

        private Vector3[] _hitPoints = System.Array.Empty<Vector3>();
        private Vector3[] _localSupportPoints = System.Array.Empty<Vector3>();
        private bool[] _lastSupportConfigured = System.Array.Empty<bool>();
        private bool[] _lastSupportHits = System.Array.Empty<bool>();
        private Vector3[] _lastSupportOrigins = System.Array.Empty<Vector3>();
        private Vector3[] _lastSupportHitPoints = System.Array.Empty<Vector3>();
        private Vector3[] _lastSupportHitNormals = System.Array.Empty<Vector3>();
        private float[] _lastSupportDistances = System.Array.Empty<float>();

        private int _lastHitCount;
        private int _lastRequiredHitCount;
        private bool _lastPlaneFitSucceeded;
        private bool _lastProjectedForwardValid;
        private string _lastFailureReason = "not_sampled";

        public static bool TryFitGroundPlane(
            Vector3[] hitPoints,
            int count,
            out Vector3 groundNormal,
            out Vector3 planeCoefficients)
        {
            groundNormal = Vector3.up;
            planeCoefficients = Vector3.zero;

            if (hitPoints == null || count < 3 || count > hitPoints.Length)
            {
                return false;
            }

            double sumX = 0d;
            double sumZ = 0d;
            double sumY = 0d;
            double sumXX = 0d;
            double sumXZ = 0d;
            double sumZZ = 0d;
            double sumXY = 0d;
            double sumZY = 0d;

            for (var index = 0; index < count; index++)
            {
                var point = hitPoints[index];
                sumX += point.x;
                sumZ += point.z;
                sumY += point.y;
                sumXX += point.x * point.x;
                sumXZ += point.x * point.z;
                sumZZ += point.z * point.z;
                sumXY += point.x * point.y;
                sumZY += point.z * point.y;
            }

            var determinant =
                sumXX * (sumZZ * count - sumZ * sumZ) -
                sumXZ * (sumXZ * count - sumZ * sumX) +
                sumX * (sumXZ * sumZ - sumZZ * sumX);

            if (System.Math.Abs(determinant) < MinimumPlaneDeterminant)
            {
                return false;
            }

            var coefficientX =
                (sumXY * (sumZZ * count - sumZ * sumZ) -
                 sumXZ * (sumZY * count - sumZ * sumY) +
                 sumX * (sumZY * sumZ - sumZZ * sumY)) / determinant;

            var coefficientZ =
                (sumXX * (sumZY * count - sumZ * sumY) -
                 sumXY * (sumXZ * count - sumZ * sumX) +
                 sumX * (sumXZ * sumY - sumZY * sumX)) / determinant;

            var coefficientY =
                (sumXX * (sumZZ * sumY - sumZY * sumZ) -
                 sumXZ * (sumXZ * sumY - sumZY * sumX) +
                 sumXY * (sumXZ * sumZ - sumZZ * sumX)) / determinant;

            planeCoefficients = new Vector3(
                (float)coefficientX,
                (float)coefficientZ,
                (float)coefficientY);
            groundNormal = new Vector3(-planeCoefficients.x, 1f, -planeCoefficients.y).normalized;
            return groundNormal.sqrMagnitude > 0.5f;
        }

        private void Awake()
        {
            EnsureSampleBuffers();
            InitializeDiagnosticFile();
        }

        private void OnDestroy()
        {
            WriteDiagnosticLifecycleRecord("session_destroyed");
            CloseDiagnosticFile();
        }

        private void Update()
        {
            if (vehicleRoot != null && vehicleRoot.health != null && vehicleRoot.health.IsDead)
            {
                return;
            }

            if (alignmentTarget == null || supportPoints == null || supportPoints.Length < 3)
            {
                return;
            }

            EnsureSampleBuffers();

            if (!TryResolveGroundPose(out var desiredPosition, out var desiredRotation))
            {
                bodySwayController?.ClearTerrainContact();
                RecordDiagnosticFrame(
                    false,
                    alignmentTarget.position,
                    alignmentTarget.rotation,
                    alignmentTarget.position,
                    alignmentTarget.rotation,
                    alignmentTarget.position,
                    alignmentTarget.rotation);
                return;
            }

            var currentPosition = alignmentTarget.position;
            var currentRotation = alignmentTarget.rotation;

            if (bodySwayController != null)
            {
                desiredRotation *= bodySwayController.GetGroundRelativeRotationOffset(
                    _lastGroundNormal,
                    desiredRotation,
                    _lastAverageGroundDistance,
                    Time.deltaTime);
            }

            var deltaTime = Mathf.Min(Time.deltaTime, Mathf.Max(0.0001f, maximumSimulationStep));
            var positionT = 1f - Mathf.Exp(-Mathf.Max(0f, positionLerpSpeed) * deltaTime);
            var rotationT = 1f - Mathf.Exp(-Mathf.Max(0f, rotationLerpSpeed) * deltaTime);

            if (applyVerticalCorrection)
            {
                alignmentTarget.position = Vector3.Lerp(alignmentTarget.position, desiredPosition, positionT);
            }
            alignmentTarget.rotation = Quaternion.Slerp(alignmentTarget.rotation, desiredRotation, rotationT);

            RecordDiagnosticFrame(
                true,
                desiredPosition,
                desiredRotation,
                currentPosition,
                currentRotation,
                alignmentTarget.position,
                alignmentTarget.rotation);
        }

        private Vector3 _lastGroundNormal = Vector3.up;
        private float _lastAverageGroundDistance;

        private bool TryResolveGroundPose(out Vector3 desiredPosition, out Quaternion desiredRotation)
        {
            desiredPosition = alignmentTarget.position;
            desiredRotation = alignmentTarget.rotation;

            var hitCount = 0;
            var averageGroundDistance = 0f;
            float scale = VehicleScaleUtility.GetUniformScale(vehicleRoot != null ? vehicleRoot.transform : transform);
            var rayLength = Mathf.Max(0f, raycastLength * scale);
            _lastHitCount = 0;
            _lastRequiredHitCount = Mathf.Clamp(minimumValidPoints, 3, supportPoints.Length);
            _lastPlaneFitSucceeded = false;
            _lastProjectedForwardValid = false;
            _lastFailureReason = "no_support_hits";

            for (var index = 0; index < supportPoints.Length; index++)
            {
                var supportPoint = supportPoints[index];
                _lastSupportConfigured[index] = supportPoint != null;
                _lastSupportHits[index] = false;
                _lastSupportOrigins[index] = supportPoint != null
                    ? supportPoint.position
                    : Vector3.zero;
                _lastSupportHitPoints[index] = Vector3.zero;
                _lastSupportHitNormals[index] = Vector3.zero;
                _lastSupportDistances[index] = 0f;
                if (supportPoint == null)
                {
                    continue;
                }

                var localSupportPoint = alignmentTarget.InverseTransformPoint(supportPoint.position);
                if (!Physics.Raycast(
                        supportPoint.position,
                        Vector3.down,
                        out var hit,
                        rayLength,
                        surfaceLayer,
                        QueryTriggerInteraction.Ignore))
                {
                    continue;
                }

                _lastSupportHits[index] = true;
                _lastSupportHitPoints[index] = hit.point;
                _lastSupportHitNormals[index] = hit.normal;
                _lastSupportDistances[index] = hit.distance;
                _hitPoints[hitCount] = hit.point;
                _localSupportPoints[hitCount] = localSupportPoint;
                averageGroundDistance += hit.distance;
                hitCount++;
            }

            _lastHitCount = hitCount;
            var requiredHitCount = _lastRequiredHitCount;
            if (hitCount < requiredHitCount ||
                !TryFitGroundPlane(_hitPoints, hitCount, out var groundNormal, out var planeCoefficients))
            {
                _lastFailureReason = hitCount < requiredHitCount
                    ? "insufficient_ground_hits"
                    : "ground_plane_fit_failed";
                return false;
            }

            _lastPlaneFitSucceeded = true;

            var parentTransform = alignmentTarget.parent;
            var referenceForward = parentTransform != null ? parentTransform.forward : alignmentTarget.forward;
            var projectedForward = Vector3.ProjectOnPlane(referenceForward, groundNormal);
            if (projectedForward.sqrMagnitude < 0.0001f)
            {
                projectedForward = Vector3.ProjectOnPlane(alignmentTarget.forward, groundNormal);
            }

            if (projectedForward.sqrMagnitude < 0.0001f)
            {
                _lastFailureReason = "projected_forward_invalid";
                return false;
            }

            _lastProjectedForwardValid = true;

            desiredRotation = Quaternion.LookRotation(projectedForward.normalized, groundNormal);

            var currentPosition = alignmentTarget.position;
            var groundHeightSum = 0d;
            for (var index = 0; index < hitCount; index++)
            {
                var rotatedSupport = desiredRotation * _localSupportPoints[index];
                var worldX = currentPosition.x + rotatedSupport.x;
                var worldZ = currentPosition.z + rotatedSupport.z;
                var groundHeight = planeCoefficients.x * worldX +
                                   planeCoefficients.y * worldZ +
                                   planeCoefficients.z;
                groundHeightSum += groundHeight - rotatedSupport.y;
            }

            var targetY = (float)(groundHeightSum / hitCount) + groundOffset * scale;
            var verticalCorrection = Mathf.Clamp(
                targetY - currentPosition.y,
                -maxVerticalCorrection * scale,
                maxVerticalCorrection * scale);
            desiredPosition = new Vector3(
                currentPosition.x,
                currentPosition.y + verticalCorrection,
                currentPosition.z);
            _lastGroundNormal = groundNormal;
            _lastAverageGroundDistance = averageGroundDistance / hitCount;
            _lastFailureReason = string.Empty;
            return true;
        }

        private void EnsureSampleBuffers()
        {
            var sampleCount = supportPoints?.Length ?? 0;
            if (_hitPoints.Length == sampleCount && _localSupportPoints.Length == sampleCount)
            {
                return;
            }

            _hitPoints = new Vector3[sampleCount];
            _localSupportPoints = new Vector3[sampleCount];
            _lastSupportConfigured = new bool[sampleCount];
            _lastSupportHits = new bool[sampleCount];
            _lastSupportOrigins = new Vector3[sampleCount];
            _lastSupportHitPoints = new Vector3[sampleCount];
            _lastSupportHitNormals = new Vector3[sampleCount];
            _lastSupportDistances = new float[sampleCount];
        }

        private void InitializeDiagnosticFile()
        {
            if (!enableFileDiagnostics || _diagnosticWriter != null)
            {
                return;
            }

            try
            {
                var desktopDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                if (string.IsNullOrEmpty(desktopDirectory))
                {
                    desktopDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
                }

                if (string.IsNullOrEmpty(desktopDirectory))
                {
                    return;
                }

                Directory.CreateDirectory(desktopDirectory);
                var safeObjectName = SanitizeFileName(gameObject.name);
                var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss_fff", CultureInfo.InvariantCulture);
                var fileName = string.Format(
                    CultureInfo.InvariantCulture,
                    "RAV_TrackedAlignment_{0}_{1}_{2}.jsonl",
                    safeObjectName,
                    timestamp,
                    Mathf.Abs(GetInstanceID()));
                var filePath = Path.Combine(desktopDirectory, fileName);
                var stream = new FileStream(filePath, FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite);
                _diagnosticWriter = new StreamWriter(stream, Utf8WithoutBom)
                {
                    AutoFlush = true
                };
                _diagnosticFilePath = filePath;
                WriteDiagnosticLifecycleRecord("session_started");
            }
            catch (Exception exception)
            {
                _diagnosticWriter = null;
                Debug.LogError(
                    $"{nameof(TrackedChassisGroundAlignmentController)} could not create its Desktop diagnostic file: {exception.Message}",
                    this);
            }
        }

        private void CloseDiagnosticFile()
        {
            if (_diagnosticWriter == null)
            {
                return;
            }

            _diagnosticWriter.Flush();
            _diagnosticWriter.Dispose();
            _diagnosticWriter = null;
        }

        private void WriteDiagnosticLifecycleRecord(string eventName)
        {
            if (_diagnosticWriter == null)
            {
                return;
            }

            var record = new DiagnosticRecord
            {
                eventName = eventName,
                objectName = gameObject.name,
                filePath = _diagnosticFilePath,
                sequence = _diagnosticSequence++,
                frame = Time.frameCount,
                time = Time.time,
                deltaTime = Time.deltaTime,
                surfaceLayer = surfaceLayer.value,
                applyVerticalCorrection = applyVerticalCorrection,
                failureReason = _diagnosticFilePath
            };
            _diagnosticWriter.WriteLine(JsonUtility.ToJson(record));
        }

        private void RecordDiagnosticFrame(
            bool poseValid,
            Vector3 desiredPosition,
            Quaternion desiredRotation,
            Vector3 currentPosition,
            Quaternion currentRotation,
            Vector3 appliedPosition,
            Quaternion appliedRotation)
        {
            var desiredAngleFromCurrent = Quaternion.Angle(currentRotation, desiredRotation);
            var appliedAngle = Quaternion.Angle(currentRotation, appliedRotation);
            var desiredAngleDelta = _hasPreviousDiagnosticPose
                ? Quaternion.Angle(_previousDesiredRotation, desiredRotation)
                : 0f;
            var groundNormalDelta = _hasPreviousDiagnosticPose
                ? Vector3.Angle(_previousGroundNormal, _lastGroundNormal)
                : 0f;
            var averageGroundDistanceDelta = _hasPreviousDiagnosticPose
                ? Mathf.Abs(_previousAverageGroundDistance - _lastAverageGroundDistance)
                : 0f;
            var hitCountChanged = _hasPreviousDiagnosticPose && _previousHitCount != _lastHitCount;
            var jerkReason = ResolveJerkReason(
                poseValid,
                desiredAngleDelta,
                groundNormalDelta,
                averageGroundDistanceDelta,
                hitCountChanged,
                appliedAngle);
            var jerkDetected = !string.IsNullOrEmpty(jerkReason);

            if (_diagnosticWriter != null &&
                (jerkDetected
                 || diagnosticSampleInterval <= 0f
                 || Time.unscaledTime >= _nextDiagnosticWriteTime))
            {
                var record = new DiagnosticRecord
                {
                    eventName = jerkDetected ? "alignment_jerk" : "alignment_sample",
                    objectName = gameObject.name,
                    filePath = _diagnosticFilePath,
                    sequence = _diagnosticSequence++,
                    frame = Time.frameCount,
                    time = Time.time,
                    deltaTime = Time.deltaTime,
                    poseValid = poseValid,
                    failureReason = _lastFailureReason,
                    hitCount = _lastHitCount,
                    requiredHitCount = _lastRequiredHitCount,
                    planeFitSucceeded = _lastPlaneFitSucceeded,
                    projectedForwardValid = _lastProjectedForwardValid,
                    surfaceLayer = surfaceLayer.value,
                    applyVerticalCorrection = applyVerticalCorrection,
                    averageGroundDistance = _lastAverageGroundDistance,
                    candidateVerticalCorrection = desiredPosition.y - currentPosition.y,
                    groundNormal = _lastGroundNormal,
                    currentPosition = currentPosition,
                    desiredPosition = desiredPosition,
                    appliedPosition = appliedPosition,
                    currentRotation = currentRotation,
                    desiredRotation = desiredRotation,
                    appliedRotation = appliedRotation,
                    desiredAngleFromCurrent = desiredAngleFromCurrent,
                    appliedAngle = appliedAngle,
                    desiredAngleDelta = desiredAngleDelta,
                    groundNormalDelta = groundNormalDelta,
                    averageGroundDistanceDelta = averageGroundDistanceDelta,
                    hitCountChanged = hitCountChanged,
                    jerkDetected = jerkDetected,
                    jerkReason = jerkReason,
                    supportPoints = BuildSupportDiagnostics()
                };
                _diagnosticWriter.WriteLine(JsonUtility.ToJson(record));
                _nextDiagnosticWriteTime = Time.unscaledTime + Mathf.Max(0f, diagnosticSampleInterval);
            }

            _hasPreviousDiagnosticPose = true;
            _previousPoseValid = poseValid;
            _previousHitCount = _lastHitCount;
            _previousDesiredRotation = desiredRotation;
            _previousGroundNormal = _lastGroundNormal;
            _previousAverageGroundDistance = _lastAverageGroundDistance;
        }

        private string ResolveJerkReason(
            bool poseValid,
            float desiredAngleDelta,
            float groundNormalDelta,
            float averageGroundDistanceDelta,
            bool hitCountChanged,
            float appliedAngle)
        {
            if (!_hasPreviousDiagnosticPose)
            {
                return string.Empty;
            }

            if (poseValid != _previousPoseValid)
            {
                return "ground_pose_validity_changed";
            }

            if (hitCountChanged)
            {
                return "support_hit_count_changed";
            }

            if (diagnosticJerkAngleThreshold > 0f && desiredAngleDelta >= diagnosticJerkAngleThreshold)
            {
                return "desired_rotation_jump";
            }

            if (diagnosticJerkAngleThreshold > 0f && appliedAngle >= diagnosticJerkAngleThreshold)
            {
                return "applied_rotation_step";
            }

            if (diagnosticJerkNormalThreshold > 0f && groundNormalDelta >= diagnosticJerkNormalThreshold)
            {
                return "ground_normal_jump";
            }

            if (diagnosticJerkGroundDistanceThreshold > 0f
                && averageGroundDistanceDelta >= diagnosticJerkGroundDistanceThreshold)
            {
                return "ground_distance_jump";
            }

            return string.Empty;
        }

        private SupportPointDiagnostic[] BuildSupportDiagnostics()
        {
            var diagnostics = new SupportPointDiagnostic[supportPoints.Length];
            for (var index = 0; index < diagnostics.Length; index++)
            {
                diagnostics[index] = new SupportPointDiagnostic
                {
                    index = index,
                    configured = _lastSupportConfigured[index],
                    hit = _lastSupportHits[index],
                    origin = _lastSupportOrigins[index],
                    point = _lastSupportHitPoints[index],
                    normal = _lastSupportHitNormals[index],
                    distance = _lastSupportDistances[index]
                };
            }

            return diagnostics;
        }

        private static string SanitizeFileName(string value)
        {
            var sanitized = string.IsNullOrEmpty(value) ? "TrackedChassis" : value;
            var invalidCharacters = Path.GetInvalidFileNameChars();
            for (var index = 0; index < invalidCharacters.Length; index++)
            {
                sanitized = sanitized.Replace(invalidCharacters[index], '_');
            }

            return sanitized;
        }

        private StreamWriter _diagnosticWriter;
        private string _diagnosticFilePath;
        private float _nextDiagnosticWriteTime;
        private bool _hasPreviousDiagnosticPose;
        private bool _previousPoseValid;
        private int _previousHitCount;
        private Quaternion _previousDesiredRotation;
        private Vector3 _previousGroundNormal = Vector3.up;
        private float _previousAverageGroundDistance;
        private int _diagnosticSequence;
    }
}
