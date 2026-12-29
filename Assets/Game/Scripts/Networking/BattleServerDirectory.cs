using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using RAV.Scripts.API;
using UnityEngine;
using UnityEngine.Networking;

namespace RAV.Scripts.Networking
{
    public static class BattleServerDirectory
    {
        [Serializable]
        public sealed class Entry
        {
            public string serverId;
            public string region;
            public bool isOnline;
            public string address;
            public int port;
            public int playersOnline;
        }

        [Serializable]
        private sealed class Status
        {
            public Entry[] servers = null;
        }

        public static List<Entry> Parse(string json, bool local)
        {
            Status status;
            try
            {
                status = JsonUtility.FromJson<Status>(json);
            }
            catch (ArgumentException)
            {
                return null;
            }

            if (status?.servers == null)
            {
                return null;
            }

            var entries = new List<Entry>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (Entry item in status.servers)
            {
                if (item == null || !item.isOnline || string.IsNullOrWhiteSpace(item.serverId)
                    || item.port < 1 || item.port > ushort.MaxValue || item.playersOnline < 0
                    || string.IsNullOrWhiteSpace(item.address))
                {
                    continue;
                }

                item.address = item.address.Trim();
                bool loopback = string.Equals(item.address, "localhost", StringComparison.OrdinalIgnoreCase)
                    || (IPAddress.TryParse(item.address, out IPAddress ip) && IPAddress.IsLoopback(ip));
                if (loopback != local || Uri.CheckHostName(item.address) == UriHostNameType.Unknown
                    || !ids.Add(item.serverId))
                {
                    continue;
                }

                if (local)
                {
                    item.address = "127.0.0.1";
                }
                entries.Add(item);
            }

            return entries;
        }

        public static IEnumerator Request(int timeoutSeconds, Action<List<Entry>, string> complete, string selectedApi = null)
        {
            string[] bases = selectedApi == null ? HttpLink.GetBaseCandidates() : new[] { selectedApi };
            foreach (string api in bases)
            {
                bool local = HttpLink.IsLocalBase(api);
                using (var request = UnityWebRequest.Get(api + "/unity-server/status"))
                {
                    request.timeout = Mathf.Clamp(timeoutSeconds, 1, local ? 2 : int.MaxValue);
                    yield return request.SendWebRequest();
                    if (request.result != UnityWebRequest.Result.Success)
                    {
                        continue;
                    }

                    var entries = Parse(request.downloadHandler.text, local);
                    if (entries == null)
                    {
                        continue;
                    }

                    HttpLink.SetResolvedBase(api);
                    complete(entries, api);
                    yield break;
                }
            }

            complete(null, null);
        }
    }
}
