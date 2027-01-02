using FishNet.Object;
using FishNet.Object.Synchronizing;
using FishNet.Connection;
using RAV.Scripts.Audio;
using RAV.Scripts.Core.Services;
using RAV.Scripts.Gameplay.Battle;
using RAV.Scripts.UI.HUD;
using UnityEngine;

namespace RAV.Scripts.Gameplay.Robots
{
    public class WeaponReloadController : NetworkBehaviour, IVehicleRootAware, IVehicleInitializable, IVehicleStatsConsumer
    {
        public VehicleRoot vehicleRoot;

        public float reloadTime = 2f;
        public int totalAmmo = VehicleRuntimeStats.DefaultShellsCount;

        public UnityEngine.Events.UnityEvent onShot;

        private GunCrosshair _crosshair;

        private readonly SyncVar<int> _ammoLeft = new();
        private readonly SyncVar<bool> _isReloading = new();
        private readonly SyncVar<float> _reloadRemain = new();

        private float _serverTimer;
        private bool _initialized;

        private float _clientReloadRemain;
        private float _nextHudResolveTime;
        private int _lastHudAmmo = int.MinValue;
        private ReloadHudState _lastHudState = ReloadHudState.Unknown;
        private int _lastReloadTenths = int.MinValue;
        private RobotFaction _faction = RobotFaction.Unknown;
        private bool _wasReloadingForAudio;
        private bool _emptyAmmoAudioPlayed;

        private enum ReloadHudState : byte
        {
            Unknown = 0,
            Ready = 1,
            Reloading = 2,
            Empty = 3
        }

        public bool ServerCanFire
        {
            get
            {
                return IsServerInitialized
                    && !BattleCountdownGate.IsServerMovementAndFiringBlocked(vehicleRoot)
                    && !_isReloading.Value
                    && _ammoLeft.Value > 0;
            }
        }

        public int ServerAmmoLeft => _ammoLeft.Value;
        public bool ServerIsReloading => _isReloading.Value;
        public float ServerReloadRemain => _reloadRemain.Value;
        public int ClientAmmoLeft => Mathf.Max(0, _ammoLeft.Value);
        public bool ClientIsReloading => _isReloading.Value;
        public float ClientReloadRemain => Mathf.Max(0f, _reloadRemain.Value);
        public float ClientReloadTime => Mathf.Max(0.01f, reloadTime);
        public RobotFaction ClientFaction
        {
            get
            {
                if (_faction != RobotFaction.Unknown)
                {
                    return _faction;
                }

                return vehicleRoot != null && vehicleRoot.RuntimeStats != null
                    ? vehicleRoot.RuntimeStats.Faction
                    : RobotFaction.Unknown;
            }
        }

        public void SetVehicleRoot(VehicleRoot root)
        {
            vehicleRoot = root;
        }

        public void ApplyVehicleStats(VehicleRuntimeStats stats)
        {
            if (stats == null)
            {
                return;
            }

            _faction = stats.Faction;
            if (stats.ReloadTime > 0f)
            {
                reloadTime = stats.ReloadTime;
            }

            ApplyTotalAmmo(stats.ShellsCount);
            if (IsOwner && _initialized)
            {
                ApplyHud();
            }
        }

        public void OnVehicleInitialized(VehicleInitializationContext context)
        {
            if (context.IsOwner && !context.IsMenu)
            {
                Init();
            }
        }

        public override void OnStartServer()
        {
            _ammoLeft.Value = totalAmmo;
            _isReloading.Value = false;
            _reloadRemain.Value = 0f;
        }

        private void ApplyTotalAmmo(int value)
        {
            int oldTotalAmmo = totalAmmo;
            int newTotalAmmo = VehicleRuntimeStats.ResolveShellsCount(value);
            if (newTotalAmmo == oldTotalAmmo)
            {
                return;
            }

            bool canResetServerAmmo = IsServerInitialized && _ammoLeft.Value == oldTotalAmmo;
            totalAmmo = newTotalAmmo;

            if (canResetServerAmmo)
            {
                _ammoLeft.Value = totalAmmo;
            }
        }

