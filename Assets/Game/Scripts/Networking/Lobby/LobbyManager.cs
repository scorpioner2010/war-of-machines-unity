using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using FishNet.Connection;
using FishNet.Managing.Scened;
using FishNet.Object;
using RAV.Scripts.API.Endpoints;
using RAV.Scripts.API.Models;
using RAV.Scripts.Audio;
using RAV.Scripts.Diagnostics;
using RAV.Scripts.Gameplay.Robots;
using RAV.Scripts.MenuController;
using RAV.Scripts.Networking.Sessions;
using RAV.Scripts.Server;
using RAV.Scripts.Testing;
using RAV.Scripts.UI.Helpers;
using RAV.Scripts.UI.Lobby;
using RAV.Scripts.UI.Localization;
using UnityEngine;

namespace RAV.Scripts.Networking.Lobby
{
    public class LobbyManager : NetworkBehaviour
    {
        private const float MatchmakingPresentationReadyTimeoutSeconds = 5f;

        [SerializeField] private ServerRoom serverRoomPrefab;

        private readonly MatchBotPopulationService _botPopulationService = new MatchBotPopulationService();

        public override void OnStartClient()
        {
            base.OnStartClient();
            GameplayRuntimeDiagnostics.BeginClientSession();
            GameplayRuntimeDiagnostics.RecordClient("lobby_client_started", "object", name);

#if UNITY_EDITOR
            if (ClientVehicleTestMode.IsEnabled)
            {
                return;
            }
#endif

            RequestServerSettingsServerRpc();
        }

        [ServerRpc(RequireOwnership = false)]
        public void FindMatchServerRpc(string selectedLocation, NetworkConnection sender = null)
        {
            if (!ServerPlayerSessions.TryGetAuthenticated(sender, out ServerPlayerSession session))
            {
                GameplayRuntimeDiagnostics.Record(
                    "match_request_rejected",
                    "reason", "session_not_authenticated",
                    "client_id", sender != null ? sender.ClientId : -1);
                return;
            }

            if (session.Profile == null)
            {
                GameplayRuntimeDiagnostics.Record(
                    "match_request_rejected",
                    "reason", "profile_not_loaded",
                    "client_id", sender.ClientId,
                    "user_id", session.UserId);
                return;
            }

            if (BattleSessionRegistry.IsVehicleLockedForUser(session.UserId, session.Profile.activeVehicleId))
            {
                GameplayRuntimeDiagnostics.Record(
                    "match_request_rejected",
                    "reason", "user_has_active_battle",
                    "client_id", sender.ClientId,
                    "user_id", session.UserId);
                TargetMatchRequestRejectedRpc(sender, "Robot is still in battle.");
                return;
            }

            Player player = CreatePlayer(sender);
            if (player == null || player.Connection == null || player.userId <= 0)
            {
                GameplayRuntimeDiagnostics.Record(
                    "match_request_rejected",
                    "reason", "player_creation_failed",
                    "client_id", sender != null ? sender.ClientId : -1);
                return;
            }

            ServerRoom room = LobbyRooms.GetNotFullAutoRoom();
            if (room == null)
            {
                room = CreateMatchmakingRoom(selectedLocation);
                LobbyRooms.AddRoom(room);
                room.OnTimeIsUp += StartGame;
                room.StartMatchmakingTimer();
            }

            room.AddPlayer(player);
            GameplayRuntimeDiagnostics.Record(
                "match_request_accepted",
                "room_id", room.roomId,
                "client_id", sender.ClientId,
                "user_id", player.userId,
                "username", player.loginName,
                "vehicle_code", player.activeVehicleCode,
                "room_players", room.GetPlayers().Count);

            if (room.IsFull())
            {
                StartGame(room);
            }
        }

        [ServerRpc(RequireOwnership = false)]
        private void RequestServerSettingsServerRpc(NetworkConnection sender = null)
        {
            if (!ServerPlayerSessions.TryGetAuthenticated(sender, out _))
            {
                return;
            }

            SendServerSettings(sender);
        }

