using UnityEngine;
using UnityEngine.UI;

namespace RAV.Scripts.UI.Settings
{
    public class SoundTabView : MonoBehaviour
    {
        public Slider MasterVolumeSlider;
        public Slider MusicVolumeSlider;
        public Slider SfxVolumeSlider;
        public Slider CommanderVolumeSlider;

        private SettingsController _controller;

        public void Initialize(SettingsController controller)
        {
            _controller = controller;

            MasterVolumeSlider.onValueChanged.AddListener(OnUiVolumeChanged);
            MusicVolumeSlider.onValueChanged.AddListener(OnMusicVolumeChanged);
            SfxVolumeSlider.onValueChanged.AddListener(OnSfxVolumeChanged);
            CommanderVolumeSlider.onValueChanged.AddListener(OnCommanderVolumeChanged);
        }

        public void SetData(SettingsModel model)
        {
            MasterVolumeSlider.SetValueWithoutNotify(model.UiVolume);
            MusicVolumeSlider.SetValueWithoutNotify(model.MusicVolume);
            SfxVolumeSlider.SetValueWithoutNotify(model.SfxVolume);
            CommanderVolumeSlider.SetValueWithoutNotify(model.CommanderVolume);
        }

        private void OnUiVolumeChanged(float value)
        {
            _controller.HandleUiVolumeChanged(value);
        }

        private void OnMusicVolumeChanged(float value)
        {
            _controller.HandleMusicVolumeChanged(value);
        }

        private void OnCommanderVolumeChanged(float value)
        {
            _controller.HandleCommanderVolumeChanged(value);
        }

        private void OnSfxVolumeChanged(float value)
        {
            _controller.HandleSfxVolumeChanged(value);
        }
    }
}
