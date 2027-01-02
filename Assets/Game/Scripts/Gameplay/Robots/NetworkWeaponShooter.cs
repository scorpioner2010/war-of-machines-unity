using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using RAV.Scripts.Client;
using RAV.Scripts.Core.Services;
using RAV.Scripts.Diagnostics;
using RAV.Scripts.Audio;
using RAV.Scripts.Gameplay.Battle;
using RAV.Scripts.Gameplay.TerrainTrees;
using RAV.Scripts.Networking.Sessions;
using RAV.Scripts.Server;
using RAV.Scripts.UI.HUD;
using UnityEngine;

namespace RAV.Scripts.Gameplay.Robots
{
    public class NetworkWeaponShooter : NetworkBehaviour, IVehicleRootAware, IVehicleInitializable, IVehicleStatsConsumer
    {
        public static event System.Action<Vector3, Vector3> AuthoritativeProjectileHit;

        public VehicleRoot vehicleRoot;

        public Projectile projectilePrefab;
        [SerializeField] private Projectile authoritativeProjectilePrefab;
        public Transform muzzleTransform;

        [Header("Runtime pooling")]
        [SerializeField] private bool prewarmProjectilePools = true;
        [SerializeField, Min(0)] private int projectilePoolPrewarmCount = 16;
        [SerializeField, Min(1)] private int projectilePoolMaxInactive = 64;

        public GunDispersionSettings dispersion = new GunDispersionSettings();

        public float projectileSpeed = VehicleRuntimeStats.DefaultShellSpeed;
        public float projectileLifeTime = 8f;
        public float maxShotDistance = 2000f;
        [Tooltip("Fallback value only. Runtime shots use ServerSettings projectile ballistics.")]
        [Min(0f)] public float projectileGravity = 6f;
        [Min(0f)] public float projectileCollisionRadius = 0.05f;
        [Tooltip("Fallback value only. Runtime shots use ServerSettings projectile ballistics.")]
        public bool useBallisticCompensation = true;
        [Tooltip("Fallback value only. Runtime shots use ServerSettings projectile ballistics.")]
        public bool preferHighArc;
        [Tooltip("Fallback value only. Runtime shots use ServerSettings projectile ballistics.")]
        public bool debugBallisticTrajectory;

        [Tooltip("Legacy artificial arc flag; ignored by ballistic projectile simulation. Use projectileGravity instead.")]
        public bool projectileUseArc = true;
        [Tooltip("Legacy artificial arc field; ignored by ballistic projectile simulation.")]
        public float projectileArcScale = 0.02f;
        [Tooltip("Legacy artificial arc field; ignored by ballistic projectile simulation.")]
        public float projectileArcMin = 0f;
        [Tooltip("Legacy artificial arc field; ignored by ballistic projectile simulation.")]
        public float projectileArcMax = 50f;
        [Tooltip("Legacy artificial arc field; ignored by ballistic projectile simulation.")]
        public float projectileArcExponent = 1f;
        [Tooltip("Legacy artificial arc field; ignored by ballistic projectile simulation.")]
        public AnimationCurve projectileArcCurve;
        [Tooltip("Legacy artificial arc field; ignored by ballistic projectile simulation.")]
        public bool projectileArcAlongWorldUp = true;

        [Tooltip("Legacy slowdown field; ignored by ballistic projectile simulation.")]
        public bool projectileUseSlowdown = true;
        [Tooltip("Legacy slowdown field; ignored by ballistic projectile simulation.")]
        [Range(0f, 1f)] public float projectileSlowdownAmount = 0.5f;
        [Tooltip("Legacy slowdown field; ignored by ballistic projectile simulation.")]
        public float projectileSlowdownExponent = 1f;
        [Tooltip("Legacy slowdown field; ignored by ballistic projectile simulation.")]
        public AnimationCurve projectileSlowdownCurve;
        [Tooltip("Legacy slowdown field; ignored by ballistic projectile simulation.")]
        [Range(0f, 1f)] public float projectileMinSpeedMultiplier = 0.1f;

        public LayerMask hitMask = ~0;
        public float damageMin = VehicleRuntimeStats.DefaultDamageMin;
        public float damageMax = VehicleRuntimeStats.DefaultDamageMax;
        public float shellPenetrationMm = 200f;
        public float normalizationDeg = 0f;

        private const float MAX_PASSED_TIME = 0.30f;
        private const float MIN_REMOTE_VISUAL_FLIGHT_SECONDS = 0.12f;
        private const float MAX_CLIENT_MUZZLE_OFFSET = 8f;
        private const int NO_NETWORK_OBJECT_ID = -1;

        private int _shotSeq;
        // Positive IDs are owner predictions. Autopilot can alternate with manual
        // fire on the same vehicle without sharing a counter across machines.
        private int _serverShotSeq;
        private float _nextServerDispersionSyncTime;
        private GunCrosshair _crosshair;
        private bool _ownerDispersionInitialized;
        private bool _serverDispersionInitialized;

        private readonly HashSet<int> _processedShots = new HashSet<int>();
        private readonly Dictionary<int, ObservedShotResolution> _observedResolvedShots =
            new Dictionary<int, ObservedShotResolution>();
        private readonly Dictionary<int, Projectile> _predictedProjectiles = new Dictionary<int, Projectile>();
        private readonly Dictionary<int, Projectile> _observedProjectiles = new Dictionary<int, Projectile>();
        private readonly GunDispersionModel _ownerDispersion = new GunDispersionModel();
        private readonly GunDispersionModel _serverDispersion = new GunDispersionModel();
        private readonly SyncVar<float> _serverDispersionDeg = new();
        private bool _testAccuracyDebugMode;
        private bool _authoritativeProjectilePoolPrepared;
        private bool _clientVisualPoolsPrepared;

        public void SetVehicleRoot(VehicleRoot root)
        {
            vehicleRoot = root;
        }

        public void SetTestAccuracyDebugMode(bool enabled)
        {
            _testAccuracyDebugMode = enabled;
        }

        public float ServerCurrentDispersionDeg
        {
            get
            {
                if (!_serverDispersionInitialized)
                {
                    return dispersion != null ? dispersion.MaxDispersion : 0f;
                }

                return _serverDispersion.CurrentDeg;
            }
        }

        public float MinDispersionDeg
        {
            get
            {
                return dispersion != null ? dispersion.MinDispersion : 0f;
            }
        }

        public float MaxDispersionDeg
        {
            get
            {
                return dispersion != null ? dispersion.MaxDispersion : 0f;
            }
        }

        public float ClientCurrentDispersionDeg
        {
            get
            {
                float minDispersion = MinDispersionDeg;
                float maxDispersion = MaxDispersionDeg;
                float syncedDispersion = _serverDispersionDeg.Value;
                if (syncedDispersion <= 0f)
                {
                    return maxDispersion;
                }

                return Mathf.Clamp(syncedDispersion, minDispersion, maxDispersion);
            }
        }

        public void ApplyVehicleStats(VehicleRuntimeStats stats)
        {
            if (stats == null)
            {
                return;
            }

            projectileSpeed = VehicleRuntimeStats.ResolveShellSpeed(stats.ShellSpeed);
            VehicleRuntimeStats.ResolveDamageRange(stats.DamageMin, stats.DamageMax, out damageMin, out damageMax);

            if (stats.Penetration > 0f)
            {
                shellPenetrationMm = stats.Penetration;
            }

            ApplyAccuracyStats(stats.Accuracy);

            if (stats.AimTime > 0f)
            {
                dispersion.aimTime = stats.AimTime;
            }

            if (_serverDispersionInitialized)
            {
                InitServerDispersion();
            }

            if (_ownerDispersionInitialized)
            {
                InitOwnerDispersion();
            }
        }

        private void ApplyAccuracyStats(float databaseAccuracy)
        {
            if (dispersion == null || databaseAccuracy <= 0f)
            {
                return;
            }

            GunDispersionGlobalSettings globalDispersion = GetGlobalDispersion();
            float minDispersionDeg = globalDispersion.GetAccuracyDispersionDeg(databaseAccuracy, dispersion.MinDispersion);
            dispersion.minDispersionDeg = minDispersionDeg;
            if (dispersion.maxDispersionDeg < minDispersionDeg)
            {
                dispersion.maxDispersionDeg = minDispersionDeg;
            }
        }