        [Server]
        private void SendServerSettings(NetworkConnection target)
        {
            if (target == null)
            {
                return;
            }

            GunDispersionGlobalSettings gunDispersion = ServerSettings.GetGunDispersion();
            RobotMovementGlobalSettings robotMovement = ServerSettings.GetRobotMovement();
            ProjectileBallisticsGlobalSettings projectileBallistics = ServerSettings.GetProjectileBallistics();
            VehicleInputSyncSettings vehicleInputSync = ServerSettings.GetVehicleInputSync();
            MatchSceneGlobalSettings matchScene = ServerSettings.GetMatchScene();
            TargetServerSettingsRpc(
                target,
                ServerSettings.GetMaxPlayersForFindRoom(),
                ServerSettings.GetFindRoomSeconds(),
                robotMovement.fallbackMaxSpeed,
                robotMovement.fallbackAcceleration,
                robotMovement.fallbackTraverseSpeedDegPerSecond,
                robotMovement.nvStoppingAccelerationMultiplier,
                robotMovement.iaStoppingAccelerationMultiplier,
                robotMovement.standardAccelerationMultiplier,
                robotMovement.standardBrakingMultiplier,
                robotMovement.leggedAccelerationMultiplier,
                robotMovement.leggedStoppingAccelerationMultiplier,
                robotMovement.leggedBrakingMultiplier,
                robotMovement.leggedAnimationReferenceSpeed,
                robotMovement.leggedAnimationMinSpeedMultiplier,
                robotMovement.leggedAnimationMaxSpeedMultiplier,
                robotMovement.leggedAnimationSpeedExponent,
                robotMovement.leggedStepDistanceMultiplier,
                robotMovement.leggedStepHeightMultiplier,
                robotMovement.leggedTurnStepDurationMultiplier,
                robotMovement.leggedTransitionSpeedMultiplier,
                robotMovement.gravity,
                robotMovement.groundedSnap,
                gunDispersion.enabled,
                gunDispersion.expandTime,
                gunDispersion.accuracyReferenceDistanceMeters,
                gunDispersion.uiMinDiameter,
                gunDispersion.uiMaxDiameter,
                gunDispersion.uiFullyAimedPixelsPerDegreeAtMaxZoom,
                gunDispersion.uiFullyAimedPixelsPerDegreeAtMaxDistance,
                gunDispersion.uiBloomPixelsPerDegreeAtMaxZoom,
                gunDispersion.uiBloomPixelsPerDegreeAtMaxDistance,
                gunDispersion.uiDiameterLerpSpeed,
                gunDispersion.uiReticleHorizontalLerpSpeed,
                gunDispersion.uiReticleVerticalLerpSpeed,
                gunDispersion.uiSniperReticleHorizontalLerpSpeed,
                gunDispersion.uiSniperReticleVerticalLerpSpeed,
                gunDispersion.serverSyncInterval,
                gunDispersion.serverSyncDeadZoneDeg,
                projectileBallistics.projectileGravity,
                projectileBallistics.useBallisticCompensation,
                projectileBallistics.preferHighArc,
                projectileBallistics.debugBallisticTrajectory,
                vehicleInputSync.sendInterval,
                vehicleInputSync.yawPitchSendDeadzoneDeg,
                vehicleInputSync.aimPointSendDeadzoneMeters,
                matchScene.sceneSlotSpacingX,
                matchScene.sceneValidationTimeout,
                matchScene.endGameDelayMilliseconds,
                matchScene.matchDurationSeconds
            );
        }

