using System.Collections.Generic;
using RAV.Scripts.Client;
using RAV.Scripts.Gameplay.Robots;
using TMPro;
using UnityEngine;

namespace RAV.Scripts.UI.HUD
{
    public class FloatingDamageText : MonoBehaviour
    {
        private const int DefaultMaxInactive = 32;

        private static readonly Dictionary<int, FloatingDamageTextPool> Pools = new Dictionary<int, FloatingDamageTextPool>(8);
        private static readonly Dictionary<int, FloatingDamageTextPool> Owners = new Dictionary<int, FloatingDamageTextPool>(64);

        public TMP_Text text;
        private Camera _camera;
        private Transform _cameraTransform;
        private float _duration;
        private float _elapsed;
        private float _moveUp;
        private float _endScale;
        private Vector3 _startPosition;
        private int _lane;

        private void OnDestroy()
        {
            Owners.Remove(GetInstanceID());
        }

        // Keep simultaneous hits on this nameplate apart. Recycle the oldest at capacity.
        private void ClaimLane()
        {
            _lane = 0;
            Transform parent = transform.parent;
            if (!parent) return;
            int occupied = 0;
            FloatingDamageText oldest = null;
            for (int i = 0; i < parent.childCount; i++)
            {
                if (!parent.GetChild(i).TryGetComponent(out FloatingDamageText other) ||
                    other == this || !other._playing) continue;
                occupied |= 1 << other._lane;
                if (!oldest || other._elapsed > oldest._elapsed) oldest = other;
            }
            while ((occupied & (1 << _lane)) != 0) _lane++;
            if (_lane >= 3 && oldest)
            {
                _lane = oldest._lane;
                oldest.ReleaseOrDestroy();
            }
        }

        internal void Cancel()
        {
            if (_playing) ReleaseOrDestroy();
        }
        private Color _visibleColor = Color.white;
        private bool _playing;

        public static void Prewarm(FloatingDamageText prefab, int count, int maxInactive)
        {
            if (prefab == null || count <= 0)
            {
                return;
            }

            FloatingDamageTextPool pool = GetPool(prefab, maxInactive);
            int targetInactive = Mathf.Min(count, pool.MaxInactive);
            while (pool.Inactive.Count < targetInactive)
            {
                FloatingDamageText instance = CreateInstance(pool);
                instance.PrepareForPoolRelease();
                pool.Inactive.Push(instance);
            }
        }

        public static FloatingDamageText Rent(FloatingDamageText prefab, Vector3 position, Quaternion rotation, Transform parent, int maxInactive)
        {
            if (prefab == null)
            {
                return null;
            }

            FloatingDamageTextPool pool = GetPool(prefab, maxInactive);
            FloatingDamageText instance;
            if (pool.Inactive.Count > 0)
            {
                instance = pool.Inactive.Pop();
            }
            else
            {
                instance = CreateInstance(pool);
            }

            Transform instanceTransform = instance.transform;
            instanceTransform.SetParent(parent, false);
            instanceTransform.SetPositionAndRotation(position, rotation);
            if (!instance.gameObject.activeSelf)
            {
                instance.gameObject.SetActive(true);
            }

            return instance;
        }

        public void SetText(string value)
        {
            if (text != null)
            {
                text.text = value ?? string.Empty;
            }

            BeginAnimation();
        }

        public void SetDamage(int value)
        {
            if (text != null)
            {
                text.SetText("{0}", value);
            }

            BeginAnimation();
        }

        public void SetDamage(int value, Color color)
        {
            if (text != null)
            {
                text.SetText("{0}", value);
            }

            BeginAnimation(color);
        }

        private void LateUpdate()
        {
            if (!_playing) return;
            _elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(_elapsed / _duration);
            Draw(t);
            if (t >= 1f)
            {
                ReleaseOrDestroy();
            }
        }

