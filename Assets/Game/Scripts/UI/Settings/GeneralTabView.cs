using TMPro;
using RAV.Scripts.UI.Localization;
using UnityEngine;
using UnityEngine.UI;

namespace RAV.Scripts.UI.Settings
{
    public class GeneralTabView : MonoBehaviour
    {
        [Header("UI References")]
        public TMP_Dropdown LanguageDropdown;
        public Button FeedbackButton;
        public Button CreditsButton;
        public Toggle ServerCrosshairToggle;
        public Toggle FpsToggle;
        public Toggle PingToggle;
        public Toggle CameraShakeToggle;
        public Slider ReticleOpacitySlider;

        private SettingsController _controller;
        private bool _suppressServerCrosshairEvent;
        private bool _suppressFpsEvent;
        private bool _suppressPingEvent;
        private bool _suppressCameraShakeEvent;
        private bool _suppressReticleOpacityEvent;
        
        public void Initialize(SettingsController controller)
        {
            _controller = controller;

            if (LanguageDropdown == null)
            {
                TMP_Dropdown[] dropdowns = GetComponentsInChildren<TMP_Dropdown>(true);
                for (int index = 0; index < dropdowns.Length; index++)
                {
                    if (dropdowns[index].gameObject.name.IndexOf("Language", System.StringComparison.OrdinalIgnoreCase) >= 0
                        || dropdowns[index].transform.parent != null
                        && dropdowns[index].transform.parent.name.IndexOf("Language", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        LanguageDropdown = dropdowns[index];
                        break;
                    }
                }
            }

            if (LanguageDropdown != null)
            {
                ClientLocalizationRuntime.ConfigureLanguageDropdown(LanguageDropdown);
                LanguageDropdown.onValueChanged.RemoveListener(OnLanguageDropdownChanged);
                LanguageDropdown.onValueChanged.AddListener(OnLanguageDropdownChanged);
            }

            if (ServerCrosshairToggle != null)
            {
                ServerCrosshairToggle.onValueChanged.RemoveListener(OnServerCrosshairToggleChanged);
                ServerCrosshairToggle.onValueChanged.AddListener(OnServerCrosshairToggleChanged);
            }

            if (FpsToggle != null)
            {
                FpsToggle.onValueChanged.RemoveListener(OnFpsToggleChanged);
                FpsToggle.onValueChanged.AddListener(OnFpsToggleChanged);
            }

            if (PingToggle != null)
            {
                PingToggle.onValueChanged.RemoveListener(OnPingToggleChanged);
                PingToggle.onValueChanged.AddListener(OnPingToggleChanged);
            }

            if (CameraShakeToggle != null)
            {
                CameraShakeToggle.onValueChanged.RemoveListener(OnCameraShakeToggleChanged);
                CameraShakeToggle.onValueChanged.AddListener(OnCameraShakeToggleChanged);
            }

            if (ReticleOpacitySlider != null)
            {
                ReticleOpacitySlider.minValue = 0f;
                ReticleOpacitySlider.maxValue = 1f;
                ReticleOpacitySlider.wholeNumbers = false;
                ReticleOpacitySlider.onValueChanged.RemoveListener(OnReticleOpacityChanged);
                ReticleOpacitySlider.onValueChanged.AddListener(OnReticleOpacityChanged);
            }
        }

        private void OnCreditsButtonClicked()
        {
            
        }

        private void OnFeedbackButtonClicked()
        {
            
        }
        
        public void SetData(SettingsModel model)
        {
            if (LanguageDropdown != null)
            {
                LanguageDropdown.SetValueWithoutNotify(GetLanguageIndex(model != null ? model.Language : "English"));
                LanguageDropdown.RefreshShownValue();
            }

            if (ServerCrosshairToggle != null)
            {
                _suppressServerCrosshairEvent = true;
                ServerCrosshairToggle.isOn = model != null && model.ServerCrosshairEnabled;
                _suppressServerCrosshairEvent = false;
            }

            if (FpsToggle != null)
            {
                _suppressFpsEvent = true;
                FpsToggle.isOn = model == null || model.FpsEnabled;
                _suppressFpsEvent = false;
            }

            if (PingToggle != null)
            {
                _suppressPingEvent = true;
                PingToggle.isOn = model == null || model.PingEnabled;
                _suppressPingEvent = false;
            }

            if (CameraShakeToggle != null)
            {
                _suppressCameraShakeEvent = true;
                CameraShakeToggle.isOn = model == null || model.CameraShakeEnabled;
                _suppressCameraShakeEvent = false;
            }

            if (ReticleOpacitySlider != null)
            {
                _suppressReticleOpacityEvent = true;
                ReticleOpacitySlider.SetValueWithoutNotify(ClientGameplaySettings.ReticleOpacity);
                _suppressReticleOpacityEvent = false;
            }
        }

        private void OnLanguageDropdownChanged(int index)
        {
            if (_controller != null)
            {
                _controller.HandleLanguageChanged(index);
            }
        }

        private void OnServerCrosshairToggleChanged(bool isOn)
        {
            if (_suppressServerCrosshairEvent || _controller == null)
            {
                return;
            }

            _controller.HandleServerCrosshairChanged(isOn);
        }

        private void OnFpsToggleChanged(bool isOn)
        {
            if (_suppressFpsEvent || _controller == null)
            {
                return;
            }

            _controller.HandleFpsChanged(isOn);
        }

        private void OnPingToggleChanged(bool isOn)
        {
            if (_suppressPingEvent || _controller == null)
            {
                return;
            }

            _controller.HandlePingChanged(isOn);
        }

        private void OnCameraShakeToggleChanged(bool isOn)
        {
            if (_suppressCameraShakeEvent || _controller == null)
            {
                return;
            }

            _controller.HandleCameraShakeChanged(isOn);
        }

        private void OnReticleOpacityChanged(float value)
        {
            if (_suppressReticleOpacityEvent || _controller == null)
            {
                return;
            }

            _controller.HandleReticleOpacityChanged(value);
        }

        private int GetLanguageIndex(string language)
        {
            return ClientLanguageUtility.ToDropdownIndex(language);
        }
    }
}
