using RAV.Scripts.Client;
using RAV.Scripts.Gameplay.Robots;
using UnityEngine;

namespace RAV.Scripts.UI.MainMenu
{
    [DefaultExecutionOrder(1000)]
    [DisallowMultipleComponent]
    public sealed class HangarRobotPresentation : MonoBehaviour
    {
        [SerializeField] private Transform spawnPoint;

        private VehicleRoot _vehicleRoot;
        private Transform _bodyTransform;
        private Transform _turretTransform;
        private Transform _gunTransform;
        private Quaternion _bodyBaseLocalRotation;
        private Quaternion _turretBaseLocalRotation;
        private Quaternion _gunBaseLocalRotation;
        private Vector3 _spawnPointBaseLocalPosition;
        private bool _hasBodyPose;
        private bool _hasTurretPose;
        private bool _hasGunPose;
        private bool _hasSpawnPointPose;
        private bool _isPlaying;
        private bool _isSuppressed;
        private bool _isIdleMotionActive;
        private bool _isSpawnBounceActive;
        private bool _animateBodyMotion;
        private bool _animateTurretMotion;
        private bool _animateGunMotion;
        private float _idleDelayRemaining;
        private float _idleMotionElapsed;
        private float _spawnBounceElapsed;
        private float _bodyYawOffset;
        private float _turretYawOffset;
        private float _gunPitchOffset;
        private float _bodyYawTarget;
        private float _turretYawTarget;
        private float _gunPitchTarget;
        private Quaternion _bodyMotionStartLocalRotation;
        private Quaternion _turretMotionStartLocalRotation;
        private Quaternion _gunMotionStartLocalRotation;
        private Quaternion _bodyMotionTargetLocalRotation;
        private Quaternion _turretMotionTargetLocalRotation;
        private Quaternion _gunMotionTargetLocalRotation;

        private void Awake()
        {
            if (spawnPoint == null)
            {
                RobotView robotView = GetComponent<RobotView>();
                spawnPoint = robotView != null ? robotView.spawnPosition : null;
            }

            CaptureSpawnPointPose();
        }

        private void OnDisable()
        {
            Stop();
        }

        public void Play(VehicleRoot vehicleRoot)
        {
            Stop();
            if (vehicleRoot == null)
            {
                return;
            }

            CaptureSpawnPointPose();
            _vehicleRoot = vehicleRoot;
            _bodyTransform = vehicleRoot.transform;
            _turretTransform = vehicleRoot.robotHullRotation != null
                ? vehicleRoot.robotHullRotation.transform
                : null;
            _gunTransform = vehicleRoot.weaponAimAtCamera != null
                ? vehicleRoot.weaponAimAtCamera.gun
                : null;

            CaptureRobotPose();
            GameplayRuntimeSettings settings = ClientSettings.GetGameplayRuntime();
            _idleDelayRemaining = ResolveIdleDelay(settings);
            _isSpawnBounceActive = settings.hangarRobotSpawnBounceEnabled;
            _spawnBounceElapsed = 0f;
            _isPlaying = true;
        }

        public void Stop()
        {
            RestoreAnimatedPose();
            _vehicleRoot = null;
            _bodyTransform = null;
            _turretTransform = null;
            _gunTransform = null;
            _isPlaying = false;
            _isIdleMotionActive = false;
            _isSpawnBounceActive = false;
            _isSuppressed = false;
        }

        public void SetSuppressed(bool suppressed)
        {
            if (_isSuppressed == suppressed)
            {
                return;
            }

            _isSuppressed = suppressed;
            if (suppressed)
            {
                RestoreAnimatedPose();
                _isIdleMotionActive = false;
                _isSpawnBounceActive = false;
                return;
            }

            if (_vehicleRoot != null)
            {
                GameplayRuntimeSettings settings = ClientSettings.GetGameplayRuntime();
                _idleDelayRemaining = ResolveIdleDelay(settings);
                _isPlaying = true;
            }
        }

        public static float EvaluateSpawnBounceWave(float normalizedTime)
        {
            return EvaluateSpawnBounceWave(normalizedTime, 2f, 1.5f);
        }

        public static float EvaluateSpawnBounceWave(
            float normalizedTime,
            float oscillations,
            float damping)
        {
            float clampedTime = Mathf.Clamp01(normalizedTime);
            float envelope = Mathf.Pow(1f - clampedTime, Mathf.Max(0.01f, damping));
            return Mathf.Sin(clampedTime * Mathf.PI * 2f * Mathf.Max(0.01f, oscillations)) * envelope;
        }

        public static float EvaluateIdleMotionProgress(float normalizedTime)
        {
            return Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(normalizedTime));
        }