        public void OnVehicleInitialized(VehicleInitializationContext context)
        {
            if (context.IsServer)
            {
                if (!context.IsMenu)
                {
                    PrepareAuthoritativeProjectilePool();
                }

                InitServerDispersion();
            }

            if (context.IsOwner && !context.IsMenu)
            {
                PrepareClientVisualPools();
                InitOwnerDispersion();
            }
        }

        private void Update()
        {
            using (ProfileScope.Measure(IsServerInitialized ? "Server.Weapon.Update" : "Client.Weapon.Update", IsServerInitialized ? DiagnosticsCategories.Server : DiagnosticsCategories.Client))
            {
                if (IsServerInitialized)
                {
                    if (!_serverDispersionInitialized)
                    {
                        InitServerDispersion();
                    }

                    GunDispersionGlobalSettings globalDispersion = GetGlobalDispersion();
                    float serverDeg;
                    if (_testAccuracyDebugMode)
                    {
                        _serverDispersion.ForceFullyAimed(vehicleRoot, dispersion, includeCameraAimMotion: false);
                        serverDeg = _serverDispersion.CurrentDeg;
                    }
                    else
                    {
                        serverDeg = _serverDispersion.Tick(vehicleRoot, dispersion, globalDispersion, Time.deltaTime, includeCameraAimMotion: false);
                    }
                    SyncServerDispersion(serverDeg, globalDispersion, force: false);
                }

                if (IsOwner && vehicleRoot != null && !vehicleRoot.IsMenu)
                {
                    if (!_ownerDispersionInitialized)
                    {
                        InitOwnerDispersion();
                    }

                    if (_testAccuracyDebugMode)
                    {
                        _ownerDispersion.ForceFullyAimed(vehicleRoot, dispersion, includeCameraAimMotion: false);
                    }
                    else
                    {
                        _ownerDispersion.Tick(vehicleRoot, dispersion, GetGlobalDispersion(), Time.deltaTime, includeCameraAimMotion: false);
                    }
                    ApplyCrosshairDispersion();
                }
            }
        }

        private enum ShotHudStatus : byte
        {
            Miss = 0,
            Penetrated = 1,
            NotPenetrated = 2
        }

        private enum ImpactAudioCode : byte
        {
            None = 0,
            PenetrationTurret = 1,
            PenetrationHull = 2,
            PenetrationRear = 3,
            NoPenetrationTurret = 4,
            NoPenetrationHull = 5,
            NoPenetrationRear = 6
        }

        private struct ResolvedShot
        {
            public bool Hit;
            public Vector3 Point;
            public Vector3 Normal;
            public bool TargetIsRobot;
            public float Damage;
            public VehicleHealth TargetHealth;
            public VehicleRoot TargetRoot;
            public int TargetObjectId;
            public ShotHudStatus HudStatus;
            public ImpactAudioCode ImpactAudio;
            public float BaseArmorMm;
            public float EffectiveArmorMm;
            public bool Penetrated;
        }

        private struct ObservedShotResolution
        {
            public bool Lethal;
            public bool Hit;
            public Vector3 ImpactPoint;
            public Vector3 ImpactNormal;
            public int TargetObjectId;
        }

        private struct DispersedShotRay
        {
            public Vector3 Direction;
            public Vector3 TargetPoint;
        }

        public void PredictAndRequest()
        {
            using (ProfileScope.Measure("Client.Weapon.PredictAndRequest", DiagnosticsCategories.Client))
            {
                if (!vehicleRoot.IsOwner)
                {
                    return;
                }

                if (BattleCountdownGate.IsClientMovementAndFiringBlocked)
                {
                    return;
                }

                Vector3 startPos = muzzleTransform.position;
                Vector3 baseAimPoint = GetShotAimPoint(startPos);
                int shotId = ++_shotSeq;
                if (!_ownerDispersionInitialized)
                {
                    InitOwnerDispersion();
                }

                float predictedDispersionDeg;
                if (_testAccuracyDebugMode)
                {
                    _ownerDispersion.ForceFullyAimed(vehicleRoot, dispersion, includeCameraAimMotion: false);
                    predictedDispersionDeg = dispersion != null ? dispersion.MinDispersion : 0f;
                }
                else
                {
                    predictedDispersionDeg = _serverDispersionDeg.Value > 0f
                        ? _serverDispersionDeg.Value
                        : _ownerDispersion.CurrentDeg;
                }
                DispersedShotRay predictedRay = BuildDispersedShotRay(startPos, baseAimPoint, shotId, predictedDispersionDeg, GetGlobalDispersion());

                Projectile predicted = SpawnLocal(startPos, predictedRay.TargetPoint, 0f, false, false, Vector3.up, true);
                if (predicted != null)
                {
                    predicted.AssignClientShot(shotId);
                    _predictedProjectiles[shotId] = predicted;
                }
                SpawnMuzzleFx(startPos, predictedRay.TargetPoint);
                SoundCaller.PlayCannon(
                    AudioEventSelector.GetShotEvent(vehicleRoot),
                    startPos,
                    vehicleRoot?.RuntimeStats?.Code, local: true);
                vehicleRoot.gunRecoilController?.PlayRecoil();
                AddOwnerShotDispersion();

                if (!IsSpawned)
                {
                    return;
                }

                ProfileScope.RecordEvent("RPC.FireRequest", DiagnosticsCategories.Rpc);
                DiagnosticsManager.RecordOutgoing("RPC.FireRequest", 64);
                FireRequestServerRpc(shotId, startPos, baseAimPoint, base.TimeManager.Tick);
            }
        }

        [Server]
        public void ServerFireAuthoritative()
        {
            using (ProfileScope.Measure("Server.Weapon.BotFire", DiagnosticsCategories.Server))
            {
                if (!IsServerInitialized || muzzleTransform == null)
                {
                    return;
                }

                if (BattleCountdownGate.IsServerMovementAndFiringBlocked(vehicleRoot))
                {
                    return;
                }

                int shotId = --_serverShotSeq;
                Vector3 startPos = muzzleTransform.position;
                Vector3 aimPoint = GetShotAimPoint(startPos);
                uint serverTick = base.TimeManager != null ? base.TimeManager.Tick : 0;
                ProcessServerFire(null, shotId, startPos, aimPoint, serverTick, 0f, false);
            }
        }

        private Vector3 GetShotAimPoint(Vector3 startPos)
        {
            WeaponAimController weaponAim = vehicleRoot != null ? vehicleRoot.weaponAimAtCamera : null;
            if (weaponAim != null)
            {
                Vector3 currentGunAimPoint = weaponAim.gun != null
                    ? weaponAim.GetCurrentAimPointForOrigin(startPos)
                    : weaponAim.CurrentAimPoint;
                if (IsFinite(currentGunAimPoint) && (currentGunAimPoint - startPos).sqrMagnitude > 0.01f)
                {
                    Vector3 aimDirection = currentGunAimPoint - startPos;
                    Vector3 muzzleForward = GetMuzzleForward();
                    if (Vector3.Dot(aimDirection, muzzleForward) >= 0f)
                    {
                        return currentGunAimPoint;
                    }

                    return startPos + muzzleForward * GetMaxShotDistance();
                }

                Vector3 gunForward = weaponAim.GetCurrentAimForwardWorld();
                if (IsFinite(gunForward) && gunForward.sqrMagnitude > 0.000001f)
                {
                    gunForward.Normalize();
                    return startPos + gunForward * GetMaxShotDistance();
                }
            }

            return startPos + GetMuzzleForward() * GetMaxShotDistance();
        }

        private Projectile SpawnLocal(
            Vector3 startPos,
            Vector3 aimPoint,
            float passedTime,
            bool authoritative,
            bool explodeOnArrival,
            Vector3 impactNormal,
            bool visible = true,
            System.Action onAuthoritativeImpact = null,
            bool configureResolvedTarget = true,
            bool enableClientVisualCollision = true)
        {
            if (authoritative)
            {
                PrepareAuthoritativeProjectilePool();
            }
            else
            {
                PrepareClientVisualPools();
            }

            ProjectileVisualSpawnParams spawnParams = CreateProjectileSpawnParams(
                startPos,
                aimPoint,
                passedTime,
                authoritative,
                explodeOnArrival,
                impactNormal,
                visible,
                onAuthoritativeImpact,
                configureResolvedTarget);
            Projectile projectile = ProjectileVisualSpawner.Spawn(spawnParams);
            if (projectile != null && !authoritative && enableClientVisualCollision)
            {
                projectile.ConfigureClientVisualCollision(vehicleRoot != null ? vehicleRoot.transform : null);
            }

            return projectile;
        }

