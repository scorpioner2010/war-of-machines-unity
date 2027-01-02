using System;
using RAV.Scripts.Client;
using RAV.Scripts.Diagnostics;
using RAV.Scripts.Gameplay.Robots;
using UnityEngine;
using UnityEngine.Rendering;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
using Unity.Profiling;
#endif

public interface IDamageable
{
    void ApplyDamage(int amount, Vector3 hitPoint, Vector3 hitNormal);
}

[Serializable]
public class ProjectileVisualSettings
{
    [Header("Projectile Glow")]
    public bool applyProjectileMaterialProperties = true;
    public bool overrideProjectileMaterial = true;
    public Material projectileMaterial;
    [ColorUsage(false, true)] public Color projectileBaseColor = new Color(1f, 0.96f, 0.86f, 1f);
    [ColorUsage(false, true)] public Color projectileEmissionColor = new Color(1f, 0.92f, 0.76f, 1f);
    [Min(0f)] public float projectileEmissionIntensity = 5f;

    [Header("Tracer")]
    public bool tracerEnabled = true;
    public TrailRenderer tracerRenderer;
    public Material tracerMaterial;
    [Min(0.01f)] public float tracerLifetime = 0.425f;
    [Min(0.001f)] public float tracerStartWidth = 0.07f;
    [Min(0f)] public float tracerEndWidth = 0.012f;
    public bool useTracerWidthCurve = true;
    [Min(0.001f)] public float tracerWidthMultiplier = 0.07f;
    public AnimationCurve tracerWidthCurve = CreateDefaultWidthCurve();
    [Min(0.001f)] public float tracerMinVertexDistance = 0.08f;
    [Range(0, 8)] public int tracerCornerVertices;
    [Range(0, 8)] public int tracerCapVertices;
    public LineAlignment tracerAlignment = LineAlignment.View;
    public LineTextureMode tracerTextureMode = LineTextureMode.Stretch;
    public ShadowCastingMode tracerShadowCastingMode = ShadowCastingMode.Off;
    public bool tracerReceiveShadows;
    public bool tracerGenerateLightingData;
    public bool tracerAllowOcclusionWhenDynamic;
    public Gradient tracerGradient = CreateDefaultTracerGradient();

    public void Validate()
    {
        projectileBaseColor = ClampHdrColor(projectileBaseColor, new Color(1f, 0.96f, 0.86f, 1f));
        projectileEmissionColor = ClampHdrColor(projectileEmissionColor, new Color(1f, 0.92f, 0.76f, 1f));
        projectileEmissionIntensity = ClampFinite(projectileEmissionIntensity, 0f, 5f);
        tracerLifetime = ClampFinite(tracerLifetime, 0.01f, 0.425f);
        tracerStartWidth = ClampFinite(tracerStartWidth, 0.001f, 0.07f);
        tracerEndWidth = ClampFinite(tracerEndWidth, 0f, 0.012f);
        if (tracerEndWidth > tracerStartWidth)
        {
            tracerEndWidth = tracerStartWidth;
        }

        tracerWidthMultiplier = ClampFinite(tracerWidthMultiplier, 0.001f, tracerStartWidth);
        tracerMinVertexDistance = ClampFinite(tracerMinVertexDistance, 0.001f, 0.08f);
        tracerCornerVertices = Mathf.Clamp(tracerCornerVertices, 0, 8);
        tracerCapVertices = Mathf.Clamp(tracerCapVertices, 0, 8);

        if (tracerGradient == null)
        {
            tracerGradient = CreateDefaultTracerGradient();
        }

        if (tracerWidthCurve == null || tracerWidthCurve.length == 0)
        {
            tracerWidthCurve = CreateDefaultWidthCurve();
        }
    }

    private static Gradient CreateDefaultTracerGradient()
    {
        Gradient gradient = new Gradient();
        GradientColorKey[] colors =
        {
            new GradientColorKey(new Color(1f, 0.96f, 0.85f, 1f), 0f),
            new GradientColorKey(new Color(1f, 0.88f, 0.69f, 1f), 0.55f),
            new GradientColorKey(new Color(1f, 0.79f, 0.54f, 1f), 1f)
        };
        GradientAlphaKey[] alphas =
        {
            new GradientAlphaKey(0.42f, 0f),
            new GradientAlphaKey(0.18f, 0.55f),
            new GradientAlphaKey(0f, 1f)
        };
        gradient.SetKeys(colors, alphas);
        return gradient;
    }

    private static AnimationCurve CreateDefaultWidthCurve()
    {
        return new AnimationCurve(
            new Keyframe(0f, 1f),
            new Keyframe(0.35f, 0.35f),
            new Keyframe(1f, 0.12f));
    }

    private static Color ClampHdrColor(Color value, Color fallback)
    {
        if (!IsFinite(value.r) || !IsFinite(value.g) || !IsFinite(value.b) || !IsFinite(value.a))
        {
            return fallback;
        }

        return new Color(
            Mathf.Max(0f, value.r),
            Mathf.Max(0f, value.g),
            Mathf.Max(0f, value.b),
            Mathf.Clamp01(value.a));
    }

    private static float ClampFinite(float value, float minValue, float fallback)
    {
        if (float.IsNaN(value) || float.IsInfinity(value))
        {
            if (float.IsNaN(fallback) || float.IsInfinity(fallback))
            {
                return minValue;
            }

            return Mathf.Max(minValue, fallback);
        }

        return Mathf.Max(minValue, value);
    }

    private static bool IsFinite(float value)
    {
        return !float.IsNaN(value) && !float.IsInfinity(value);
    }
}

public class Projectile : MonoBehaviour
{
    private const int CollisionBufferSize = 128;
    private const int EmbeddedCollisionBufferSize = 128;
    private const int TravelDistanceSamples = 12;
    private const float CollisionCastPadding = 0.01f;
    private const float MinLifetime = 0.01f;
    private const float PredictedWorldImpactDedupDistance = 2f;
    private const int NoNetworkObjectId = -1;
    private const string DefaultLayerName = "Default";
    private const string GroundLayerName = "Ground";
    private const string ObstacleLayerName = "Obstacle";

    private static readonly RaycastHit[] CollisionBuffer = new RaycastHit[CollisionBufferSize];
    private static readonly Collider[] EmbeddedCollisionBuffer = new Collider[EmbeddedCollisionBufferSize];
    private static int _defaultLayer = -1;
    private static int _groundLayer = -1;
    private static int _obstacleLayer = -1;
    private static bool _layersInitialized;
    private static readonly int BaseColorPropertyId = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorPropertyId = Shader.PropertyToID("_Color");
    private static readonly int EmissionColorPropertyId = Shader.PropertyToID("_EmissionColor");

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    private static readonly ProfilerMarker UpdateMarker = new ProfilerMarker("Projectile.Update");
    private static readonly ProfilerMarker ReleaseMarker = new ProfilerMarker("Projectile.Release");
#endif

    public LayerMask hitMask = ~0;
    public float hitRadius = 0.05f;
    public int damage = 40;
    public PooledImpactFx robotImpactFxPrefab;
    public PooledImpactFx groundImpactFxPrefab;

