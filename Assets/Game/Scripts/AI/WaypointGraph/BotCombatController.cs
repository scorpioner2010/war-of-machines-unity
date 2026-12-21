using RAV.Scripts.Diagnostics;
using RAV.Scripts.Gameplay.Robots;
using RAV.Scripts.Networking.Lobby;
using RAV.Scripts.Server;
using UnityEngine;

namespace RAV.Scripts.AI.WaypointGraph
{
    public sealed class BotCombatController
    {
        private readonly BotCombatState _state = new BotCombatState();
        private readonly BotTargetValidator _targetValidator = new BotTargetValidator();
        private readonly BotAimPointResolver _aimPointResolver = new BotAimPointResolver();
        private readonly BotLineOfFireChecker _lineOfFireChecker = new BotLineOfFireChecker();
        private readonly BotAimController _aimController = new BotAimController();
        private readonly BotTargetMotionTracker _motionTracker = new BotTargetMotionTracker();
        private readonly BotCombatInputWriter _inputWriter = new BotCombatInputWriter();
        private readonly BotCombatNavigationController _navigationController = new BotCombatNavigationController();
        private readonly BotCombatEngagementController _engagementController = new BotCombatEngagementController();
        private readonly BotCombatTacticSelector _tacticSelector = new BotCombatTacticSelector();
        private readonly BotFireDecision _fireDecision;
        private readonly BotIdleAimController _idleAimController;
        private readonly BotTargetScanner _targetScanner;

        private VehicleRoot _vehicleRoot;
        private ServerRoom _room;
        private BotNavigator _navigator;
        private bool _isInitialized;

        public BotCombatController()
        {
            _fireDecision = new BotFireDecision(_aimController);
            _idleAimController = new BotIdleAimController(_aimController, _inputWriter);
            _targetScanner = new BotTargetScanner(_targetValidator, _aimPointResolver, _lineOfFireChecker, _aimController);
        }

        public VehicleRoot TargetRoot => _state.TargetRoot;
#if UNITY_EDITOR
        internal static event System.Action<float, float, float, bool, float, float> TestShot;
        internal static event System.Action<Component, Component, float> TestTargetShot;
#endif

        public void Initialize(VehicleRoot vehicleRoot, ServerRoom room, BotNavigator navigator)
        {
            _vehicleRoot = vehicleRoot;
            _room = room;
            _navigator = navigator;
            _navigationController.Initialize(navigator);
            _state.ClearTarget();
            _motionTracker.Reset();
            _engagementController.Reset();
            _tacticSelector.Reset();
            _isInitialized = true;

            float now = Time.time;
            BotCombatSettings settings = ServerSettings.GetBotCombat();
            _state.InitializeTimings(settings, now);
        }

        public void Stop()
        {
            _inputWriter.ClearCombatInput(_vehicleRoot);
            _navigationController.ReleaseControl();
            _state.ClearTarget();
            _motionTracker.Reset();
            _engagementController.Reset();
            _tacticSelector.Reset();
            _isInitialized = false;
        }

        public void Tick(float now)
        {
            if (!_isInitialized || !IsServerReady())
            {
                return;
            }

            using (ProfileScope.Measure("Server.BotCombat.Tick", DiagnosticsCategories.Ai))
            {
                if (_vehicleRoot.health != null && _vehicleRoot.health.IsDead)
                {
                    Stop();
                    return;
                }

                BotCombatSettings settings = ServerSettings.GetBotCombat();
                if (!settings.enabled)
                {
                    _inputWriter.ClearCombatInput(_vehicleRoot);
                    _navigationController.ReleaseControl();
                    _state.ClearTarget();
                    _motionTracker.Reset();
                    _engagementController.Reset();
                    _tacticSelector.Reset();
                    return;
                }

                if (now < _state.NextThinkTime)
                {
                    return;
                }

                _state.ScheduleNextThink(settings, now);
                RefreshCurrentTargetFromMap(now);

                if (now >= _state.NextScanTime)
                {
                    ScanForTarget(settings, now);
                }

                if (_state.TargetRoot == null)
                {
                    _engagementController.Reset();
                    _navigationController.ReleaseControl();
                    _idleAimController.ApplyNoTargetTravelAim(_vehicleRoot, _navigator, settings);
                    return;
                }

                TickTarget(settings, now);
            }
        }