        private ProjectileVisualSpawnParams CreateProjectileSpawnParams(
            Vector3 startPos,
            Vector3 aimPoint,
            float passedTime,
            bool authoritative,
            bool explodeOnArrival,
            Vector3 impactNormal,
            bool visible,
            System.Action onAuthoritativeImpact,
            bool configureResolvedTarget)
        {
            ClientProjectileVisualSettings visualSettings = visible ? GetClientProjectileVisualSettings() : null;
            Projectile spawnPrefab = GetProjectilePrefabForSpawn(authoritative, visualSettings);
            ProjectileVisualSpawnParams spawnParams = new ProjectileVisualSpawnParams
            {
                ProjectilePrefab = spawnPrefab,
                HitMask = hitMask,
                Damage = Mathf.RoundToInt(Mathf.Max(0f, damageMax)),
                StartPosition = startPos,
                AimPoint = aimPoint,
                InitialSpeed = VehicleRuntimeStats.FlightSpeed(projectileSpeed),
                Gravity = GetProjectileGravity(),
                LifeTime = projectileLifeTime,
                CollisionRadius = GetProjectileCollisionRadius(),
                UseBallisticCompensation = ShouldUseBallisticCompensation(),
                PreferHighArc = ShouldPreferHighArc(),
                DebugBallisticTrajectory = ShouldDebugBallisticTrajectory(),
                PassedTime = passedTime,
                Authoritative = authoritative,
                ExplodeOnArrival = explodeOnArrival,
                ImpactNormal = impactNormal,
                Visible = visible,
                OnAuthoritativeImpact = onAuthoritativeImpact,
                ConfigureResolvedTarget = configureResolvedTarget,
                MaxShotDistance = GetMaxShotDistance(),
                VisualSettings = visualSettings
            };

            return spawnParams;
        }

        private Projectile GetProjectilePrefabForSpawn(bool authoritative, ClientProjectileVisualSettings visualSettings)
        {
            if (authoritative)
            {
                return authoritativeProjectilePrefab != null
                    ? authoritativeProjectilePrefab
                    : projectilePrefab;
            }

            if (visualSettings != null && visualSettings.projectilePrefab != null)
            {
                return visualSettings.projectilePrefab;
            }

            return projectilePrefab;
        }

        private ClientProjectileVisualSettings GetClientProjectileVisualSettings()
        {
            if (ClientSettings.In == null)
            {
                return null;
            }

            return ClientSettings.GetProjectileVisuals();
        }

        private void PrepareAuthoritativeProjectilePool()
        {
            if (_authoritativeProjectilePoolPrepared)
            {
                return;
            }

            _authoritativeProjectilePoolPrepared = true;
            Projectile serverPrefab = authoritativeProjectilePrefab != null
                ? authoritativeProjectilePrefab
                : projectilePrefab;
            if (serverPrefab == null)
            {
                return;
            }

            int projectileMaxInactive = Mathf.Max(1, projectilePoolMaxInactive);
            ProjectileRuntimePool.ConfigureProjectilePool(serverPrefab, projectileMaxInactive);
            if (prewarmProjectilePools && projectilePoolPrewarmCount > 0)
            {
                ProjectileRuntimePool.PrewarmProjectile(serverPrefab, projectilePoolPrewarmCount, projectileMaxInactive);
            }
        }

        private void PrepareClientVisualPools()
        {
            if (_clientVisualPoolsPrepared)
            {
                return;
            }

            ClientProjectileVisualSettings visualSettings = GetClientProjectileVisualSettings();
            if (visualSettings == null)
            {
                return;
            }

            _clientVisualPoolsPrepared = true;
            Projectile visualProjectilePrefab = visualSettings.projectilePrefab != null ? visualSettings.projectilePrefab : projectilePrefab;
            if (visualProjectilePrefab != null)
            {
                int visualProjectileMaxInactive = Mathf.Max(1, visualSettings.clientProjectilePoolMaxInactive);
                ProjectileRuntimePool.ConfigureProjectilePool(visualProjectilePrefab, visualProjectileMaxInactive);
                if (prewarmProjectilePools && visualSettings.clientProjectilePoolPrewarmCount > 0)
                {
                    ProjectileRuntimePool.PrewarmProjectile(
                        visualProjectilePrefab,
                        visualSettings.clientProjectilePoolPrewarmCount,
                        visualProjectileMaxInactive);
                }

                PrepareImpactFxPool(visualProjectilePrefab.robotImpactFxPrefab, visualSettings);
                PrepareImpactFxPool(visualProjectilePrefab.groundImpactFxPrefab, visualSettings);
            }

            PrepareMuzzleFxPool(visualSettings.muzzleFlashPrefab, visualSettings);
            PrepareMuzzleFxPool(visualSettings.muzzleSmokePrefab, visualSettings);
        }

        private void PrepareImpactFxPool(PooledImpactFx prefab, ClientProjectileVisualSettings visualSettings)
        {
            if (prefab == null || visualSettings == null)
            {
                return;
            }

            int maxInactive = Mathf.Max(1, visualSettings.clientImpactFxPoolMaxInactive);
            ProjectileRuntimePool.ConfigureImpactFxPool(prefab, maxInactive);
            if (prewarmProjectilePools && visualSettings.clientImpactFxPoolPrewarmCount > 0)
            {
                ProjectileRuntimePool.PrewarmImpactFx(
                    prefab,
                    visualSettings.clientImpactFxPoolPrewarmCount,
                    maxInactive);
            }
        }

        private void PrepareMuzzleFxPool(PooledImpactFx prefab, ClientProjectileVisualSettings visualSettings)
        {
            if (prefab == null || visualSettings == null)
            {
                return;
            }

            int maxInactive = Mathf.Max(1, visualSettings.muzzleFxPoolMaxInactive);
            ProjectileRuntimePool.ConfigureVisualFxPool(prefab, maxInactive);
            if (prewarmProjectilePools && visualSettings.muzzleFxPoolPrewarmCount > 0)
            {
                ProjectileRuntimePool.PrewarmVisualFx(prefab, visualSettings.muzzleFxPoolPrewarmCount, maxInactive);
            }
        }

        [ServerRpc(RequireOwnership = true)]
        private void FireRequestServerRpc(int shotId, Vector3 startPos, Vector3 aimPoint, uint clientTick, NetworkConnection sender = null)
        {
            using (ProfileScope.Measure("RPC.FireRequest", DiagnosticsCategories.Rpc))
            {
                GameplayRuntimeDiagnostics.Record(
                    "shot_request_received",
                    "shot_id", shotId,
                    "object_id", NetworkObject != null ? NetworkObject.ObjectId : -1,
                    "client_id", sender != null ? sender.ClientId : -1,
                    "start_position", startPos,
                    "aim_point", aimPoint);
                if (!IsServerInitialized || !ServerPlayerSessions.TryGetAuthenticated(sender, out _))
                {
                    GameplayRuntimeDiagnostics.Record("shot_request_rejected", "reason", "server_session_invalid", "shot_id", shotId);
                    return;
                }

                if (sender != base.Owner || shotId <= 0)
                {
                    GameplayRuntimeDiagnostics.Record("shot_request_rejected", "reason", "owner_mismatch", "shot_id", shotId);
                    return;
                }

                if (BattleCountdownGate.IsServerMovementAndFiringBlocked(vehicleRoot))
                {
                    GameplayRuntimeDiagnostics.Record("shot_request_rejected", "reason", "battle_countdown", "shot_id", shotId);
                    RejectOwnerShot(sender, shotId);
                    return;
                }

                if (_processedShots.Contains(shotId))
                {
                    return;
                }

                if (!TryValidateOwnerShotRequest(startPos, aimPoint))
                {
                    GameplayRuntimeDiagnostics.Record("shot_request_rejected", "reason", "invalid_geometry", "shot_id", shotId);
                    RejectOwnerShot(sender, shotId);
                    return;
                }

                WeaponReloadController reloadController = vehicleRoot != null
                    ? vehicleRoot.weaponReloadController
                    : null;
                if (reloadController == null || !reloadController.ServerTryApproveOwnerShot(sender))
                {
                    GameplayRuntimeDiagnostics.Record("shot_request_rejected", "reason", "reload_blocked", "shot_id", shotId);
                    RejectOwnerShot(sender, shotId);
                    return;
                }

                _processedShots.Add(shotId);
                GameplayRuntimeDiagnostics.Record("shot_request_approved", "shot_id", shotId, "client_id", sender.ClientId);

                float passed = (float)base.TimeManager.TimePassed(clientTick, allowNegative: false);
                passed = Mathf.Min(MAX_PASSED_TIME, passed);
                ProcessServerFire(sender, shotId, startPos, aimPoint, clientTick, passed, true);
            }
        }

