using FishNet;
using FishNet.Object;
using RAV.Scripts.Diagnostics;
using RAV.Scripts.Gameplay.TerrainTrees;
using RAV.Scripts.Gameplay.Robots.t1;
using RAV.Scripts.Gameplay.Robots.t2;
using RAV.Scripts.UI.HUD;
using RAV.Scripts.World.Spawns;
using System.Collections.Generic;
using UnityEngine;

namespace RAV.Scripts.Gameplay.Robots
{
    public class VehicleRoot : NetworkBehaviour
    {
        private static readonly List<VehicleRoot> ActiveVehicles = new List<VehicleRoot>(64);

        public static event System.Action<VehicleRoot> LocalPlayerVehicleChanged;
        public static VehicleRoot LocalPlayerVehicle { get; private set; }

        public NetworkObject networkObject;
        public VehicleNetworkInitializer characterInit;
        public VehicleInputController inputManager;
        public VehicleAutoAimController autoAimController;
        public VehicleHealth health;
        public VehicleMovementController objectMover;
        public VehicleHudInitializer uiSenerd;
        public CameraController cameraController;
        public VehicleTurretRotationController robotHullRotation;
        public WeaponAimController weaponAimAtCamera;
        public WeaponReticlePresenter gunReticleUIFollower;
        public NetworkWeaponShooter shooterNet;
        public WeaponReloadController weaponReloadController;
        public VehicleGunRecoilController gunRecoilController;
        public VehicleArmorController armorController;
        public TrackedVehicleAnimator trackedVehicleAnimator;
        public CaterpillarSuspensionController suspensionController;
        public WalkerAnimationController walkerAnimationController;
        public VehicleGroundAlignmentController groundAlignmentController;
        public VehicleBodySwayController bodySwayController;
        public VehicleBodyVerticalSpringController bodyVerticalSpringController;
        public VehicleHUD vehicleHUD;
        public VehicleClientVisibility clientVisibility;
        public VehicleBotBrain botBrain;
        public VehicleHoverOutline hoverOutline;
        public Component[] menuStripComponents = System.Array.Empty<Component>();

        [Header("Configured component lists")]
        [SerializeField] private MonoBehaviour[] rootAwareBehaviours = System.Array.Empty<MonoBehaviour>();
        [SerializeField] private MonoBehaviour[] initializableBehaviours = System.Array.Empty<MonoBehaviour>();
        [SerializeField] private MonoBehaviour[] statsConsumerBehaviours = System.Array.Empty<MonoBehaviour>();

        private readonly List<IVehicleInitializable> _initializables = new List<IVehicleInitializable>(16);
        private readonly List<IVehicleStatsConsumer> _statsConsumers = new List<IVehicleStatsConsumer>(16);
        private bool _componentsCached;
        private bool _registeredActiveVehicle;
        private VehicleRuntimeStats _runtimeStats;

        public bool IsMenu { get; set; }
        public VehicleRuntimeStats RuntimeStats => _runtimeStats;
        public bool HasRuntimeStats => _runtimeStats != null && _runtimeStats.IsValid;
        public static int ActiveVehicleCount => ActiveVehicles.Count;

        public static VehicleRoot GetActiveVehicle(int index)
        {
            if (index < 0 || index >= ActiveVehicles.Count)
            {
                return null;
            }

            return ActiveVehicles[index];
        }

        private void Awake()
        {
            CacheComponents();
        }

        private void OnEnable()
        {
            RegisterActiveVehicle();
        }

        private void OnDisable()
        {
            UnregisterActiveVehicle();
        }

        public override void OnStartServer()
        {
            GameplayRuntimeDiagnostics.Record(
                "vehicle_network_server_started",
                "vehicle", name,
                "object_id", networkObject != null ? networkObject.ObjectId : -1,
                "position", transform.position);
            CacheComponents();
            InitializeComponents(VehicleInitializationPhase.Server);
            MatchSpawnOrientationResolver.ApplyMapCenterRotation(gameObject.scene, transform);
            VehicleColliderRegistry.RegisterNetworkRoot(this);

            if (!InstanceFinder.IsClientStarted)
            {
                ApplyServerOnlyPresentation();
            }
        }

