using RAV.Scripts.Audio;
using RAV.Scripts.Client;
using RAV.Scripts.UI.Localization;
using UnityEngine;

namespace RAV.Scripts.UI.Settings
{
    [System.Serializable]
    public class SettingsModel
    {
        public string Language = "English";

        public int FullScreenIndex = (int)FullScreenMode.FullScreenWindow;
        public int ResolutionIndex = 0;
        public int QualityIndex = 2;
        public float Gamma = 1.0f;
        public int TargetFrameRate = ClientFramePacingSettings.DefaultTargetFrameRate;
        public bool VerticalSyncEnabled = ClientFramePacingSettings.DefaultVerticalSyncEnabled;
        public bool FramePacingOverrideSaved = false;

        public float UiVolume = 1.0f;
        public float MusicVolume = 1.0f;
        public float SfxVolume = 1.0f;
        public float CommanderVolume = 1.0f;

        public float MouseSensitivity = 1.0f;
        public float GameplayMouseSensitivity = ClientGameplaySettings.DefaultGameplayMouseSensitivity;
        public float SniperMouseSensitivity = ClientGameplaySettings.DefaultSniperMouseSensitivity;
        public float DropdownScrollSensitivity = ClientDropdownScrollSettings.DefaultSensitivity;
        public bool InvertXAxis = false;
        public bool InvertYAxis = false;
        public string WalkKey = "WASD";
        public string AttackKey = "RMB";
        public bool ServerCrosshairEnabled = false;
        public bool FpsEnabled = ClientGameplaySettings.DefaultFpsEnabled;
        public bool PingEnabled = ClientGameplaySettings.DefaultPingEnabled;
        public bool CameraShakeEnabled = true;

        public const string LanguageKey = "Settings.Language";
        public const string FullScreenIndexKey = "Settings.FullScreenIndex";
        public const string ResolutionIndexKey = "Settings.ResolutionIndex";
        public const string QualityIndexKey = "Settings.QualityIndex";
        public const string GammaKey = "Settings.Gamma";
        public const string TargetFrameRateKey = "Settings.TargetFrameRate";
        public const string VerticalSyncEnabledKey = "Settings.VerticalSyncEnabled";
        public const string FramePacingOverrideSavedKey = "Settings.FramePacingOverrideSaved";
        public const string MouseSensitivityKey = "Settings.MouseSensitivity";
        public const string InvertXAxisKey = "Settings.InvertXAxis";
        public const string InvertYAxisKey = "Settings.InvertYAxis";
        public const string WalkKeyKey = "Settings.WalkKey";
        public const string AttackKeyKey = "Settings.AttackKey";
        public const string CameraShakeEnabledKey = "Settings.CameraShakeEnabled";

        public static bool LoadStoredCameraShakeEnabled()
        {
            return PlayerPrefs.GetInt(CameraShakeEnabledKey, 1) == 1;
        }
        
        public void Load()
        {
            ApplyFramePacingDefaultsFromClientSettings();

            Language = ClientLanguageUtility.ToPreferenceValue(
                ClientLanguageUtility.Parse(PlayerPrefs.GetString(LanguageKey, Language)));
            FullScreenIndex = PlayerPrefs.GetInt(FullScreenIndexKey, FullScreenIndex);
            ResolutionIndex = PlayerPrefs.GetInt(ResolutionIndexKey, ResolutionIndex);
            QualityIndex = PlayerPrefs.GetInt(QualityIndexKey, QualityIndex);
            Gamma = PlayerPrefs.GetFloat(GammaKey, Gamma);
            TargetFrameRate = PlayerPrefs.GetInt(TargetFrameRateKey, TargetFrameRate);
            VerticalSyncEnabled = PlayerPrefs.GetInt(VerticalSyncEnabledKey, VerticalSyncEnabled ? 1 : 0) == 1;
            FramePacingOverrideSaved = PlayerPrefs.GetInt(
                FramePacingOverrideSavedKey,
                FramePacingOverrideSaved ? 1 : 0) == 1;

            UiVolume = PlayerPrefs.GetFloat(AudioManager.UIVol, UiVolume);
            MusicVolume = PlayerPrefs.GetFloat(AudioManager.MusicVol, MusicVolume);
            SfxVolume = PlayerPrefs.GetFloat(AudioManager.SfxVol, SfxVolume);
            CommanderVolume = PlayerPrefs.GetFloat(AudioManager.CommanderVol, CommanderVolume);

            MouseSensitivity = PlayerPrefs.GetFloat(MouseSensitivityKey, MouseSensitivity);
            GameplayMouseSensitivity = ClientGameplaySettings.GameplayMouseSensitivity;
            SniperMouseSensitivity = ClientGameplaySettings.SniperMouseSensitivity;
            DropdownScrollSensitivity = ClientDropdownScrollSettings.Load();
            InvertXAxis = PlayerPrefs.GetInt(InvertXAxisKey, InvertXAxis ? 1 : 0) == 1;
            InvertYAxis = PlayerPrefs.GetInt(InvertYAxisKey, InvertYAxis ? 1 : 0) == 1;
            WalkKey = PlayerPrefs.GetString(WalkKeyKey, WalkKey);
            AttackKey = PlayerPrefs.GetString(AttackKeyKey, AttackKey);
            ServerCrosshairEnabled = ClientGameplaySettings.ServerCrosshairEnabled;
            FpsEnabled = ClientGameplaySettings.FpsEnabled;
            PingEnabled = ClientGameplaySettings.PingEnabled;
            CameraShakeEnabled = LoadStoredCameraShakeEnabled();

            if (!FramePacingOverrideSaved || !ClientFramePacingSettings.IsSupportedTargetFrameRate(TargetFrameRate))
            {
                FramePacingOverrideSaved = false;
                ApplyFramePacingDefaultsFromClientSettings();
            }

            ValidateVideo();
            ValidateControls();
        }
        