        private void Update()
        {
            if (IsOwner && _clientReloadRemain > 0f)
            {
                _clientReloadRemain -= Time.deltaTime;
            }

            if (IsServerInitialized && _isReloading.Value)
            {
                float dt = Time.deltaTime;
                _serverTimer -= dt;
                if (_serverTimer < 0f)
                {
                    _serverTimer = 0f;
                }

                _reloadRemain.Value = _serverTimer;

                if (_serverTimer <= 0f)
                {
                    _isReloading.Value = false;
                    _reloadRemain.Value = 0f;
                }
            }

            if (ShouldProcessServerBotFire())
            {
                ServerTryFireAuthoritative();
            }

            if (IsOwner)
            {
                bool isReloadingForAudio = _clientReloadRemain > 0f || _isReloading.Value;
                if (_wasReloadingForAudio && !isReloadingForAudio && _ammoLeft.Value > 0)
                {
                    SoundCaller.PlaySfxForRobot(
                        AudioEventSelector.GetReloadReadyEvent(vehicleRoot),
                        vehicleRoot != null ? vehicleRoot.transform.position : transform.position,
                        vehicleRoot?.RuntimeStats?.Code)?.ConfigureForeground(45);
                    CommanderRadio.Speak(RadioCue.Ready);
                }

                _wasReloadingForAudio = isReloadingForAudio;
                if (_ammoLeft.Value > 0)
                {
                    _emptyAmmoAudioPlayed = false;
                }
            }
        }

        public void Init()
        {
            if (_initialized)
            {
                return;
            }

            TryResolveCrosshair(true);
            _initialized = true;

            ApplyHud();
        }

        private void LateUpdate()
        {
            if (!_initialized)
            {
                return;
            }

            if (IsOwner)
            {
                ApplyHud();

                if (_ammoLeft.Value <= 0
                    && vehicleRoot != null
                    && vehicleRoot.inputManager != null
                    && vehicleRoot.inputManager.Shoot
                    && !_emptyAmmoAudioPlayed)
                {
                    SoundCaller.PlayUi(AudioEventNames.UiAmmoEmpty);
                    _emptyAmmoAudioPlayed = true;
                }

                bool localGate = (_clientReloadRemain > 0f);

                if (!localGate
                    && !BattleCountdownGate.IsClientMovementAndFiringBlocked
                    && !_isReloading.Value
                    && _ammoLeft.Value > 0
                    && vehicleRoot.inputManager.Shoot)
                {
                    _clientReloadRemain = Mathf.Max(_clientReloadRemain, reloadTime);
                    ApplyHud();
                    vehicleRoot.shooterNet.PredictAndRequest();
                }
            }
        }

        [Server]
        public bool ServerTryApproveOwnerShot(NetworkConnection sender)
        {
            if (!IsServerInitialized || sender == null || sender != base.Owner)
            {
                return false;
            }

            if (!ServerCanFire)
            {
                return false;
            }

            _ammoLeft.Value = Mathf.Max(0, _ammoLeft.Value - 1);
            StartServerReloadTimer();

            FireApprovedTargetRpc(sender);
            onShot?.Invoke();
            return true;
        }

        [TargetRpc]
        private void FireApprovedTargetRpc(NetworkConnection conn)
        {
            ApplyHud();
        }

        public void ReconcileRejectedOwnerShot(float serverReloadRemain)
        {
            _clientReloadRemain = Mathf.Max(0f, serverReloadRemain);
            ApplyHud();
        }

        private void StartServerReloadTimer()
        {
            _isReloading.Value = true;
            _serverTimer = Mathf.Max(0.01f, reloadTime);
            _reloadRemain.Value = _serverTimer;
        }

        private bool ShouldProcessServerBotFire()
        {
            return IsServerInitialized
                   && vehicleRoot != null
                   && vehicleRoot.botBrain != null
                   && vehicleRoot.botBrain.IsRunning
                   && vehicleRoot.inputManager != null
                   && vehicleRoot.inputManager.Shoot;
        }