    public PooledImpactFx GetImpactFxPrefab(VehicleRoot impactTarget)
    {
        return impactTarget != null ? robotImpactFxPrefab : groundImpactFxPrefab;
    }

    [Header("Projectile Visuals")]
    [SerializeField] private ProjectileVisualSettings visualSettings = new ProjectileVisualSettings();
    [SerializeField] private Rigidbody projectileRigidbody;
    [SerializeField] private Renderer[] projectileRenderers = Array.Empty<Renderer>();
    [SerializeField] private ParticleSystem[] projectileParticles = Array.Empty<ParticleSystem>();
    [SerializeField] private Collider[] projectileColliders = Array.Empty<Collider>();

    [Header("Debug")]
    public bool debugDrawTrajectory;
    public bool debugDrawSweepSegment;
    public bool debugDrawCollisionRadius;
    public bool debugDrawHitPoint;
    public bool debugDrawVelocityDirection;
    public bool debugBallisticTrajectory;
    [Min(0.1f)] public float debugTrajectorySeconds = 3f;
    [Range(4, 96)] public int debugTrajectorySteps = 32;
    [Min(0f)] public float debugDrawDuration = 0.05f;
    [Min(0f)] public float debugHitDrawDuration = 2f;

    private Vector3 _origin;
    private Vector3 _initialVelocity;
    private Vector3 _gravity;
    private Vector3 _previousPosition;
    private Vector3 _currentVelocity;
    private Vector3 _lastHitPoint;
    private Vector3 _lastHitNormal = Vector3.up;
    private Vector3 _debugAimPoint;
    private Vector3 _debugInitialDirection;

    private float _elapsedTime;
    private float _maxLifetime;
    private float _maxDistance;
    private float _travelledDistance;
    private float _collisionRadius;
    private float _pendingAuthoritativeCatchupTime;
    private float _debugGravityValue;
    private float _debugEstimatedDrop;

    private bool _initialized;
    private bool _authoritative;
    private bool _visualsEnabled = true;
    private bool _liveCollisionEnabled;
    private bool _initialEmbeddedCollisionChecked;
    private bool _resolvedTargetHandled;
    private bool _hasLastHitPoint;
    private bool _hasDebugAimPoint;
    private bool _debugUsedBallisticCompensation;
    private bool _debugBallisticSolutionFound;
    private bool _predictedImpactPlayed;

    private Transform _ignoredRoot;
    private Action<RaycastHit, Vector3> _onAuthoritativeLiveHit;
    private Action _onAuthoritativeLiveMiss;
    private Rigidbody _cachedRigidbody;
    private Renderer[] _cachedRenderers;
    private ParticleSystem[] _cachedParticles;
    private Collider[] _cachedColliders;
    private TrailRenderer _trailRenderer;
    private AnimationCurve _clientTracerWidthCurve;
    private Gradient _clientTracerGradient;
    private MaterialPropertyBlock _projectilePropertyBlock;
    private MaterialPropertyBlock _tracerPropertyBlock;
    private float _clientTracerStartWidth;
    private float _clientTracerEndWidth;
    private Color _clientTracerTailColor;
    private Color _clientTracerHeadColor;
    private float _clientTracerOpacity;
    private float _clientTracerFadeMidpoint;
    private float _clientTracerMidOpacityMultiplier;
    private bool _componentCacheBuilt;
    private bool _tracerConfigured;
    private bool _waitingForTrailFade;
    private bool _waitingForAuthoritativeResolution;
    private bool _pendingResolvedImpact;
    private bool _clientTracerWidthConfigured;
    private bool _clientTracerGradientConfigured;
    private float _trailReleaseTime;
    private float _normalTrailTime;
    private bool _lethalTrail;

    public void ExtendLethalTracer()
    {
        if (!_visualsEnabled || !_tracerConfigured || !_trailRenderer) return;
        _lethalTrail = true;
        _trailRenderer.time = _normalTrailTime * 2f;
    }
    private int _clientShotId;
    private int _predictedImpactTargetObjectId = NoNetworkObjectId;
    private Vector3 _pendingImpactPoint;
    private Vector3 _pendingImpactNormal;
    private int _pendingImpactTargetObjectId = NoNetworkObjectId;
    private Transform _pendingImpactAttachmentParent;
    private VehicleRoot _pendingImpactTarget;
    private float _pendingImpactTime;

    public Vector3 Origin => _origin;
    public Vector3 InitialVelocity => _initialVelocity;
    public Vector3 Gravity => _gravity;
    public float ElapsedTime => _elapsedTime;
    public float TravelledDistance => _travelledDistance;

    public bool MatchesClientShot(int shotId)
    {
        return _clientShotId == shotId && gameObject.activeInHierarchy;
    }

    private void Awake()
    {
        ValidateVisualSettings();
        EnsureComponentCache();
    }

    private void OnValidate()
    {
        ValidateVisualSettings();
    }

    private void ValidateVisualSettings()
    {
        if (visualSettings == null)
        {
            visualSettings = new ProjectileVisualSettings();
        }

        visualSettings.Validate();
    }

    private void OnEnable()
    {
        DiagnosticsRuntimeCounters.RegisterProjectile();
    }

    private void OnDisable()
    {
        DiagnosticsRuntimeCounters.UnregisterProjectile();
    }
    public bool IsAuthoritative => _authoritative;

    public void ApplyClientVisualSettings(ClientProjectileVisualSettings settings)
    {
        if (settings != null)
        {
            settings.Validate();
        }

        ValidateVisualSettings();
        EnsureComponentCache();
        ApplyProjectileMaterial(visualSettings, settings);
        ConfigureTracer(visualSettings, settings);
    }