        public void Save()
        {
            WriteGeneral();
            WriteVideo();
            WriteAudio();
            WriteControls();
            PlayerPrefs.Save();
        }

        private void WriteGeneral()
        {
            Language = ClientLanguageUtility.ToPreferenceValue(ClientLanguageUtility.Parse(Language));
            PlayerPrefs.SetString(LanguageKey, Language);
            ClientGameplaySettings.SetServerCrosshairEnabled(ServerCrosshairEnabled, false);
            ClientGameplaySettings.SetFpsEnabled(FpsEnabled);
            ClientGameplaySettings.SetPingEnabled(PingEnabled);
            PlayerPrefs.SetInt(CameraShakeEnabledKey, CameraShakeEnabled ? 1 : 0);
        }

        private void WriteVideo()
        {
            ValidateVideo();
            PlayerPrefs.SetInt(FullScreenIndexKey, FullScreenIndex);
            PlayerPrefs.SetInt(ResolutionIndexKey, ResolutionIndex);
            PlayerPrefs.SetInt(QualityIndexKey, QualityIndex);
            PlayerPrefs.SetFloat(GammaKey, Gamma);
            PlayerPrefs.SetInt(TargetFrameRateKey, TargetFrameRate);
            PlayerPrefs.SetInt(VerticalSyncEnabledKey, VerticalSyncEnabled ? 1 : 0);
            PlayerPrefs.SetInt(FramePacingOverrideSavedKey, FramePacingOverrideSaved ? 1 : 0);
        }

        private void WriteAudio()
        {
            PlayerPrefs.SetFloat(AudioManager.UIVol, Mathf.Clamp01(UiVolume));
            PlayerPrefs.SetFloat(AudioManager.MusicVol, Mathf.Clamp01(MusicVolume));
            PlayerPrefs.SetFloat(AudioManager.SfxVol, Mathf.Clamp01(SfxVolume));
            PlayerPrefs.SetFloat(AudioManager.CommanderVol, Mathf.Clamp01(CommanderVolume));
        }

        private void WriteControls()
        {
            ValidateControls();
            PlayerPrefs.SetFloat(MouseSensitivityKey, MouseSensitivity);
            ClientGameplaySettings.SetMouseSensitivities(GameplayMouseSensitivity, SniperMouseSensitivity, false);
            PlayerPrefs.SetFloat(
                ClientDropdownScrollSettings.PlayerPrefsKey,
                ClientDropdownScrollSettings.Clamp(DropdownScrollSensitivity));
            PlayerPrefs.SetInt(InvertXAxisKey, InvertXAxis ? 1 : 0);
            PlayerPrefs.SetInt(InvertYAxisKey, InvertYAxis ? 1 : 0);
            PlayerPrefs.SetString(WalkKeyKey, WalkKey ?? string.Empty);
            PlayerPrefs.SetString(AttackKeyKey, AttackKey ?? string.Empty);
        }

        public void SaveGeneral()
        {
            WriteGeneral();
            PlayerPrefs.Save();
        }

        public void SaveVideo()
        {
            FramePacingOverrideSaved = true;
            WriteVideo();
            PlayerPrefs.Save();
        }

        public void SaveAudio()
        {
            WriteAudio();
            PlayerPrefs.Save();
        }

        public void SaveControls()
        {
            WriteControls();
            PlayerPrefs.Save();
        }

        private void ValidateControls()
        {
            GameplayMouseSensitivity = ClientGameplaySettings.ClampMouseSensitivity(
                GameplayMouseSensitivity,
                ClientGameplaySettings.DefaultGameplayMouseSensitivity);
            SniperMouseSensitivity = ClientGameplaySettings.ClampMouseSensitivity(
                SniperMouseSensitivity,
                ClientGameplaySettings.DefaultSniperMouseSensitivity);
            DropdownScrollSensitivity = ClientDropdownScrollSettings.Clamp(DropdownScrollSensitivity);
        }

        private void ValidateVideo()
        {
            FullScreenIndex = ClientVideoSettings.NormalizeFullScreenModeIndex(FullScreenIndex);
            QualityIndex = ClientVideoSettings.ClampQualityIndex(QualityIndex);
            Gamma = ClientVideoSettings.ClampGamma(Gamma);
            TargetFrameRate = ClientFramePacingSettings.ClampTargetFrameRate(TargetFrameRate);
            VideoResolutionOptions.Refresh();
            ResolutionIndex = VideoResolutionOptions.ClampIndex(ResolutionIndex);
        }

        private void ApplyFramePacingDefaultsFromClientSettings()
        {
            ClientFramePacingSettings framePacing = ClientSettings.GetFramePacing();
            if (framePacing == null)
            {
                TargetFrameRate = ClientFramePacingSettings.DefaultTargetFrameRate;
                VerticalSyncEnabled = ClientFramePacingSettings.DefaultVerticalSyncEnabled;
                return;
            }

            TargetFrameRate = framePacing.targetFrameRate;
            VerticalSyncEnabled = framePacing.verticalSyncEnabled;
        }
    }
}
