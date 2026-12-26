using FishNet;
using FishNet.Managing.Timing;
using RAV.Scripts.Diagnostics;
using RAV.Scripts.UI.Localization;
using RAV.Scripts.UI.Settings;
using TMPro;
using UnityEngine;

namespace RAV.Scripts.UI.HUD
{
    public class PingController : MonoBehaviour
    {
        private const long WarningPingThresholdMilliseconds = 100;
        private const long CriticalPingThresholdMilliseconds = 150;
        private const long MaximumFontSizePingMilliseconds = 200;
        private const float MinimumPingFontSize = 15f;
        private const float MaximumPingFontSize = 40f;

        public TMP_Text pingText;
        [SerializeField] private float updateInterval = 0.25f;

        private float _nextUpdateTime;
        private long _lastPing = long.MinValue;
        private PingState _lastState = PingState.Unknown;

        private void Update()
        {
            using (ProfileScope.Measure("Client.UI.PingController.Update", DiagnosticsCategories.Ui))
            {
                if (Time.unscaledTime < _nextUpdateTime)
                {
                    return;
                }

                _nextUpdateTime = Time.unscaledTime + Mathf.Max(0.1f, updateInterval);

                if (pingText != null)
                {
                    pingText.enabled = ClientGameplaySettings.PingEnabled;
                    if (!pingText.enabled)
                    {
                        return;
                    }
                }

                ApplyPing(GetPing());
            }
        }

        private static long GetPing()
        {
            if (!InstanceFinder.IsClientStarted)
            {
                return -1;
            }

            TimeManager timeManager = InstanceFinder.TimeManager;
            if (timeManager == null)
            {
                return -1;
            }

            long ping = timeManager.RoundTripTime;
            long tickDeduction = (long)(timeManager.TickDelta * 2000d);
            return (long)Mathf.Max(1, ping - tickDeduction);
        }

        private void ApplyPing(long ping)
        {
            PingState state = ResolveState(ping);
            if (ping == _lastPing && state == _lastState)
            {
                return;
            }

            _lastPing = ping;
            _lastState = state;

            if (pingText != null)
            {
                pingText.text = ClientLocalizationRuntime.Translate($"Ping: {FormatPing(ping)}");
                pingText.enableAutoSizing = false;
                pingText.fontSize = GetPingFontSize(ping);
                pingText.color = GetPingColor(ping);
            }
        }

        public static string FormatPing(long ping)
        {
            return ping < 0 ? "--" : ping.ToString();
        }

        public static float GetPingFontSize(long ping)
        {
            if (ping < 0)
            {
                return MinimumPingFontSize;
            }

            float normalizedPing = Mathf.Clamp01(ping / (float)MaximumFontSizePingMilliseconds);
            return Mathf.Lerp(MinimumPingFontSize, MaximumPingFontSize, normalizedPing);
        }

        public static Color GetPingColor(long ping)
        {
            switch (ResolveState(ping))
            {
                case PingState.Warning:
                    return Color.yellow;
                case PingState.Critical:
                    return Color.red;
                default:
                    return Color.white;
            }
        }

        private static PingState ResolveState(long ping)
        {
            if (ping < 0)
            {
                return PingState.Unknown;
            }

            if (ping > CriticalPingThresholdMilliseconds)
            {
                return PingState.Critical;
            }

            if (ping > WarningPingThresholdMilliseconds)
            {
                return PingState.Warning;
            }

            return PingState.Normal;
        }

        private enum PingState
        {
            Unknown,
            Normal,
            Warning,
            Critical
        }
    }
}