    public void SetVisualsEnabled(bool enabled)
    {
        _visualsEnabled = enabled;

        EnsureComponentCache();
        for (int i = 0; i < _cachedRenderers.Length; i++)
        {
            Renderer cachedRenderer = _cachedRenderers[i];
            if (cachedRenderer != null && cachedRenderer != _trailRenderer)
            {
                cachedRenderer.enabled = enabled;
            }
        }

        for (int i = 0; i < _cachedParticles.Length; i++)
        {
            ParticleSystem particle = _cachedParticles[i];
            if (particle == null)
            {
                continue;
            }

            if (enabled)
            {
                particle.Play();
            }
            else
            {
                particle.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
        }

        SetTracerVisible(enabled && _tracerConfigured);
    }

    private void ApplyProjectileMaterial(ProjectileVisualSettings projectileVisuals, ClientProjectileVisualSettings clientSettings)
    {
        if (projectileVisuals == null)
        {
            return;
        }

        Material material = projectileVisuals.projectileMaterial;
        bool useClientFallbackMaterial = material == null
                                         && clientSettings != null
                                         && clientSettings.overrideProjectileMaterial
                                         && clientSettings.projectileMaterial != null;
        if (useClientFallbackMaterial)
        {
            material = clientSettings.projectileMaterial;
        }

        bool shouldOverrideMaterial = material != null
                                      && (projectileVisuals.overrideProjectileMaterial || useClientFallbackMaterial);

        if (!projectileVisuals.applyProjectileMaterialProperties && !shouldOverrideMaterial)
        {
            return;
        }

        Color emission = projectileVisuals.projectileEmissionColor * Mathf.Max(0f, projectileVisuals.projectileEmissionIntensity);
        emission.a = projectileVisuals.projectileEmissionColor.a;

        if (_projectilePropertyBlock == null)
        {
            _projectilePropertyBlock = new MaterialPropertyBlock();
        }

        _projectilePropertyBlock.Clear();
        _projectilePropertyBlock.SetColor(BaseColorPropertyId, projectileVisuals.projectileBaseColor);
        _projectilePropertyBlock.SetColor(ColorPropertyId, projectileVisuals.projectileBaseColor);
        _projectilePropertyBlock.SetColor(EmissionColorPropertyId, emission);

        for (int i = 0; i < _cachedRenderers.Length; i++)
        {
            Renderer cachedRenderer = _cachedRenderers[i];
            if (cachedRenderer == null || cachedRenderer == _trailRenderer || cachedRenderer is ParticleSystemRenderer)
            {
                continue;
            }

            if (shouldOverrideMaterial)
            {
                cachedRenderer.sharedMaterial = material;
            }

            if (projectileVisuals.applyProjectileMaterialProperties)
            {
                cachedRenderer.SetPropertyBlock(_projectilePropertyBlock);
            }
        }
    }

    private void ConfigureTracer(ProjectileVisualSettings projectileVisuals, ClientProjectileVisualSettings clientSettings)
    {
        if (projectileVisuals == null || !projectileVisuals.tracerEnabled || (clientSettings != null && !clientSettings.tracerEnabled))
        {
            DisableTracer();
            return;
        }

        EnsureTrailRendererReference(projectileVisuals);
        if (_trailRenderer == null)
        {
            _tracerConfigured = false;
            return;
        }

        _tracerConfigured = true;
        _trailRenderer.sharedMaterial = ResolveTracerMaterial(projectileVisuals, clientSettings);
        _normalTrailTime = clientSettings != null ? clientSettings.tracerLifetime : projectileVisuals.tracerLifetime;
        _trailRenderer.time = _normalTrailTime;
        ApplyTracerWidth(projectileVisuals, clientSettings);
        _trailRenderer.minVertexDistance = clientSettings != null ? clientSettings.tracerMinVertexDistance : projectileVisuals.tracerMinVertexDistance;
        _trailRenderer.numCornerVertices = clientSettings != null ? clientSettings.tracerCornerVertices : projectileVisuals.tracerCornerVertices;
        _trailRenderer.numCapVertices = clientSettings != null ? clientSettings.tracerCapVertices : projectileVisuals.tracerCapVertices;
        _trailRenderer.alignment = projectileVisuals.tracerAlignment;
        _trailRenderer.textureMode = projectileVisuals.tracerTextureMode;
        _trailRenderer.shadowCastingMode = projectileVisuals.tracerShadowCastingMode;
        _trailRenderer.receiveShadows = projectileVisuals.tracerReceiveShadows;
        _trailRenderer.generateLightingData = projectileVisuals.tracerGenerateLightingData;
        _trailRenderer.allowOcclusionWhenDynamic = projectileVisuals.tracerAllowOcclusionWhenDynamic;
        _trailRenderer.autodestruct = false;
        _trailRenderer.colorGradient = ResolveTracerGradient(projectileVisuals, clientSettings);
        ApplyTracerMaterialProperties(clientSettings);
        SetTracerVisible(_visualsEnabled && _initialized);
    }

    private void EnsureTrailRendererReference(ProjectileVisualSettings projectileVisuals)
    {
        if (projectileVisuals == null)
        {
            return;
        }

        if (_trailRenderer == projectileVisuals.tracerRenderer)
        {
            return;
        }

        _trailRenderer = projectileVisuals.tracerRenderer;
    }

    private Material ResolveTracerMaterial(ProjectileVisualSettings projectileVisuals, ClientProjectileVisualSettings clientSettings)
    {
        if (projectileVisuals.tracerMaterial != null)
        {
            return projectileVisuals.tracerMaterial;
        }

        if (clientSettings != null && clientSettings.tracerMaterial != null)
        {
            return clientSettings.tracerMaterial;
        }

        if (projectileVisuals.projectileMaterial != null)
        {
            return projectileVisuals.projectileMaterial;
        }

        return clientSettings != null ? clientSettings.projectileMaterial : null;
    }

    private void ApplyTracerWidth(ProjectileVisualSettings projectileVisuals, ClientProjectileVisualSettings clientSettings)
    {
        if (clientSettings != null)
        {
            ApplyClientTracerWidth(clientSettings);
            return;
        }

        if (projectileVisuals.useTracerWidthCurve
            && projectileVisuals.tracerWidthCurve != null
            && projectileVisuals.tracerWidthCurve.length > 0)
        {
            _trailRenderer.widthCurve = projectileVisuals.tracerWidthCurve;
            _trailRenderer.widthMultiplier = projectileVisuals.tracerWidthMultiplier;
            return;
        }

        _trailRenderer.widthMultiplier = 1f;
        _trailRenderer.startWidth = projectileVisuals.tracerStartWidth;
        _trailRenderer.endWidth = projectileVisuals.tracerEndWidth;
    }

    private void ApplyClientTracerWidth(ClientProjectileVisualSettings clientSettings)
    {
        float headWidth = clientSettings.tracerStartWidth;
        float tailWidth = clientSettings.tracerEndWidth;

        if (_clientTracerWidthCurve == null)
        {
            _clientTracerWidthCurve = new AnimationCurve();
        }

        if (!_clientTracerWidthConfigured
            || _clientTracerStartWidth != headWidth
            || _clientTracerEndWidth != tailWidth)
        {
            Keyframe[] widthKeys =
            {
                new Keyframe(0f, headWidth),
                new Keyframe(1f, tailWidth)
            };

            _clientTracerWidthCurve.keys = widthKeys;
            _clientTracerStartWidth = headWidth;
            _clientTracerEndWidth = tailWidth;
            _clientTracerWidthConfigured = true;
        }

        _trailRenderer.widthMultiplier = 1f;
        _trailRenderer.widthCurve = _clientTracerWidthCurve;
    }

    private Gradient ResolveTracerGradient(ProjectileVisualSettings projectileVisuals, ClientProjectileVisualSettings clientSettings)
    {
        if (clientSettings == null)
        {
            return projectileVisuals.tracerGradient;
        }

        if (_clientTracerGradient == null)
        {
            _clientTracerGradient = new Gradient();
        }

        if (!_clientTracerGradientConfigured
            || _clientTracerTailColor != clientSettings.tracerTailColor
            || _clientTracerHeadColor != clientSettings.tracerHeadColor
            || _clientTracerOpacity != clientSettings.tracerOpacity
            || _clientTracerFadeMidpoint != clientSettings.tracerFadeMidpoint
            || _clientTracerMidOpacityMultiplier != clientSettings.tracerMidOpacityMultiplier)
        {
            Color tailColor = clientSettings.tracerTailColor;
            Color headColor = clientSettings.tracerHeadColor;
            float opacity = clientSettings.tracerOpacity;
            float fadeMidpoint = clientSettings.tracerFadeMidpoint;
            float midOpacityMultiplier = clientSettings.tracerMidOpacityMultiplier;
            Color midColor = Color.Lerp(headColor, tailColor, fadeMidpoint);

            GradientColorKey[] colors =
            {
                new GradientColorKey(headColor, 0f),
                new GradientColorKey(midColor, fadeMidpoint),
                new GradientColorKey(tailColor, 1f)
            };
            GradientAlphaKey[] alphas =
            {
                new GradientAlphaKey(headColor.a * opacity, 0f),
                new GradientAlphaKey(headColor.a * opacity * midOpacityMultiplier, fadeMidpoint),
                new GradientAlphaKey(tailColor.a * opacity, 1f)
            };

            _clientTracerGradient.SetKeys(colors, alphas);
            _clientTracerTailColor = tailColor;
            _clientTracerHeadColor = headColor;
            _clientTracerOpacity = opacity;
            _clientTracerFadeMidpoint = fadeMidpoint;
            _clientTracerMidOpacityMultiplier = midOpacityMultiplier;
            _clientTracerGradientConfigured = true;
        }

        return _clientTracerGradient;
    }

    private void ApplyTracerMaterialProperties(ClientProjectileVisualSettings clientSettings)
    {
        if (_trailRenderer == null)
        {
            return;
        }

        if (clientSettings == null)
        {
            if (_tracerPropertyBlock != null)
            {
                _trailRenderer.SetPropertyBlock(null);
            }

            return;
        }

        if (_tracerPropertyBlock == null)
        {
            _tracerPropertyBlock = new MaterialPropertyBlock();
        }

        Color materialColor = clientSettings.tracerHeadColor;
        materialColor.a = clientSettings.tracerMaterialAlpha;

        Color emission = clientSettings.tracerEmissionColor * Mathf.Max(0f, clientSettings.tracerEmissionIntensity);
        emission.a = clientSettings.tracerEmissionColor.a;

        _tracerPropertyBlock.Clear();
        _tracerPropertyBlock.SetColor(BaseColorPropertyId, materialColor);
        _tracerPropertyBlock.SetColor(ColorPropertyId, materialColor);
        _tracerPropertyBlock.SetColor(EmissionColorPropertyId, emission);
        _trailRenderer.SetPropertyBlock(_tracerPropertyBlock);
    }

    private void SetTracerVisible(bool visible)
    {
        if (_trailRenderer == null)
        {
            return;
        }

        bool enabled = visible && _tracerConfigured;
        _trailRenderer.enabled = enabled;
        _trailRenderer.emitting = enabled && _initialized && !_waitingForTrailFade;
        if (!enabled)
        {
            _trailRenderer.Clear();
        }
    }

    private void DisableTracer()
    {
        _tracerConfigured = false;
        if (_trailRenderer == null)
        {
            return;
        }

        _trailRenderer.emitting = false;
        _trailRenderer.enabled = false;
        _trailRenderer.Clear();
    }

    public void Init(
        Vector3 origin,
        Vector3 initialVelocity,
        Vector3 gravity,
        float maxLifetime,
        float maxDistance,
        float collisionRadius,
        float passedTime = 0f,
        bool authoritative = false)
    {
        _origin = BallisticProjectileMath.IsFinite(origin) ? origin : transform.position;
        _initialVelocity = BallisticProjectileMath.IsFinite(initialVelocity) ? initialVelocity : Vector3.zero;
        _gravity = BallisticProjectileMath.IsFinite(gravity) ? gravity : Vector3.zero;
        _maxLifetime = Mathf.Max(MinLifetime, maxLifetime);
        _maxDistance = Mathf.Max(0f, maxDistance);
        _collisionRadius = Mathf.Max(0f, collisionRadius);
        hitRadius = _collisionRadius;

        _authoritative = authoritative;
        _liveCollisionEnabled = false;
        _initialEmbeddedCollisionChecked = false;
        _resolvedTargetHandled = false;
        _hasLastHitPoint = false;
        _predictedImpactPlayed = false;
        _predictedImpactTargetObjectId = NoNetworkObjectId;
        _waitingForTrailFade = false;
        _waitingForAuthoritativeResolution = false;
        ClearPendingResolvedImpact();
        _trailReleaseTime = 0f;

        _elapsedTime = authoritative ? 0f : Mathf.Max(0f, passedTime);
        _pendingAuthoritativeCatchupTime = authoritative ? Mathf.Max(0f, passedTime) : 0f;
        _travelledDistance = EstimateTravelledDistance(0f, _elapsedTime);

        Vector3 currentPosition = BallisticProjectileMath.GetPosition(_origin, _initialVelocity, _gravity, _elapsedTime);
        transform.position = currentPosition;
        _previousPosition = currentPosition;
        _currentVelocity = BallisticProjectileMath.GetVelocity(_initialVelocity, _gravity, _elapsedTime);
        ApplyRotation(_currentVelocity);

        _initialized = true;
        ConfigureScriptedPhysics();
        ResetTracerForFlight();
    }

    public void AssignClientShot(int shotId)
    {
        _clientShotId = shotId;
    }

    public void ReconfigureBallistic(Vector3 initialVelocity, Vector3 gravity)
    {
        if (!BallisticProjectileMath.IsFinite(initialVelocity) || !BallisticProjectileMath.IsFinite(gravity))
        {
            return;
        }

        _initialVelocity = initialVelocity;
        _gravity = gravity;

        Vector3 correctedPosition = BallisticProjectileMath.GetPosition(_origin, _initialVelocity, _gravity, _elapsedTime);
        _currentVelocity = BallisticProjectileMath.GetVelocity(_initialVelocity, _gravity, _elapsedTime);
        _previousPosition = correctedPosition;
        transform.position = correctedPosition;
        ApplyRotation(_currentVelocity);
    }

    public void ConfigureBallisticDebug(
        Vector3 aimPoint,
        Vector3 initialVelocity,
        Vector3 gravity,
        float estimatedDirectDrop,
        bool usedBallisticCompensation,
        bool ballisticSolutionFound,
        bool enableDebug)
    {
        _hasDebugAimPoint = BallisticProjectileMath.IsFinite(aimPoint);
        _debugAimPoint = aimPoint;
        _debugInitialDirection = initialVelocity.sqrMagnitude > 0.000001f
            ? initialVelocity.normalized
            : Vector3.forward;
        _debugGravityValue = gravity.magnitude;
        _debugEstimatedDrop = Mathf.Max(0f, estimatedDirectDrop);
        _debugUsedBallisticCompensation = usedBallisticCompensation;
        _debugBallisticSolutionFound = ballisticSolutionFound;

        if (enableDebug)
        {
            debugBallisticTrajectory = true;
            debugDrawVelocityDirection = true;
        }
    }

    private void ConfigureScriptedPhysics()
    {
        EnsureComponentCache();
        if (_cachedRigidbody != null)
        {
            _cachedRigidbody.linearVelocity = Vector3.zero;
            _cachedRigidbody.angularVelocity = Vector3.zero;
            _cachedRigidbody.useGravity = false;
            _cachedRigidbody.isKinematic = true;
            _cachedRigidbody.detectCollisions = false;
        }

        for (int i = 0; i < _cachedColliders.Length; i++)
        {
            if (_cachedColliders[i] != null)
            {
                _cachedColliders[i].enabled = false;
            }
        }
    }

    public void ConfigureResolvedImpact(Vector3 targetPoint, Vector3 impactNormal, Action onAuthoritativeImpact = null)
    {
    }

    public void ResolveImpactNow(
        Vector3 impactPoint,
        Vector3 impactNormal,
        int targetObjectId,
        Transform attachmentParent = null,
        VehicleRoot impactTarget = null)
    {
        ClearPendingResolvedImpact();
        bool shouldPlayAuthoritativeImpact = ShouldPlayAuthoritativeImpact(impactPoint, targetObjectId);
        _waitingForAuthoritativeResolution = false;
        _hasLastHitPoint = true;
        _lastHitPoint = impactPoint;
        _lastHitNormal = impactNormal.sqrMagnitude > 0.000001f ? impactNormal.normalized : Vector3.up;

        transform.position = impactPoint;
        DrawDebugHit(impactPoint, _lastHitNormal);
        if (shouldPlayAuthoritativeImpact)
        {
            Explode(impactPoint, _lastHitNormal, attachmentParent, impactTarget);
        }

        CompleteFlight();
    }

    public void ResolveImpactAfterMinimumFlight(
        Vector3 impactPoint,
        Vector3 impactNormal,
        int targetObjectId,
        Transform attachmentParent = null,
        VehicleRoot impactTarget = null,
        float minimumFlightSeconds = 0f)
    {
        float targetTime = Mathf.Max(_elapsedTime, Mathf.Max(0f, minimumFlightSeconds));
        if (!_initialized || targetTime <= _elapsedTime)
        {
            ResolveImpactNow(impactPoint, impactNormal, targetObjectId, attachmentParent, impactTarget);
            return;
        }

        _pendingResolvedImpact = true;
        _pendingImpactPoint = impactPoint;
        _pendingImpactNormal = impactNormal;
        _pendingImpactTargetObjectId = targetObjectId;
        _pendingImpactAttachmentParent = attachmentParent;
        _pendingImpactTarget = impactTarget;
        _pendingImpactTime = targetTime;
    }

    public void CancelPrediction()
    {
        _waitingForAuthoritativeResolution = false;
        CompleteFlight();
    }

    public void ResolveMiss(float maxDistance)
    {
        ClearPendingResolvedImpact();
        if (_waitingForAuthoritativeResolution)
        {
            _waitingForAuthoritativeResolution = false;
            CompleteFlight();
            return;
        }

        SetMaxDistance(maxDistance);
    }

    public void ConfigureResolvedMiss(Vector3 targetPoint, Action onAuthoritativeMiss = null)
    {
        ConfigureResolvedMiss(targetPoint, 0f, onAuthoritativeMiss);
    }

    public void ConfigureResolvedMiss(Vector3 targetPoint, float missContinuationMaxDistance, Action onAuthoritativeMiss = null)
    {
        SetMissContinuationMaxDistance(missContinuationMaxDistance);

        if (onAuthoritativeMiss != null)
        {
            _onAuthoritativeLiveMiss = onAuthoritativeMiss;
        }
    }

    public void SetMissContinuationMaxDistance(float maxDistance)
    {
        SetMaxDistance(maxDistance);
    }

    public void SetMaxDistance(float maxDistance)
    {
        if (maxDistance > 0f)
        {
            _maxDistance = Mathf.Max(_maxDistance, maxDistance);
        }
    }

    public void ConfigureLiveCollision(
        Transform ignoredRoot,
        Action<RaycastHit, Vector3> onAuthoritativeHit,
        Action onAuthoritativeMiss,
        float missContinuationMaxDistance = 0f)
    {
        _ignoredRoot = ignoredRoot;
        _onAuthoritativeLiveHit = onAuthoritativeHit;
        _onAuthoritativeLiveMiss = onAuthoritativeMiss;
        _liveCollisionEnabled = _authoritative;
        _resolvedTargetHandled = false;
        SetMissContinuationMaxDistance(missContinuationMaxDistance);
    }

    public void ConfigureClientVisualCollision(Transform ignoredRoot)
    {
        if (_authoritative)
        {
            return;
        }

        _ignoredRoot = ignoredRoot;
        _liveCollisionEnabled = true;
        _resolvedTargetHandled = false;
    }

    private void Update()
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        using (UpdateMarker.Auto())
#endif
        using (ProfileScope.Measure(_authoritative ? "Server.Projectile.Update" : "Client.Projectile.Update", _authoritative ? DiagnosticsCategories.Physics : DiagnosticsCategories.Client))
        {
            if (_waitingForAuthoritativeResolution)
            {
                return;
            }

            if (_waitingForTrailFade)
            {
                if (Time.time >= _trailReleaseTime)
                {
                    ReleaseOrDestroy();
                }

                return;
            }

            if (_pendingResolvedImpact && _initialized && _elapsedTime >= _pendingImpactTime)
            {
                Vector3 impactPoint = _pendingImpactPoint;
                Vector3 impactNormal = _pendingImpactNormal;
                int targetObjectId = _pendingImpactTargetObjectId;
                Transform attachmentParent = _pendingImpactAttachmentParent;
                VehicleRoot impactTarget = _pendingImpactTarget;
                ClearPendingResolvedImpact();
                ResolveImpactNow(impactPoint, impactNormal, targetObjectId, attachmentParent, impactTarget);
                return;
            }

            if (!_initialized)
            {
                return;
            }

            float dt = Time.deltaTime + _pendingAuthoritativeCatchupTime;
            _pendingAuthoritativeCatchupTime = 0f;
            if (dt <= 0f)
            {
                return;
            }

            Vector3 previousPosition = _previousPosition;
            float previousTime = _elapsedTime;
            _elapsedTime += dt;

            BallisticProjectileMath.TravelSegment segment = BallisticProjectileMath.GetTravelSegment(
                _origin,
                _initialVelocity,
                _gravity,
                previousTime,
                _elapsedTime);

            Vector3 newPosition = segment.CurrentPosition;
            _currentVelocity = segment.CurrentVelocity;

            Vector3 travel = newPosition - previousPosition;
            float segmentDistance = segment.Distance;
            Vector3 travelDirection = segmentDistance > 0.000001f
                ? travel / segmentDistance
                : GetSafeVelocityDirection();

            if (_liveCollisionEnabled
                && !_initialEmbeddedCollisionChecked)
            {
                _initialEmbeddedCollisionChecked = true;
                if (TryCastEmbeddedCollision(previousPosition, travelDirection, out RaycastHit embeddedHit))
                {
                    HandleLiveHit(embeddedHit, travelDirection);
                    return;
                }
            }

            if (segmentDistance > 0f)
            {
                _travelledDistance += segmentDistance;
            }

            DrawDebugStep(previousPosition, newPosition, _currentVelocity);

            if (_liveCollisionEnabled && segmentDistance > 0.000001f)
            {
                float castDistance = segmentDistance + GetCollisionCastPadding();
                if (TryCastCollision(previousPosition, travelDirection, castDistance, out RaycastHit hit))
                {
                    HandleLiveHit(hit, travelDirection);
                    return;
                }
            }

            transform.position = newPosition;
            _previousPosition = newPosition;
            ApplyRotation(_currentVelocity);

            if (HasExceededLimits())
            {
                CompleteLiveMiss();
                DestroyWithoutExplosion();
            }
        }
    }

