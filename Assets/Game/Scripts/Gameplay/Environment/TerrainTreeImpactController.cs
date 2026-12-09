using UnityEngine;
using RAV.Scripts.Gameplay.Robots;

namespace RAV.Scripts.Gameplay.TerrainTrees
{
    public sealed class TerrainTreeImpactController : MonoBehaviour
    {
        private VehicleMovementController _movementController;
        private VehicleRoot _vehicleRoot;

        public void Configure(VehicleMovementController movementController, VehicleRoot vehicleRoot)
        {
            _movementController = movementController;
            _vehicleRoot = vehicleRoot;
        }

        private void Awake()
        {
            _movementController ??= GetComponent<VehicleMovementController>();
            _vehicleRoot ??= GetComponentInParent<VehicleRoot>();
        }

        private void OnControllerColliderHit(ControllerColliderHit hit)
        {
            if (_movementController == null)
            {
                return;
            }

            _vehicleRoot ??= GetComponentInParent<VehicleRoot>();
            if (_vehicleRoot == null || !_vehicleRoot.IsServerInitialized || _vehicleRoot.IsMenu)
            {
                return;
            }

            if (!TerrainTreeImpactManager.TryApplyServerImpact(
                    hit,
                    _movementController.transform,
                    out TerrainTreeImpact impact))
            {
                return;
            }

            _movementController.ApplyTerrainTreeImpactSpeedLoss();
            _vehicleRoot.ServerBroadcastTerrainTreeImpact(impact);
        }
    }
}