        private void LateUpdate()
        {
            if (!_isPlaying || _isSuppressed || _vehicleRoot == null)
            {
                return;
            }

            GameplayRuntimeSettings settings = ClientSettings.GetGameplayRuntime();
            float deltaTime = Mathf.Max(0f, Time.unscaledDeltaTime);
            UpdateSpawnBounce(settings, deltaTime);
            UpdateIdleMotion(settings, deltaTime);
        }

        private void UpdateSpawnBounce(GameplayRuntimeSettings settings, float deltaTime)
        {
            if (!settings.hangarRobotSpawnBounceEnabled)
            {
                if (_isSpawnBounceActive)
                {
                    RestoreSpawnPointPose();
                }

                _isSpawnBounceActive = false;
                return;
            }

            if (!_isSpawnBounceActive)
            {
                return;
            }

            _spawnBounceElapsed += deltaTime;
            float duration = Mathf.Max(0.01f, settings.hangarRobotSpawnBounceDurationSeconds);
            float normalizedTime = _spawnBounceElapsed / duration;
            if (normalizedTime >= 1f)
            {
                RestoreSpawnPointPose();
                _isSpawnBounceActive = false;
                return;
            }

            if (!_hasSpawnPointPose || spawnPoint == null)
            {
                return;
            }

            float wave = EvaluateSpawnBounceWave(
                normalizedTime,
                settings.hangarRobotSpawnBounceOscillations,
                settings.hangarRobotSpawnBounceDamping);
            spawnPoint.localPosition = _spawnPointBaseLocalPosition
                                       + Vector3.up * settings.hangarRobotSpawnBounceHeight * wave;
        }

        private void UpdateIdleMotion(GameplayRuntimeSettings settings, float deltaTime)
        {
            if (!settings.hangarRobotIdleEnabled)
            {
                if (_isIdleMotionActive)
                {
                    RestoreRobotPose();
                }

                _isIdleMotionActive = false;
                _idleDelayRemaining = -1f;
                return;
            }

            if (!_isIdleMotionActive)
            {
                if (_idleDelayRemaining < 0f)
                {
                    _idleDelayRemaining = ResolveIdleDelay(settings);
                }

                _idleDelayRemaining -= deltaTime;
                if (_idleDelayRemaining > 0f)
                {
                    return;
                }

                BeginIdleMotion(settings);
                if (!_isIdleMotionActive)
                {
                    _idleDelayRemaining = ResolveIdleDelay(settings);
                    return;
                }
            }

            _idleMotionElapsed += deltaTime;
            float duration = Mathf.Max(0.01f, settings.hangarRobotIdleMotionDurationSeconds);
            float normalizedTime = _idleMotionElapsed / duration;
            if (normalizedTime >= 1f)
            {
                CompleteIdleMotion();
                _isIdleMotionActive = false;
                _idleDelayRemaining = ResolveIdleDelay(settings);
                return;
            }

            ApplyRobotPose(EvaluateIdleMotionProgress(normalizedTime));
        }

        private void BeginIdleMotion(GameplayRuntimeSettings settings)
        {
            _isIdleMotionActive = true;
            _idleMotionElapsed = 0f;
            _animateBodyMotion = false;
            _animateTurretMotion = false;
            _animateGunMotion = false;

            int availableMotionCount = GetAvailableMotionCount(settings);
            if (availableMotionCount == 0)
            {
                _isIdleMotionActive = false;
                return;
            }

            int selectedMotion = Random.Range(0, availableMotionCount);
            if (_hasBodyPose && settings.hangarRobotIdleBodyYawDegrees > 0f)
            {
                if (selectedMotion == 0)
                {
                    ConfigureBodyMotion(settings);
                    return;
                }

                selectedMotion--;
            }

            if (HasTurretMotion(settings))
            {
                if (selectedMotion == 0)
                {
                    ConfigureTurretMotion(settings);
                    return;
                }

                selectedMotion--;
            }

            ConfigureGunMotion(settings);
        }

        private int GetAvailableMotionCount(GameplayRuntimeSettings settings)
        {
            int count = 0;
            if (_hasBodyPose && settings.hangarRobotIdleBodyYawDegrees > 0f)
            {
                count++;
            }

            if (HasTurretMotion(settings))
            {
                count++;
            }

            if (CanMoveGun(settings))
            {
                count++;
            }

            return count;
        }

        private bool HasTurretMotion(GameplayRuntimeSettings settings)
        {
            return _hasTurretPose
                   && _turretTransform != null
                   && _turretTransform != _bodyTransform
                   && settings.hangarRobotIdleTurretYawDegrees > 0f;
        }