        private bool TryValidateOwnerShotRequest(Vector3 startPos, Vector3 aimPoint)
        {
            if (muzzleTransform == null
                || !IsFinite(startPos)
                || !IsFinite(aimPoint)
                || !IsFinite(muzzleTransform.position))
            {
                return false;
            }

            float maxOffset = VehicleScaleUtility.ScaleWorldLength(
                vehicleRoot != null ? vehicleRoot.transform : transform,
                MAX_CLIENT_MUZZLE_OFFSET);
            float maxOffsetSqr = maxOffset * maxOffset;
            if ((startPos - muzzleTransform.position).sqrMagnitude > maxOffsetSqr)
            {
                return false;
            }

            return (aimPoint - startPos).sqrMagnitude > 0.01f;
        }

        [Server]
        private void RejectOwnerShot(NetworkConnection sender, int shotId)
        {
            if (sender == null)
            {
                return;
            }

            float serverReloadRemain = vehicleRoot != null && vehicleRoot.weaponReloadController != null
                ? vehicleRoot.weaponReloadController.ServerReloadRemain
                : 0f;
            GameplayRuntimeDiagnostics.Record(
                "shot_rejected",
                "shot_id", shotId,
                "client_id", sender.ClientId,
                "reload_remaining", serverReloadRemain);
            ProfileScope.RecordEvent("RPC.RejectOwnerShot", DiagnosticsCategories.Rpc);
            DiagnosticsManager.RecordOutgoing("RPC.RejectOwnerShot", 16, sender.ClientId);
            RejectOwnerShotTargetRpc(sender, shotId, serverReloadRemain);
        }

        private void ProcessServerFire(
            NetworkConnection sender,
            int shotId,
            Vector3 startPos,
            Vector3 aimPoint,
            uint clientTick,
            float passed,
            bool configureOwnerPrediction)
        {
            if (!IsServerInitialized)
            {
                return;
            }

            if (!_serverDispersionInitialized)
            {
                InitServerDispersion();
            }

            GunDispersionGlobalSettings globalDispersion = GetGlobalDispersion();
            float currentDispersionDeg = _serverDispersion.CurrentDeg;
            if (_testAccuracyDebugMode)
            {
                _serverDispersion.ForceFullyAimed(vehicleRoot, dispersion, includeCameraAimMotion: false);
                currentDispersionDeg = dispersion != null ? dispersion.MinDispersion : 0f;
            }

            DispersedShotRay dispersedRay = BuildDispersedShotRay(startPos, aimPoint, shotId, currentDispersionDeg, globalDispersion);
            AddServerShotDispersion(globalDispersion);

            if (sender != null && configureOwnerPrediction)
            {
                ProfileScope.RecordEvent("RPC.ConfigureOwnerProjectileTrajectory", DiagnosticsCategories.Rpc);
                DiagnosticsManager.RecordOutgoing("RPC.ConfigureOwnerProjectileTrajectory", 32, sender.ClientId);
                ConfigureOwnerProjectileTrajectoryTargetRpc(sender, shotId, dispersedRay.TargetPoint);
            }

            Projectile serverProjectile = SpawnLocal(
                startPos,
                dispersedRay.TargetPoint,
                passed,
                true,
                false,
                Vector3.up,
                false,
                null,
                configureResolvedTarget: false
            );

            if (serverProjectile != null)
            {
                serverProjectile.ConfigureLiveCollision(
                    vehicleRoot != null ? vehicleRoot.transform : null,
                    (hit, direction) => HandleAuthoritativeProjectileHit(sender, shotId, hit, direction),
                    () => HandleAuthoritativeProjectileMiss(
                        sender,
                        shotId,
                        serverProjectile != null ? serverProjectile.transform.position : dispersedRay.TargetPoint),
                    GetMaxShotDistance()
                );
            }

            GameplayRuntimeDiagnostics.Record(
                "shot_authoritative_fired",
                "shot_id", shotId,
                "object_id", NetworkObject != null ? NetworkObject.ObjectId : -1,
                "client_id", sender != null ? sender.ClientId : -1,
                "projectile_created", serverProjectile != null,
                "start_position", startPos,
                "target_point", dispersedRay.TargetPoint,
                "dispersion_degrees", currentDispersionDeg);

            ProfileScope.RecordEvent("RPC.FireObservers", DiagnosticsCategories.Rpc);
            DiagnosticsManager.RecordOutgoing("RPC.FireObservers", 64);
            FireObserversRpc(shotId, startPos, dispersedRay.TargetPoint);
        }

        private void InitOwnerDispersion()
        {
            _ownerDispersion.Reset(vehicleRoot, dispersion);
            _crosshair = Singleton<GunCrosshair>.CurrentOrNull;
            _ownerDispersionInitialized = true;
            ApplyCrosshairDispersion();
        }

        private void InitServerDispersion()
        {
            _serverDispersion.Reset(vehicleRoot, dispersion);
            _serverDispersionInitialized = true;
            SyncServerDispersion(_serverDispersion.CurrentDeg, GetGlobalDispersion(), force: true);
        }

        private void AddOwnerShotDispersion()
        {
            if (_testAccuracyDebugMode)
            {
                return;
            }

            if (!_ownerDispersionInitialized)
            {
                InitOwnerDispersion();
            }

            _ownerDispersion.AddShotDispersion(dispersion, GetGlobalDispersion());
            ApplyCrosshairDispersion();
        }

        private void AddServerShotDispersion(GunDispersionGlobalSettings globalDispersion)
        {
            if (_testAccuracyDebugMode)
            {
                return;
            }

            if (!_serverDispersionInitialized)
            {
                InitServerDispersion();
            }

            globalDispersion ??= GetGlobalDispersion();
            _serverDispersion.AddShotDispersion(dispersion, globalDispersion);
            SyncServerDispersion(_serverDispersion.CurrentDeg, globalDispersion, force: true);
        }

        private void SyncServerDispersion(float value, GunDispersionGlobalSettings globalDispersion, bool force)
        {
            if (!IsServerInitialized)
            {
                return;
            }

            globalDispersion ??= GunDispersionGlobalSettings.Default;
            if (!force && Time.time < _nextServerDispersionSyncTime && Mathf.Abs(_serverDispersionDeg.Value - value) < globalDispersion.serverSyncDeadZoneDeg)
            {
                return;
            }

            _serverDispersionDeg.Value = value;
            _nextServerDispersionSyncTime = Time.time + Mathf.Max(0.001f, globalDispersion.serverSyncInterval);
        }

        private void ApplyCrosshairDispersion()
        {
            if (IsLocalSpectatorHudActive())
            {
                return;
            }

            if (_crosshair == null)
            {
                _crosshair = Singleton<GunCrosshair>.CurrentOrNull;
            }

            if (_crosshair == null || dispersion == null)
            {
                return;
            }

            GunDispersionGlobalSettings globalDispersion = GetGlobalDispersion();
            float uiZoom01 = GetCrosshairUiZoom01();
            float aimingCircleDiameter = GetCrosshairAimingCircleDiameter();
            float localDeg = _testAccuracyDebugMode ? dispersion.MinDispersion : _ownerDispersion.CurrentDeg;
            float localDiameter = globalDispersion.GetUiDiameter(
                localDeg,
                dispersion.MinDispersion,
                uiZoom01,
                aimingCircleDiameter);
            float serverDeg = _testAccuracyDebugMode
                ? localDeg
                : _serverDispersionDeg.Value > 0f ? _serverDispersionDeg.Value : _ownerDispersion.CurrentDeg;
            float serverDiameter = globalDispersion.GetUiDiameter(
                serverDeg,
                dispersion.MinDispersion,
                uiZoom01,
                aimingCircleDiameter);
            _crosshair.SetAimingDiameters(localDiameter, serverDiameter, globalDispersion.uiDiameterLerpSpeed);
            _crosshair.SetAimStatus(localDeg, dispersion.MinDispersion, dispersion.MaxDispersion);
        }

