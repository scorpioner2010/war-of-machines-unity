using System;
using RAV.Scripts.Networking;
using RAV.Scripts.UI.Localization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RAV.Scripts.UI.Helpers
{
    public sealed class BattleServerRow : MonoBehaviour
    {
        [SerializeField] private Button button;
        [SerializeField] private TMP_Text serverName;
        [SerializeField] private TMP_Text online;
        [SerializeField] private TMP_Text ping;
        [SerializeField] private GameObject checkmark;

        private string _serverId;
        private string _address;
        private int _port;

        public void Bind(BattleServerDirectory.Entry entry, Action<string> choose)
        {
            if (_serverId == null)
            {
                button.onClick.AddListener(() => choose(_serverId));
            }

            if (_serverId != entry.serverId || _address != entry.address || _port != entry.port)
            {
                SetLatency(null);
            }

            _serverId = entry.serverId;
            _address = entry.address;
            _port = entry.port;
            ClientLocalizationRuntime.PreserveValue(serverName);
            string region = entry.region;
            // Preserve distinguishing suffixes for long server IDs on narrow screens.
            string id = entry.serverId;
            if (id.Length > 24)
            {
                id = id.Substring(0, 11) + "..." + id.Substring(id.Length - 9);
            }

            serverName.text = string.IsNullOrWhiteSpace(region) || region == "default" || region.Length + id.Length > 22
                ? id : region + "  /  " + id;
            online.text = entry.playersOnline.ToString();
        }

        public void Select(bool selected)
        {
            checkmark.SetActive(selected);
            serverName.color = selected ? new Color32(255, 209, 108, 255) : Color.white;
        }

        public void SetLatency(int? milliseconds)
        {
            ping.text = milliseconds.HasValue ? milliseconds + " " + ClientLocalizationRuntime.Translate("ms") : "--";
            ping.color = !milliseconds.HasValue ? Color.gray
                : milliseconds <= 100 ? new Color32(165, 239, 145, 255)
                : milliseconds <= 150 ? new Color32(255, 214, 120, 255) : new Color32(255, 135, 110, 255);
        }
    }
}