        private bool CanMoveGun(GameplayRuntimeSettings settings)
        {
            if (!_hasGunPose
                || _gunTransform == null
                || _gunTransform == _turretTransform
                || _vehicleRoot == null
                || _vehicleRoot.weaponAimAtCamera == null)
            {
                return false;
            }

            WeaponAimController weaponAim = _vehicleRoot.weaponAimAtCamera;
            float configuredMax = Mathf.Max(0f, settings.hangarRobotIdleGunPitchDegrees);
            return configuredMax > 0f
                   && (Mathf.Max(0f, weaponAim.maxPitch) > 0f
                       || Mathf.Max(0f, -weaponAim.minPitch) > 0f);
        }

        private void ConfigureBodyMotion(GameplayRuntimeSettings settings)
        {
            _animateBodyMotion = true;
            _bodyMotionStartLocalRotation = _bodyTransform.localRotation;
            _bodyYawTarget = ResolvePersistentOffset(
                _bodyYawOffset,
                settings.hangarRobotIdleBodyYawMinDegrees,
                settings.hangarRobotIdleBodyYawDegrees);
            _bodyMotionTargetLocalRotation = _bodyBaseLocalRotation
                                             * Quaternion.Euler(0f, _bodyYawTarget, 0f);
        }

        private void ConfigureTurretMotion(GameplayRuntimeSettings settings)
        {
            _animateTurretMotion = true;
            _turretMotionStartLocalRotation = _turretTransform.localRotation;
            _turretYawTarget = ResolvePersistentOffset(
                _turretYawOffset,
                settings.hangarRobotIdleTurretYawMinDegrees,
                settings.hangarRobotIdleTurretYawDegrees);
            _turretMotionTargetLocalRotation = _turretBaseLocalRotation
                                                * Quaternion.Euler(0f, _turretYawTarget, 0f);
        }

        private void ConfigureGunMotion(GameplayRuntimeSettings settings)
        {
            _animateGunMotion = true;
            _gunMotionStartLocalRotation = _gunTransform.localRotation;
            _gunPitchTarget = ResolveGunPitchOffset(settings);
            _gunMotionTargetLocalRotation = _gunBaseLocalRotation
                                             * Quaternion.AngleAxis(_gunPitchTarget, ResolveGunPitchAxis());
        }

        private float ResolveGunPitchOffset(GameplayRuntimeSettings settings)
        {
            WeaponAimController weaponAim = _vehicleRoot.weaponAimAtCamera;
            float positiveMax = Mathf.Min(
                Mathf.Max(0f, settings.hangarRobotIdleGunPitchDegrees),
                Mathf.Max(0f, weaponAim.maxPitch));
            float negativeMax = Mathf.Min(
                Mathf.Max(0f, settings.hangarRobotIdleGunPitchDegrees),
                Mathf.Max(0f, -weaponAim.minPitch));
            return ResolvePersistentSignedOffset(
                _gunPitchOffset,
                settings.hangarRobotIdleGunPitchMinDegrees,
                positiveMax,
                negativeMax);
        }

        private void ApplyRobotPose(float progress)
        {
            if (_animateBodyMotion && _bodyTransform != null)
            {
                _bodyTransform.localRotation = Quaternion.Slerp(
                    _bodyMotionStartLocalRotation,
                    _bodyMotionTargetLocalRotation,
                    progress);
            }

            if (_animateTurretMotion && _turretTransform != null)
            {
                _turretTransform.localRotation = Quaternion.Slerp(
                    _turretMotionStartLocalRotation,
                    _turretMotionTargetLocalRotation,
                    progress);
            }

            if (_animateGunMotion && _gunTransform != null)
            {
                _gunTransform.localRotation = Quaternion.Slerp(
                    _gunMotionStartLocalRotation,
                    _gunMotionTargetLocalRotation,
                    progress);
            }
        }

        private void CompleteIdleMotion()
        {
            if (_animateBodyMotion && _bodyTransform != null)
            {
                _bodyTransform.localRotation = _bodyMotionTargetLocalRotation;
                _bodyYawOffset = _bodyYawTarget;
            }

            if (_animateTurretMotion && _turretTransform != null)
            {
                _turretTransform.localRotation = _turretMotionTargetLocalRotation;
                _turretYawOffset = _turretYawTarget;
            }

            if (_animateGunMotion && _gunTransform != null)
            {
                _gunTransform.localRotation = _gunMotionTargetLocalRotation;
                _gunPitchOffset = _gunPitchTarget;
            }

            _animateBodyMotion = false;
            _animateTurretMotion = false;
            _animateGunMotion = false;
        }