        private bool IsLocalSpectatorHudActive()
        {
            return vehicleRoot != null
                   && vehicleRoot.IsOwner
                   && vehicleRoot.cameraController != null
                   && vehicleRoot.cameraController.IsDeathSpectatorActive;
        }

        private float GetCrosshairUiZoom01()
        {
            if (vehicleRoot == null || vehicleRoot.cameraController == null)
            {
                return 1f;
            }

            return vehicleRoot.cameraController.GetAimUiZoom01();
        }

        private float GetCrosshairAimingCircleDiameter()
        {
            if (vehicleRoot == null || vehicleRoot.cameraController == null)
            {
                return float.NaN;
            }

            CameraZoomProfile profile = vehicleRoot.cameraController.CurrentZoomProfile;
            return profile != null ? profile.aimingCircleDiameter : float.NaN;
        }

        private GunDispersionGlobalSettings GetGlobalDispersion()
        {
            if (IsServerInitialized)
            {
                return ServerSettings.GetGunDispersion();
            }

            return RemoteServerSettings.GunDispersion;
        }

        private ProjectileBallisticsGlobalSettings GetProjectileBallistics()
        {
            if (IsServerInitialized)
            {
                return ServerSettings.GetProjectileBallistics();
            }

            return RemoteServerSettings.ProjectileBallistics;
        }

        private DispersedShotRay BuildDispersedShotRay(Vector3 startPos, Vector3 aimPoint, int shotId, float dispersionDeg, GunDispersionGlobalSettings globalDispersion)
        {
            globalDispersion ??= GunDispersionGlobalSettings.Default;
            float maxDistance = GetMaxShotDistance();
            Vector3 baseDirection = aimPoint - startPos;
            float distance = baseDirection.magnitude;
            Vector3 muzzleForward = GetMuzzleForward();
            if (!IsFinite(baseDirection) || float.IsNaN(distance) || float.IsInfinity(distance) || distance <= 0.001f)
            {
                baseDirection = muzzleForward;
                distance = maxDistance;
            }
            else
            {
                baseDirection /= distance;
                if (Vector3.Dot(baseDirection, muzzleForward) < 0f)
                {
                    baseDirection = muzzleForward;
                }
            }

            float targetDistance = Mathf.Clamp(distance, 0.001f, maxDistance);

            if (dispersion == null || !globalDispersion.enabled || dispersionDeg <= 0f)
            {
                return new DispersedShotRay
                {
                    Direction = baseDirection,
                    TargetPoint = startPos + baseDirection * targetDistance
                };
            }

            Vector2 unitCircle = GetDeterministicUnitCircle(shotId);

            Vector3 dispersedDirection = DispersionConeProjection.BuildDispersedDirection(
                baseDirection,
                unitCircle,
                dispersionDeg);

            return new DispersedShotRay
            {
                Direction = dispersedDirection,
                TargetPoint = startPos + dispersedDirection * targetDistance
            };
        }

        private float GetMaxShotDistance()
        {
            return Mathf.Max(1f, maxShotDistance);
        }

        private Vector3 GetMuzzleForward()
        {
            Vector3 forward = muzzleTransform != null ? muzzleTransform.forward : transform.forward;
            if (!IsFinite(forward) || forward.sqrMagnitude <= 0.000001f)
            {
                return Vector3.forward;
            }

            return forward.normalized;
        }

        private Vector3 GetProjectileGravity()
        {
            ProjectileBallisticsGlobalSettings ballistics = GetProjectileBallistics();
            float gravity = ballistics != null
                ? ballistics.projectileGravity
                : projectileGravity;

            if (float.IsNaN(gravity) || float.IsInfinity(gravity))
            {
                gravity = ProjectileBallisticsGlobalSettings.Default.projectileGravity;
            }

            if (gravity <= 0f)
            {
                return Vector3.zero;
            }

            return Vector3.down * gravity;
        }

        private bool ShouldUseBallisticCompensation()
        {
            ProjectileBallisticsGlobalSettings ballistics = GetProjectileBallistics();
            if (ballistics == null)
            {
                return useBallisticCompensation;
            }

            return ballistics.useBallisticCompensation;
        }

        private bool ShouldPreferHighArc()
        {
            ProjectileBallisticsGlobalSettings ballistics = GetProjectileBallistics();
            if (ballistics == null)
            {
                return preferHighArc;
            }

            return ballistics.preferHighArc;
        }

        private bool ShouldDebugBallisticTrajectory()
        {
            ProjectileBallisticsGlobalSettings ballistics = GetProjectileBallistics();
            if (ballistics == null)
            {
                return debugBallisticTrajectory;
            }

            return ballistics.debugBallisticTrajectory;
        }

        private float GetProjectileCollisionRadius()
        {
            if (projectileCollisionRadius > 0f)
            {
                return projectileCollisionRadius;
            }

            return projectilePrefab != null ? Mathf.Max(0f, projectilePrefab.hitRadius) : 0f;
        }

        private Vector2 GetDeterministicUnitCircle(int shotId)
        {
            unchecked
            {
                int objectId = NetworkObject != null ? NetworkObject.ObjectId : 0;
                int seed = shotId * 73856093 ^ objectId * 19349663;
                System.Random random = new System.Random(seed);

                float angle = (float)random.NextDouble() * Mathf.PI * 2f;
                float radius = Mathf.Sqrt((float)random.NextDouble());
                return new Vector2(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius);
            }
        }

        private static bool IsFinite(Vector3 value)
        {
            return !float.IsNaN(value.x)
                   && !float.IsNaN(value.y)
                   && !float.IsNaN(value.z)
                   && !float.IsInfinity(value.x)
                   && !float.IsInfinity(value.y)
                   && !float.IsInfinity(value.z);
        }

        private void HandleAuthoritativeProjectileHit(NetworkConnection shooterConnection, int shotId, RaycastHit hit, Vector3 shotDirection)
        {
            using (ProfileScope.Measure("Server.Projectile.AuthoritativeHit", DiagnosticsCategories.Server))
            {
                if (!IsServerInitialized)
                {
                    return;
                }

                ResolvedShot shot = ResolveProjectileHit(
                    hit,
                    shotDirection,
                    out ServerHitResolver.HitResult hitResult);
                if (TerrainTreeImpactManager.TryApplyProjectileImpact(hit, shotDirection, out var tree))
                    vehicleRoot.ServerBroadcastTerrainTreeImpact(tree);

                LogAuthoritativeHit(shot, hitResult);
                GameplayRuntimeDiagnostics.Record(
                    "shot_authoritative_resolved",
                    "shot_id", shotId,
                    "object_id", NetworkObject != null ? NetworkObject.ObjectId : -1,
                    "client_id", shooterConnection != null ? shooterConnection.ClientId : -1,
                    "target", shot.TargetRoot != null ? shot.TargetRoot.name : string.Empty,
                    "hit", shot.Hit,
                    "penetrated", shot.Penetrated,
                    "damage", shot.Damage,
                    "hud_status", shot.HudStatus,
                    "target_object_id", shot.TargetObjectId);
                AuthoritativeProjectileHit?.Invoke(hit.point, hit.normal);
                if (shooterConnection != null)
                {
                    ProfileScope.RecordEvent("RPC.ResolveOwnerProjectileTarget", DiagnosticsCategories.Rpc);
                    DiagnosticsManager.RecordOutgoing("RPC.ResolveOwnerProjectileTarget", 44, shooterConnection.ClientId);
            ResolveOwnerProjectileTargetRpc(
                        shooterConnection,
                        shotId,
                        shot.Point,
                        shot.Normal,
                        shot.TargetObjectId,
                        shot.Hit,
                        shot.ImpactAudio);
                }

                ProfileScope.RecordEvent("RPC.ResolveObserversProjectileTarget", DiagnosticsCategories.Rpc);
                DiagnosticsManager.RecordOutgoing("RPC.ResolveObserversProjectileTarget", 44);
                ResolveObserversProjectileTargetRpc(
                    shotId,
                    shot.Point,
                    shot.Normal,
                    shot.TargetObjectId,
                    shot.Hit,
                    shot.ImpactAudio,
                    shot.TargetHealth != null && shot.TargetHealth.Current > 0f &&
                    shot.Damage >= shot.TargetHealth.Current);
                ApplyResolvedShotDamage(shooterConnection, shot);
            }
        }

