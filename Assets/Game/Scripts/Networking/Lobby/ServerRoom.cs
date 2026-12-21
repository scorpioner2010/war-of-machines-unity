using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using FishNet.Connection;
using RAV.Scripts.Gameplay.Robots;
using RAV.Scripts.Server;
using RAV.Scripts.World.Spawns;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RAV.Scripts.Networking.Lobby
{
    public class ServerRoom : MonoBehaviour
    {
        private const int DefaultMmr = 1000;
        public const int NoSceneSlot = -1;

        public string roomId;
        public string roomName;
        public int maxPlayers;
        public string selectedLocation;
        public bool isInGame;
        public DateTime CreatedTime;
        public string loadedSceneName;
        public int handle;
        public int sceneSlotIndex = NoSceneSlot;
        public int sceneOffsetX;
        public List<Player> players = new List<Player>();
        public bool isAutoRoom;
        public event Action<ServerRoom> OnTimeIsUp;
        public NetworkGameplayTimer gameplayTimer;
        public bool isGameFinished;
        public bool spawnStarted;
        public bool spawnComplete;
        public bool matchEndSubmitted;
        public bool matchRewardsSent;
        public int matchId;
        public BattleSessionState BattleSession { get; } = new BattleSessionState();

        private MatchVisibilityService _visibility;
        private readonly MatchSpawnSideAssignment _spawnSideAssignment = new MatchSpawnSideAssignment();
        private readonly HashSet<int> _matchmakingPresentationReadyClientIds = new HashSet<int>();
        private float _matchmakingTimeRemaining;
        private bool _matchmakingTimerStarted;

        public bool IsEmpty => players.Count == 0;
        public bool IsActiveMatch => isInGame && !matchRewardsSent;
        // A fully spawned battle has its own timer and can finish with bots alone.
        public bool ShouldCancelEmptyStartup => IsActiveMatch && !spawnComplete
            && !isGameFinished && !matchEndSubmitted && !HasConnectedRealPlayers();

        public bool HasSceneSlot => sceneSlotIndex != NoSceneSlot;
        public bool HasLoadedScene => handle != 0;
        public MatchVisibilityService Visibility
        {
            get
            {
                if (_visibility == null)
                {
                    _visibility = new MatchVisibilityService();
                }

                return _visibility;
            }
        }

        private void OnDestroy()
        {
            BattleSession.Clear();

            if (_visibility != null)
            {
                _visibility.Stop();
            }

            if (gameplayTimer != null)
            {
                Destroy(gameplayTimer.gameObject);
            }
        }

        public void AssignSceneSlot(int slotIndex, int offsetX)
        {
            sceneSlotIndex = slotIndex;
            sceneOffsetX = offsetX;
        }

        public void AssignLoadedScene(Scene scene)
        {
            if (!scene.IsValid())
            {
                return;
            }

            loadedSceneName = scene.name;
            handle = scene.handle;
        }

        public Scene GetLoadedScene()
        {
            if (!HasLoadedScene)
            {
                return default;
            }

            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (scene.handle == handle)
                {
                    return scene;
                }
            }

            return default;
        }

        public void ClearSceneSlot()
        {
            sceneSlotIndex = NoSceneSlot;
            sceneOffsetX = 0;
        }

        public void ClearLoadedScene()
        {
            loadedSceneName = string.Empty;
            handle = 0;
        }

        private void SyncedTimeOnChange(float newTime)
        {
            RemoveNullPlayers();
            _matchmakingTimeRemaining = newTime;
            PublishMatchmakingState();
        }

        public void StartMatchmakingTimer()
        {
            _matchmakingTimeRemaining = ServerSettings.GetFindRoomSeconds();
            _matchmakingTimerStarted = true;
            RunMatchmakingTimer().Forget();
        }

        private async UniTask RunMatchmakingTimer()
        {
            float currentTime = _matchmakingTimeRemaining > 0f
                ? _matchmakingTimeRemaining
                : ServerSettings.GetFindRoomSeconds();

            _matchmakingTimeRemaining = currentTime;
            
            while (currentTime > 0 && !isInGame)
            {
                await UniTask.Delay(1000);
                currentTime--;
                _matchmakingTimeRemaining = currentTime;
                SyncedTimeOnChange(currentTime);
            }

            if (!isInGame && RealPlayersCount() > 0)
            {
                OnTimeIsUp?.Invoke(this);
            }
        }
        
        public void AddPlayer(Player player)
        {
            if (player == null)
            {
                return;
            }

            players.Add(player);

            if (!isInGame)
            {
                PublishMatchmakingState();
            }
        }

        public MatchSpawnSideAssignment SpawnSideAssignment => _spawnSideAssignment;

        public void RemovePlayer(Player player)
        {
            RemoveNullPlayers();
            if (player != null)
            {
                players.Remove(player);
            }

            if (!isInGame)
            {
                PublishMatchmakingState();
            }
        }

        private void PublishMatchmakingState()
        {
            if (isInGame)
            {
                return;
            }

            float timeRemaining = _matchmakingTimerStarted
                ? _matchmakingTimeRemaining
                : ServerSettings.GetFindRoomSeconds();
            RoomController.UpdateTimer(timeRemaining, players);
        }
        
        public int PlayersCount()
        {
            return players.Count;
        }

        public int RealPlayersCount()
        {
            int count = 0;
            for (int i = 0; i < players.Count; i++)
            {
                Player player = players[i];
                if (player != null && !player.isBot)
                {
                    count++;
                }
            }

            return count;
        }

        public int ConnectedRealPlayersCount()
        {
            int count = 0;
            for (int i = 0; i < players.Count; i++)
            {
                Player player = players[i];
                if (player != null
                    && !player.isBot
                    && !player.leftBattle
                    && player.Connection != null)
                {
                    count++;
                }
            }

            return count;
        }

        public bool HasConnectedRealPlayers()
        {
            return ConnectedRealPlayersCount() > 0;
        }

        public bool MarkMatchmakingPresentationReady(NetworkConnection connection)
        {
            if (!isInGame || connection == null)
            {
                return false;
            }

            Player player = GetPlayerByConnection(connection);
            if (player == null || player.isBot)
            {
                return false;
            }

            return _matchmakingPresentationReadyClientIds.Add(connection.ClientId);
        }

        public bool AreAllRealPlayersReadyForPresentation()
        {
            int realPlayers = RealPlayersCount();
            return realPlayers > 0 && _matchmakingPresentationReadyClientIds.Count >= realPlayers;
        }

        public bool HasPlayer(NetworkConnection connection)
        {
            if (connection == null)
            {
                return false;
            }

            return GetPlayerByConnection(connection) != null;
        }
        
        public bool HasPlayer(int clientId)
        {
            for (int i = 0; i < players.Count; i++)
            {
                Player player = players[i];
                if (player != null && player.Connection != null && player.Connection.ClientId == clientId)
                {
                    return true;
                }
            }

            return false;
        }

        public Player GetPlayerByConnection(NetworkConnection connection)
        {
            if (connection == null)
            {
                return null;
            }

            for (int i = 0; i < players.Count; i++)
            {
                Player player = players[i];
                if (player != null && player.Connection == connection)
                {
                    return player;
                }
            }

            return null;
        }
        
        public Player GetPlayerByName(string name)
        {
            for (int i = 0; i < players.Count; i++)
            {
                Player player = players[i];
                if (player != null && player.loginName == name)
                {
                    return player;
                }
            }

            return null;
        }

        public Player GetPlayerByUserId(int userId)
        {
            for (int i = 0; i < players.Count; i++)
            {
                Player player = players[i];
                if (player != null && player.userId == userId)
                {
                    return player;
                }
            }

            return null;
        }

        public Player GetPlayerByVehicle(VehicleRoot vehicleRoot)
        {
            if (vehicleRoot == null)
            {
                return null;
            }

            for (int i = 0; i < players.Count; i++)
            {
                Player player = players[i];
                if (player != null && player.playerRoot == vehicleRoot)
                {
                    return player;
                }
            }

            return null;
        }

        public List<Player> GetPlayers()
        {
            return players;
        }

        public void BeginBattleSession()
        {
            _spawnSideAssignment.EnsureAssigned();
            BattleSession.Begin(players);
        }
        
        public List<Player> GetRealPlayers()
        {
            List<Player> realPlayers = new List<Player>();

            foreach (Player player in players)
            {
                if (player != null && player.isBot == false)
                {
                    realPlayers.Add(player);
                }
            }

            return realPlayers;
        }

        public bool AreAllRealPlayersLoaded()
        {
            bool hasRealPlayer = false;

            for (int i = 0; i < players.Count; i++)
            {
                Player player = players[i];
                if (player == null || player.isBot || player.leftBattle)
                {
                    continue;
                }

                hasRealPlayer = true;
                if (!player.randomPlayerConnected)
                {
                    return false;
                }
            }

            return hasRealPlayer;
        }

        public void AssignTeams()
        {
            List<Player> realPlayers = new List<Player>();
            List<Player> botPlayers = new List<Player>();

            for (int i = 0; i < players.Count; i++)
            {
                Player player = players[i];
                if (player != null)
                {
                    player.team = MatchTeam.None;
                    if (player.isBot)
                    {
                        botPlayers.Add(player);
                    }
                    else
                    {
                        realPlayers.Add(player);
                    }
                }
            }

            int teamACount = 0;
            int teamBCount = 0;
            int teamAMmr = 0;
            int teamBMmr = 0;
            bool preferTeamA = true;

            realPlayers.Sort(CompareForTeamBalance);
            AssignPlayersToBalancedTeams(realPlayers, ref teamACount, ref teamBCount, ref teamAMmr, ref teamBMmr, ref preferTeamA);

            botPlayers.Sort(CompareForTeamBalance);
            int teamATargetCount = (realPlayers.Count + botPlayers.Count + 1) / 2;
            int teamBTargetCount = realPlayers.Count + botPlayers.Count - teamATargetCount;
            int teamASlotsForBots = Mathf.Max(0, teamATargetCount - teamACount);
            int teamBSlotsForBots = Mathf.Max(0, teamBTargetCount - teamBCount);
            AssignBotsToTeamSlots(botPlayers, ref teamASlotsForBots, ref teamBSlotsForBots, ref preferTeamA);
        }

        private static void AssignBotsToTeamSlots(
            List<Player> botPlayers,
            ref int teamASlots,
            ref int teamBSlots,
            ref bool preferTeamA)
        {
            for (int i = 0; i < botPlayers.Count; i++)
            {
                Player bot = botPlayers[i];
                if (bot == null)
                {
                    continue;
                }

                MatchTeam team;
                if (teamASlots > teamBSlots)
                {
                    team = MatchTeam.TeamA;
                }
                else if (teamBSlots > teamASlots)
                {
                    team = MatchTeam.TeamB;
                }
                else
                {
                    team = preferTeamA ? MatchTeam.TeamA : MatchTeam.TeamB;
                }

                bot.team = team;
                if (team == MatchTeam.TeamA)
                {
                    teamASlots--;
                }
                else
                {
                    teamBSlots--;
                }

                preferTeamA = !preferTeamA;
            }
        }

        private static void AssignPlayersToBalancedTeams(
            List<Player> playersForBalance,
            ref int teamACount,
            ref int teamBCount,
            ref int teamAMmr,
            ref int teamBMmr,
            ref bool preferTeamA)
        {
            for (int i = 0; i < playersForBalance.Count; i++)
            {
                Player player = playersForBalance[i];
                if (player == null)
                {
                    continue;
                }

                MatchTeam team = ChooseTeam(teamACount, teamBCount, teamAMmr, teamBMmr, preferTeamA);

                player.team = team;
                if (team == MatchTeam.TeamA)
                {
                    teamACount++;
                    teamAMmr += GetMmr(player);
                }
                else
                {
                    teamBCount++;
                    teamBMmr += GetMmr(player);
                }

                preferTeamA = !preferTeamA;
            }
        }

        private static MatchTeam ChooseTeam(int teamACount, int teamBCount, int teamAMmr, int teamBMmr, bool preferTeamA)
        {
            if (teamACount < teamBCount)
            {
                return MatchTeam.TeamA;
            }

            if (teamBCount < teamACount)
            {
                return MatchTeam.TeamB;
            }

            if (teamAMmr < teamBMmr)
            {
                return MatchTeam.TeamA;
            }

            if (teamBMmr < teamAMmr)
            {
                return MatchTeam.TeamB;
            }

            return preferTeamA ? MatchTeam.TeamA : MatchTeam.TeamB;
        }

        private static int CompareForTeamBalance(Player left, Player right)
        {
            int leftMmr = GetMmr(left);
            int rightMmr = GetMmr(right);

            if (leftMmr != rightMmr)
            {
                return rightMmr.CompareTo(leftMmr);
            }

            int leftClientId = GetClientId(left);
            int rightClientId = GetClientId(right);
            if (leftClientId != rightClientId)
            {
                return leftClientId.CompareTo(rightClientId);
            }

            string leftName = left != null ? left.loginName : string.Empty;
            string rightName = right != null ? right.loginName : string.Empty;
            return string.Compare(leftName, rightName, StringComparison.Ordinal);
        }

        private static int GetMmr(Player player)
        {
            if (player == null || player.mmr <= 0)
            {
                return DefaultMmr;
            }

            return player.mmr;
        }

        private static int GetClientId(Player player)
        {
            if (player == null || player.Connection == null)
            {
                return int.MaxValue;
            }

            return player.Connection.ClientId;
        }

        public bool IsFull()
        {
            return RealPlayersCount() >= maxPlayers;
        }

        public string GetApiToken()
        {
            foreach (Player player in players)
            {
                if (player != null && !string.IsNullOrEmpty(player.token))
                {
                    return player.token;
                }
            }

            return string.Empty;
        }

        private void RemoveNullPlayers()
        {
            for (int i = players.Count - 1; i >= 0; i--)
            {
                if (players[i] == null)
                {
                    players.RemoveAt(i);
                }
            }
        }
    }
}