    private void HandleLiveHit(RaycastHit hit, Vector3 travelDirection)
    {
        using (ProfileScope.Measure(
            _authoritative ? "Server.Projectile.HandleLiveHit" : "Client.Projectile.HandleLiveHit",
            _authoritative ? DiagnosticsCategories.Server : DiagnosticsCategories.Client))
        {
            HandleLiveHitInternal(hit, travelDirection);
        }
    }

    private void HandleLiveHitInternal(RaycastHit hit, Vector3 travelDirection)
    {
        _hasLastHitPoint = true;
        _lastHitPoint = hit.point;
        _lastHitNormal = hit.normal.sqrMagnitude > 0.000001f ? hit.normal.normalized : Vector3.up;
        transform.position = hit.point;
        _previousPosition = hit.point;

        if (!_authoritative)
        {
            _predictedImpactTargetObjectId = GetImpactTargetObjectId(hit.collider);
            VehicleRoot impactTarget = GetImpactTargetRoot(hit.collider);
            _predictedImpactPlayed = _visualsEnabled && GetImpactFxPrefab(impactTarget) != null;
            DrawDebugHit(hit.point, _lastHitNormal);
            Explode(
                hit.point,
                _lastHitNormal,
                GetImpactAttachmentParent(hit.collider),
                impactTarget,
                hit.collider);
            StopClientVisualAtCollision();
            return;
        }

        if (!_resolvedTargetHandled)
        {
            _resolvedTargetHandled = true;
            _onAuthoritativeLiveHit?.Invoke(hit, travelDirection);
        }

        DrawDebugHit(hit.point, _lastHitNormal);
        Explode(
            hit.point,
            _lastHitNormal,
            GetImpactAttachmentParent(hit.collider),
            GetImpactTargetRoot(hit.collider),
            hit.collider);
        CompleteFlight();
    }

