using RAV.Scripts.Client;
using RAV.Scripts.Gameplay.Robots;
using UnityEngine;

namespace RAV.Scripts.UI.MainMenu
{
    [DefaultExecutionOrder(-100)]
    [DisallowMultipleComponent]
    public sealed class HangarRobotAutonomousController : MonoBehaviour
    {
        private VehicleRoot _vehicleRoot;
        private Transform _movementTransform;
        private Vector2 _currentInput;
        private float _delayRemaining;
        private float _commandRemaining;
        private float _nextForwardDirection = 1f;
        private Vector3 _anchorPosition;
        private bool _hasAnchor;
        private bool _isPlaying;
        private bool _isSuppressed;

        public Vector2 CurrentInput => _currentInput;
        public bool IsPlaying => _isPlaying && !_isSuppressed && _vehicleRoot != null;

        private void OnDisable()
        {
            Stop();
        }

        public void Play(VehicleRoot vehicleRoot)
        {
            Play(vehicleRoot, null);
        }

        public void Play(VehicleRoot vehicleRoot, Transform anchor)
        {
            Stop();
            if (vehicleRoot == null || vehicleRoot.inputManager == null || !vehicleRoot.IsMenu)
            {
                return;
            }

            _vehicleRoot = vehicleRoot;
            _movementTransform = vehicleRoot.objectMover != null
                ? vehicleRoot.objectMover.MovementTransform
                : vehicleRoot.transform;
            _anchorPosition = anchor != null ? anchor.position : _movementTransform.position;
            _hasAnchor = true;
            _nextForwardDirection = 1f;
            _delayRemaining = ResolveDelay(ClientSettings.GetGameplayRuntime());
            _isPlaying = true;
        }

        public void Stop()
        {
            ClearInput();
            _vehicleRoot = null;
            _movementTransform = null;
            _isPlaying = false;
            _isSuppressed = false;
            _delayRemaining = 0f;
            _commandRemaining = 0f;
            _anchorPosition = Vector3.zero;
            _hasAnchor = false;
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
                ClearInput();
                _commandRemaining = 0f;
                return;
            }

            if (_vehicleRoot != null)
            {
                _delayRemaining = ResolveDelay(ClientSettings.GetGameplayRuntime());
            }
        }

        private void Update()
        {
            if (!IsPlaying)
            {
                return;
            }

            GameplayRuntimeSettings settings = ClientSettings.GetGameplayRuntime();
            if (!settings.hangarRobotAutonomousMovementEnabled)
            {
                ClearInput();
                _commandRemaining = 0f;
                _delayRemaining = ResolveDelay(settings);
                return;
            }

            float deltaTime = Mathf.Max(0f, Time.deltaTime);
            if (_commandRemaining > 0f)
            {
                if (IsMovingOutOfBounds(settings))
                {
                    ClearInput();
                    _commandRemaining = 0f;
                    _delayRemaining = 0f;
                    _nextForwardDirection = -Mathf.Sign(_currentInput.y);
                    return;
                }

                _commandRemaining -= deltaTime;
                if (_commandRemaining <= 0f)
                {
                    ClearInput();
                    _delayRemaining = ResolveDelay(settings);
                }

                return;
            }

            if (_delayRemaining > 0f)
            {
                _delayRemaining -= deltaTime;
                return;
            }

            BeginCommand(settings);
        }

        private void BeginCommand(GameplayRuntimeSettings settings)
        {
            float forwardMagnitude = Mathf.Clamp01(settings.hangarRobotAutonomousMovementForwardInput);
            float turnMagnitude = Mathf.Clamp01(settings.hangarRobotAutonomousMovementTurnInput);
            float direction = ResolveCommandDirection(settings, _nextForwardDirection);
            float turn = IsNearTravelBoundary(settings)
                ? 0f
                : ResolveTurnInput(turnMagnitude);
            _currentInput = new Vector2(turn, forwardMagnitude * direction);
            _nextForwardDirection *= -1f;
            _commandRemaining = Mathf.Max(0.01f, settings.hangarRobotAutonomousMovementDurationSeconds);
            _vehicleRoot.inputManager.SetMenuInput(_currentInput);
        }

        private bool IsMovingOutOfBounds(GameplayRuntimeSettings settings)
        {
            if (!_hasAnchor || _vehicleRoot == null)
            {
                return false;
            }

            Vector3 offset = GetMovementPosition() - _anchorPosition;
            offset.y = 0f;
            float maxDistance = Mathf.Max(0.25f, settings.hangarRobotAutonomousMovementMaxDistance);
            if (offset.sqrMagnitude < maxDistance * maxDistance)
            {
                return false;
            }

            return true;
        }

        private bool IsNearTravelBoundary(GameplayRuntimeSettings settings)
        {
            if (!_hasAnchor || _vehicleRoot == null)
            {
                return false;
            }

            Vector3 offset = GetMovementPosition() - _anchorPosition;
            offset.y = 0f;
            float maxDistance = Mathf.Max(0.25f, settings.hangarRobotAutonomousMovementMaxDistance);
            return offset.sqrMagnitude >= maxDistance * maxDistance * 0.64f;
        }

        private float ResolveCommandDirection(GameplayRuntimeSettings settings, float defaultDirection)
        {
            if (!_hasAnchor || _vehicleRoot == null || !IsNearTravelBoundary(settings))
            {
                return defaultDirection;
            }

            Vector3 toAnchor = _anchorPosition - GetMovementPosition();
            toAnchor.y = 0f;
            return Vector3.Dot(toAnchor, _vehicleRoot.transform.forward) >= 0f ? 1f : -1f;
        }

        private Vector3 GetMovementPosition()
        {
            return _movementTransform != null ? _movementTransform.position : _vehicleRoot.transform.position;
        }

        private static float ResolveTurnInput(float turnMagnitude)
        {
            if (turnMagnitude <= 0.001f)
            {
                return 0f;
            }

            return Random.value < 0.5f ? -turnMagnitude : turnMagnitude;
        }

        private void ClearInput()
        {
            _currentInput = Vector2.zero;
            if (_vehicleRoot != null && _vehicleRoot.inputManager != null)
            {
                _vehicleRoot.inputManager.ClearMenuInput();
            }
        }

        private static float ResolveDelay(GameplayRuntimeSettings settings)
        {
            return Random.Range(
                Mathf.Max(0f, settings.hangarRobotAutonomousMovementDelayMinSeconds),
                Mathf.Max(
                    settings.hangarRobotAutonomousMovementDelayMinSeconds,
                    settings.hangarRobotAutonomousMovementDelayMaxSeconds));
        }
    }
}