        private static float ResolvePersistentOffset(float currentOffset, float minMagnitude, float maxMagnitude)
        {
            float maximum = Mathf.Max(0f, maxMagnitude);
            float minimum = Mathf.Min(Mathf.Max(0f, minMagnitude), maximum);
            if (maximum <= 0f)
            {
                return 0f;
            }

            float currentMagnitude = Mathf.Min(Mathf.Abs(currentOffset), maximum);
            float direction = Mathf.Abs(currentOffset) > 0.01f
                ? Mathf.Sign(currentOffset)
                : (Random.value < 0.5f ? -1f : 1f);
            float targetMinimum = Mathf.Max(minimum, currentMagnitude);
            return direction * Random.Range(targetMinimum, maximum);
        }

        private static float ResolvePersistentSignedOffset(
            float currentOffset,
            float minMagnitude,
            float positiveMaximum,
            float negativeMaximum)
        {
            bool usePositive = Mathf.Abs(currentOffset) <= 0.01f
                ? positiveMaximum > 0f && (negativeMaximum <= 0f || Random.value < 0.5f)
                : currentOffset > 0f;
            float sideMaximum = usePositive ? positiveMaximum : negativeMaximum;
            if (sideMaximum <= 0f)
            {
                usePositive = !usePositive;
                sideMaximum = usePositive ? positiveMaximum : negativeMaximum;
            }

            if (sideMaximum <= 0f)
            {
                return 0f;
            }

            float minimum = Mathf.Min(Mathf.Max(0f, minMagnitude), sideMaximum);
            float currentMagnitude = Mathf.Abs(currentOffset);
            float targetMinimum = Mathf.Max(minimum, Mathf.Min(currentMagnitude, sideMaximum));
            float targetMagnitude = Random.Range(targetMinimum, sideMaximum);
            return usePositive ? targetMagnitude : -targetMagnitude;
        }

        private Vector3 ResolveGunPitchAxis()
        {
            if (_vehicleRoot == null || _vehicleRoot.weaponAimAtCamera == null)
            {
                return Vector3.right;
            }

            switch (_vehicleRoot.weaponAimAtCamera.localPitchAxis)
            {
                case WeaponAimController.Axis.Y:
                    return Vector3.up;
                case WeaponAimController.Axis.Z:
                    return Vector3.forward;
                default:
                    return Vector3.right;
            }
        }

        private void CaptureRobotPose()
        {
            _hasBodyPose = _bodyTransform != null;
            _hasTurretPose = _turretTransform != null;
            _hasGunPose = _gunTransform != null;
            if (_hasBodyPose)
            {
                _bodyBaseLocalRotation = _bodyTransform.localRotation;
            }

            if (_hasTurretPose)
            {
                _turretBaseLocalRotation = _turretTransform.localRotation;
            }

            if (_hasGunPose)
            {
                _gunBaseLocalRotation = _gunTransform.localRotation;
            }

            _bodyYawOffset = 0f;
            _turretYawOffset = 0f;
            _gunPitchOffset = 0f;
            _animateBodyMotion = false;
            _animateTurretMotion = false;
            _animateGunMotion = false;
        }

        private void CaptureSpawnPointPose()
        {
            if (_hasSpawnPointPose || spawnPoint == null)
            {
                return;
            }

            _spawnPointBaseLocalPosition = spawnPoint.localPosition;
            _hasSpawnPointPose = true;
        }

        private void RestoreAnimatedPose()
        {
            RestoreRobotPose();
            RestoreSpawnPointPose();
        }

        private void RestoreRobotPose()
        {
            if (_hasBodyPose && _bodyTransform != null)
            {
                _bodyTransform.localRotation = _bodyBaseLocalRotation;
            }

            if (_hasTurretPose && _turretTransform != null)
            {
                _turretTransform.localRotation = _turretBaseLocalRotation;
            }

            if (_hasGunPose && _gunTransform != null)
            {
                _gunTransform.localRotation = _gunBaseLocalRotation;
            }

            _bodyYawOffset = 0f;
            _turretYawOffset = 0f;
            _gunPitchOffset = 0f;
            _animateBodyMotion = false;
            _animateTurretMotion = false;
            _animateGunMotion = false;
        }

        private void RestoreSpawnPointPose()
        {
            if (!_hasSpawnPointPose || spawnPoint == null)
            {
                return;
            }

            spawnPoint.localPosition = _spawnPointBaseLocalPosition;
        }

        private static float ResolveIdleDelay(GameplayRuntimeSettings settings)
        {
            float minDelay = Mathf.Max(0f, settings.hangarRobotIdleDelayMinSeconds);
            float maxDelay = Mathf.Max(minDelay, settings.hangarRobotIdleDelayMaxSeconds);
            return Random.Range(minDelay, maxDelay);
        }
    }
}