    private void StopClientVisualAtCollision()
    {
        _initialized = false;
        _liveCollisionEnabled = false;
        _pendingAuthoritativeCatchupTime = 0f;
        _waitingForAuthoritativeResolution = true;

        if (_trailRenderer != null)
        {
            _trailRenderer.emitting = false;
        }

        HideNonTracerVisuals();
    }

    private bool ShouldPlayAuthoritativeImpact(Vector3 impactPoint, int targetObjectId)
    {
        if (!_predictedImpactPlayed)
        {
            return true;
        }

        bool hasAuthoritativeTarget = targetObjectId != NoNetworkObjectId;
        bool hasPredictedTarget = _predictedImpactTargetObjectId != NoNetworkObjectId;
        if (hasAuthoritativeTarget && hasPredictedTarget)
        {
            return targetObjectId != _predictedImpactTargetObjectId;
        }

        float dedupDistance = Mathf.Max(
            PredictedWorldImpactDedupDistance,
            _collisionRadius * 4f);
        return (_lastHitPoint - impactPoint).sqrMagnitude > dedupDistance * dedupDistance;
    }

    private static int GetImpactTargetObjectId(Collider hitCollider)
    {
        if (!VehicleColliderRegistry.TryGetRoot(hitCollider, out VehicleRoot targetRoot)
            || targetRoot == null
            || targetRoot.networkObject == null)
        {
            return NoNetworkObjectId;
        }

        return targetRoot.networkObject.ObjectId;
    }