        [Server]
        public bool ServerTryFireAuthoritative()
        {
            if (!ServerCanFire)
            {
                return false;
            }

            if (vehicleRoot == null || vehicleRoot.shooterNet == null)
            {
                return false;
            }

            _ammoLeft.Value = Mathf.Max(0, _ammoLeft.Value - 1);
            StartServerReloadTimer();

            vehicleRoot.shooterNet.ServerFireAuthoritative();
            onShot?.Invoke();
            return true;
        }

        private void ApplyHud()
        {
            if (IsLocalSpectatorHudActive())
            {
                return;
            }

            if (!TryResolveCrosshair(false))
            {
                return;
            }

            bool factionBindingsChanged = _crosshair.SetFaction(_faction);

            int ammoLeft = _ammoLeft.Value;
            bool isReloading = _isReloading.Value;
            float reloadRemain = _reloadRemain.Value;
            _crosshair.SetWeaponChargeProgress(GetWeaponChargeProgress(ammoLeft, isReloading, reloadRemain));

            int safeAmmoLeft = Mathf.Max(0, ammoLeft);
            if (_crosshair.ammoLeftText != null && (factionBindingsChanged || _lastHudAmmo != safeAmmoLeft))
            {
                _lastHudAmmo = safeAmmoLeft;
                _crosshair.ammoLeftText.SetText("{0}", safeAmmoLeft);
            }

            if (ammoLeft <= 0 && !isReloading)
            {
                if (_crosshair.reloadText != null)
                {
                    ApplyReloadText(ReloadHudState.Empty, 0, factionBindingsChanged);
                }
                return;
            }

            if (isReloading)
            {
                if (_crosshair.reloadText != null)
                {
                    int reloadTenths = Mathf.CeilToInt(Mathf.Max(0f, reloadRemain) * 10f);
                    ApplyReloadText(ReloadHudState.Reloading, reloadTenths, factionBindingsChanged);
                }
                return;
            }

            if (_crosshair.reloadText != null)
            {
                ApplyReloadText(ReloadHudState.Ready, 0, factionBindingsChanged);
            }
        }

        private bool IsLocalSpectatorHudActive()
        {
            return vehicleRoot != null
                   && vehicleRoot.IsOwner
                   && vehicleRoot.cameraController != null
                   && vehicleRoot.cameraController.IsDeathSpectatorActive;
        }

        private float GetWeaponChargeProgress(int ammoLeft, bool isReloading, float reloadRemain)
        {
            bool hasLocalReload = IsOwner && _clientReloadRemain > 0f;
            bool hasReload = hasLocalReload || isReloading;
            if (!hasReload)
            {
                return ammoLeft > 0 ? 1f : 0f;
            }

            float effectiveReloadRemain = hasLocalReload
                ? Mathf.Max(_clientReloadRemain, reloadRemain)
                : reloadRemain;
            if (reloadTime <= 0.0001f)
            {
                return 1f;
            }

            return Mathf.Clamp01(1f - (Mathf.Max(0f, effectiveReloadRemain) / reloadTime));
        }

        private void ApplyReloadText(ReloadHudState state, int reloadTenths, bool force = false)
        {
            if (_crosshair == null || _crosshair.reloadText == null)
            {
                return;
            }

            if (!force && _lastHudState == state && _lastReloadTenths == reloadTenths)
            {
                return;
            }

            _lastHudState = state;
            _lastReloadTenths = reloadTenths;

            if (state == ReloadHudState.Empty)
            {
                _crosshair.reloadText.text = "EMPTY";
                return;
            }

            if (state == ReloadHudState.Ready)
            {
                _crosshair.reloadText.text = "READY";
                return;
            }

            _crosshair.reloadText.SetText("{0:0.0}s", reloadTenths * 0.1f);
        }

        private bool TryResolveCrosshair(bool force)
        {
            if (_crosshair != null)
            {
                return true;
            }

            if (!force && Time.unscaledTime < _nextHudResolveTime)
            {
                return false;
            }

            _nextHudResolveTime = Time.unscaledTime + 0.25f;
            _crosshair = Singleton<GunCrosshair>.CurrentOrNull;
            return _crosshair != null;
        }
    }
}