        private void Draw(float t)
        {
            // Use canvas coordinates so turning, driving and zooming cannot drag
            // numbers through the HP bar. Limit apparent glyph size at both extremes.
            float size = 1f;
            Transform parent = transform.parent;
            if (_camera && parent && text)
            {
                float depth = Vector3.Dot(parent.position - _cameraTransform.position, _cameraTransform.forward);
                float halfHeight = _camera.orthographic ? _camera.orthographicSize :
                    Mathf.Max(.01f, depth) * Mathf.Tan(_camera.fieldOfView * Mathf.Deg2Rad * .5f);
                float em = text.fontSize * Mathf.Abs(parent.lossyScale.y) / Mathf.Max(.001f, 2f * halfHeight);
                float minEm = Mathf.Max(.022f, 19f / Mathf.Max(1, _camera.pixelHeight));
                size = Mathf.Clamp(Mathf.Clamp(em, minEm, Mathf.Max(.037f, minEm * 1.5f)) / Mathf.Max(.00001f, em), .05f, 4f);
            }

            float rise = t * (2f - t);
            float pop = t < .12f ? Mathf.SmoothStep(.82f, 1.12f, t / .12f)
                : Mathf.SmoothStep(1.12f, 1f, (t - .12f) / .22f);
            float scale = size * pop * Mathf.Lerp(1f, _endScale, rise);
            float x = _lane == 0 ? 0f : (_lane == 1 ? 1f : -1f) * (173f + 16f * rise);
            transform.localPosition = _startPosition + new Vector3(x * size,
                25f + size * (42f + _moveUp * 50f * rise), 0f);
            transform.localScale = Vector3.one * scale;
            if (text) text.alpha = 1f - Mathf.SmoothStep(0f, 1f, (t - .58f) / .42f);
        }

        internal void PrepareForPoolRelease()
        {
            _playing = false;
            if (gameObject.activeSelf)
            {
                gameObject.SetActive(false);
            }
        }

        private void BeginAnimation()
        {
            BeginAnimation(text != null ? text.color : Color.white);
        }

        private void BeginAnimation(Color color)
        {
            _camera = CameraSync.In != null ? CameraSync.In.gameplayCamera : null;
            _cameraTransform = _camera != null ? _camera.transform : null;
            GameplayRuntimeSettings settings = GameplayRuntimeSettingsProvider.Get();
            _duration = Mathf.Max(0.01f, settings.floatingDamageTextDuration);
            _moveUp = settings.floatingDamageTextMoveUp;
            _endScale = Mathf.Max(0.01f, settings.floatingDamageTextEndScale);
            _elapsed = 0f;
            ClaimLane();
            _startPosition = transform.localPosition;
            transform.localRotation = Quaternion.identity;
            transform.localScale = Vector3.one;

            if (text != null)
            {
                _visibleColor = color;
                _visibleColor.a = 1f;
                text.color = _visibleColor;
            }

            _playing = true;
            Draw(0f);
        }

        private void ReleaseOrDestroy()
        {
            if (!Release(this))
            {
                Destroy(gameObject);
            }
        }

        private static bool Release(FloatingDamageText instance)
        {
            if (instance == null)
            {
                return false;
            }

            if (!Owners.TryGetValue(instance.GetInstanceID(), out FloatingDamageTextPool pool))
            {
                return false;
            }

            instance._playing = false;
            if (pool.Inactive.Count >= pool.MaxInactive)
            {
                Owners.Remove(instance.GetInstanceID());
                Destroy(instance.gameObject);
                return true;
            }

            instance.PrepareForPoolRelease();
            instance.transform.SetParent(pool.Root, false);
            pool.Inactive.Push(instance);
            return true;
        }

        private static FloatingDamageTextPool GetPool(FloatingDamageText prefab, int maxInactive)
        {
            int prefabId = prefab.GetInstanceID();
            if (Pools.TryGetValue(prefabId, out FloatingDamageTextPool pool))
            {
                if (maxInactive > pool.MaxInactive)
                {
                    pool.MaxInactive = maxInactive;
                }

                return pool;
            }

            pool = new FloatingDamageTextPool(prefab, Mathf.Max(1, maxInactive));
            Pools.Add(prefabId, pool);
            return pool;
        }

        private static FloatingDamageText CreateInstance(FloatingDamageTextPool pool)
        {
            FloatingDamageText instance = Instantiate(pool.Prefab, pool.Root);
            Owners[instance.GetInstanceID()] = pool;
            return instance;
        }

        private sealed class FloatingDamageTextPool
        {
            public readonly FloatingDamageText Prefab;
            public readonly Stack<FloatingDamageText> Inactive;
            public readonly Transform Root;
            public int MaxInactive;

            public FloatingDamageTextPool(FloatingDamageText prefab, int maxInactive)
            {
                Prefab = prefab;
                MaxInactive = Mathf.Max(1, maxInactive > 0 ? maxInactive : DefaultMaxInactive);
                Inactive = new Stack<FloatingDamageText>(MaxInactive);
                GameObject rootObject = new GameObject("FloatingDamageTextPool_" + prefab.name);
                rootObject.hideFlags = HideFlags.HideInHierarchy;
                DontDestroyOnLoad(rootObject);
                Root = rootObject.transform;
            }
        }
    }
}
