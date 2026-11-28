using UnityEngine;
using UnityEngine.UI;

namespace RAV.Scripts.UI.Settings
{
    public class ControlsTabView : MonoBehaviour
    {
        public Slider MouseSensitivitySlider;
        public Slider GameplayMouseSensitivitySlider;
        public Slider SniperMouseSensitivitySlider;
        public Slider DropdownScrollSensitivitySlider;
        public Toggle InvertXAxisToggle;
        public Toggle InvertYAxisToggle;
        public Text WalkKeyText;
        public Text AttackKeyText;
        public Button RebindWalkButton;
        public Button RebindAttackButton;

        private SettingsController _controller;
        private bool _suppressSliderEvents;
        private bool _suppressToggleEvents;

        public void Initialize(SettingsController controller)
        {
            _controller = controller;

            if (DropdownScrollSensitivitySlider != null)
            {
                DropdownScrollSensitivitySlider.minValue = ClientDropdownScrollSettings.MinSensitivity;
                DropdownScrollSensitivitySlider.maxValue = ClientDropdownScrollSettings.MaxSensitivity;
                DropdownScrollSensitivitySlider.wholeNumbers = true;
                DropdownScrollSensitivitySlider.onValueChanged.RemoveListener(OnDropdownScrollSensitivityChanged);
                DropdownScrollSensitivitySlider.onValueChanged.AddListener(OnDropdownScrollSensitivityChanged);
            }

            if (GameplayMouseSensitivitySlider != null)
            {
                GameplayMouseSensitivitySlider.onValueChanged.RemoveListener(OnGameplayMouseSensitivityChanged);
                GameplayMouseSensitivitySlider.onValueChanged.AddListener(OnGameplayMouseSensitivityChanged);
            }

            if (SniperMouseSensitivitySlider != null)
            {
                SniperMouseSensitivitySlider.onValueChanged.RemoveListener(OnSniperMouseSensitivityChanged);
                SniperMouseSensitivitySlider.onValueChanged.AddListener(OnSniperMouseSensitivityChanged);
            }

            if (MouseSensitivitySlider != null)
            {
                MouseSensitivitySlider.onValueChanged.RemoveListener(OnMouseSensitivityChanged);
                MouseSensitivitySlider.onValueChanged.AddListener(OnMouseSensitivityChanged);
            }

            if (InvertXAxisToggle != null)
            {
                InvertXAxisToggle.onValueChanged.RemoveListener(OnInvertXAxisChanged);
                InvertXAxisToggle.onValueChanged.AddListener(OnInvertXAxisChanged);
            }

            if (InvertYAxisToggle != null)
            {
                InvertYAxisToggle.onValueChanged.RemoveListener(OnInvertYAxisChanged);
                InvertYAxisToggle.onValueChanged.AddListener(OnInvertYAxisChanged);
            }
        }

        public void SetData(SettingsModel model)
        {
            _suppressSliderEvents = true;
            _suppressToggleEvents = true;

            if (MouseSensitivitySlider != null)
            {
                MouseSensitivitySlider.SetValueWithoutNotify(model != null
                    ? model.MouseSensitivity
                    : ClientGameplaySettings.DefaultGameplayMouseSensitivity);
            }

            if (GameplayMouseSensitivitySlider != null)
            {
                GameplayMouseSensitivitySlider.value = model != null
                    ? model.GameplayMouseSensitivity
                    : ClientGameplaySettings.DefaultGameplayMouseSensitivity;
            }

            if (SniperMouseSensitivitySlider != null)
            {
                SniperMouseSensitivitySlider.value = model != null
                    ? model.SniperMouseSensitivity
                    : ClientGameplaySettings.DefaultSniperMouseSensitivity;
            }

            if (DropdownScrollSensitivitySlider != null)
            {
                DropdownScrollSensitivitySlider.SetValueWithoutNotify(model != null
                    ? model.DropdownScrollSensitivity
                    : ClientDropdownScrollSettings.DefaultSensitivity);
            }

            if (InvertXAxisToggle != null)
            {
                InvertXAxisToggle.SetIsOnWithoutNotify(model != null && model.InvertXAxis);
            }

            if (InvertYAxisToggle != null)
            {
                InvertYAxisToggle.SetIsOnWithoutNotify(model != null && model.InvertYAxis);
            }

            _suppressSliderEvents = false;
            _suppressToggleEvents = false;

            if (WalkKeyText != null)
            {
                WalkKeyText.text = model != null ? model.WalkKey : string.Empty;
            }

            if (AttackKeyText != null)
            {
                AttackKeyText.text = model != null ? model.AttackKey : string.Empty;
            }
        }

        private void OnMouseSensitivityChanged(float value)
        {
            if (_suppressSliderEvents || _controller == null)
            {
                return;
            }

            _controller.HandleMouseSensitivityChanged(value);
        }

        private void OnGameplayMouseSensitivityChanged(float value)
        {
            if (_suppressSliderEvents || _controller == null)
            {
                return;
            }

            _controller.HandleGameplayMouseSensitivityChanged(value);
        }

        private void OnSniperMouseSensitivityChanged(float value)
        {
            if (_suppressSliderEvents || _controller == null)
            {
                return;
            }

            _controller.HandleSniperMouseSensitivityChanged(value);
        }

        private void OnDropdownScrollSensitivityChanged(float value)
        {
            if (_suppressSliderEvents || _controller == null)
            {
                return;
            }

            _controller.HandleDropdownScrollSensitivityChanged(value);
        }

        private void OnInvertXAxisChanged(bool isOn)
        {
            if (_suppressToggleEvents || _controller == null)
            {
                return;
            }

            _controller.HandleInvertXAxisChanged(isOn);
        }

        private void OnInvertYAxisChanged(bool isOn)
        {
            if (_suppressToggleEvents || _controller == null)
            {
                return;
            }

            _controller.HandleInvertYAxisChanged(isOn);
        }

        private void OnWalkKeyBound(string newKey)
        {
            _controller.HandleWalkKeyChanged(newKey);
            if (WalkKeyText != null)
            {
                WalkKeyText.text = newKey;
            }
        }

        private void OnAttackKeyBound(string newKey)
        {
            _controller.HandleAttackKeyChanged(newKey);
            if (AttackKeyText != null)
            {
                AttackKeyText.text = newKey;
            }
        }

    }
}