        [TargetRpc]
        private void TargetServerSettingsRpc(
            NetworkConnection target,
            int maxPlayersForFindRoom,
            int findRoomSeconds,
            float robotFallbackMaxSpeed,
            float robotFallbackAcceleration,
            float robotFallbackTraverseSpeed,
            float robotNvStoppingAccelerationMultiplier,
            float robotIaStoppingAccelerationMultiplier,
            float robotStandardAccelerationMultiplier,
            float robotStandardBrakingMultiplier,
            float robotLeggedAccelerationMultiplier,
            float robotLeggedStoppingAccelerationMultiplier,
            float robotLeggedBrakingMultiplier,
            float robotLeggedAnimationReferenceSpeed,
            float robotLeggedAnimationMinSpeedMultiplier,
            float robotLeggedAnimationMaxSpeedMultiplier,
            float robotLeggedAnimationSpeedExponent,
            float robotLeggedStepDistanceMultiplier,
            float robotLeggedStepHeightMultiplier,
            float robotLeggedTurnStepDurationMultiplier,
            float robotLeggedTransitionSpeedMultiplier,
            float robotGravity,
            float robotGroundedSnap,
            bool gunDispersionEnabled,
            float gunDispersionExpandTime,
            float gunDispersionAccuracyReferenceDistanceMeters,
            float gunDispersionUiMinDiameter,
            float gunDispersionUiMaxDiameter,
            float gunDispersionUiFullyAimedPixelsPerDegreeAtMaxZoom,
            float gunDispersionUiFullyAimedPixelsPerDegreeAtMaxDistance,
            float gunDispersionUiBloomPixelsPerDegreeAtMaxZoom,
            float gunDispersionUiBloomPixelsPerDegreeAtMaxDistance,
            float gunDispersionUiDiameterLerpSpeed,
            float gunDispersionUiReticleHorizontalLerpSpeed,
            float gunDispersionUiReticleVerticalLerpSpeed,
            float gunDispersionUiSniperReticleHorizontalLerpSpeed,
            float gunDispersionUiSniperReticleVerticalLerpSpeed,
            float gunDispersionServerSyncInterval,
            float gunDispersionServerSyncDeadZoneDeg,
            float projectileGravity,
            bool projectileUseBallisticCompensation,
            bool projectilePreferHighArc,
            bool projectileDebugBallisticTrajectory,
            float inputSendInterval,
            float inputYawPitchSendDeadzoneDeg,
            float inputAimPointSendDeadzoneMeters,
            int matchSceneSlotSpacingX,
            float matchSceneValidationTimeout,
            int matchEndGameDelayMilliseconds,
            float matchDurationSeconds)
        {
            RemoteServerSettings.Apply(
                maxPlayersForFindRoom,
                findRoomSeconds,
                robotFallbackMaxSpeed,
                robotFallbackAcceleration,
                robotFallbackTraverseSpeed,
                robotNvStoppingAccelerationMultiplier,
                robotIaStoppingAccelerationMultiplier,
                robotStandardAccelerationMultiplier,
                robotStandardBrakingMultiplier,
                robotLeggedAccelerationMultiplier,
                robotLeggedStoppingAccelerationMultiplier,
                robotLeggedBrakingMultiplier,
                robotLeggedAnimationReferenceSpeed,
                robotLeggedAnimationMinSpeedMultiplier,
                robotLeggedAnimationMaxSpeedMultiplier,
                robotLeggedAnimationSpeedExponent,
                robotLeggedStepDistanceMultiplier,
                robotLeggedStepHeightMultiplier,
                robotLeggedTurnStepDurationMultiplier,
                robotLeggedTransitionSpeedMultiplier,
                robotGravity,
                robotGroundedSnap,
                gunDispersionEnabled,
                gunDispersionExpandTime,
                gunDispersionAccuracyReferenceDistanceMeters,
                gunDispersionUiMinDiameter,
                gunDispersionUiMaxDiameter,
                gunDispersionUiFullyAimedPixelsPerDegreeAtMaxZoom,
                gunDispersionUiFullyAimedPixelsPerDegreeAtMaxDistance,
                gunDispersionUiBloomPixelsPerDegreeAtMaxZoom,
                gunDispersionUiBloomPixelsPerDegreeAtMaxDistance,
                gunDispersionUiDiameterLerpSpeed,
                gunDispersionUiReticleHorizontalLerpSpeed,
                gunDispersionUiReticleVerticalLerpSpeed,
                gunDispersionUiSniperReticleHorizontalLerpSpeed,
                gunDispersionUiSniperReticleVerticalLerpSpeed,
                gunDispersionServerSyncInterval,
                gunDispersionServerSyncDeadZoneDeg,
                projectileGravity,
                projectileUseBallisticCompensation,
                projectilePreferHighArc,
                projectileDebugBallisticTrajectory,
                inputSendInterval,
                inputYawPitchSendDeadzoneDeg,
                inputAimPointSendDeadzoneMeters,
                matchSceneSlotSpacingX,
                matchSceneValidationTimeout,
                matchEndGameDelayMilliseconds,
                matchDurationSeconds
            );
        }

        [ServerRpc(RequireOwnership = false)]
        public void CancelFindRoomServerRpc(NetworkConnection sender = null)
        {
            if (!ServerPlayerSessions.TryGetAuthenticated(sender, out _))
            {
                return;
            }

            ServerRoom room = LobbyRooms.GetRoomByConnection(sender);
            if (room != null && room.isInGame)
            {
                return;
            }

            if (room != null)
            {
                Player player = room.GetPlayerByConnection(sender);
                if (player != null)
                {
                    LobbyRooms.RemovePlayerFromRoom(room.roomId, player.loginName);
                }
            }

            TargetMatchmakingCancelledRpc(sender);
        }

