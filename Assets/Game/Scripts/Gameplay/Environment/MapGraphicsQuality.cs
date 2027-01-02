using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace RAV.Scripts.Gameplay.MapPresentation
{
    [DisallowMultipleComponent]
    public sealed class MapGraphicsQuality : MonoBehaviour
    {
        [SerializeField] private Volume daylight;
        [SerializeField] private UniversalAdditionalCameraData cameraData;
        [SerializeField, Min(0)] private float mediumDistance = 105;
        [SerializeField, Range(0,1)] private float mediumDensity = 0.17f;
        [SerializeField, Min(0)] private float highDistance = 165;
        [SerializeField, Range(0,1)] private float highDensity = 0.21f;
        [SerializeField, Min(0)] private float veryHighDistance = 205;
        [SerializeField, Range(0,1)] private float veryHighDensity = 0.34f;
        [SerializeField] private VolumeProfile veryHighDaylight;
        [SerializeField] private GameObject distantGrass;
        [SerializeField] private VolumeProfile highDaylight;
        [SerializeField] private Material highTerrainMaterial;
        [SerializeField] private Light sun;
        [SerializeField] private Material highSky;
        [SerializeField] private Material mediumSky;
        [SerializeField] private GameObject landscape;
        [SerializeField] private Renderer river;
        [SerializeField] private Material highRiver;
        [SerializeField] private Texture2D groundShade;
        [SerializeField] private Vector4 shadeBounds;
        [SerializeField] private Texture2D clouds;
        private UniversalAdditionalLightData _sunData;
        private Texture _originalCookie;
        private Vector2 _originalCookieSize;
        private Material _originalRiver;
        private VolumeProfile _mediumDaylight;
        private Material _mediumSky;
        private readonly System.Collections.Generic.Dictionary<Terrain, Material> _terrainMaterials = new();
        private Renderer[] _farChunks;
        private float _nextCull;
        private readonly System.Collections.Generic.Dictionary<int, EnvironmentState> _savedEnvironments = new();
        private int _quality = -1;
        private const int VeryHigh = 3;
        private static readonly int VeryHighId = Shader.PropertyToID("_RAV_MapVeryHigh");

        private struct EnvironmentState
        {
            public Material Sky;
            public bool Fog;
            public FogMode FogMode;
            public Color FogColor, AmbientSky, AmbientEquator, AmbientGround;
            public float FogDensity, AmbientIntensity;
            public AmbientMode AmbientMode;
            public SphericalHarmonicsL2 AmbientProbe;
            public static EnvironmentState Capture() => new EnvironmentState
            {
                Sky=RenderSettings.skybox, Fog=RenderSettings.fog, FogMode=RenderSettings.fogMode,
                FogColor=RenderSettings.fogColor, FogDensity=RenderSettings.fogDensity,
                AmbientMode=RenderSettings.ambientMode, AmbientSky=RenderSettings.ambientSkyColor,
                AmbientEquator=RenderSettings.ambientEquatorColor, AmbientGround=RenderSettings.ambientGroundColor,
                AmbientIntensity=RenderSettings.ambientIntensity, AmbientProbe=RenderSettings.ambientProbe
            };
            public void Restore()
            {
                RenderSettings.skybox=Sky;
                RenderSettings.fog=Fog;
                RenderSettings.fogMode=FogMode;
                RenderSettings.fogColor=FogColor;
                RenderSettings.fogDensity=FogDensity;
                RenderSettings.ambientMode=AmbientMode;
                RenderSettings.ambientSkyColor=AmbientSky;
                RenderSettings.ambientEquatorColor=AmbientEquator;
                RenderSettings.ambientGroundColor=AmbientGround;
                RenderSettings.ambientIntensity=AmbientIntensity;
                RenderSettings.ambientProbe=AmbientProbe;
            }
        }

        private void OnEnable()
        {
            _quality = -1;
            UnityEngine.SceneManagement.SceneManager.activeSceneChanged += OnActiveSceneChanged;
        }
        private void OnDisable()
        {
            UnityEngine.SceneManagement.SceneManager.activeSceneChanged -= OnActiveSceneChanged;
            foreach(var pair in _terrainMaterials)
                if(pair.Key) pair.Key.materialTemplate=pair.Value;
            _terrainMaterials.Clear();
            if (_quality >= 0 && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
                Shader.SetGlobalFloat(VeryHighId, 0f);
            if (landscape) landscape.SetActive(false);
            if (river && _originalRiver) river.sharedMaterial = _originalRiver;
            if (_sunData && sun)
            {
                sun.cookie = _originalCookie;
                _sunData.lightCookieSize = _originalCookieSize;
            }
            int handle=UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle;
            if (_savedEnvironments.TryGetValue(handle,out var environment))
                environment.Restore();
            _savedEnvironments.Clear();
        }
        private void Start()
        {
            _mediumDaylight = daylight.sharedProfile;
            _mediumSky = mediumSky ? mediumSky : RenderSettings.skybox;
            if (river) _originalRiver = river.sharedMaterial;
            if (sun && sun.TryGetComponent(out _sunData))
            {
                _originalCookie = sun.cookie;
                _originalCookieSize = _sunData.lightCookieSize;
            }
            if (distantGrass)
                _farChunks = distantGrass.GetComponentsInChildren<Renderer>(true);
            Apply();
        }
        private void LateUpdate()
        {
            if (_quality != QualitySettings.GetQualityLevel())
                Apply();
            if (_quality >= 2 && Time.unscaledTime >= _nextCull)
                CullDistantGrass();
        }

        private void CullDistantGrass()
        {
            _nextCull = Time.unscaledTime + .075f;
            if (_farChunks == null) return;
            var camera = cameraData ? cameraData.GetComponent<Camera>() : null;
            if (!camera || !camera.isActiveAndEnabled) camera = Camera.main;
            if (!camera) return;
            var eye = camera.transform.position;
            foreach (var chunk in _farChunks)
            {
                if (!chunk) continue;
                Bounds bounds = chunk.bounds;
                float nearest = Vector3.Distance(eye,bounds.ClosestPoint(eye));
                float furthest = Vector3.Distance(eye,bounds.center)+bounds.extents.magnitude;
                chunk.enabled = _quality == VeryHigh
                    ? nearest < 355f && furthest > 125f
                    : nearest < 280f && furthest > 92f;
            }
        }

        private void Apply()
        {
            _quality = QualitySettings.GetQualityLevel();
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                return;
            bool high = _quality >= 2;
            bool veryHigh = _quality == VeryHigh;
            var (distance, density) = _quality switch
            {
                VeryHigh => (veryHighDistance, veryHighDensity),
                2 => (highDistance, highDensity),
                1 => (mediumDistance, mediumDensity),
                _ => (0f, 0f)
            };
            Shader.SetGlobalFloat(VeryHighId, veryHigh ? 1f : 0f);
            Shader.SetGlobalFloat("_RAV_MapGrassRange", distance);
            Shader.SetGlobalVector("_RAV_MapGrassFade", high ? new Vector4(.70f,.82f,.93f,.99f) : new Vector4(.48f,.64f,.87f,.96f));
            if (distantGrass) distantGrass.SetActive(high);
            if (landscape) landscape.SetActive(high);
            if (river && highRiver) river.sharedMaterial = high ? highRiver : _originalRiver;
            if (high && groundShade)
            {
                Shader.SetGlobalTexture("_RAV_GroundShade", groundShade);
                Shader.SetGlobalVector("_RAV_ShadeBounds", shadeBounds);
            }
            if (high) CullDistantGrass();
            daylight.sharedProfile = veryHigh && veryHighDaylight ? veryHighDaylight
                : high && highDaylight ? highDaylight : _mediumDaylight;
            if (sun)
            {
                if (_sunData && clouds)
                {
                    _sunData.lightCookieSize = high ? new Vector2(420, 310) : _originalCookieSize;
                    sun.cookie = high ? clouds : _originalCookie;
                }
                // Keep the sun azimuth aligned with the baked canopy mask on every tier.
                sun.transform.rotation = Quaternion.Euler(veryHigh ? 28f : 31f, -118f, 0f);
                sun.intensity = _quality switch { VeryHigh => 3.38f, 2 => 3.14f, 1 => 2.52f, _ => 1.72f };
                sun.color = veryHigh ? new Color(1f,.944f,.832f) : new Color(1f,.948f,.859f);
                sun.shadowStrength = veryHigh ? .87f : high ? .84f : .76f;
            }
            ApplyEnvironment(high);
            daylight.enabled = _quality > 0;
            daylight.weight = high ? 1f : 0.82f;
            ApplyCameraQuality(cameraData);
            foreach (var root in gameObject.scene.GetRootGameObjects())
            foreach (var terrain in root.GetComponentsInChildren<Terrain>(true))
            {
                if (!_terrainMaterials.ContainsKey(terrain))
                    _terrainMaterials.Add(terrain, terrain.materialTemplate);
                if (highTerrainMaterial)
                    terrain.materialTemplate = high ? highTerrainMaterial : _terrainMaterials[terrain];
                terrain.detailObjectDistance = distance;
                terrain.detailObjectDensity = density;
            }
        }

        private void ApplyCameraQuality(UniversalAdditionalCameraData camera)
        {
            camera.renderPostProcessing = _quality > 0;
            if (_quality < 2)
            {
                camera.antialiasing = _quality == 1 ? AntialiasingMode.FastApproximateAntialiasing : AntialiasingMode.None;
                return;
            }

            camera.antialiasing = AntialiasingMode.TemporalAntiAliasing;
            bool veryHigh = _quality == VeryHigh;
            camera.taaSettings.quality = veryHigh ? TemporalAAQuality.VeryHigh : TemporalAAQuality.High;
            camera.taaSettings.baseBlendFactor = veryHigh ? .51f : .62f;
            camera.taaSettings.contrastAdaptiveSharpening = veryHigh ? .43f : .34f;
            camera.resetHistory = true;
        }

        private void OnActiveSceneChanged(UnityEngine.SceneManagement.Scene previous, UnityEngine.SceneManagement.Scene current)
        {
            if (_quality >= 0)
                ApplyEnvironment(_quality >= 2);
        }

        private void ApplyEnvironment(bool high)
        {
            if (!highSky || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            var active=UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            // FishNet loads Map additively and may keep Client as the active scene.
            if(active!=gameObject.scene && active.name!="Client")return;
            if(!_savedEnvironments.ContainsKey(active.handle))
                _savedEnvironments.Add(active.handle,EnvironmentState.Capture());
            RenderSettings.skybox = high ? highSky : _mediumSky;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            bool veryHigh = _quality == VeryHigh;
            RenderSettings.fogColor = high ? new Color(.675f,.733f,.778f) : new Color(.655f,.713f,.766f);
            // Sunlit air integrates the first 210 m in the Very High renderer.
            RenderSettings.fogDensity = veryHigh ? .00072f : high ? .00086f : .00081f;
            RenderSettings.ambientMode = AmbientMode.Skybox;
            RenderSettings.ambientIntensity = 1f;
            var probe = new SphericalHarmonicsL2();
            float sky = veryHigh ? .43f : high ? .4f : .35f;
            probe.AddAmbientLight(veryHigh ? new Color(.241f,.268f,.304f) : new Color(.245f,.272f,.305f));
            probe.AddDirectionalLight(Vector3.up, new Color(.51f,.69f,.88f), sky);
            probe.AddDirectionalLight(Vector3.down, new Color(.55f,.46f,.32f), high ? .42f : .32f);
            // Broad sky fill on the side facing away from the sun. No extra shadow pass.
            if (sun)
            {
                var fill = Vector3.ProjectOnPlane(sun.transform.forward, Vector3.up).normalized;
                probe.AddDirectionalLight(fill, new Color(.74f, .82f, .94f), high ? .32f : .25f);
            }
            RenderSettings.ambientProbe = probe;
        }
    }
}