    private static VehicleRoot GetImpactTargetRoot(Collider hitCollider)
    {
        return VehicleColliderRegistry.TryGetRoot(hitCollider, out VehicleRoot targetRoot)
            ? targetRoot
            : null;
    }

    private static Transform GetImpactAttachmentParent(Collider hitCollider)
    {
        if (!VehicleColliderRegistry.TryGetArmor(
                hitCollider,
                out _,
                out _,
                out VehicleRoot targetRoot)
            || targetRoot == null)
        {
            return null;
        }

        return hitCollider.transform;
    }

    private bool HasExceededLimits()
    {
        if (_elapsedTime >= _maxLifetime)
        {
            return true;
        }

        if (_maxDistance > 0f && _travelledDistance >= _maxDistance)
        {
            return true;
        }

        return false;
    }

    private float EstimateTravelledDistance(float startTime, float endTime)
    {
        if (endTime <= startTime)
        {
            return 0f;
        }

        int samples = Mathf.Max(1, TravelDistanceSamples);
        float distance = 0f;
        Vector3 previous = BallisticProjectileMath.GetPosition(_origin, _initialVelocity, _gravity, startTime);
        for (int i = 1; i <= samples; i++)
        {
            float t = Mathf.Lerp(startTime, endTime, i / (float)samples);
            Vector3 current = BallisticProjectileMath.GetPosition(_origin, _initialVelocity, _gravity, t);
            distance += Vector3.Distance(previous, current);
            previous = current;
        }

        return distance;
    }

    private float GetCollisionCastPadding()
    {
        return Mathf.Max(CollisionCastPadding, _collisionRadius * 0.5f);
    }

    private bool TryCastEmbeddedCollision(Vector3 origin, Vector3 direction, out RaycastHit bestHit)
    {
        EnsureCollisionLayers();

        float overlapRadius = Mathf.Max(_collisionRadius, CollisionCastPadding);
        int count = Physics.OverlapSphereNonAlloc(
            origin,
            overlapRadius,
            EmbeddedCollisionBuffer,
            hitMask,
            QueryTriggerInteraction.Ignore);

        float backtrackDistance = 0f;
        for (int i = 0; i < count; i++)
        {
            Collider collider = EmbeddedCollisionBuffer[i];
            if (collider == null
                || IsUnderRoot(collider.transform, _ignoredRoot)
                || !IsProjectileCollisionCandidate(collider))
            {
                continue;
            }

            float boundsRadius = collider.bounds.extents.magnitude;
            if (float.IsNaN(boundsRadius) || float.IsInfinity(boundsRadius))
            {
                continue;
            }

            backtrackDistance = Mathf.Max(backtrackDistance, boundsRadius * 2f + GetCollisionCastPadding());
        }

        if (backtrackDistance <= 0f)
        {
            bestHit = default;
            return false;
        }

        Vector3 safeDirection = direction.sqrMagnitude > 0.000001f
            ? direction.normalized
            : Vector3.forward;
        return TryCastCollision(
            origin - safeDirection * backtrackDistance,
            safeDirection,
            backtrackDistance + GetCollisionCastPadding(),
            out bestHit);
    }

    private Vector3 GetSafeVelocityDirection()
    {
        if (_currentVelocity.sqrMagnitude > 0.000001f)
        {
            return _currentVelocity.normalized;
        }

        if (_initialVelocity.sqrMagnitude > 0.000001f)
        {
            return _initialVelocity.normalized;
        }

        return transform.forward.sqrMagnitude > 0.000001f ? transform.forward : Vector3.forward;
    }