        [ServerRpc(RequireOwnership = false)]
        public void MatchmakingPresentationReadyServerRpc(NetworkConnection sender = null)
        {
            if (sender == null || !ServerPlayerSessions.TryGetAuthenticated(sender, out _))
            {
                return;
            }

            ServerRoom room = LobbyRooms.GetRoomByConnection(sender);
            if (room == null || !room.MarkMatchmakingPresentationReady(sender))
            {
                return;
            }

            GameplayRuntimeDiagnostics.Record(
                "matchmaking_presentation_ready",
                "room_id", room.roomId,
                "client_id", sender.ClientId,
                "all_clients_ready", room.AreAllRealPlayersReadyForPresentation());
        }

        private void StartGame(ServerRoom room)
        {
            if (room == null || room.isInGame)
            {
                return;
            }

            List<NetworkConnection> connections = GetRealPlayerConnections(room);
            if (connections.Count == 0)
            {
                LobbyRooms.RemoveRoom(room);
                return;
            }

            bool requiresMatchmakingCompletion = room.RealPlayersCount() < room.maxPlayers;
            GameplayRuntimeDiagnostics.Record(
                "match_starting",
                "room_id", room.roomId,
                "map", room.selectedLocation,
                "real_players", connections.Count,
                "target_players", room.maxPlayers);
            if (ServerSettings.AreBotsEnabled())
            {
                int botsAdded = _botPopulationService.FillToTarget(
                    room,
                    room.maxPlayers,
                    ServerSettings.GetDefaultBotVehicleCode());
                GameplayRuntimeDiagnostics.Record(
                    "bots_added_to_match",
                    "room_id", room.roomId,
                    "count", botsAdded,
                    "total_players", room.GetPlayers().Count);
            }

            room.isInGame = true;
            room.AssignTeams();
            room.BeginBattleSession();
            StartApiMatch(room).Forget();
            NotifyMatchStarting(connections);
            ContinueStartingGameAsync(room, requiresMatchmakingCompletion).Forget();
        }

        private async UniTask ContinueStartingGameAsync(ServerRoom room, bool waitForMatchmakingCompletion)
        {
            if (waitForMatchmakingCompletion)
            {
                await WaitForMatchmakingPresentationAsync(room);
            }

            if (room == null || !room.isInGame)
            {
                return;
            }

            List<NetworkConnection> connections = GetRealPlayerConnections(room);
            if (connections.Count == 0)
            {
                List<int> usersToRefresh = new List<int>();
                foreach (Player player in room.GetRealPlayers())
                {
                    if (player != null && player.userId > 0)
                    {
                        usersToRefresh.Add(player.userId);
                    }
                }

                room.BattleSession.Clear();
                LobbyRooms.RemoveRoom(room);
                for (int i = 0; i < usersToRefresh.Count; i++)
                {
                    GameplaySpawner.In?.RefreshBattleSessionSnapshot(usersToRefresh[i]);
                }

                return;
            }

            LoadScene(room, connections);
        }

        private static async UniTask WaitForMatchmakingPresentationAsync(ServerRoom room)
        {
            float deadline = Time.realtimeSinceStartup + MatchmakingPresentationReadyTimeoutSeconds;
            while (room != null && room.isInGame && !room.AreAllRealPlayersReadyForPresentation() && Time.realtimeSinceStartup < deadline)
            {
                await UniTask.Delay(TimeSpan.FromMilliseconds(50), ignoreTimeScale: true);
            }

            if (room != null && !room.AreAllRealPlayersReadyForPresentation())
            {
                GameplayRuntimeDiagnostics.Record(
                    "matchmaking_presentation_ready_timeout",
                    "room_id", room.roomId,
                    "real_players", room.RealPlayersCount());
            }
        }

        private void NotifyMatchStarting(List<NetworkConnection> connections)
        {
            for (int i = 0; i < connections.Count; i++)
            {
                TargetStartGameResponseRpc(connections[i]);
            }
        }

        private async UniTask StartApiMatch(ServerRoom room)
        {
            MatchRosterInput[] roster = BuildMatchRoster(room);
            if (roster.Length == 0)
            {
                return;
            }

            (bool isSuccess, _, int matchId) = await MatchesManager.StartMatchAsDedicatedServer(room.selectedLocation, roster);
            if (isSuccess)
            {
                room.matchId = matchId;
            }
        }

