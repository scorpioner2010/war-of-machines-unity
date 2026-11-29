using FishNet;
using FishNet.Managing.Timing;
using RAV.Scripts.Diagnostics;
using RAV.Scripts.UI.Localization;
using TMPro;
using UnityEngine;

namespace RAV.Scripts.UI.HUD
{
    public class PingController : MonoBehaviour
    {
        public TMP_Text pingText;
        public GameObject criticalPing;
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
                if (state == PingState.Warning)
                {
                    pingText.color = Color.yellow;
                }
                else if (state == PingState.Critical)
                {
                    pingText.color = Color.red;
                }
                else
                {
                    pingText.color = Color.white;
                }
            }

            if (criticalPing != null)
            {
                bool showCritical = state == PingState.Critical;
                if (criticalPing.activeSelf != showCritical)
                {
                    criticalPing.SetActive(showCritical);
                }
            }
        }

        public static string FormatPing(long ping)
        {
            return ping < 0 ? "--" : ping.ToString();
        }

        private static PingState ResolveState(long ping)
        {
            if (ping < 0)
            {
                return PingState.Unknown;
            }

            if (ping > 150)
            {
                return PingState.Critical;
            }

            if (ping > 80)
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