        private bool IsServerReady()
        {
            return _vehicleRoot != null
                   && _vehicleRoot.IsServerInitialized
                   && _vehicleRoot.inputManager != null
                   && _vehicleRoot.weaponAimAtCamera != null
                   && _vehicleRoot.robotHullRotation != null;
        }

        private void RefreshCurrentTargetFromMap(float now)
        {
            if (_state.TargetRoot == null)
            {
                return;
            }

            if (!_targetValidator.IsEnemyTarget(_vehicleRoot, _state.TargetRoot))
            {
                ClearTarget();
                return;
            }

            if (!_targetScanner.TryRefreshCurrentTarget(_vehicleRoot, _room, _state.TargetRoot, now, out MatchVisibleEnemy visibleEnemy))
            {
                ClearTarget();
                return;
            }

            _state.RefreshTargetMapVisibility(visibleEnemy.Position, visibleEnemy.IsDirectlySpotted);
        }

        private void ScanForTarget(BotCombatSettings settings, float now)
        {
            _state.ScheduleNextScan(settings, now);

            if (!_targetScanner.TryFindBestTarget(_vehicleRoot, _room, _state.TargetRoot, settings, now, out BotTargetCandidate candidate))
            {
                if (_state.TargetRoot == null)
                {
                    return;
                }

                ClearTarget();
                return;
            }

            if (candidate.Root == _state.TargetRoot)
            {
                _state.RefreshTargetMapVisibility(candidate.MapPosition, candidate.IsDirectlySpotted);
                return;
            }

            _tacticSelector.Reset();
            _state.SetTarget(candidate.Root, candidate.MapPosition, candidate.IsDirectlySpotted, settings, now);
            if (candidate.IsDirectlySpotted)
            {
                _motionTracker.Start(candidate.Root, now);
            }
            else
            {
                _motionTracker.Reset();
            }
        }

