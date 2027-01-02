using System;
using RAV.Scripts.API;
using RAV.Scripts.Gameplay.Robots;
using UnityEngine;
using UnityEngine.UI;

namespace RAV.Scripts.UI.MainMenu
{
    public class VehicleSlotView : MonoBehaviour
    {
        [SerializeField] private Button slotButton;
        [SerializeField] private Transform vehicleRoot;

        private VehicleItemView _vehicle;
        private int _vehicleId;
        private VehicleSlotVehicleData _vehicleData;
        private Action<int> _onVehicleSelected;
        private Action<VehicleSlotVehicleData> _onVehicleSellRequested;

        public int SlotIndex { get; private set; }
        public bool HasVehicle => _vehicle != null;
        public int VehicleId => _vehicleId;

        public void SetSlotIndex(int slotIndex)
        {
            SlotIndex = slotIndex;
        }

        public void InitEmpty(int slotIndex)
        {
            SlotIndex = slotIndex;
            _vehicleId = 0;
            _vehicleData = null;
            _onVehicleSelected = null;
            _onVehicleSellRequested = null;

            if (_vehicle != null)
            {
                Destroy(_vehicle.gameObject);
                _vehicle = null;
            }

            if (slotButton != null)
            {
                slotButton.onClick.RemoveListener(OnSlotClicked);
                slotButton.interactable = false;
            }
        }

        public bool TryUpdateVehicle(
            VehicleSlotVehicleData data,
            Action<int> onVehicleSelected,
            Action<VehicleSlotVehicleData> onVehicleSellRequested)
        {
            if (_vehicle == null || data == null || _vehicleId != data.VehicleId)
            {
                return false;
            }

            _vehicleData = data;
            _onVehicleSelected = onVehicleSelected;
            _onVehicleSellRequested = onVehicleSellRequested;
            _vehicle.Apply(data);
            _vehicle.SetSellAction(_onVehicleSellRequested);

            if (slotButton != null)
            {
                slotButton.onClick.RemoveListener(OnSlotClicked);
                slotButton.onClick.AddListener(OnSlotClicked);
                slotButton.interactable = !data.IsSelected && !data.IsBattleLocked;
            }

            return true;
        }

        public void PlaceVehicle(
            VehicleItemView vehicle,
            VehicleSlotVehicleData data,
            Action<int> onVehicleSelected,
            Action<VehicleSlotVehicleData> onVehicleSellRequested)
        {
            if (vehicle == null || data == null)
            {
                return;
            }

            if (_vehicle != null)
            {
                Destroy(_vehicle.gameObject);
            }

            _vehicle = vehicle;
            _vehicleId = data.VehicleId;
            _vehicleData = data;
            _onVehicleSelected = onVehicleSelected;
            _onVehicleSellRequested = onVehicleSellRequested;

            Transform root = vehicleRoot != null ? vehicleRoot : transform;
            _vehicle.transform.SetParent(root, false);
            _vehicle.Apply(data);
            _vehicle.SetSellAction(_onVehicleSellRequested);

            if (slotButton != null)
            {
                slotButton.onClick.RemoveListener(OnSlotClicked);
                slotButton.onClick.AddListener(OnSlotClicked);
                slotButton.interactable = !data.IsSelected && !data.IsBattleLocked;
            }
        }

        public void SetBattleLocked(bool locked)
        {
            if (_vehicle == null || _vehicleData == null || _vehicleData.IsBattleLocked == locked)
            {
                return;
            }

            _vehicleData.IsBattleLocked = locked;
            _vehicle.Apply(_vehicleData);
            if (slotButton != null)
            {
                slotButton.interactable = !_vehicleData.IsSelected && !locked;
            }

            if (_vehicleData.IsSelected)
            {
                MainMenu.In?.UpdateVehicleInfo(_vehicleData);
            }
        }

        private void OnSlotClicked()
        {
            if (_vehicleId <= 0 || _onVehicleSelected == null || _vehicleData == null
                || _vehicleData.IsSelected || _vehicleData.IsBattleLocked)
            {
                return;
            }

            _onVehicleSelected.Invoke(_vehicleId);
        }
    }

    public class VehicleSlotVehicleData
    {
        public int VehicleId;
        public string Name;
        public Sprite Icon;
        public bool IsSelected;
        public bool IsBattleLocked;
        public bool IsPremium;
        public bool HasSalePrice;
        public int PurchaseCost;
        public int SalePrice;
        public string FactionName;
        public string Class;
        public int Level;
        public int Hp;
        public int Penetration;
        public float ShellSpeed;
        public int ShellsCount;
        public float DamageMin;
        public float DamageMax;
        public float ReloadTime;
        public float Accuracy;
        public float AimTime;
        public float ViewRange;
        public float Speed;
        public float Acceleration;
        public float EnginePower;
        public float TraverseSpeed;
        public float TurretTraverseSpeed;
        public string TurretArmor;
        public string HullArmor;

        public void ApplyVehicleLite(VehicleLite vehicle)
        {
            if (vehicle == null)
            {
                return;
            }

            PurchaseCost = Mathf.Max(0, vehicle.purchaseCost);
            SalePrice = PurchaseCost / 2;
            HasSalePrice = true;

            if (string.IsNullOrEmpty(Name))
            {
                Name = vehicle.name;
            }

            FactionName = vehicle.factionName;
            Class = vehicle.@class;
            Level = vehicle.level;
            Hp = vehicle.hp;
            Penetration = vehicle.penetration;
            ShellSpeed = VehicleRuntimeStats.ResolveShellSpeed(vehicle.shellSpeed);
            ShellsCount = VehicleRuntimeStats.ResolveShellsCount(vehicle.shellsCount);
            VehicleRuntimeStats.ResolveDamageRange(vehicle.damageMin, vehicle.damageMax, out DamageMin, out DamageMax);
            ReloadTime = vehicle.reloadTime;
            Accuracy = vehicle.accuracy;
            AimTime = vehicle.aimTime;
            ViewRange = VehicleRuntimeStats.ResolveViewRange(vehicle.viewRange);
            Speed = vehicle.speed;
            Acceleration = vehicle.acceleration;
            EnginePower = vehicle.enginePower;
            TraverseSpeed = vehicle.traverseSpeed;
            TurretTraverseSpeed = vehicle.turretTraverseSpeed;
            TurretArmor = vehicle.turretArmor;
            HullArmor = vehicle.hullArmor;
        }
    }
}