        private void HandleAuthoritativeProjectileMiss(NetworkConnection shooterConnection, int shotId, Vector3 missPoint)
        {
            using (ProfileScope.Measure("Server.Projectile.AuthoritativeMiss", DiagnosticsCategories.Server))
            {
                if (!IsServerInitialized)
                {
                    return;
                }

                Debug.Log(
                    $"[CombatHit] status=Miss target=none collider=none armorZone=None armorMm=0 effectiveArmorMm=0 penetrationMm={shellPenetrationMm:0.##} damage=0");
                GameplayRuntimeDiagnostics.Record(
                    "shot_authoritative_miss",
                    "shot_id", shotId,
                    "object_id", NetworkObject != null ? NetworkObject.ObjectId : -1,
                    "client_id", shooterConnection != null ? shooterConnection.ClientId : -1,
                    "position", missPoint);

                if (shooterConnection != null)
                {
                    ProfileScope.RecordEvent("RPC.ResolveOwnerProjectileTarget", DiagnosticsCategories.Rpc);
                    DiagnosticsManager.RecordOutgoing("RPC.ResolveOwnerProjectileTarget", 44, shooterConnection.ClientId);
                    ResolveOwnerProjectileTargetRpc(
                        shooterConnection,
                        shotId,
                        missPoint,
                        Vector3.up,
                        NO_NETWORK_OBJECT_ID,
                        false,
                        ImpactAudioCode.None);
                    ProfileScope.RecordEvent("RPC.ShowShotResult", DiagnosticsCategories.Rpc);
                    DiagnosticsManager.RecordOutgoing("RPC.ShowShotResult", 8, shooterConnection.ClientId);
                    ShowShotResultTargetRpc(shooterConnection, (byte)ShotHudStatus.Miss);
                }

                ProfileScope.RecordEvent("RPC.ResolveObserversProjectileTarget", DiagnosticsCategories.Rpc);
                DiagnosticsManager.RecordOutgoing("RPC.ResolveObserversProjectileTarget", 44);
                ResolveObserversProjectileTargetRpc(
                    shotId,
                    missPoint,
                    Vector3.up,
                    NO_NETWORK_OBJECT_ID,
                    false,
                    ImpactAudioCode.None, false);
            }
        }

        private ResolvedShot ResolveProjectileHit(
            RaycastHit hit,
            Vector3 shotDirection,
            out ServerHitResolver.HitResult hitResult)
        {
            float damage = RollDamage();
            hitResult = ServerHitResolver.ResolveHit(
                hit,
                shotDirection,
                shellPenetrationMm,
                normalizationDeg,
                damage
            );

            return BuildResolvedShot(hitResult, hit.point, hit.normal);
        }

        private float RollDamage()
        {
            VehicleRuntimeStats.ResolveDamageRange(damageMin, damageMax, out float min, out float max);
            if (Mathf.Approximately(min, max))
            {
                return min;
            }

            return Random.Range(min, max);
        }

        private ResolvedShot BuildResolvedShot(ServerHitResolver.HitResult hr, Vector3 missPoint, Vector3 missNormal)
        {
            VehicleHealth targetHealth = null;
            VehicleRoot targetRoot = null;

            if (hr.hit && hr.collider != null)
            {
                if (hr.armor != null && hr.armor.VehicleRoot != null)
                {
                    targetRoot = hr.armor.VehicleRoot;
                }

                if (targetRoot != null)
                {
                    targetHealth = targetRoot.health;
                }
            }

            bool targetIsRobot = targetHealth != null && targetRoot != null;
            ShotHudStatus status = GetHudStatus(targetIsRobot, hr.penetrated, hr.damage);

            return new ResolvedShot
            {
                Hit = hr.hit,
                Point = hr.hit ? hr.point : missPoint,
                Normal = hr.hit && hr.normal.sqrMagnitude > 1e-6f ? hr.normal : missNormal,
                TargetIsRobot = targetIsRobot,
                Damage = targetIsRobot ? hr.damage : 0f,
                TargetHealth = targetHealth,
                TargetRoot = targetRoot,
                TargetObjectId = targetRoot != null && targetRoot.networkObject != null
                    ? targetRoot.networkObject.ObjectId
                    : NO_NETWORK_OBJECT_ID,
                HudStatus = status,
                ImpactAudio = GetImpactAudioCode(targetRoot, hr, hr.penetrated),
                BaseArmorMm = hr.baseMm,
                EffectiveArmorMm = hr.losMm,
                Penetrated = hr.penetrated
            };
        }

        private void LogAuthoritativeHit(
            ResolvedShot shot,
            ServerHitResolver.HitResult hitResult)
        {
            string target = shot.TargetRoot != null ? shot.TargetRoot.name : "none";
            string collider = hitResult.collider != null ? hitResult.collider.name : "none";
            string armorZone = hitResult.armor != null ? hitResult.armorZone.ToString() : "None";
            Debug.Log(
                $"[CombatHit] status={GetShotStatusLabel(shot.HudStatus)} target={target} collider={collider} armorZone={armorZone} armorMm={shot.BaseArmorMm:0.##} effectiveArmorMm={shot.EffectiveArmorMm:0.##} penetrationMm={shellPenetrationMm:0.##} penetrated={shot.Penetrated} damage={shot.Damage:0.##}");
            GameplayRuntimeDiagnostics.Record(
                "shot_hit_logged",
                "object_id", NetworkObject != null ? NetworkObject.ObjectId : -1,
                "target", target,
                "collider", collider,
                "armor_zone", armorZone,
                "penetrated", shot.Penetrated,
                "damage", shot.Damage,
                "status", GetShotStatusLabel(shot.HudStatus));
        }

        private static string GetShotStatusLabel(ShotHudStatus status)
        {
            return status switch
            {
                ShotHudStatus.Penetrated => "Penetrated",
                ShotHudStatus.NotPenetrated => "NoPenetration",
                _ => "Miss"
            };
        }

        private static ImpactAudioCode GetImpactAudioCode(
            VehicleRoot targetRoot,
            ServerHitResolver.HitResult hit,
            bool penetrated)
        {
            if (targetRoot == null || hit.armor == null)
            {
                return ImpactAudioCode.None;
            }

            string eventName = penetrated
                ? AudioEventSelector.GetArmorImpactEvent(targetRoot, hit.armorZone, hit.normal)
                : AudioEventSelector.GetNoPenetrationEvent(targetRoot, hit.armorZone, hit.normal);

            if (eventName == AudioEventNames.PenetrationTurret)
            {
                return ImpactAudioCode.PenetrationTurret;
            }

            if (eventName == AudioEventNames.PenetrationRear)
            {
                return ImpactAudioCode.PenetrationRear;
            }

            if (eventName == AudioEventNames.NoPenetrationTurret)
            {
                return ImpactAudioCode.NoPenetrationTurret;
            }

            if (eventName == AudioEventNames.NoPenetrationRear)
            {
                return ImpactAudioCode.NoPenetrationRear;
            }

            return penetrated
                ? ImpactAudioCode.PenetrationHull
                : ImpactAudioCode.NoPenetrationHull;
        }

        private ShotHudStatus GetHudStatus(bool targetIsRobot, bool penetrated, float damage)
        {
            if (!targetIsRobot)
            {
                return ShotHudStatus.Miss;
            }

            if (penetrated && damage > 0f)
            {
                return ShotHudStatus.Penetrated;
            }

            return ShotHudStatus.NotPenetrated;
        }