        private void TickTarget(BotCombatSettings settings, float now)
        {
            if (!_state.TargetIsDirectlySpotted)
            {
                _motionTracker.Reset();
                _engagementController.Reset();
                _tacticSelector.Reset();
                Vector3 approach = BotCombatTacticSelector.KeepApproachDistance(
                    BotCombatUtility.GetMovePosition(_vehicleRoot), _state.TargetMapPosition, _state.TargetMapPosition);
                _navigationController.UpdateForTarget(settings, _state.TargetRoot, approach, false);
                _idleAimController.ApplyNoTargetTravelAim(_vehicleRoot, _navigator, settings);
                return;
            }

            _motionTracker.Tick(_state.TargetRoot, settings, now);
            Vector3 visibleAimPoint = _aimPointResolver.Resolve(_state.TargetRoot, settings, _state.TargetAimOffset);
            bool hasLineOfFire = _lineOfFireChecker.TryGetTrackedAimPoint(
                _vehicleRoot, visibleAimPoint, _state.TargetRoot, settings, _motionTracker, out Vector3 aimPoint);
            if (!hasLineOfFire) aimPoint = visibleAimPoint;

            Vector3 aimForward = _aimController.ResolveAimForward(_vehicleRoot, aimPoint);
            VehicleAimInputResult aimResult = _aimController.SolveAim(_vehicleRoot, aimPoint, aimForward);
            hasLineOfFire &= _aimController.IsReachable(_vehicleRoot, aimPoint, aimResult);
            float aimReadiness01 = BotCombatTacticSelector.GetAimReadiness01(_vehicleRoot);
            BotCombatTacticContext tacticContext = BotCombatTacticSelector.BuildContext(
                _vehicleRoot,
                _state.TargetRoot,
                _room,
                settings,
                _state.TargetMapPosition,
                _state.TargetIsDirectlySpotted,
                hasLineOfFire,
                aimResult.HasState,
                aimReadiness01,
                now);
            BotCombatTacticDecision tacticDecision = _tacticSelector.Tick(tacticContext, visibleAimPoint, _lineOfFireChecker);

            bool weaponCanFire = _vehicleRoot.weaponReloadController != null
                                 && _vehicleRoot.weaponReloadController.ServerCanFire;
            BotCombatEngagementDecision engagementDecision = _engagementController.Tick(
                _vehicleRoot,
                _state.TargetRoot,
                _state.TargetIsDirectlySpotted,
                hasLineOfFire,
                aimResult.HasState,
                tacticDecision.AllowFire,
                weaponCanFire,
                now);

            if (!weaponCanFire && tacticDecision.HoldPosition)
            {
                engagementDecision.HoldPosition = true;
            }

            if (!aimResult.HasState)
            {
                _navigationController.UpdateForTarget(
                    settings,
                    _state.TargetRoot,
                    tacticDecision.NavigationPosition,
                    engagementDecision.HoldPosition);
                _inputWriter.ClearCombatInput(_vehicleRoot);
                return;
            }

            bool shoot = engagementDecision.AllowFire
                         && hasLineOfFire
                         && _fireDecision.CanShootAtTarget(_vehicleRoot, _state, aimResult, aimPoint, settings, now,
                             _motionTracker.IsMoving, engagementDecision.TrackingSeconds, tacticDecision.RequiredAimReadiness01);

            _navigationController.UpdateForTarget(
                settings,
                _state.TargetRoot,
                tacticDecision.NavigationPosition,
                engagementDecision.HoldPosition);

            Vector2 move = engagementDecision.HoldPosition
                ? Vector2.zero
                : _navigator != null ? _navigator.CurrentMovementInput : _vehicleRoot.inputManager.Move;
            if (engagementDecision.HoldPosition && !shoot && _motionTracker.IsMoving && settings.leadMovingTargets)
            {
                Vector3 next = _motionTracker.NextTrackingPoint(aimPoint, settings.thinkInterval);
                var command = _aimController.SolveAim(_vehicleRoot, next, _aimController.ResolveAimForward(_vehicleRoot, next));
                if (_aimController.IsReachable(_vehicleRoot, next, command))
                {
                    aimResult = command;
                }
            }
            else if (engagementDecision.HoldPosition)
            {
                _aimController.StabilizeSettledYaw(_vehicleRoot, aimPoint, ref aimResult);
            }
            _inputWriter.ApplyCombatInput(_vehicleRoot, aimResult, shoot, move);

            if (shoot && _vehicleRoot.weaponReloadController != null)
            {
#if UNITY_EDITOR
                float beforeShot = _vehicleRoot.shooterNet.ServerCurrentDispersionDeg;
#endif
                if (_vehicleRoot.weaponReloadController.ServerTryFireAuthoritative())
                {
#if UNITY_EDITOR
                    TestTargetShot?.Invoke(_vehicleRoot, _state.TargetRoot, beforeShot);
                    TestShot?.Invoke(beforeShot, _vehicleRoot.shooterNet.MinDispersionDeg, _vehicleRoot.shooterNet.MaxDispersionDeg,
                        _motionTracker.IsMoving, engagementDecision.TrackingSeconds,
                        Vector3.Distance(BotCombatUtility.GetAimOrigin(_vehicleRoot), aimPoint));
#endif
                    _engagementController.MarkShot();
                    _inputWriter.ClearCombatInput(_vehicleRoot);
                }
            }
        }

        private void ClearTarget()
        {
            _state.ClearTarget();
            _motionTracker.Reset();
            _engagementController.Reset();
            _tacticSelector.Reset();
            _navigationController.ReleaseControl();
            _inputWriter.ClearCombatInput(_vehicleRoot);
        }

    }
}