        private static MatchRosterInput[] BuildMatchRoster(ServerRoom room)
        {
            List<MatchRosterInput> roster = new List<MatchRosterInput>();
            if (room == null)
            {
                return roster.ToArray();
            }

            foreach (Player player in room.GetPlayers())
            {
                if (player == null || player.isBot || player.userId <= 0 || player.activeVehicleId <= 0 || player.team == MatchTeam.None)
                {
                    continue;
                }

                roster.Add(new MatchRosterInput
                {
                    userId = player.userId,
                    vehicleId = player.activeVehicleId,
                    team = (int)player.team
                });
            }

            return roster.ToArray();
        }

        private void LoadScene(ServerRoom room, List<NetworkConnection> connections)
        {
            if (GameplaySpawner.In == null)
            {
                Debug.LogWarning("Cannot load gameplay scene without GameplaySpawner.");
                return;
            }

            int offset = GameplaySpawner.In.ReserveSceneSlot(room);
            room.loadedSceneName = room.selectedLocation;

            SceneLoadData sceneLoadData = new SceneLoadData(room.selectedLocation)
            {
                Options =
                {
                    AllowStacking = true,
                    AutomaticallyUnload = false,
                },
                Params =
                {
                    ServerParams = new object[]
                    {
                        room
                    },
                    ClientParams = BitConverter.GetBytes(offset)
                }
            };

            for (int i = 0; i < connections.Count; i++)
            {
                SendServerSettings(connections[i]);
            }

            GameplayRuntimeDiagnostics.Record(
                "match_scene_load_requested",
                "room_id", room.roomId,
                "map", room.selectedLocation,
                "offset", offset,
                "connection_count", connections.Count);
            SceneManager.LoadConnectionScenes(connections.ToArray(), sceneLoadData);
        }

        [TargetRpc]
        private void TargetMatchmakingCancelledRpc(NetworkConnection target)
        {
            MatchmakingStatusView.CancelSearch();
            MenuManager.OpenMenu(MenuType.MainMenu);
        }

        [TargetRpc]
        private void TargetMatchRequestRejectedRpc(NetworkConnection target, string message)
        {
            MatchmakingStatusView.CancelSearch();
            MenuManager.OpenMenu(MenuType.MainMenu);
            Popup.ShowText(ClientLocalizationRuntime.Translate(message), Color.yellow);
        }

        [TargetRpc]
        private void TargetStartGameResponseRpc(NetworkConnection target)
        {
            GameplayRuntimeDiagnostics.Record(
                "match_found_client",
                "client_id", target != null ? target.ClientId : -1);
            SoundCaller.PlayUi(AudioEventNames.UiMatchFound);
            SoundCaller.StartBattleAudio();
            MatchmakingStatusView.BeginGameTransition();
        }

        private List<NetworkConnection> GetRealPlayerConnections(ServerRoom room)
        {
            List<NetworkConnection> connections = new List<NetworkConnection>();

            foreach (Player player in room.GetPlayers())
            {
                if (player != null && !player.isBot && player.Connection != null)
                {
                    connections.Add(player.Connection);
                }
            }

            return connections;
        }

        private Player CreatePlayer(NetworkConnection sender)
        {
            if (!ServerPlayerSessions.TryGetAuthenticated(sender, out ServerPlayerSession session))
            {
                return null;
            }

            PlayerProfile profile = session.Profile;

            return new Player
            {
                loginName = profile != null ? profile.username : string.Empty,
                Connection = sender,
                token = session.Token,
                userId = session.UserId,
                mmr = profile != null ? profile.mmr : 1000,
                activeVehicleId = profile != null ? profile.activeVehicleId : 0,
                activeVehicleCode = profile != null ? profile.activeVehicleCode : string.Empty,
                team = MatchTeam.None
            };
        }

        private ServerRoom CreateMatchmakingRoom(string selectedLocation)
        {
            ServerRoom room = Instantiate(serverRoomPrefab, transform);
            room.roomId = Guid.NewGuid().ToString();
            room.maxPlayers = ServerSettings.GetMaxPlayersForFindRoom();
            room.selectedLocation = selectedLocation;
            room.isAutoRoom = true;
            return room;
        }
    }
}
