using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using RAV.Scripts.Networking;
using RAV.Scripts.UI.Localization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Entry = RAV.Scripts.Networking.BattleServerDirectory.Entry;

namespace RAV.Scripts.UI.Helpers
{
    public sealed class BattleServerBrowser : MonoBehaviour
    {
        [SerializeField] private BattleServerRow rowTemplate;
        [SerializeField] private TMP_Text message;
        [SerializeField] private TMP_Text heading;
        [SerializeField] private Button login;
        [SerializeField] private RectTransform panel;
        [SerializeField] private float refreshSeconds = 5f;

        private readonly List<BattleServerRow> _rows = new List<BattleServerRow>();
        private List<Entry> _entries;
        private CancellationTokenSource _lifetime;
        private int _timeout;
        public string SelectedId { get; private set; }
        public string SelectedApi { get; private set; }

        public void Initialize(int timeout)
        {
            _timeout = timeout;
            gameObject.SetActive(true);
        }

        private void OnEnable()
        {
            _lifetime = new CancellationTokenSource();
            StartCoroutine(Refresh(_lifetime.Token));
        }

        private void OnDisable()
        {
            StopAllCoroutines();
            _lifetime?.Cancel();
            _lifetime?.Dispose();
            _lifetime = null;
        }

        private IEnumerator Refresh(CancellationToken cancellation)
        {
            _entries = null;
            foreach (var row in _rows)
            {
                row.gameObject.SetActive(false);
            }
            ShowMessage("Checking servers...");
            while (true)
            {
                yield return BattleServerDirectory.Request(_timeout, ShowServers, SelectedApi);
                if (_entries != null)
                {
                    yield return UpdateLatency(_entries, cancellation);
                }

                yield return new WaitForSecondsRealtime(Mathf.Max(2f, refreshSeconds));
            }
        }

        private void ShowMessage(string text)
        {
            login.interactable = text == null;
            bool choiceNeeded = text != null && _entries != null && _entries.Count > 0;
            heading.gameObject.SetActive(!choiceNeeded);
            message.rectTransform.anchoredPosition = choiceNeeded ? heading.rectTransform.anchoredPosition : new Vector2(0, -65);
            message.rectTransform.sizeDelta = choiceNeeded ? heading.rectTransform.sizeDelta : new Vector2(386, 32);
            message.gameObject.SetActive(text != null);
            if (text != null)
            {
                message.text = ClientLocalizationRuntime.Translate(text);
            }
        }

        public void ShowServers(List<Entry> entries, string api)
        {
            _entries = entries;
            int count = entries?.Count ?? 0;
            panel.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 52 + 44 * Mathf.Clamp(count, 1, 4));
            for (int i = count; i < _rows.Count; i++)
            {
                _rows[i].gameObject.SetActive(false);
            }

            if (count == 0)
            {
                ShowMessage(entries == null ? "Server list unavailable" : "No servers online");
                return;
            }

            SelectedApi = api;
            // Keep the initial recommendation from the API, then stabilize the order while counts change.
            if (SelectedId == null)
            {
                SelectedId = entries[0].serverId;
            }

            entries.Sort((a, b) => string.CompareOrdinal(a.serverId, b.serverId));
            for (int i = 0; i < count; i++)
            {
                if (i == _rows.Count)
                {
                    _rows.Add(Instantiate(rowTemplate, rowTemplate.transform.parent, false));
                }

                var row = _rows[i];
                row.gameObject.SetActive(true);
                row.Bind(entries[i], Select);
            }

            Select(SelectedId);
        }

        private void Select(string id)
        {
            SelectedId = id;
            bool found = false;
            for (int i = 0; i < _entries.Count; i++)
            {
                bool selected = _entries[i].serverId == id;
                found |= selected;
                _rows[i].Select(selected);
            }

            ShowMessage(found ? null : "Choose another server");
        }

        private IEnumerator UpdateLatency(List<Entry> entries, CancellationToken cancellation)
        {
            const int batchSize = 16;
            for (int offset = 0; offset < entries.Count; offset += batchSize)
            {
                var tasks = new Task<int?>[Math.Min(entries.Count - offset, batchSize)];
                for (int i = 0; i < tasks.Length; i++)
                {
                    Entry entry = entries[offset + i];
                    tasks[i] = ServerLatencyProbe.MeasureAsync(entry.address, (ushort)entry.port, cancellation);
                }

                var pending = Task.WhenAll(tasks);
                while (!pending.IsCompleted)
                {
                    yield return null;
                }

                for (int i = 0; i < tasks.Length; i++)
                {
                    _rows[offset + i].SetLatency(tasks[i].Status == TaskStatus.RanToCompletion ? tasks[i].Result : null);
                }
            }
        }
    }
}