        public override void OnStartClient()
        {
            GameplayRuntimeDiagnostics.Record(
                "vehicle_network_client_started",
                "vehicle", name,
                "object_id", networkObject != null ? networkObject.ObjectId : -1,
                "owner", IsOwner,
                "position", transform.position);
            // FishNet spawns the root with the server's rotation. Chassis motion is relative to that root.
            VehicleColliderRegistry.RegisterNetworkRoot(this);
            if (clientVisibility != null)
            {
                clientVisibility.OnVehicleClientStarted();
            }
        }

        public void Init(bool isMenu = false)
        {
            IsMenu = isMenu;
            GameplayRuntimeDiagnostics.Record(
                "vehicle_initialized",
                "vehicle", name,
                "object_id", networkObject != null ? networkObject.ObjectId : -1,
                "owner", IsOwner,
                "menu", isMenu,
                "position", transform.position);
            CacheComponents();
            if (vehicleHUD != null)
            {
                vehicleHUD.RefreshVisibility();
            }

            if (!IsOwner && !IsMenu)
            {
                return;
            }

            InitializeComponents(VehicleInitializationPhase.Owner);

            if (!IsMenu)
            {
                SetLocalPlayerVehicle(this);
                CameraCrosshair.SetActiveScreen(true);

                Cursor.visible = false;
                Cursor.lockState = CursorLockMode.Locked;
            }
        }

        private void OnDestroy()
        {
            UnregisterActiveVehicle();

            if (LocalPlayerVehicle == this)
            {
                SetLocalPlayerVehicle(null);
            }
        }

        private void RegisterActiveVehicle()
        {
            if (_registeredActiveVehicle)
            {
                return;
            }

            _registeredActiveVehicle = true;
            ActiveVehicles.Add(this);
        }

        private void UnregisterActiveVehicle()
        {
            if (!_registeredActiveVehicle)
            {
                return;
            }

            _registeredActiveVehicle = false;
            int index = ActiveVehicles.IndexOf(this);
            if (index >= 0)
            {
                ActiveVehicles.RemoveAt(index);
            }
        }

        private static void SetLocalPlayerVehicle(VehicleRoot vehicleRoot)
        {
            if (LocalPlayerVehicle == vehicleRoot)
            {
                return;
            }

            LocalPlayerVehicle = vehicleRoot;
            GameplayRuntimeDiagnostics.Record(
                vehicleRoot != null ? "local_vehicle_bound" : "local_vehicle_cleared",
                "vehicle", vehicleRoot != null ? vehicleRoot.name : string.Empty,
                "object_id", vehicleRoot != null && vehicleRoot.networkObject != null ? vehicleRoot.networkObject.ObjectId : -1,
                "position", vehicleRoot != null ? vehicleRoot.transform.position : Vector3.zero);
            LocalPlayerVehicleChanged?.Invoke(vehicleRoot);
        }

        private void CacheComponents()
        {
            if (_componentsCached)
            {
                return;
            }

            _initializables.Clear();
            _statsConsumers.Clear();

            ApplyRootAware(characterInit);
            ApplyRootAware(inputManager);
            ApplyRootAware(autoAimController);
            ApplyRootAware(objectMover);
            ApplyRootAware(uiSenerd);
            ApplyRootAware(cameraController);
            ApplyRootAware(robotHullRotation);
            ApplyRootAware(weaponAimAtCamera);
            ApplyRootAware(gunReticleUIFollower);
            ApplyRootAware(shooterNet);
            ApplyRootAware(weaponReloadController);
            ApplyRootAware(gunRecoilController);
            ApplyRootAware(armorController);
            ApplyRootAware(trackedVehicleAnimator);
            ApplyRootAware(suspensionController);
            ApplyRootAware(walkerAnimationController);
            ApplyRootAware(groundAlignmentController);
            ApplyRootAware(bodySwayController);
            ApplyRootAware(bodyVerticalSpringController);
            ApplyRootAware(vehicleHUD);
            ApplyRootAware(clientVisibility);
            ApplyRootAware(botBrain);
            ApplyRootAware(hoverOutline);
            ApplyRootAware(rootAwareBehaviours);

            AddInitializable(characterInit);
            AddInitializable(objectMover);
            AddInitializable(uiSenerd);
            AddInitializable(cameraController);
            AddInitializable(robotHullRotation);
            AddInitializable(weaponAimAtCamera);
            AddInitializable(gunReticleUIFollower);
            AddInitializable(shooterNet);
            AddInitializable(weaponReloadController);
            AddInitializable(autoAimController);
            AddInitializable(hoverOutline);
            AddInitializable(initializableBehaviours);

            AddStatsConsumer(health);
            AddStatsConsumer(vehicleHUD);
            AddStatsConsumer(objectMover);
            AddStatsConsumer(robotHullRotation);
            AddStatsConsumer(shooterNet);
            AddStatsConsumer(weaponReloadController);
            AddStatsConsumer(statsConsumerBehaviours);
            AddStatsConsumer(armorController);

            _componentsCached = true;
        }

