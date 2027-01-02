using System.Collections.Generic;
using RAV.Scripts.Core.Resources;
using RAV.Scripts.Server;
using UnityEngine;

namespace RAV.Scripts.Networking.Lobby
{
    public sealed class MatchBotPopulationService
    {
        public int FillToTarget(ServerRoom room, int targetPlayerCount, string defaultVehicleCode)
        {
            if (room == null || targetPlayerCount <= 0)
            {
                return 0;
            }

            int desiredBotCount = Mathf.Max(0, targetPlayerCount - room.RealPlayersCount());
            int existingBots = CountBots(room);
            int botsToAdd = Mathf.Max(0, desiredBotCount - existingBots);
            if (botsToAdd <= 0)
            {
                return 0;
            }

            List<string> vehicleCodes = BuildVehicleCodePool(defaultVehicleCode);
            if (vehicleCodes.Count == 0)
            {
                Debug.LogWarning("Cannot add match bots: no bot vehicle codes were found in registry or default settings.");
                return 0;
            }

            Shuffle(vehicleCodes);
            int botMmr = ServerSettings.GetBotMmr();
            var used = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
            foreach (Player member in room.players)
                if (member != null && !string.IsNullOrWhiteSpace(member.loginName))
                    used.Add(member.loginName.Trim());
            string[] names = GetBotNames();

            for (int i = 0; i < botsToAdd; i++)
            {
                if (i > 0 && i % vehicleCodes.Count == 0)
                {
                    Shuffle(vehicleCodes);
                }

                Player bot = new Player
                {
                    loginName = BuildBotName(names, used),
                    Connection = null,
                    token = string.Empty,
                    userId = 0,
                    mmr = botMmr,
                    activeVehicleId = 0,
                    activeVehicleCode = vehicleCodes[i % vehicleCodes.Count],
                    team = MatchTeam.None,
                    isBot = true,
                    randomPlayerConnected = true
                };

                room.AddPlayer(bot);
            }

            return botsToAdd;
        }

        private static int CountBots(ServerRoom room)
        {
            int count = 0;
            for (int i = 0; i < room.players.Count; i++)
            {
                Player player = room.players[i];
                if (player != null && player.isBot)
                {
                    count++;
                }
            }

            return count;
        }

        private static List<string> BuildVehicleCodePool(string defaultVehicleCode)
        {
            List<string> vehicleCodes = new List<string>(16);
            GameResourceManager.FillVehicleCodes(vehicleCodes);
            vehicleCodes.Remove("nv_l2_bastion");

            if (vehicleCodes.Count == 0 && !string.IsNullOrEmpty(defaultVehicleCode))
            {
                vehicleCodes.Add(defaultVehicleCode);
            }

            if (vehicleCodes.Count == 0)
            {
                string fallbackCode = GameResourceManager.GetFirstVehicleCode();
                if (!string.IsNullOrEmpty(fallbackCode))
                {
                    vehicleCodes.Add(fallbackCode);
                }
            }

            return vehicleCodes;
        }

        private static void Shuffle(List<string> values)
        {
            if (values == null)
            {
                return;
            }

            for (int i = values.Count - 1; i > 0; i--)
            {
                int swapIndex = Random.Range(0, i + 1);
                string temp = values[i];
                values[i] = values[swapIndex];
                values[swapIndex] = temp;
            }
        }

        private static string[] _botNames;

        private static string[] GetBotNames()
        {
            if (_botNames != null) return _botNames;
            TextAsset file = UnityEngine.Resources.Load<TextAsset>("RavBotNames");
            _botNames = file ? file.text.Split(new[] { '\r', '\n' }, System.StringSplitOptions.RemoveEmptyEntries)
                : System.Array.Empty<string>();
            return _botNames;
        }

        private static string BuildBotName(string[] names, HashSet<string> used)
        {
            if (names.Length > 0)
            {
                int start = Random.Range(0, names.Length);
                for (int i = 0; i < names.Length; i++)
                {
                    string name = names[(start + i) % names.Length].Trim();
                    if (name.Length > 0 && used.Add(name)) return name;
                }
            }

            string prefix = ServerSettings.GetBotNamePrefix();
            for (int i = 1; ; i++)
            {
                string fallback = prefix + i;
                if (used.Add(fallback)) return fallback;
            }
        }
    }
}