        private void ApplyResolvedShotDamage(NetworkConnection shooterConnection, ResolvedShot shot)
        {
            using (ProfileScope.Measure("Server.Projectile.ApplyResolvedShotDamage", DiagnosticsCategories.Server))
            {
                if (!IsServerInitialized)
                {
                    return;
                }

                if (shot.TargetIsRobot && shot.TargetHealth != null && shot.Damage > 0f)
                {
                    DamageService.ApplyVehicleShotDamage(vehicleRoot, shot.TargetRoot, shot.TargetHealth, shot.Damage);
                }

                if (shooterConnection != null)
                {
                    ProfileScope.RecordEvent("RPC.ShowShotResult", DiagnosticsCategories.Rpc);
                    DiagnosticsManager.RecordOutgoing("RPC.ShowShotResult", 8, shooterConnection.ClientId);
                    ShowShotResultTargetRpc(shooterConnection, (byte)shot.HudStatus);
                }
            }
        }

        [ObserversRpc]
        private void FireObserversRpc(int shotId, Vector3 startPos, Vector3 targetPoint)
        {
            if (IsOwner && shotId > 0)
            {
                return;
            }

            SpawnMuzzleFx(startPos, targetPoint);
            SoundCaller.PlayCannon(
                AudioEventSelector.GetShotEvent(vehicleRoot),
                startPos,
                vehicleRoot?.RuntimeStats?.Code, local: IsOwner);
            vehicleRoot.gunRecoilController?.PlayRecoil();

            bool hasBufferedResolution = _observedResolvedShots.TryGetValue(
                shotId,
                out ObservedShotResolution bufferedResolution);
            if (hasBufferedResolution)
            {
                _observedResolvedShots.Remove(shotId);
            }

            Projectile projectile = SpawnLocal(
                startPos,
                targetPoint,
                0f,
                false,
                false,
                Vector3.up,
                enableClientVisualCollision: false
            );
            if (projectile != null)
            {
                projectile.AssignClientShot(shotId);
                _observedProjectiles[shotId] = projectile;
                if (hasBufferedResolution)
                {
                    ApplyObservedShotResolution(shotId, projectile, bufferedResolution);
                }
            }
            else if (hasBufferedResolution && bufferedResolution.Hit)
            {
                SpawnImpactFx(
                    bufferedResolution.ImpactPoint,
                    bufferedResolution.ImpactNormal,
                    bufferedResolution.TargetObjectId);
            }
            else if (!hasBufferedResolution)
            {
                // A missing visual should still consume the later resolution.
                _observedProjectiles[shotId] = null;
            }
        }

        [TargetRpc]
        private void ConfigureOwnerProjectileTrajectoryTargetRpc(NetworkConnection conn, int shotId, Vector3 serverAimPoint)
        {
            if (!_predictedProjectiles.TryGetValue(shotId, out Projectile projectile))
            {
                return;
            }

            if (projectile == null || !projectile.MatchesClientShot(shotId))
            {
                _predictedProjectiles.Remove(shotId);
                return;
            }

            CorrectPredictedProjectileTrajectory(projectile, serverAimPoint);
            projectile.SetMaxDistance(GetMaxShotDistance());
        }

        private void CorrectPredictedProjectileTrajectory(Projectile projectile, Vector3 serverAimPoint)
        {
            if (projectile == null)
            {
                return;
            }

            ProjectileVisualSpawnParams spawnParams = CreateProjectileSpawnParams(
                projectile.Origin,
                serverAimPoint,
                0f,
                false,
                false,
                Vector3.up,
                true,
                null,
                false);

            Vector3 initialVelocity = ProjectileVisualSpawner.BuildInitialVelocity(
                spawnParams,
                out bool usedBallisticCompensation,
                out bool ballisticSolutionFound);

            projectile.ReconfigureBallistic(initialVelocity, spawnParams.Gravity);
            projectile.ConfigureBallisticDebug(
                serverAimPoint,
                initialVelocity,
                spawnParams.Gravity,
                BallisticProjectileMath.EstimateDirectDrop(
                    spawnParams.StartPosition,
                    spawnParams.AimPoint,
                    spawnParams.InitialSpeed,
                    spawnParams.Gravity),
                usedBallisticCompensation,
                ballisticSolutionFound,
                spawnParams.DebugBallisticTrajectory);
        }

        [TargetRpc]
        private void RejectOwnerShotTargetRpc(NetworkConnection conn, int shotId, float serverReloadRemain)
        {
            if (_predictedProjectiles.TryGetValue(shotId, out Projectile projectile))
            {
                if (projectile != null && projectile.MatchesClientShot(shotId))
                {
                    projectile.CancelPrediction();
                }

                _predictedProjectiles.Remove(shotId);
            }

            if (vehicleRoot != null && vehicleRoot.weaponReloadController != null)
            {
                vehicleRoot.weaponReloadController.ReconcileRejectedOwnerShot(serverReloadRemain);
            }
        }

        [TargetRpc]
        private void ResolveOwnerProjectileTargetRpc(
            NetworkConnection conn,
            int shotId,
            Vector3 impactPoint,
            Vector3 impactNormal,
            int targetObjectId,
            bool hit,
            ImpactAudioCode impactAudio)
        {
            if (!_predictedProjectiles.TryGetValue(shotId, out Projectile projectile))
            {
                if (hit)
                {
                    SpawnImpactFx(impactPoint, impactNormal, targetObjectId);
                    PlayImpactAudio(impactAudio, impactPoint, targetObjectId);
                }
                return;
            }

            if (projectile == null || !projectile.MatchesClientShot(shotId))
            {
                _predictedProjectiles.Remove(shotId);
                if (hit)
                {
                    SpawnImpactFx(impactPoint, impactNormal, targetObjectId);
                    PlayImpactAudio(impactAudio, impactPoint, targetObjectId);
                }
                return;
            }

            if (hit)
            {
                projectile.ResolveImpactNow(
                    impactPoint,
                    impactNormal,
                    targetObjectId,
                    GetImpactAttachmentTransform(targetObjectId, impactPoint, impactNormal),
                    GetImpactTargetRoot(targetObjectId));
                PlayImpactAudio(impactAudio, impactPoint, targetObjectId);
            }
            else
            {
                projectile.ResolveMiss(GetMaxShotDistance());
            }

            _predictedProjectiles.Remove(shotId);
        }

        [ObserversRpc]
        private void ResolveObserversProjectileTargetRpc(
            int shotId,
            Vector3 impactPoint,
            Vector3 impactNormal,
            int targetObjectId,
            bool hit,
            ImpactAudioCode impactAudio,
            bool lethal)
        {
            if (IsOwner && shotId > 0) return;
            // Audio belongs to the confirmed impact. Visuals can arrive later or be pooled.
            if (hit)
            {
                PlayImpactAudio(impactAudio, impactPoint, targetObjectId);
            }

            var resolution = new ObservedShotResolution
            {
                Lethal = lethal,
                Hit = hit,
                ImpactPoint = impactPoint,
                ImpactNormal = impactNormal,
                TargetObjectId = targetObjectId
            };
            if (!_observedProjectiles.TryGetValue(shotId, out Projectile projectile))
            {
                _observedResolvedShots[shotId] = resolution;
                return;
            }

            if (projectile == null || !projectile.MatchesClientShot(shotId))
            {
                _observedProjectiles.Remove(shotId);
                if (hit)
                {
                    SpawnImpactFx(impactPoint, impactNormal, targetObjectId);
                }
                return;
            }

            ApplyObservedShotResolution(shotId, projectile, resolution);
        }

        private void ApplyObservedShotResolution(
            int shotId,
            Projectile projectile,
            ObservedShotResolution resolution)
        {
            if (resolution.Hit)
            {
                if (resolution.Lethal)
                    projectile.ExtendLethalTracer();
                projectile.ResolveImpactAfterMinimumFlight(
                    resolution.ImpactPoint,
                    resolution.ImpactNormal,
                    resolution.TargetObjectId,
                    GetImpactAttachmentTransform(
                        resolution.TargetObjectId,
                        resolution.ImpactPoint,
                        resolution.ImpactNormal),
                    GetImpactTargetRoot(resolution.TargetObjectId),
                    MIN_REMOTE_VISUAL_FLIGHT_SECONDS);
            }
            else
            {
                projectile.ResolveMiss(GetMaxShotDistance());
            }

            _observedProjectiles.Remove(shotId);
        }