        private void ApplyRootAware(MonoBehaviour behaviour)
        {
            if (behaviour is IVehicleRootAware rootAware)
            {
                rootAware.SetVehicleRoot(this);
            }
        }

        private void ApplyRootAware(MonoBehaviour[] behaviours)
        {
            if (behaviours == null)
            {
                return;
            }

            for (int i = 0; i < behaviours.Length; i++)
            {
                ApplyRootAware(behaviours[i]);
            }
        }

        private void AddInitializable(MonoBehaviour behaviour)
        {
            if (behaviour is IVehicleInitializable initializable && !_initializables.Contains(initializable))
            {
                _initializables.Add(initializable);
            }
        }

        private void AddInitializable(MonoBehaviour[] behaviours)
        {
            if (behaviours == null)
            {
                return;
            }

            for (int i = 0; i < behaviours.Length; i++)
            {
                AddInitializable(behaviours[i]);
            }
        }

        private void AddStatsConsumer(MonoBehaviour behaviour)
        {
            if (behaviour is IVehicleStatsConsumer statsConsumer && !_statsConsumers.Contains(statsConsumer))
            {
                _statsConsumers.Add(statsConsumer);
            }
        }

        private void AddStatsConsumer(MonoBehaviour[] behaviours)
        {
            if (behaviours == null)
            {
                return;
            }

            for (int i = 0; i < behaviours.Length; i++)
            {
                AddStatsConsumer(behaviours[i]);
            }
        }

        private void InitializeComponents(VehicleInitializationPhase phase)
        {
            VehicleInitializationContext context = new VehicleInitializationContext(this, phase, IsMenu);
            for (int i = 0; i < _initializables.Count; i++)
            {
                IVehicleInitializable initializable = _initializables[i];
                if (initializable != null)
                {
                    initializable.OnVehicleInitialized(context);
                }
            }
        }

        public void ServerApplyRuntimeStats(VehicleRuntimeStats stats, bool syncObservers)
        {
            ApplyRuntimeStats(stats);

            if (syncObservers && IsServerInitialized && IsSpawned && HasRuntimeStats)
            {
                RuntimeStatsObserversRpc(
                    _runtimeStats.VehicleId,
                    _runtimeStats.Code,
                    _runtimeStats.Name,
                    _runtimeStats.Level,
                    _runtimeStats.Faction,
                    _runtimeStats.MaxHealth,
                    _runtimeStats.Penetration,
                    _runtimeStats.ShellSpeed,
                    _runtimeStats.ShellsCount,
                    _runtimeStats.DamageMin,
                    _runtimeStats.DamageMax,
                    _runtimeStats.ReloadTime,
                    _runtimeStats.Accuracy,
                    _runtimeStats.AimTime,
                    _runtimeStats.ViewRange,
                    _runtimeStats.Speed,
                    _runtimeStats.Acceleration,
                    _runtimeStats.EnginePower,
                    _runtimeStats.TraverseAcceleration,
                    _runtimeStats.TraverseSpeed,
                    _runtimeStats.TurretTraverseSpeed,
                    _runtimeStats.HullArmor.Front,
                    _runtimeStats.HullArmor.Side,
                    _runtimeStats.HullArmor.Rear,
                    _runtimeStats.TurretArmor.Front,
                    _runtimeStats.TurretArmor.Side,
                    _runtimeStats.TurretArmor.Rear
                );
            }
        }

