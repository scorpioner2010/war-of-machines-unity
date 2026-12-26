using FishNet;
using FishNet.Managing.Timing;
using RAV.Scripts.UI.Localization;
using RAV.Scripts.UI.Settings;
using TMPro;
using UnityEngine;

namespace RAV.Scripts.UI.HUD
{
    public sealed class PerformanceStatsHud : MonoBehaviour
    {
        [SerializeField] private TMP_Text statsText;
        [SerializeField] private Vector2 anchoredPosition = new Vector2(14f, -14f);
        [SerializeField] private Vector2 sizeDelta = new Vector2(180f, 44f);
        [SerializeField] private float fontSize = 15f;
        [SerializeField] private float updateInterval = 0.25f;

        private float _nextUpdateTime;
        private int _frameCount;
        private float _frameWindowStart;
        private int _lastFps = -1;
        private long _lastPing = -1;
        private bool _lastFpsVisibility;
        private bool _lastPingVisibility;

        private void Awake()
        {
            EnsureText();
            _frameWindowStart = Time.unscaledTime;
            _nextUpdateTime = Time.unscaledTime;
            ApplyText(-1, -1, ClientGameplaySettings.FpsEnabled, ClientGameplaySettings.PingEnabled);
        }

        private void Update()
        {
            _frameCount++;

            float now = Time.unscaledTime;
            if (now < _nextUpdateTime)
            {
                return;
            }

            float elapsed = Mathf.Max(0.001f, now - _frameWindowStart);
            int fps = Mathf.RoundToInt(_frameCount / elapsed);
            _frameCount = 0;
            _frameWindowStart = now;
            _nextUpdateTime = now + Mathf.Max(0.1f, updateInterval);

            long ping = GetPing();
            bool showFps = ClientGameplaySettings.FpsEnabled;
            bool showPing = ClientGameplaySettings.PingEnabled;
            if (fps == _lastFps && ping == _lastPing
                && showFps == _lastFpsVisibility && showPing == _lastPingVisibility)
            {
                return;
            }

            _lastFps = fps;
            _lastPing = ping;
            ApplyText(fps, ping, showFps, showPing);
        }

        private long GetPing()
        {
            TimeManager timeManager = InstanceFinder.TimeManager;
            if (timeManager == null)
            {
                return 0;
            }

            long ping = timeManager.RoundTripTime;
            long tickDeduction = (long)(timeManager.TickDelta * 2000d);
            return (long)Mathf.Max(1f, ping - tickDeduction);
        }

        private void EnsureText()
        {
            if (statsText == null)
            {
                return;
            }

            RectTransform hudRect = transform as RectTransform;
            RectTransform textRect = statsText.rectTransform;
            if (hudRect != null && textRect.parent != hudRect)
            {
                textRect.SetParent(hudRect, false);
            }

            textRect.anchorMin = new Vector2(0f, 1f);
            textRect.anchorMax = new Vector2(0f, 1f);
            textRect.pivot = new Vector2(0f, 1f);
            textRect.anchoredPosition = anchoredPosition;
            textRect.sizeDelta = sizeDelta;
            textRect.SetAsLastSibling();
            statsText.raycastTarget = false;
            statsText.fontSize = Mathf.Max(8f, fontSize);
            statsText.alignment = TextAlignmentOptions.TopLeft;
            statsText.textWrappingMode = TextWrappingModes.NoWrap;
            statsText.overflowMode = TextOverflowModes.Overflow;
            statsText.color = Color.white;
            statsText.text = ClientLocalizationRuntime.Translate("FPS --\nPING -- ms");
        }

        private void ApplyText(int fps, long ping, bool showFps, bool showPing)
        {
            _lastFpsVisibility = showFps;
            _lastPingVisibility = showPing;

            if (statsText == null)
            {
                return;
            }

            statsText.enabled = showFps || showPing;
            if (!statsText.enabled)
            {
                statsText.text = string.Empty;
                return;
            }

            if (showFps && showPing)
            {
                statsText.text = ClientLocalizationRuntime.Translate($"FPS {fps}\nPING {ping} ms");
            }
            else if (showFps)
            {
                statsText.text = ClientLocalizationRuntime.Translate($"FPS {fps}");
            }
            else
            {
                statsText.text = ClientLocalizationRuntime.Translate($"PING {ping} ms");
            }
        }
    }
}