    private bool TryCastCollision(Vector3 origin, Vector3 direction, float distance, out RaycastHit bestHit)
    {
        EnsureCollisionLayers();

        int count = Physics.RaycastNonAlloc(
            origin,
            direction,
            CollisionBuffer,
            distance,
            hitMask,
            QueryTriggerInteraction.Ignore
        );

        int bestArmorIndex = -1;
        float bestArmorDistance = float.PositiveInfinity;
        int bestBlockerIndex = -1;
        float bestBlockerDistance = float.PositiveInfinity;
        for (int i = 0; i < count; i++)
        {
            Collider hitCollider = CollisionBuffer[i].collider;
            if (hitCollider == null || IsUnderRoot(hitCollider.transform, _ignoredRoot))
            {
                continue;
            }

            float hitDistance = CollisionBuffer[i].distance;
            if (VehicleColliderRegistry.TryGetArmor(
                    hitCollider,
                    out _,
                    out _,
                    out _))
            {
                if (hitDistance < bestArmorDistance)
                {
                    bestArmorDistance = hitDistance;
                    bestArmorIndex = i;
                }
                continue;
            }

            if (!IsBlockingLayer(hitCollider.gameObject.layer)
                || (VehicleColliderRegistry.TryGetRoot(hitCollider, out VehicleRoot vehicleRoot)
                    && vehicleRoot != null))
            {
                continue;
            }

            if (hitDistance < bestBlockerDistance)
            {
                bestBlockerDistance = hitDistance;
                bestBlockerIndex = i;
            }
        }

        if (bestBlockerIndex >= 0
            && (bestArmorIndex < 0 || bestBlockerDistance <= bestArmorDistance))
        {
            bestHit = CollisionBuffer[bestBlockerIndex];
            return true;
        }

        if (bestArmorIndex >= 0)
        {
            bestHit = CollisionBuffer[bestArmorIndex];
            return true;
        }

        bestHit = default;
        return false;
    }

    private static bool IsBlockingLayer(int layer)
    {
        return (_defaultLayer >= 0 && layer == _defaultLayer)
               || (_groundLayer >= 0 && layer == _groundLayer)
               || (_obstacleLayer >= 0 && layer == _obstacleLayer);
    }

    private static bool IsProjectileCollisionCandidate(Collider collider)
    {
        if (collider == null)
        {
            return false;
        }

        if (VehicleColliderRegistry.TryGetArmor(
                collider,
                out _,
                out _,
                out _))
        {
            return true;
        }

        if (!IsBlockingLayer(collider.gameObject.layer))
        {
            return false;
        }

        return !VehicleColliderRegistry.TryGetRoot(collider, out VehicleRoot vehicleRoot)
               || vehicleRoot == null;
    }

    private static void EnsureCollisionLayers()
    {
        if (_layersInitialized)
        {
            return;
        }

        _defaultLayer = LayerMask.NameToLayer(DefaultLayerName);
        _groundLayer = LayerMask.NameToLayer(GroundLayerName);
        _obstacleLayer = LayerMask.NameToLayer(ObstacleLayerName);
        _layersInitialized = true;
    }

    private static bool IsUnderRoot(Transform transform, Transform root)
    {
        if (root == null)
        {
            return false;
        }

        Transform current = transform;
        while (current != null)
        {
            if (current == root)
            {
                return true;
            }

            current = current.parent;
        }

        return false;
    }

    private void ApplyRotation(Vector3 velocity)
    {
        if (velocity.sqrMagnitude > 0.000001f)
        {
            transform.rotation = Quaternion.LookRotation(velocity.normalized, Vector3.up);
        }
    }

    private void Explode(
        Vector3 position,
        Vector3 normal,
        Transform attachmentParent = null,
        VehicleRoot impactTarget = null,
        Collider impactCollider = null)
    {
        PooledImpactFx impactFxPrefab = GetImpactFxPrefab(impactTarget);
        if (_visualsEnabled && impactFxPrefab != null)
        {
            Vector3 safeNormal = normal.sqrMagnitude > 0.000001f ? normal.normalized : Vector3.up;
            using (ProfileScope.Measure("Client.Projectile.ImpactFx.Spawn", DiagnosticsCategories.Client))
            {
                ProjectileRuntimePool.SpawnImpactFx(
                    impactFxPrefab,
                    position,
                    CreateSurfaceRotation(safeNormal),
                    attachmentParent,
                    impactTarget,
                    impactCollider);
            }
        }
    }

    private static Quaternion CreateSurfaceRotation(Vector3 normal)
    {
        Vector3 stableUp = Vector3.Cross(normal, Vector3.up);
        if (stableUp.sqrMagnitude <= 0.000001f)
        {
            stableUp = Vector3.Cross(normal, Vector3.right);
        }

        return Quaternion.LookRotation(normal, stableUp.normalized);
    }

    private void DestroyWithoutExplosion()
    {
        CompleteFlight();
    }

    private void CompleteFlight()
    {
        ClearPendingResolvedImpact();
        _initialized = false;
        _liveCollisionEnabled = false;
        _pendingAuthoritativeCatchupTime = 0f;
        _waitingForAuthoritativeResolution = false;

        if (BeginTrailFade())
        {
            return;
        }

        ReleaseOrDestroy();
    }

    private bool BeginTrailFade()
    {
        if (!_visualsEnabled || !_tracerConfigured || _trailRenderer == null || !_trailRenderer.enabled || _trailRenderer.time <= 0.01f)
        {
            return false;
        }

        _trailRenderer.emitting = false;
        if (_lethalTrail)
        {
            // Refresh the actual curved flight after impact so the camera cut
            // doesn't lose the older end of an incoming round.
            _trailRenderer.Clear();
            const int segments = 24;
            for (int i = 0; i < segments; i++)
                _trailRenderer.AddPosition(BallisticProjectileMath.GetPosition(
                    _origin, _initialVelocity, _gravity, _elapsedTime * i / segments));
            _trailRenderer.AddPosition(transform.position);
        }
        _waitingForTrailFade = true;
        _trailReleaseTime = Time.time + _trailRenderer.time + 0.02f;
        HideNonTracerVisuals();
        return true;
    }

    private void HideNonTracerVisuals()
    {
        EnsureComponentCache();
        for (int i = 0; i < _cachedRenderers.Length; i++)
        {
            Renderer cachedRenderer = _cachedRenderers[i];
            if (cachedRenderer != null && cachedRenderer != _trailRenderer)
            {
                cachedRenderer.enabled = false;
            }
        }

        StopCachedParticles();
        ConfigureScriptedPhysics();
    }

    private void ResetTracerForFlight()
    {
        if (_trailRenderer == null)
        {
            return;
        }

        _lethalTrail = false;
        _trailRenderer.time = _normalTrailTime;
        _trailRenderer.Clear();
        SetTracerVisible(_visualsEnabled && _tracerConfigured);
    }

    private void ClearPendingResolvedImpact()
    {
        _pendingResolvedImpact = false;
        _pendingImpactPoint = Vector3.zero;
        _pendingImpactNormal = Vector3.up;
        _pendingImpactTargetObjectId = NoNetworkObjectId;
        _pendingImpactAttachmentParent = null;
        _pendingImpactTarget = null;
        _pendingImpactTime = 0f;
    }

