using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace RAV.Scripts.UI.Settings
{
    public static class ClientDropdownScrollSettings
    {
        public const string PlayerPrefsKey = "Settings.DropdownScrollSensitivity";
        public const float DefaultSensitivity = 20f;
        public const float MinSensitivity = 1f;
        public const float MaxSensitivity = 50f;

        private static bool _sceneLoadHookRegistered;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Initialize()
        {
            if (!_sceneLoadHookRegistered)
            {
                SceneManager.sceneLoaded += OnSceneLoaded;
                _sceneLoadHookRegistered = true;
            }

            ApplyToLoadedDropdowns();
        }

        public static float Load()
        {
            return Clamp(PlayerPrefs.GetFloat(PlayerPrefsKey, DefaultSensitivity));
        }

        public static float Clamp(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
            {
                return DefaultSensitivity;
            }

            return Mathf.Clamp(value, MinSensitivity, MaxSensitivity);
        }

        public static void Set(float value, bool save = true)
        {
            float clampedValue = Clamp(value);
            PlayerPrefs.SetFloat(PlayerPrefsKey, clampedValue);

            if (save)
            {
                PlayerPrefs.Save();
            }

            ApplyToLoadedDropdowns(clampedValue);
        }

        public static void ApplyToLoadedDropdowns()
        {
            ApplyToLoadedDropdowns(Load());
        }

        public static void ApplyToLoadedDropdowns(float value)
        {
            float clampedValue = Clamp(value);
            TMP_Dropdown[] dropdowns = Resources.FindObjectsOfTypeAll<TMP_Dropdown>();

            foreach (TMP_Dropdown dropdown in dropdowns)
            {
                if (dropdown == null || !dropdown.gameObject.scene.IsValid() || dropdown.template == null)
                {
                    continue;
                }

                ScrollRect scrollRect = dropdown.template.GetComponent<ScrollRect>();
                if (scrollRect != null)
                {
                    scrollRect.scrollSensitivity = clampedValue;
                }
            }
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            ApplyToLoadedDropdowns();
        }
    }
}
