using System;
using RAV.Scripts.UI.Localization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RAV.Scripts.UI.MainMenu
{
    public class VehicleItemView : MonoBehaviour
    {
        [SerializeField] private Image iconImage;
        [SerializeField] private TMP_Text nameText;
        [SerializeField] private TMP_Text battleStatus;
        [SerializeField] private GameObject selectedMarker;
        [SerializeField] private VehicleBlink vehicleBlink;
        [SerializeField] private Button sellButton;

        private VehicleSlotVehicleData _vehicleData;
        private Action<VehicleSlotVehicleData> _onSellRequested;

        public void SetSellAction(Action<VehicleSlotVehicleData> onSellRequested)
        {
            _onSellRequested = onSellRequested;
            if (sellButton == null)
            {
                return;
            }

            sellButton.onClick.RemoveListener(OnSellClicked);
            if (_onSellRequested != null)
            {
                sellButton.onClick.AddListener(OnSellClicked);
            }
        }

        public void Apply(VehicleSlotVehicleData data)
        {
            if (data == null)
            {
                return;
            }

            _vehicleData = data;

            string displayName = string.IsNullOrEmpty(data.Name) ? "Vehicle" : data.Name;
            name = displayName;

            if (nameText != null)
            {
                ClientLocalizationRuntime.PreserveValue(nameText);
                nameText.text = data.IsPremium ? displayName.Replace(" model ", "\nmodel ") : displayName;
            }

            if (iconImage != null)
            {
                iconImage.sprite = data.Icon;
                iconImage.enabled = data.Icon != null;
            }

            if (battleStatus != null)
            {
                battleStatus.text = ClientLocalizationRuntime.Translate("IN BATTLE");
                battleStatus.gameObject.SetActive(data.IsBattleLocked);
            }

            if (selectedMarker != null)
            {
                selectedMarker.SetActive(data.IsSelected && !data.IsBattleLocked);
            }

            if (vehicleBlink != null)
            {
                vehicleBlink.SetBlinking(data.IsSelected && !data.IsBattleLocked);
            }

            if (sellButton != null)
            {
                bool canSell = !data.IsPremium && !data.IsSelected && !data.IsBattleLocked;
                sellButton.gameObject.SetActive(canSell);
                sellButton.interactable = canSell;
            }
        }

        private void OnSellClicked()
        {
            if (_vehicleData == null
                || _vehicleData.IsSelected
                || _vehicleData.IsBattleLocked
                || _onSellRequested == null)
            {
                return;
            }

            _onSellRequested.Invoke(_vehicleData);
        }
    }
}