        private static void PlayImpactAudio(
            ImpactAudioCode impactAudio,
            Vector3 impactPoint,
            int targetObjectId)
        {
            string eventName = impactAudio switch
            {
                // PlayImpactAudio is invoked only for resolved hits, never a range timeout.
                ImpactAudioCode.None when targetObjectId == NO_NETWORK_OBJECT_ID => AudioEventNames.GroundHit,
                ImpactAudioCode.PenetrationTurret => AudioEventNames.PenetrationTurret,
                ImpactAudioCode.PenetrationHull => AudioEventNames.PenetrationHull,
                ImpactAudioCode.PenetrationRear => AudioEventNames.PenetrationRear,
                ImpactAudioCode.NoPenetrationTurret => AudioEventNames.NoPenetrationTurret,
                ImpactAudioCode.NoPenetrationHull => AudioEventNames.NoPenetrationHull,
                ImpactAudioCode.NoPenetrationRear => AudioEventNames.NoPenetrationRear,
                _ => null
            };

            if (string.IsNullOrEmpty(eventName))
            {
                return;
            }

            VehicleRoot targetRoot = GetImpactTargetRoot(targetObjectId);
            if (targetRoot != null)
            {
                if (targetRoot.IsOwner && (impactAudio == ImpactAudioCode.NoPenetrationHull ||
                                           impactAudio == ImpactAudioCode.NoPenetrationRear ||
                                           impactAudio == ImpactAudioCode.NoPenetrationTurret))
                {
                    eventName = AudioEventSelector.LocalBlockSound(UnityEngine.Random.Range(0, 4));
                }
                else if (targetRoot.IsOwner)
                {
                    CommanderRadio.Speak(RadioCue.Damage);
                }
                Transform parent = targetRoot.transform;
                SoundCaller.PlaySfx(eventName, parent, parent.InverseTransformPoint(impactPoint));
                return;
            }

            AudioPreset impact = SoundCaller.PlaySfx(eventName, impactPoint);
            if (eventName == AudioEventNames.GroundHit)
            {
                impact?.ConfigureGroundImpact();
            }
        }

        private void SpawnImpactFx(Vector3 impactPoint, Vector3 impactNormal, int targetObjectId)
        {
            ClientProjectileVisualSettings visualSettings = GetClientProjectileVisualSettings();
            Projectile visualProjectilePrefab = visualSettings != null && visualSettings.projectilePrefab != null
                ? visualSettings.projectilePrefab
                : projectilePrefab;
            ProjectileVisualSpawner.SpawnImpactFx(
                visualProjectilePrefab,
                impactPoint,
                impactNormal,
                GetImpactAttachmentTransform(targetObjectId, impactPoint, impactNormal),
                GetImpactTargetRoot(targetObjectId));
        }

        private static Transform GetImpactAttachmentTransform(
            int targetObjectId,
            Vector3 impactPoint,
            Vector3 impactNormal)
        {
            VehicleRoot targetRoot = GetImpactTargetRoot(targetObjectId);
            if (targetRoot == null)
            {
                return null;
            }

            return targetRoot.transform;
        }

        private static VehicleRoot GetImpactTargetRoot(int targetObjectId)
        {
            if (targetObjectId == NO_NETWORK_OBJECT_ID
                || !VehicleColliderRegistry.TryGetRoot(targetObjectId, out VehicleRoot targetRoot)
                || targetRoot == null)
            {
                return null;
            }

            return targetRoot;
        }

        private void SpawnMuzzleFx(Vector3 startPos, Vector3 targetPoint)
        {
            ClientProjectileVisualSettings visualSettings = GetClientProjectileVisualSettings();
            if (visualSettings == null || !visualSettings.muzzleFxEnabled)
            {
                return;
            }

            if (ShouldHideMuzzleFxForSniperMode(visualSettings))
            {
                return;
            }

            if (visualSettings.muzzleFlashPrefab == null && visualSettings.muzzleSmokePrefab == null)
            {
                return;
            }

            PrepareClientVisualPools();
            // Observers can receive a shot after the visual gun has already moved.
            // Only the flash and smoke use the current muzzle, never the projectile.
            Vector3 direction = muzzleTransform != null ? GetMuzzleForward() : targetPoint - startPos;
            if (!IsFinite(direction) || direction.sqrMagnitude <= 0.000001f)
            {
                direction = transform.forward;
            }

            if (!IsFinite(direction) || direction.sqrMagnitude <= 0.000001f)
            {
                direction = Vector3.forward;
            }

            direction.Normalize();
            Quaternion rotation = CreateDirectionRotation(direction);
            Vector3 origin = muzzleTransform != null ? muzzleTransform.position : startPos;
            Vector3 position = origin + direction * visualSettings.muzzleForwardOffset;
            SpawnMuzzleFxPrefab(visualSettings.muzzleFlashPrefab, position, rotation, visualSettings.muzzleFlashScale);
            SpawnMuzzleFxPrefab(visualSettings.muzzleSmokePrefab, position, rotation, visualSettings.muzzleSmokeScale);
        }

        private bool ShouldHideMuzzleFxForSniperMode(ClientProjectileVisualSettings visualSettings)
        {
            if (visualSettings == null || !visualSettings.hideMuzzleFxInSniperMode)
            {
                return false;
            }

            return vehicleRoot != null
                   && vehicleRoot.IsOwner
                   && vehicleRoot.cameraController != null
                   && vehicleRoot.cameraController.IsSniperModeActive;
        }

        internal void ClearMuzzleFxForScope()
        {
            var settings = GetClientProjectileVisualSettings();
            if (ShouldHideMuzzleFxForSniperMode(settings))
            {
                ReleaseMuzzleFx(settings);
            }
        }

        public override void OnStopClient()
        {
            ReleaseMuzzleFx(GetClientProjectileVisualSettings());
            base.OnStopClient();
        }

        private void ReleaseMuzzleFx(ClientProjectileVisualSettings settings)
        {
            if (settings == null || muzzleTransform == null)
            {
                return;
            }
            ProjectileRuntimePool.ReleaseMuzzleFx(settings.muzzleFlashPrefab, muzzleTransform);
            ProjectileRuntimePool.ReleaseMuzzleFx(settings.muzzleSmokePrefab, muzzleTransform);
        }

        private void SpawnMuzzleFxPrefab(PooledImpactFx prefab, Vector3 position, Quaternion rotation, float scale)
        {
            if (prefab == null)
            {
                return;
            }

            ProjectileRuntimePool.SpawnMuzzleFx(prefab, position, rotation, scale, muzzleTransform);
        }

        private static Quaternion CreateDirectionRotation(Vector3 direction)
        {
            Vector3 stableUp = Vector3.Cross(direction, Vector3.up);
            if (stableUp.sqrMagnitude <= 0.000001f)
            {
                stableUp = Vector3.Cross(direction, Vector3.right);
            }

            return Quaternion.LookRotation(direction, stableUp.normalized);
        }

        [TargetRpc]
        private void ShowShotResultTargetRpc(NetworkConnection conn, byte status)
        {
            if (status == (byte)ShotHudStatus.Penetrated) CommanderRadio.Penetrated();
            else if (status == (byte)ShotHudStatus.NotPenetrated) CommanderRadio.Speak(RadioCue.Block);

            GunCrosshair activeCrosshair = Singleton<GunCrosshair>.CurrentOrNull;
            if (activeCrosshair == null)
            {
                return;
            }

            bool autonomousControl = vehicleRoot != null
                && vehicleRoot.inputManager != null
                && vehicleRoot.inputManager.IsAutonomous;
            activeCrosshair.SetPenetrationStatus(GetShotHudStatusText(status, autonomousControl));
        }

        private static string GetShotHudStatusText(byte status, bool autonomousControl)
        {
            if (autonomousControl
                && (status == (byte)ShotHudStatus.Penetrated
                    || status == (byte)ShotHudStatus.NotPenetrated))
            {
                return GunCrosshair.PenetrationStatusGlyph;
            }

            if (status == (byte)ShotHudStatus.Penetrated)
            {
                return "Penetrated";
            }

            if (status == (byte)ShotHudStatus.NotPenetrated)
            {
                return "No penetration";
            }

            return "Miss";
        }
    }
}
