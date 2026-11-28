using System;
using RAV.Scripts.Audio;
using RAV.Scripts.Client;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace RAV.Scripts.UI.Settings
{
    public class SettingsController
    {
        private SettingsModel _model;
        
        private Volume _postProcessingVolume;

        public SettingsController(SettingsModel model)
        {
            _model = model;
            _model.Load();
            SyncAudioVolumePreferences();
            ClientGameplaySettings.SetServerCrosshairEnabled(_model.ServerCrosshairEnabled, false);
            ClientGameplaySettings.SetCameraShakeEnabled(_model.CameraShakeEnabled, false);
            ClientGameplaySettings.SetMouseSensitivities(
                _model.GameplayMouseSensitivity,
                _model.SniperMouseSensitivity,
                true);
            ClientDropdownScrollSettings.ApplyToLoadedDropdowns(_model.DropdownScrollSensitivity);
            ApplyFramePacing();
        }
        
        public void SetPostProcessingVolume(Volume volume)
        {
            _postProcessingVolume = volume;
        }

        public void HandleLanguageChanged(int index)
        {
            _model.Language = GetLanguageByIndex(index);
        }

        
        public void HandleFullScreenChanged(int index)
        {
            _model.FullScreenIndex = index;
        }

        public void HandleResolutionChanged(int index)
        {
            _model.ResolutionIndex = index;
        }

        public void HandleQualityChanged(int index)
        {
            _model.QualityIndex = index;
        }

        public void HandleGammaChanged(float value)
        {
            _model.Gamma = value;
        }

        public void HandleTargetFrameRateChanged(int value)
        {
            _model.TargetFrameRate = ClientFramePacingSettings.ClampTargetFrameRate(value);
        }

        public void HandleVerticalSyncChanged(bool isOn)
        {
            _model.VerticalSyncEnabled = isOn;
        }

        public void HandleUiVolumeChanged(float value)
        {
            _model.UiVolume = value;
            PlayerPrefs.SetFloat("UIVol", value);
        }

        public void HandleMusicVolumeChanged(float value)
        {
            _model.MusicVolume = value;
            PlayerPrefs.SetFloat("MusicVol", value);
            
        }

        public void HandleSfxVolumeChanged(float value)
        {   
            _model.SfxVolume = value;
            PlayerPrefs.SetFloat("SFXVol", value);
        }

        public void HandleMouseSensitivityChanged(float value)
        {
            _model.MouseSensitivity = ClientGameplaySettings.ClampMouseSensitivity(value);
            HandleGameplayMouseSensitivityChanged(value);
        }

        public void HandleGameplayMouseSensitivityChanged(float value)
        {
            _model.GameplayMouseSensitivity = ClientGameplaySettings.ClampMouseSensitivity(value);
            ClientGameplaySettings.SetGameplayMouseSensitivity(_model.GameplayMouseSensitivity);
        }

        public void HandleSniperMouseSensitivityChanged(float value)
        {
            _model.SniperMouseSensitivity = ClientGameplaySettings.ClampMouseSensitivity(value);
            ClientGameplaySettings.SetSniperMouseSensitivity(_model.SniperMouseSensitivity);
        }

        public void HandleDropdownScrollSensitivityChanged(float value)
        {
            _model.DropdownScrollSensitivity = ClientDropdownScrollSettings.Clamp(value);
            ClientDropdownScrollSettings.Set(_model.DropdownScrollSensitivity);
        }

        public void HandleInvertXAxisChanged(bool isOn)
        {
            _model.InvertXAxis = isOn;
        }

        public void HandleInvertYAxisChanged(bool isOn)
        {
            _model.InvertYAxis = isOn;
        }

        public void HandleServerCrosshairChanged(bool isOn)
        {
            _model.ServerCrosshairEnabled = isOn;
            ClientGameplaySettings.SetServerCrosshairEnabled(isOn);
        }

        public void HandleReticleOpacityChanged(float value)
        {
            ClientGameplaySettings.SetReticleOpacity(value);
        }

        public void HandleCameraShakeChanged(bool isOn)
        {
            _model.CameraShakeEnabled = isOn;
            ClientGameplaySettings.SetCameraShakeEnabled(isOn);
            _model.Save();
        }

        public void HandleWalkKeyChanged(string newKey)
        {
            _model.WalkKey = newKey;
        }

        public void HandleAttackKeyChanged(string newKey)
        {
            _model.AttackKey = newKey;
        }

        public void ApplyChanges(SettingsView.TabType tabType)
        {
            switch (tabType)
            {
                case SettingsView.TabType.General:
                    _model.SaveGeneral();
                    break;
                case SettingsView.TabType.Video:
                    _model.SaveVideo();
                    var fullScreenMode = (FullScreenMode)_model.FullScreenIndex;

                    VideoResolutionOptions.Refresh();
                    int chosenIndex = VideoResolutionOptions.ClampIndex(_model.ResolutionIndex);
                    _model.ResolutionIndex = chosenIndex;
                    Resolution chosenResolution = VideoResolutionOptions.GetResolution(chosenIndex);
                    Screen.SetResolution(chosenResolution.width, chosenResolution.height, fullScreenMode, chosenResolution.refreshRateRatio);

                    QualitySettings.SetQualityLevel(_model.QualityIndex);
                    ApplyFramePacing();

                    if (_postProcessingVolume != null &&
                        _postProcessingVolume.profile.TryGet(out ColorAdjustments colorAdjustments))
                    {
                        float postExposure = Mathf.Log(_model.Gamma);
                        colorAdjustments.postExposure.Override(postExposure);
                    }
                    
                    break;
                case SettingsView.TabType.Sounds:
                    _model.SaveAudio();
                    SoundCaller.GetAudioManager()?.UpdateVolume();
                    PlayerPrefs.Save();
                    break;
                case SettingsView.TabType.Controls:
                    _model.SaveControls();
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(tabType), tabType, null);
            }
            
            _model.Save();

        }

        private void SyncAudioVolumePreferences()
        {
            PlayerPrefs.SetFloat(AudioManager.UIVol, Mathf.Clamp01(_model.UiVolume));
            PlayerPrefs.SetFloat(AudioManager.MusicVol, Mathf.Clamp01(_model.MusicVolume));
            PlayerPrefs.SetFloat(AudioManager.SfxVol, Mathf.Clamp01(_model.SfxVolume));
            SoundCaller.GetAudioManager()?.UpdateVolume();
            PlayerPrefs.Save();
        }

        private string GetLanguageByIndex(int index)
        {
            return "English";
        }

        private void ApplyFramePacing()
        {
            ClientSettings.ApplyFramePacing(_model.TargetFrameRate, _model.VerticalSyncEnabled);
        }
    }
}