    internal void PrepareForPoolRelease()
    {
        _initialized = false;
        _authoritative = false;
        _visualsEnabled = true;
        _liveCollisionEnabled = false;
        _resolvedTargetHandled = false;
        _hasLastHitPoint = false;
        _predictedImpactPlayed = false;
        _predictedImpactTargetObjectId = NoNetworkObjectId;
        _pendingAuthoritativeCatchupTime = 0f;
        _waitingForTrailFade = false;
        _waitingForAuthoritativeResolution = false;
        ClearPendingResolvedImpact();
        _trailReleaseTime = 0f;
        _clientShotId = 0;
        _ignoredRoot = null;
        _onAuthoritativeLiveHit = null;
        _onAuthoritativeLiveMiss = null;

        DisableTracer();
        StopCachedParticles();
        ConfigureScriptedPhysics();

        if (gameObject.activeSelf)
        {
            gameObject.SetActive(false);
        }
    }

    private void ReleaseOrDestroy()
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        using (ReleaseMarker.Auto())
#endif
        {
            if (!ProjectileRuntimePool.Release(this))
            {
                Destroy(gameObject);
            }
        }
    }

    private void EnsureComponentCache()
    {
        if (_componentCacheBuilt)
        {
            return;
        }

        _cachedRigidbody = projectileRigidbody;
        _cachedRenderers = projectileRenderers ?? Array.Empty<Renderer>();
        _cachedParticles = projectileParticles ?? Array.Empty<ParticleSystem>();
        _cachedColliders = projectileColliders ?? Array.Empty<Collider>();
        _trailRenderer = visualSettings != null ? visualSettings.tracerRenderer : null;
        _componentCacheBuilt = true;
    }

    private void StopCachedParticles()
    {
        EnsureComponentCache();
        for (int i = 0; i < _cachedParticles.Length; i++)
        {
            ParticleSystem particle = _cachedParticles[i];
            if (particle != null)
            {
                particle.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
        }
    }

    private void CompleteLiveMiss()
    {
        if (_liveCollisionEnabled && _authoritative && !_resolvedTargetHandled)
        {
            _resolvedTargetHandled = true;
            _onAuthoritativeLiveMiss?.Invoke();
        }
    }

    private void DrawDebugStep(Vector3 previousPosition, Vector3 newPosition, Vector3 velocity)
    {
        if (debugDrawSweepSegment)
        {
            Debug.DrawLine(previousPosition, newPosition, Color.yellow, debugDrawDuration);
        }

        if (debugDrawVelocityDirection && velocity.sqrMagnitude > 0.000001f)
        {
            Debug.DrawRay(newPosition, velocity.normalized * 2f, Color.blue, debugDrawDuration);
        }

        if (debugDrawCollisionRadius && _collisionRadius > 0f)
        {
            DrawDebugSphere(newPosition, _collisionRadius, Color.green, debugDrawDuration);
        }

        if (debugDrawTrajectory || debugBallisticTrajectory)
        {
            DrawDebugTrajectory(_elapsedTime, debugTrajectorySeconds, debugTrajectorySteps, debugDrawDuration);
        }
    }

    private void DrawDebugHit(Vector3 hitPoint, Vector3 hitNormal)
    {
        if (!debugDrawHitPoint)
        {
            return;
        }

        DrawDebugSphere(hitPoint, Mathf.Max(0.05f, _collisionRadius), Color.red, debugHitDrawDuration);
        Debug.DrawRay(hitPoint, hitNormal.normalized * 1.5f, Color.red, debugHitDrawDuration);
    }

    private void DrawDebugTrajectory(float startTime, float seconds, int steps, float duration)
    {
        int safeSteps = Mathf.Clamp(steps, 4, 96);
        float safeSeconds = Mathf.Max(0.1f, seconds);
        Vector3 previous = BallisticProjectileMath.GetPosition(_origin, _initialVelocity, _gravity, startTime);
        for (int i = 1; i <= safeSteps; i++)
        {
            float t = startTime + safeSeconds * (i / (float)safeSteps);
            Vector3 current = BallisticProjectileMath.GetPosition(_origin, _initialVelocity, _gravity, t);
            Debug.DrawLine(previous, current, Color.cyan, duration);
            previous = current;
        }
    }

    private static void DrawDebugSphere(Vector3 center, float radius, Color color, float duration)
    {
        float r = Mathf.Max(0.001f, radius);
        Debug.DrawLine(center + Vector3.right * r, center - Vector3.right * r, color, duration);
        Debug.DrawLine(center + Vector3.up * r, center - Vector3.up * r, color, duration);
        Debug.DrawLine(center + Vector3.forward * r, center - Vector3.forward * r, color, duration);
    }

    private void OnDrawGizmosSelected()
    {
        using (ProfileScope.Measure("Gizmos.Projectile.OnDrawGizmosSelected", DiagnosticsCategories.Editor))
        {
            if (!_initialized)
            {
                return;
            }

            if (debugDrawTrajectory || debugBallisticTrajectory)
            {
                Gizmos.color = Color.cyan;
                int safeSteps = Mathf.Clamp(debugTrajectorySteps, 4, 96);
                float safeSeconds = Mathf.Max(0.1f, debugTrajectorySeconds);
                Vector3 previous = transform.position;
                for (int i = 1; i <= safeSteps; i++)
                {
                    float t = _elapsedTime + safeSeconds * (i / (float)safeSteps);
                    Vector3 current = BallisticProjectileMath.GetPosition(_origin, _initialVelocity, _gravity, t);
                    Gizmos.DrawLine(previous, current);
                    previous = current;
                }
            }

            if (debugBallisticTrajectory && _hasDebugAimPoint)
            {
                Gizmos.color = Color.magenta;
                Gizmos.DrawWireSphere(_debugAimPoint, 0.25f);
                Gizmos.DrawLine(_origin, _origin + _debugInitialDirection * 4f);

                Gizmos.color = Color.red;
                Gizmos.DrawLine(_debugAimPoint, _debugAimPoint + Vector3.down * Mathf.Max(0.25f, _debugEstimatedDrop));

                Gizmos.color = _debugUsedBallisticCompensation && _debugBallisticSolutionFound
                    ? Color.green
                    : Color.white;
                Gizmos.DrawLine(_origin, _origin + _gravity.normalized * Mathf.Clamp(_debugGravityValue, 0.25f, 4f));
            }

            if (debugDrawSweepSegment)
            {
                Gizmos.color = Color.yellow;
                Gizmos.DrawLine(_previousPosition, transform.position);
            }

            if (debugDrawCollisionRadius && _collisionRadius > 0f)
            {
                Gizmos.color = Color.green;
                Gizmos.DrawWireSphere(transform.position, _collisionRadius);
            }

            if (debugDrawVelocityDirection && _currentVelocity.sqrMagnitude > 0.000001f)
            {
                Gizmos.color = Color.blue;
                Gizmos.DrawLine(transform.position, transform.position + _currentVelocity.normalized * 2f);
            }

            if (debugDrawHitPoint && _hasLastHitPoint)
            {
                Gizmos.color = Color.red;
                Gizmos.DrawWireSphere(_lastHitPoint, Mathf.Max(0.05f, _collisionRadius));
                Gizmos.DrawLine(_lastHitPoint, _lastHitPoint + _lastHitNormal.normalized * 1.5f);
            }
        }
    }
}
