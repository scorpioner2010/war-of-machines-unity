using System;
using RAV.Scripts.Audio;
using RAV.Scripts.Client;
using RAV.Scripts.UI.Localization;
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
            ClientLanguageService.SetLanguage(ClientLanguageUtility.Parse(_model.Language), false);
            SyncAudioVolumePreferences();
            ClientGameplaySettings.SetServerCrosshairEnabled(_model.ServerCrosshairEnabled, false);
            ClientGameplaySettings.SetFpsEnabled(_model.FpsEnabled);
            ClientGameplaySettings.SetPingEnabled(_model.PingEnabled);
            ClientGameplaySettings.SetCameraShakeEnabled(_model.CameraShakeEnabled, false);
            ClientGameplaySettings.SetMouseSensitivities(
                _model.GameplayMouseSensitivity,
                _model.SniperMouseSensitivity,
                true);
            ClientDropdownScrollSettings.ApplyToLoadedDropdowns(_model.DropdownScrollSensitivity);
            ApplyFramePacing();
            ApplyVideoSettings();
        }
        
        public void SetPostProcessingVolume(Volume volume)
        {
            _postProcessingVolume = volume;
        }

        public void HandleLanguageChanged(int index)
        {
            ClientLanguage language = ClientLanguageUtility.FromDropdownIndex(index);
            _model.Language = ClientLanguageUtility.ToPreferenceValue(language);
            if (ClientLanguageService.Current != language)
            {
                ClientLanguageService.SetLanguage(language);
            }
        }

        
        public void HandleFullScreenChanged(int index)
        {
            _model.FullScreenIndex = ClientVideoSettings.NormalizeFullScreenModeIndex(index);
        }

        public void HandleResolutionChanged(int index)
        {
            _model.ResolutionIndex = index;
        }

        public void HandleQualityChanged(int index)
        {
            _model.QualityIndex = ClientVideoSettings.ClampQualityIndex(index);
        }

        public void HandleGammaChanged(float value)
        {
            _model.Gamma = ClientVideoSettings.ClampGamma(value);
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

        public void HandleCommanderVolumeChanged(float value)
        {
            _model.CommanderVolume = Mathf.Clamp01(value);
            PlayerPrefs.SetFloat(AudioManager.CommanderVol, _model.CommanderVolume);
            SoundCaller.GetAudioManager()?.UpdateVolume();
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

        public void HandleFpsChanged(bool isOn)
        {
            _model.FpsEnabled = isOn;
            ClientGameplaySettings.SetFpsEnabled(isOn);
        }

        public void HandlePingChanged(bool isOn)
        {
            _model.PingEnabled = isOn;
            ClientGameplaySettings.SetPingEnabled(isOn);
        }

        public void HandleReticleOpacityChanged(float value)
        {
            ClientGameplaySettings.SetReticleOpacity(value);
        }

        public void HandleCameraShakeChanged(bool isOn)
        {
            _model.CameraShakeEnabled = isOn;
            ClientGameplaySettings.SetCameraShakeEnabled(isOn);
            _model.Language = ClientLanguageUtility.ToPreferenceValue(ClientLanguageService.Current);
            _model.SaveGeneral();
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
                    _model.Language = ClientLanguageUtility.ToPreferenceValue(ClientLanguageService.Current);
                    _model.SaveGeneral();
                    break;
                case SettingsView.TabType.Video:
                    _model.SaveVideo();
                    ApplyVideoSettings();
                    break;
                case SettingsView.TabType.Sounds:
                    _model.SaveAudio();
                    SoundCaller.GetAudioManager()?.UpdateVolume();
                    break;
                case SettingsView.TabType.Controls:
                    _model.SaveControls();
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(tabType), tabType, null);
            }

        }

        private void SyncAudioVolumePreferences()
        {
            PlayerPrefs.SetFloat(AudioManager.UIVol, Mathf.Clamp01(_model.UiVolume));
            PlayerPrefs.SetFloat(AudioManager.MusicVol, Mathf.Clamp01(_model.MusicVolume));
            PlayerPrefs.SetFloat(AudioManager.SfxVol, Mathf.Clamp01(_model.SfxVolume));
            PlayerPrefs.SetFloat(AudioManager.CommanderVol, Mathf.Clamp01(_model.CommanderVolume));
            SoundCaller.GetAudioManager()?.UpdateVolume();
            PlayerPrefs.Save();
        }

        private void ApplyVideoSettings()
        {
            VideoResolutionOptions.Refresh();
            ClientVideoSettings.Apply(_model, _postProcessingVolume);
        }

        private string GetLanguageByIndex(int index)
        {
            return ClientLanguageUtility.ToPreferenceValue(ClientLanguageUtility.FromDropdownIndex(index));
        }

        private void ApplyFramePacing()
        {
            ClientSettings.ApplyFramePacing(_model.TargetFrameRate, _model.VerticalSyncEnabled);
        }
    }

    public static class ClientVideoSettings
    {
        private const float MinimumGamma = 0.001f;

        public static void Apply(SettingsModel model, Volume sceneVolume)
        {
            if (model == null)
            {
                return;
            }

            int fullScreenIndex = NormalizeFullScreenModeIndex(model.FullScreenIndex);
            int resolutionIndex = VideoResolutionOptions.ClampIndex(model.ResolutionIndex);
            Resolution resolution = VideoResolutionOptions.GetResolution(resolutionIndex);
            if (resolution.width > 0 && resolution.height > 0)
            {
                Screen.SetResolution(
                    resolution.width,
                    resolution.height,
                    (FullScreenMode)fullScreenIndex,
                    resolution.refreshRateRatio);
            }

            QualitySettings.SetQualityLevel(ClampQualityIndex(model.QualityIndex));
            ApplyGamma(model.Gamma, sceneVolume);
        }

        public static int NormalizeFullScreenModeIndex(int index)
        {
            return index == (int)FullScreenMode.Windowed
                ? (int)FullScreenMode.Windowed
                : (int)FullScreenMode.FullScreenWindow;
        }

        public static int ClampQualityIndex(int index)
        {
            int qualityCount = QualitySettings.names.Length;
            if (qualityCount == 0)
            {
                return 0;
            }

            return Mathf.Clamp(index, 0, qualityCount - 1);
        }

        public static float ClampGamma(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
            {
                return 1f;
            }

            return Mathf.Clamp01(value);
        }

        public static float GetPostExposure(float gamma)
        {
            return Mathf.Log(Mathf.Max(MinimumGamma, ClampGamma(gamma)));
        }

        private static void ApplyGamma(float gamma, Volume sceneVolume)
        {
            ColorAdjustments colorAdjustments = GetColorAdjustments(sceneVolume);
            if (colorAdjustments == null)
            {
                return;
            }

            colorAdjustments.postExposure.Override(GetPostExposure(gamma));
        }

        private static ColorAdjustments GetColorAdjustments(Volume sceneVolume)
        {
            if (sceneVolume != null && sceneVolume.profile != null &&
                sceneVolume.profile.TryGet(out ColorAdjustments sceneColorAdjustments))
            {
                return sceneColorAdjustments;
            }

            VolumeStack volumeStack = VolumeManager.instance.stack;
            return volumeStack != null ? volumeStack.GetComponent<ColorAdjustments>() : null;
        }
    }
}
