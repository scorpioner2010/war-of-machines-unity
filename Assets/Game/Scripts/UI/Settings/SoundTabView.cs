using UnityEngine;
using UnityEngine.UI;

namespace RAV.Scripts.UI.Settings
{
    public class SoundTabView : MonoBehaviour
    {
        public Slider MasterVolumeSlider;
        public Slider MusicVolumeSlider;
        public Slider SfxVolumeSlider;

        private SettingsController _controller;

        public void Initialize(SettingsController controller)
        {
            _controller = controller;

            MasterVolumeSlider.onValueChanged.AddListener(OnUiVolumeChanged);
            MusicVolumeSlider.onValueChanged.AddListener(OnMusicVolumeChanged);
            SfxVolumeSlider.onValueChanged.AddListener(OnSfxVolumeChanged);
        }

        public void SetData(SettingsModel model)
        {
            MasterVolumeSlider.SetValueWithoutNotify(model.UiVolume);
            MusicVolumeSlider.SetValueWithoutNotify(model.MusicVolume);
            SfxVolumeSlider.SetValueWithoutNotify(model.SfxVolume);
        }

        private void OnUiVolumeChanged(float value)
        {
            _controller.HandleUiVolumeChanged(value);
        }

        private void OnMusicVolumeChanged(float value)
        {
            _controller.HandleMusicVolumeChanged(value);
        }

        private void OnSfxVolumeChanged(float value)
        {
            _controller.HandleSfxVolumeChanged(value);
        }
    }
}