        public void ServerBroadcastTerrainTreeImpact(TerrainTreeImpact impact)
        {
            if (!IsServerInitialized || !IsSpawned)
            {
                return;
            }

            TerrainTreeImpactObserversRpc(
                impact.TerrainDataName,
                impact.TreeIndex,
                impact.FallDirection,
                TimeManager.Tick);
        }

        public void DestroyConfiguredMenuStripComponents()
        {
            if (menuStripComponents == null)
            {
                return;
            }

            for (int i = 0; i < menuStripComponents.Length; i++)
            {
                Component component = menuStripComponents[i];
                if (component != null)
                {
                    Destroy(component);
                }
            }
        }

        private void ApplyServerOnlyPresentation()
        {
            if (armorController != null)
            {
                armorController.SetServerEditorVisualization(true);
            }

            if (clientVisibility != null)
            {
                clientVisibility.HideVisualObjectsForServer();
            }
        }

        public void ApplyRuntimeStats(VehicleRuntimeStats stats)
        {
            if (stats == null || !stats.IsValid)
            {
                return;
            }

            _runtimeStats = stats.Clone();
            CacheComponents();
            ApplyRuntimeStatsToComponents();
        }

        private void ApplyRuntimeStatsToComponents()
        {
            for (int i = 0; i < _statsConsumers.Count; i++)
            {
                IVehicleStatsConsumer consumer = _statsConsumers[i];
                if (consumer != null)
                {
                    consumer.ApplyVehicleStats(_runtimeStats);
                }
            }
        }

        [ObserversRpc(BufferLast = true)]
        private void RuntimeStatsObserversRpc(
            int vehicleId,
            string code,
            string vehicleName,
            int level,
            RobotFaction faction,
            float maxHealth,
            float penetration,
            float shellSpeed,
            int shellsCount,
            float damageMin,
            float damageMax,
            float reloadTime,
            float accuracy,
            float aimTime,
            float viewRange,
            float speed,
            float acceleration,
            float enginePower,
            float traverseAcceleration,
            float traverseSpeed,
            float turretTraverseSpeed,
            int hullFront,
            int hullSide,
            int hullRear,
            int turretFront,
            int turretSide,
            int turretRear)
        {
            VehicleRuntimeStats stats = new VehicleRuntimeStats
            {
                VehicleId = vehicleId,
                Code = code,
                Name = vehicleName,
                Level = level,
                Faction = faction,
                MaxHealth = maxHealth,
                Penetration = penetration,
                ShellSpeed = shellSpeed,
                ShellsCount = shellsCount,
                DamageMin = damageMin,
                DamageMax = damageMax,
                ReloadTime = reloadTime,
                Accuracy = accuracy,
                AimTime = aimTime,
                ViewRange = viewRange,
                Speed = speed,
                Acceleration = acceleration,
                EnginePower = enginePower,
                TraverseAcceleration = traverseAcceleration,
                TraverseSpeed = traverseSpeed,
                TurretTraverseSpeed = turretTraverseSpeed,
                HullArmor = new VehicleArmorValues
                {
                    Front = hullFront,
                    Side = hullSide,
                    Rear = hullRear
                },
                TurretArmor = new VehicleArmorValues
                {
                    Front = turretFront,
                    Side = turretSide,
                    Rear = turretRear
                }
            };

            ApplyRuntimeStats(stats);
        }

        [ObserversRpc(BufferLast = false)]
        private void TerrainTreeImpactObserversRpc(
            string terrainDataName,
            int treeIndex,
            Vector3 fallDirection,
            uint impactTick)
        {
            if (IsServerInitialized) return; // Host already applied the impact.
            TerrainTreeImpactManager.ApplyObserverImpact(
                terrainDataName,
                treeIndex,
                fallDirection,
                (float)TimeManager.TimePassed(impactTick, allowNegative: false));
        }
    }
}
