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
        [SerializeField, Min(0)] private float mediumDistance = 90;
        [SerializeField, Range(0,1)] private float mediumDensity = 0.16f;
        [SerializeField, Min(0)] private float highDistance = 165;
        [SerializeField, Range(0,1)] private float highDensity = 0.19f;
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
                chunk.enabled = nearest < 280f && furthest > 92f;
            }
        }

        private void Apply()
        {
            _quality = QualitySettings.GetQualityLevel();
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                return;
            bool high = _quality >= 2;
            float distance = _quality == 0 ? 0 : high ? highDistance : mediumDistance;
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
            if (highDaylight) daylight.sharedProfile = high ? highDaylight : _mediumDaylight;
            if (sun)
            {
                if (_sunData && clouds)
                {
                    _sunData.lightCookieSize = high ? new Vector2(420, 310) : _originalCookieSize;
                    sun.cookie = high ? clouds : _originalCookie;
                }
                sun.intensity = high ? 3.35f : 2.25f;
                sun.color = high ? new Color(1f,.944f,.851f) : new Color(1f,.954f,.884f);
                sun.shadowStrength = high ? .87f : .77f;
                sun.transform.rotation = high ? Quaternion.Euler(31,-118,0) : new Quaternion(.2831936f,-.6333565f,.2195793f,.6858906f);
            }
            ApplyEnvironment(high);
            daylight.enabled = _quality > 0;
            daylight.weight = high ? 1f : 0.55f;
            ApplyCameraQuality(cameraData);
            foreach (var root in gameObject.scene.GetRootGameObjects())
            foreach (var terrain in root.GetComponentsInChildren<Terrain>(true))
            {
                if (!_terrainMaterials.ContainsKey(terrain))
                    _terrainMaterials.Add(terrain, terrain.materialTemplate);
                if (highTerrainMaterial)
                    terrain.materialTemplate = high ? highTerrainMaterial : _terrainMaterials[terrain];
                terrain.detailObjectDistance = distance;
                terrain.detailObjectDensity = _quality == 0 ? 0 : high ? highDensity : mediumDensity;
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
            camera.taaSettings.baseBlendFactor = .79f;
            camera.taaSettings.contrastAdaptiveSharpening = .27f;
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
            RenderSettings.fogColor = high ? new Color(.60f,.687f,.75f) : new Color(.9292453f,.95911235f,1f);
            RenderSettings.fogDensity = high ? .00072f : .0005f;
            RenderSettings.ambientMode = AmbientMode.Skybox;
            RenderSettings.ambientSkyColor = high ? new Color(.46f,.53f,.60f) : new Color(.212f,.227f,.259f);
            RenderSettings.ambientEquatorColor = high ? new Color(.31f,.34f,.32f) : new Color(.114f,.125f,.133f);
            RenderSettings.ambientGroundColor = high ? new Color(.19f,.16f,.12f) : new Color(.047f,.043f,.035f);
            RenderSettings.ambientIntensity = 1f;
            if (high)
            {
                var probe = new SphericalHarmonicsL2();
                probe.AddAmbientLight(new Color(.177f,.218f,.264f));
                probe.AddDirectionalLight(Vector3.up,new Color(.49f,.658f,.86f),.4f);
                probe.AddDirectionalLight(Vector3.down,new Color(.35f,.28f,.19f),.12f);
                RenderSettings.ambientProbe = probe;
            }
            else
                RenderSettings.ambientProbe = _savedEnvironments[active.handle].AmbientProbe;
        }
    }
}
