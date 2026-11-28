using System.Collections;
using System.Collections.Generic;
using RAV.Scripts.Core.Services;
using RAV.Scripts.Gameplay.Robots;
using RAV.Scripts.UI.HUD;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class HealthBar : MonoBehaviour
{
    public Slider slider;
    public Image fillImage;
    public TMP_Text label;
    public TMP_Text vehicleNameLabel;
    public Image vehicleIcon;

    public void SetNormalizedValue(float value)
    {
        float normalizedValue = Mathf.Clamp01(value);
        if (slider != null)
        {
            slider.value = normalizedValue;
        }

        if (fillImage != null)
        {
            fillImage.fillAmount = normalizedValue;
        }
    }

    public void SetVehicleIcon(VehicleRoot target)
    {
        SetVehicleIcon(VehicleIconResolver.Resolve(target));
    }

    public void SetVehicleIcon(Sprite icon)
    {
        if (vehicleIcon == null)
        {
            return;
        }

        bool hasIcon = icon != null;
        vehicleIcon.sprite = icon;
        vehicleIcon.enabled = hasIcon;
        vehicleIcon.gameObject.SetActive(hasIcon);
    }

    private void OnEnable()
    {
        Singleton<HealthBar>.Register(this);
        SetVehicleIcon((Sprite)null);
    }

    private void OnDisable()
    {
        Singleton<HealthBar>.Unregister(this);
    }
}
