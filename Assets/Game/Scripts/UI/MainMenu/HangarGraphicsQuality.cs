using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace RAV.Scripts.UI.MainMenu
{
    // Lives on RobotPlatform. The preview is disabled for matchmaking and gameplay.
    public sealed class HangarGraphicsQuality : MonoBehaviour
    {
        [SerializeField] private UniversalAdditionalCameraData previewCamera;
        [SerializeField] private Light keyLight;
        [SerializeField] private Light rimLight;
        [SerializeField] private Light fillLight;
        [SerializeField] private Light workshopLight;

        // Renderer 0 stays the gameplay default. Slot 1 is the indoor SSAO renderer.
        private const int IndoorRenderer = 1;
        private int _quality = -1;

        private void OnEnable() => Apply(QualitySettings.GetQualityLevel());

        private void LateUpdate()
        {
            int quality = QualitySettings.GetQualityLevel();
            if (quality != _quality)
                Apply(quality);
        }

        private void OnDisable()
        {
            if (previewCamera)
                previewCamera.SetRenderer(-1);
            _quality = -1;
        }

        private void Apply(int quality)
        {
            _quality = quality;
            bool high = quality >= 2;
            bool veryHigh = quality >= 3;
            previewCamera.SetRenderer(high ? IndoorRenderer : -1);
            Vector3 center = transform.position + Vector3.up * 2f;
            // Low URP has no additional lights. Use one unshadowed main light inside the roof.
            keyLight.type = quality == 0 ? LightType.Directional : LightType.Spot;
            keyLight.intensity = quality == 0 ? 1.45f : 96f;
            ConfigureBeam(keyLight, center, high, .85f);

            fillLight.enabled = quality > 0;
            // Broad workshop bounce keeps the doors and service equipment legible
            // without spending six shadow faces on another point source.
            fillLight.type = LightType.Directional;
            fillLight.transform.LookAt(center);
            fillLight.color = new Color(1f, .94f, .84f);
            fillLight.intensity = high ? .87f : 1f;
            rimLight.enabled = high;
            rimLight.type = LightType.Spot;
            rimLight.intensity = 84f;
            ConfigureBeam(rimLight, center, veryHigh, .8f);
            workshopLight.enabled = high;
        }

        private static void ConfigureBeam(Light light, Vector3 target, bool castShadows, float strength)
        {
            light.transform.LookAt(target);
            light.spotAngle = 102f;
            light.innerSpotAngle = 59f;
            light.shadows = castShadows ? LightShadows.Soft : LightShadows.None;
            light.shadowStrength = strength;
            light.shadowBias = .16f;
            light.shadowNormalBias = .25f;
            light.shadowNearPlane = .4f;
        }
    }
}
