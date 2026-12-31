using RAV.Scripts.Client;
using RAV.Scripts.Diagnostics;
using RAV.Scripts.Networking.Lobby;
using RAV.Scripts.UI.HUD;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RAV.Scripts.Gameplay.Robots
{
    public class VehicleHUD : MonoBehaviour, IVehicleRootAware, IVehicleStatsConsumer
    {
        public VehicleRoot vehicleRoot;
        private Camera _mainCamera;
        [SerializeField] private TMP_Text nickName;
        [SerializeField] private Image hpView;
        [SerializeField] private CanvasGroup nameCanvasGroup;
        public FloatingDamageText floatingTextPrefab;
        [SerializeField, Min(0)] private int floatingTextPoolPrewarmCount = 8;
        [SerializeField, Min(1)] private int floatingTextPoolMaxInactive = 32;

        private float _nextTeamColorRefreshTime;
        private bool _subscribedToLocalPlayer;
        private bool _subscribedToHealth;
        private Vector3 _baseLocalScale;
        private Vector3 _unscaledBaseLocalScale;
        private bool _hasBaseLocalScale;
        private float _lastVehicleScale = -1f;
        private bool _mapVisible = true;
        private bool _isDead;
        private bool _worldCanvasHidden;
        private GameplayRuntimeSettings _runtimeSettings;
        private string _fallbackDisplayName;

        public void SetVehicleRoot(VehicleRoot root)
        {
            if (vehicleRoot != root)
            {
                UnsubscribeFromHealth();
            }

            vehicleRoot = root;
            CaptureBaseLocalScale();
            _nextTeamColorRefreshTime = 0f;
            TrySubscribeHealth();
            RefreshHpView();
            RefreshDisplayName();
            ApplyHpColor();
            ApplyRootVisibility();
        }

        public void ApplyVehicleStats(VehicleRuntimeStats stats)
        {
            RefreshDisplayName(stats);
        }

        private void Awake()
        {
            CaptureBaseLocalScale();
        }

        private void OnEnable()
        {
            CaptureBaseLocalScale();
            TrySubscribeHealth();
            SubscribeToLocalPlayerChange();
            PrewarmFloatingTextPool();
            _nextTeamColorRefreshTime = 0f;
            RefreshHpView();
            ApplyHpColor();
            ApplyRootVisibility();
        }

        private void OnDisable()
        {
            UnsubscribeFromLocalPlayerChange();
            ResetDistanceScale();
        }
        
        private void Start()
        {
            TrySubscribeHealth();
            RefreshHpView();
            ApplyHpColor();
        }

        private void OnDestroy()
        {
            UnsubscribeFromLocalPlayerChange();
            UnsubscribeFromHealth();
        }

        private void TrySubscribeHealth()
        {
            if (_subscribedToHealth)
            {
                return;
            }

            if (vehicleRoot == null || vehicleRoot.health == null)
            {
                return;
            }

            vehicleRoot.health.OnDamaged += OnDamaged;
            vehicleRoot.health.OnHealthChanged += OnHealthChanged;
            vehicleRoot.health.onDeath.AddListener(OnDeath);
            _subscribedToHealth = true;
            RefreshHpView();
        }

        private void UnsubscribeFromHealth()
        {
            if (!_subscribedToHealth)
            {
                return;
            }

            if (vehicleRoot != null && vehicleRoot.health != null)
            {
                vehicleRoot.health.OnDamaged -= OnDamaged;
                vehicleRoot.health.OnHealthChanged -= OnHealthChanged;
                vehicleRoot.health.onDeath.RemoveListener(OnDeath);
            }

            _subscribedToHealth = false;
        }

        private void OnDamaged(float damageAmount, float currentHealth, float maxHealth)
        {
            OnHealthChanged(currentHealth, maxHealth);
            ShowFloatingText(damageAmount);
        }

        private void OnHealthChanged(float currentHealth, float maxHealth)
        {
            SetHpFill(currentHealth, maxHealth);
        }

        private void RefreshHpView()
        {
            if (vehicleRoot == null || vehicleRoot.health == null)
            {
                SetHpFill(1f, 1f);
                return;
            }

            SetHpFill(vehicleRoot.health.Current, vehicleRoot.health.MaxHealth);
        }

        private void SetHpFill(float currentHealth, float maxHealth)
        {
            if (hpView == null)
            {
                return;
            }

            hpView.fillAmount = Mathf.Clamp01(currentHealth / Mathf.Max(1f, maxHealth));
        }

        private void OnDeath()
        {
            _isDead = true;
            ApplyRootVisibility();
        }
        
        private void ShowFloatingText(float dmg)
        {
            if (dmg <= 0f || !ShouldDisplayRoot() || floatingTextPrefab == null)
            {
                return;
            }

            FloatingDamageText floatingText = FloatingDamageText.Rent(
                floatingTextPrefab,
                transform.position,
                Quaternion.identity,
                transform,
                floatingTextPoolMaxInactive);
            if (floatingText != null)
            {
                Color team = GetHpColor();
                Color tint = team.b > team.r ? new Color(.48f, .84f, 1f) : new Color(1f, .5f, .32f);
                floatingText.SetDamage(Mathf.Max(1, Mathf.RoundToInt(dmg)), Color.Lerp(team, tint, .85f));
            }
        }

        public void SetNick(string nick)
        {
            _fallbackDisplayName = nick;
            RefreshDisplayName();

            ApplyHpColor();
            ApplyRootVisibility();
        }

        public void SetMapVisible(bool visible)
        {
            _mapVisible = visible;
            ApplyRootVisibility();
        }

        public void RefreshVisibility()
        {
            ApplyRootVisibility();
        }
        
        public void SetCamera(Camera cam)
        {
            _mainCamera = cam;
            AlignToCamera(cam);
        }

        public void SetActiveView(bool active)
        {
            if (nickName != null)
            {
                nickName.gameObject.SetActive(active);
            }
        }
        
        private void LateUpdate()
        {
            using (ProfileScope.Measure("Client.UI.VehicleHUD.LateUpdate", DiagnosticsCategories.Ui))
            {
                RefreshHpColorIfNeeded();

                Camera camera = ResolveCamera();
                AlignToCamera(camera);
            }
        }

        public void SetWorldCanvasHidden(bool hidden)
        {
            _worldCanvasHidden = hidden;
            ApplyRootVisibility();
        }

        private void AlignToCamera(Camera camera)
        {
            if (camera != null)
            {
                transform.forward = camera.transform.forward;
            }

            ApplyDistanceEffects(camera);
        }

        private void ApplyDistanceEffects(Camera camera)
        {
            CaptureBaseLocalScale();

            if (camera == null)
            {
                ResetDistanceScale();
                ApplyNameCanvasAlpha(1f);
                return;
            }

            GameplayRuntimeSettings settings = GetRuntimeSettings();
            Transform cameraTransform = camera.transform;
            Vector3 offset = transform.position - cameraTransform.position;
            float distance = Mathf.Sqrt(offset.sqrMagnitude);
            if (settings.worldHpBarDistanceScaleEnabled)
            {
                float minDistance = settings.worldHpBarScaleMinDistance;
                float maxDistance = settings.worldHpBarScaleMaxDistance;
                if (maxDistance <= minDistance)
                {
                    maxDistance = minDistance + 0.01f;
                }

                float minScale = settings.worldHpBarMinDistanceScale;
                float maxScale = settings.worldHpBarMaxDistanceScale;
                if (maxScale < minScale)
                {
                    maxScale = minScale;
                }

                float distance01 = Mathf.InverseLerp(minDistance, maxDistance, distance);
                float scale = Mathf.Lerp(minScale, maxScale, distance01);
                transform.localScale = _baseLocalScale * scale;
            }
            else
            {
                ResetDistanceScale();
            }

            float fadeStartDistance = settings.worldHpBarCanvasFadeStartDistance;
            float fullyTransparentDistance = settings.worldHpBarCanvasFullyTransparentDistance;
            float alpha = distance <= fullyTransparentDistance
                ? 0f
                : distance >= fadeStartDistance
                    ? 1f
                    : Mathf.InverseLerp(fullyTransparentDistance, fadeStartDistance, distance);
            ApplyNameCanvasAlpha(alpha);
        }

        private void ApplyNameCanvasAlpha(float alpha)
        {
            if (nameCanvasGroup == null || Mathf.Approximately(nameCanvasGroup.alpha, alpha))
            {
                return;
            }

            nameCanvasGroup.alpha = alpha;
        }

        private Camera ResolveCamera()
        {
            if (_mainCamera != null)
            {
                return _mainCamera;
            }

            if (CameraSync.In != null && CameraSync.In.gameplayCamera != null)
            {
                _mainCamera = CameraSync.In.gameplayCamera;
                return _mainCamera;
            }

            return _mainCamera;
        }

        private void CaptureBaseLocalScale()
        {
            if (!_hasBaseLocalScale)
            {
                _unscaledBaseLocalScale = transform.localScale;
                _hasBaseLocalScale = true;
            }

            float vehicleScale = VehicleScaleUtility.GetUniformScale(vehicleRoot != null ? vehicleRoot.transform : null);
            if (Mathf.Approximately(_lastVehicleScale, vehicleScale))
            {
                return;
            }

            _baseLocalScale = _unscaledBaseLocalScale / vehicleScale;
            _lastVehicleScale = vehicleScale;
        }

        private void ResetDistanceScale()
        {
            if (!_hasBaseLocalScale)
            {
                return;
            }

            transform.localScale = _baseLocalScale;
        }

        private void PrewarmFloatingTextPool()
        {
            if (floatingTextPrefab == null || floatingTextPoolPrewarmCount <= 0)
            {
                return;
            }

            FloatingDamageText.Prewarm(floatingTextPrefab, floatingTextPoolPrewarmCount, floatingTextPoolMaxInactive);
        }

        private void RefreshHpColorIfNeeded()
        {
            if (Time.unscaledTime < _nextTeamColorRefreshTime)
            {
                return;
            }

            GameplayRuntimeSettings settings = RefreshRuntimeSettings();
            _nextTeamColorRefreshTime = Time.unscaledTime + Mathf.Max(0.1f, settings.hpTeamColorRefreshInterval);
            ApplyHpColor();
        }

        private void ApplyHpColor()
        {
            if (hpView == null)
            {
                return;
            }

            hpView.color = GetHpColor();
        }

        private Color GetHpColor()
        {
            VehicleHudRelation relation = GetRelationToLocalPlayer();
            GameplayRuntimeSettings settings = GetRuntimeSettings();
            return relation == VehicleHudRelation.Ally ? settings.alliedHpColor : settings.enemyHpColor;
        }

        private void RefreshDisplayName(VehicleRuntimeStats stats = null)
        {
            if (nickName == null)
            {
                return;
            }

            VehicleRuntimeStats resolvedStats = stats;
            if (resolvedStats == null && vehicleRoot != null)
            {
                resolvedStats = vehicleRoot.RuntimeStats;
            }

            if (resolvedStats != null)
            {
                if (!string.IsNullOrEmpty(resolvedStats.Name))
                {
                    nickName.text = resolvedStats.Name;
                    return;
                }

                if (!string.IsNullOrEmpty(resolvedStats.Code))
                {
                    nickName.text = resolvedStats.Code;
                    return;
                }
            }

            if (vehicleRoot != null && !string.IsNullOrEmpty(vehicleRoot.name))
            {
                nickName.text = vehicleRoot.name;
                return;
            }

            nickName.text = _fallbackDisplayName ?? string.Empty;
        }

        private GameplayRuntimeSettings GetRuntimeSettings()
        {
            if (_runtimeSettings == null)
            {
                return RefreshRuntimeSettings();
            }

            return _runtimeSettings;
        }

        private GameplayRuntimeSettings RefreshRuntimeSettings()
        {
            _runtimeSettings = GameplayRuntimeSettingsProvider.Get();
            return _runtimeSettings;
        }

        private VehicleHudRelation GetRelationToLocalPlayer()
        {
            return VehicleTeamRelationResolver.Resolve(vehicleRoot) == VehicleTeamRelation.Enemy
                ? VehicleHudRelation.Enemy
                : VehicleHudRelation.Ally;
        }

        private void SubscribeToLocalPlayerChange()
        {
            if (_subscribedToLocalPlayer)
            {
                return;
            }

            VehicleRoot.LocalPlayerVehicleChanged += OnLocalPlayerVehicleChanged;
            _subscribedToLocalPlayer = true;
        }

        private void UnsubscribeFromLocalPlayerChange()
        {
            if (!_subscribedToLocalPlayer)
            {
                return;
            }

            VehicleRoot.LocalPlayerVehicleChanged -= OnLocalPlayerVehicleChanged;
            _subscribedToLocalPlayer = false;
        }

        private void OnLocalPlayerVehicleChanged(VehicleRoot vehicle)
        {
            _nextTeamColorRefreshTime = 0f;
            ApplyHpColor();
            ApplyRootVisibility();
        }

        private void ApplyRootVisibility()
        {
            bool visible = ShouldDisplayRoot();
            if (!visible && gameObject.activeSelf)
            {
                // Deactivated labels would otherwise resume stale hits on re-spot.
                for (int i = transform.childCount - 1; i >= 0; i--)
                    if (transform.GetChild(i).TryGetComponent(out FloatingDamageText hit)) hit.Cancel();
            }
            gameObject.SetActive(visible);
        }

        private bool ShouldDisplayRoot()
        {
            if (vehicleRoot == null || vehicleRoot.IsMenu)
            {
                return false;
            }

            if (_worldCanvasHidden)
            {
                return false;
            }

            if (!_mapVisible || _isDead)
            {
                return false;
            }

            return !vehicleRoot.IsOwner && vehicleRoot != VehicleRoot.LocalPlayerVehicle;
        }

        private enum VehicleHudRelation
        {
            Ally,
            Enemy
        }
    }
}
