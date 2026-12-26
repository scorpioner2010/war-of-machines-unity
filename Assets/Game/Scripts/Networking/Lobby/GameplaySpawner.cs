using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using FishNet.Connection;
using FishNet.Managing.Scened;
using FishNet.Object;
using FishNet.Transporting;
using RAV.Scripts.Audio;
using RAV.Scripts.Gameplay.Battle;
using RAV.Scripts.Gameplay.Robots;
using RAV.Scripts.Diagnostics;
using RAV.Scripts.MenuController;
using RAV.Scripts.Networking.Sessions;
using RAV.Scripts.Server;
using RAV.Scripts.UI.HUD;
using RAV.Scripts.UI.Lobby;
using RAV.Scripts.UI.MainMenu;
using RAV.Scripts.World.Maps;
using UnityEngine;
using UnityEngine.SceneManagement;
using NetworkChannel = FishNet.Transporting.Channel;
using UEScene = UnityEngine.SceneManagement.Scene;
using UESceneManager = UnityEngine.SceneManagement.SceneManager;

namespace RAV.Scripts.Networking.Lobby
{
    public enum GameMaps
    {
        Map = 0,
    }
    
    public class GameplaySpawner : NetworkBehaviour, IMatchVisibilityUpdateSink
    {
        public static GameplaySpawner In;
        public GameMaps[] scenes;
        public NetworkGameplayTimer gameplayTimerPrefab;

        private readonly MatchSceneOffsetService _sceneOffsetService = new MatchSceneOffsetService();
        private readonly MatchVehicleSpawner _vehicleSpawner = new MatchVehicleSpawner();
        private readonly Dictionary<int, int> _sceneSlotsByHandle = new Dictionary<int, int>();
        private readonly Dictionary<int, ServerRoom> _roomsBySceneHandle = new Dictionary<int, ServerRoom>();
        private MatchSceneSlotAllocator _sceneSlotAllocator;

        private void Awake()
        {
            In = this;
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            MatchSettlement.Resume();
            GameplayRuntimeDiagnostics.BeginServerSession();
            GameplayRuntimeDiagnostics.Record("gameplay_spawner_server_started", "object", name);
            GameplayRuntimeDiagnostics.RecordServer("gameplay_spawner_server_started_role", "object", name);
            _sceneSlotAllocator = new MatchSceneSlotAllocator(GetSceneSlotSpacing());
            SceneManager.OnLoadEnd += HandleServerLoadEnd;
            SceneManager.OnUnloadEnd += SceneManagerOnUnloadEnd;
            ServerManager.OnRemoteConnectionState += OnRemoteConnectionState;
        }

        public override void OnStopServer()
        {
            GameplayRuntimeDiagnostics.Record("gameplay_spawner_server_stopped", "object", name);
            GameplayRuntimeDiagnostics.RecordServer("gameplay_spawner_server_stopped_role", "object", name);
            MatchSettlement.Stop();
            base.OnStopServer();
            SceneManager.OnLoadEnd -= HandleServerLoadEnd;
            SceneManager.OnUnloadEnd -= SceneManagerOnUnloadEnd;
            ServerManager.OnRemoteConnectionState -= OnRemoteConnectionState;
            foreach (ServerRoom room in LobbyRooms.Rooms.Values)
            {
                if (room != null)
                {
                    room.Visibility.Stop();
                }
            }

            _sceneSlotsByHandle.Clear();
            _roomsBySceneHandle.Clear();
            _sceneSlotAllocator.Clear();
            BattleCountdownGate.ClearAllServerLocks();
            BattleResultInbox.Clear();
            GameplayRuntimeDiagnostics.EndServerSession();
        }

        private void Update()
        {
            if (IsClientInitialized)
            {
                GameplayMapVisibilityState.Tick(Time.unscaledTime);
            }

            if (!IsServerInitialized)
            {
                return;
            }

            using (ProfileScope.Measure("Server.GameplaySpawner.Update", DiagnosticsCategories.Server))
            {
                float now = Time.time;
                foreach (ServerRoom room in LobbyRooms.Rooms.Values)
                {
                    if (room == null || !room.IsActiveMatch || !room.spawnStarted || room.isGameFinished)
                    {
                        continue;
                    }

                    using (ProfileScope.Measure("Server.Visibility.Tick", DiagnosticsCategories.Server))
                    {
                        room.Visibility.Tick(now, this);
                    }
                }
            }
        }

        private void OnRemoteConnectionState(NetworkConnection conn, RemoteConnectionStateArgs args)
        {
            GameplayRuntimeDiagnostics.Record(
                "remote_connection_state",
                "client_id", conn != null ? conn.ClientId : -1,
                "state", args.ConnectionState);
            if (args.ConnectionState == RemoteConnectionState.Stopped)
            {
                List<ServerRoom> rooms = LobbyRooms.GetRoomsByConnection(conn);
                for (int i = 0; i < rooms.Count; i++)
                {
                    ServerRoom serverRoom = rooms[i];
                    if (serverRoom == null)
                    {
                        continue;
                    }
                
                    Player player = serverRoom.GetPlayerByConnection(conn);
                    if (player == null)
                    {
                        continue;
                    }

                    if (serverRoom.isInGame)
                    {
                        if (HandlePlayerLeave(serverRoom, player))
                        {
                            CleanupAbandonedMatch(serverRoom);
                        }
                        continue;
                    }

                    LobbyRooms.RemovePlayerFromRoom(serverRoom.roomId, player.loginName);
                }
            }
        }

        private void HandleServerLoadEnd(SceneLoadEndEventArgs args)
        {
            ServerRoom serverRoom = GetLoadedServerRoom(args);
            if (serverRoom == null)
            {
                // The last pilot can disconnect while FishNet still has this stacked load queued.
                if (args.QueueData.SceneLoadData.Params.ServerParams is { Length: > 0 } payload
                    && payload[0] is ServerRoom)
                {
                    foreach (Scene orphan in args.LoadedScenes)
                    {
                        if (orphan.IsValid() && !_roomsBySceneHandle.ContainsKey(orphan.handle))
                        {
                            SceneManager.UnloadConnectionScenes(new SceneUnloadData(orphan));
                        }
                    }
                }
                GameplayRuntimeDiagnostics.Record("server_scene_load_ignored", "reason", "room_missing");
                return;
            }

            foreach (Scene scene in args.LoadedScenes)
            {
                if (IsRoomLoadedScene(serverRoom, scene))
                {
                    GameplayRuntimeDiagnostics.Record(
                        "server_scene_loaded",
                        "room_id", serverRoom.roomId,
                        "scene", scene.name,
                        "handle", scene.handle,
                        "player_count", serverRoom.GetPlayers().Count);
                    AudioListenerRoot.TrySetGameplayTarget(scene);
                    RegisterRoomScene(serverRoom, scene);
                    // A host shares the server scene. Its client load may have no newly loaded scenes.
                    if (IsClientInitialized && serverRoom.GetPlayerByConnection(LocalConnection) != null)
                    {
                        NotifyServerSceneLoaded();
                    }

                    if (serverRoom.AreAllRealPlayersLoaded())
                    {
                        SpawnBattleVehiclesAsync(serverRoom).Forget();
                    }
                    return;
                }
            }
        }

        public int ReserveSceneSlot(ServerRoom serverRoom)
        {
            if (serverRoom == null)
            {
                return 0;
            }

            if (_sceneSlotAllocator == null)
            {
                _sceneSlotAllocator = new MatchSceneSlotAllocator(GetSceneSlotSpacing());
            }

            if (serverRoom.HasSceneSlot)
            {
                return serverRoom.sceneOffsetX;
            }

            int slot = _sceneSlotAllocator.ReserveSlot();
            int offset = _sceneSlotAllocator.GetOffset(slot);
            serverRoom.AssignSceneSlot(slot, offset);
            return offset;
        }

        public void ReleaseRoomSceneSlot(ServerRoom serverRoom)
        {
            if (serverRoom == null || !serverRoom.HasSceneSlot)
            {
                return;
            }

            if (serverRoom.HasLoadedScene && serverRoom.GetLoadedScene().IsValid())
            {
                return;
            }

            if (serverRoom.HasLoadedScene)
            {
                _sceneSlotsByHandle.Remove(serverRoom.handle);
                _roomsBySceneHandle.Remove(serverRoom.handle);
                serverRoom.ClearLoadedScene();
            }

            ReleaseSceneSlot(serverRoom.sceneSlotIndex);
            serverRoom.ClearSceneSlot();
        }

        private ServerRoom GetLoadedServerRoom(SceneLoadEndEventArgs args)
        {
            object[] serverParams = args.QueueData.SceneLoadData.Params.ServerParams;
            if (serverParams == null)
            {
                return null;
            }

            for (int i = 0; i < serverParams.Length; i++)
            {
                if (serverParams[i] is ServerRoom roomInfo)
                {
                    return roomInfo ? LobbyRooms.GetRoomById(roomInfo.roomId) : null;
                }
            }

            return null;
        }

        private bool IsRoomLoadedScene(ServerRoom serverRoom, Scene scene)
        {
            if (serverRoom == null || !IsValidScene(scene))
            {
                return false;
            }

            if (!string.IsNullOrEmpty(serverRoom.loadedSceneName) && scene.name == serverRoom.loadedSceneName)
            {
                return true;
            }

            return scene.name == serverRoom.selectedLocation;
        }

        private void RegisterRoomScene(ServerRoom serverRoom, Scene scene)
        {
            if (serverRoom == null || !scene.IsValid())
            {
                return;
            }

            int offset = ReserveSceneSlot(serverRoom);
            serverRoom.AssignLoadedScene(scene);
            MapScopedObjectRegistry.RegisterMapScene(scene);

            if (!_sceneSlotsByHandle.ContainsKey(scene.handle))
            {
                _sceneSlotsByHandle[scene.handle] = serverRoom.sceneSlotIndex;
                _roomsBySceneHandle[scene.handle] = serverRoom;
                _sceneOffsetService.ApplyOffset(scene, offset);
            }
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            GameplayRuntimeDiagnostics.BeginClientSession();
            GameplayRuntimeDiagnostics.RecordClient("gameplay_spawner_client_started", "object", name);
            BattleSessionClientState.Clear();
            UESceneManager.sceneLoaded += HandleClientSceneLoaded;
            SceneManager.OnLoadEnd += HandleClientLoadEnd;
        }

        public override void OnStopClient()
        {
            GameplayRuntimeDiagnostics.RecordClient("gameplay_spawner_client_stopped", "object", name);
            base.OnStopClient();
            UESceneManager.sceneLoaded -= HandleClientSceneLoaded;
            SceneManager.OnLoadEnd -= HandleClientLoadEnd;
            GameplayMapVisibilityState.Clear();
            BattleSessionClientState.Clear();
            GameplayRuntimeDiagnostics.EndClientSession();
        }

        private void HandleClientSceneLoaded(UEScene scene, LoadSceneMode mode)
        {
            if (!IsValidScene(scene))
            {
                return;
            }
            GameplayRuntimeDiagnostics.Record("client_scene_loaded", "scene", scene.name, "mode", mode);
        }

        private void HandleClientLoadEnd(SceneLoadEndEventArgs args)
        {
            GameplayPlayerListHud.In?.BeginBattle();

            if (IsServerInitialized)
            {
                return;
            }

            GameplayMapVisibilityState.Clear();
            byte[] cp = args.QueueData.SceneLoadData.Params.ClientParams;
            int offset = (cp != null && cp.Length >= 4) ? BitConverter.ToInt32(cp, 0) : 0;
            bool mapReady = false;
            foreach (Scene scene in args.LoadedScenes)
            {
                if (!IsValidScene(scene))
                {
                    continue;
                }

                MapScopedObjectRegistry.RegisterMapScene(scene);
                _sceneOffsetService.ApplyOffset(scene, offset);
                AudioListenerRoot.TrySetGameplayTarget(scene);
                GameplayRuntimeDiagnostics.Record(
                    "client_scene_load_completed",
                    "scene", scene.name,
                    "handle", scene.handle,
                    "offset", offset);
                mapReady = true;
            }

            // Unity sceneLoaded fires before FishNet supplies the room offset. Only now may the server spawn.
            if (mapReady)
            {
                NotifyServerSceneLoaded();
            }
        }

        private void SceneManagerOnUnloadEnd(SceneUnloadEndEventArgs obj)
        {
            if (!IsServerInitialized || obj.UnloadedScenesV2 == null)
            {
                return;
            }

            for (int i = 0; i < obj.UnloadedScenesV2.Count; i++)
            {
                ReleaseSceneSlotForHandle(obj.UnloadedScenesV2[i].Handle);
            }
        }
        
        public void ReturnToMainMenu()
        {
            GameplayRuntimeDiagnostics.RecordClient(
                "client_return_to_main_menu_requested",
                "menu", MenuManager.CurrentType,
                "active_scene", UESceneManager.GetActiveScene().name,
                "client_initialized", IsClientInitialized,
                "server_initialized", IsServerInitialized);
            GameplayMapVisibilityState.Clear();
            RobotView.GenerateIcons();

            if (MainMenu.In != null)
            {
                MainMenu.In.SetActive(true);
            }

            MenuManager.CloseMenu(MenuType.GameplayHUD);
            MenuManager.CloseMenu(MenuType.GameplayPause);

            RequestPlayerDisconnectServerRpc();
            EnsureMainMenuAfterDisconnect().Forget();
        }

        public void SendMapVisibility(
            NetworkConnection target,
            int version,
            int count,
            int[] objectIds,
            byte[] relations,
            Vector3[] positions,
            float[] yaws,
            float[] remainingVisibilitySeconds)
        {
            if (target == null)
            {
                return;
            }

            uint snapshotTick = TimeManager != null ? TimeManager.Tick : 0;
            int estimatedBytes = 36 + Mathf.Max(0, count) * 25;
            DiagnosticsManager.RecordOutgoing("Network.SendMapVisibility", estimatedBytes, target.ClientId);
            ProfileScope.RecordEvent("RPC.TargetMapVisibility", DiagnosticsCategories.Rpc);
            using (ProfileScope.Measure("Network.SendMapVisibility", DiagnosticsCategories.Network))
            {
                TargetMapVisibilityRpc(
                    target,
                    version,
                    snapshotTick,
                    count,
                    objectIds,
                    relations,
                    positions,
                    yaws,
                    remainingVisibilitySeconds,
                    NetworkChannel.Reliable);
            }
        }

        [TargetRpc(DataLength = 768)]
        private void TargetMapVisibilityRpc(
            NetworkConnection target,
            int version,
            uint snapshotTick,
            int count,
            int[] objectIds,
            byte[] relations,
            Vector3[] positions,
            float[] yaws,
            float[] remainingVisibilitySeconds,
            NetworkChannel channel = NetworkChannel.Reliable)
        {
            using (ProfileScope.Measure("Client.NetworkSnapshot.Receive", DiagnosticsCategories.Network))
            {
                using (ProfileScope.Measure("Client.NetworkSnapshot.Apply", DiagnosticsCategories.Client))
                {
                    float snapshotAgeSeconds = TimeManager != null
                        ? (float)TimeManager.TimePassed(snapshotTick, allowNegative: false)
                        : 0f;
                    GameplayMapVisibilityState.Apply(
                        version,
                        count,
                        objectIds,
                        relations,
                        positions,
                        yaws,
                        remainingVisibilitySeconds,
                        snapshotAgeSeconds);
                }
            }
        }

        private async UniTask EnsureMainMenuAfterDisconnect()
        {
            await UniTask.Delay(1200);

            if (MenuManager.CurrentType == MenuType.LoadScreen)
            {
                MenuManager.OpenMenu(MenuType.MainMenu);
            }
        }

        [ServerRpc(RequireOwnership = false)]
        public void RequestPlayerDisconnectServerRpc(NetworkConnection sender = null)
        {
            using (ProfileScope.Measure("RPC.RequestPlayerDisconnect", DiagnosticsCategories.Rpc))
            {
                if (!ServerPlayerSessions.TryGetAuthenticated(sender, out _))
                {
                    GameplayRuntimeDiagnostics.RecordServer(
                        "battle_disconnect_request_rejected",
                        "reason", "session_not_authenticated",
                        "client_id", sender != null ? sender.ClientId : -1);
                    return;
                }

                ServerRoom serverRoom = LobbyRooms.GetRoomByConnection(sender);
                GameplayRuntimeDiagnostics.RecordServer(
                    "battle_disconnect_request_received",
                    "client_id", sender != null ? sender.ClientId : -1,
                    "room_id", serverRoom != null ? serverRoom.roomId : string.Empty,
                    "room_in_game", serverRoom != null && serverRoom.isInGame,
                    "room_finished", serverRoom != null && serverRoom.isGameFinished,
                    "match_end_submitted", serverRoom != null && serverRoom.matchEndSubmitted,
                    "match_rewards_sent", serverRoom != null && serverRoom.matchRewardsSent,
                    "room_players", serverRoom != null ? serverRoom.PlayersCount() : 0,
                    "room_real_players", serverRoom != null ? serverRoom.RealPlayersCount() : 0);

                if (serverRoom != null)
                {
                    Player player = serverRoom.GetPlayerByConnection(sender);

                    if (player != null)
                    {
                        if (serverRoom.isInGame)
                        {
                            bool abandonedMatch = HandlePlayerLeave(serverRoom, player);
                            SendBattleSessionSnapshot(sender);
                            UnloadRoomSceneForConnection(sender, serverRoom);
                            if (abandonedMatch)
                            {
                                CleanupAbandonedMatch(serverRoom);
                            }
                            GameplayRuntimeDiagnostics.RecordServer(
                                "battle_disconnect_request_completed",
                                "client_id", sender != null ? sender.ClientId : -1,
                                "room_id", serverRoom.roomId,
                                "player_left_battle", player.leftBattle,
                                "room_finished", serverRoom.isGameFinished,
                                "match_end_submitted", serverRoom.matchEndSubmitted,
                                "match_rewards_sent", serverRoom.matchRewardsSent,
                                "room_real_players", serverRoom.RealPlayersCount());
                            return;
                        }

                        UnloadRoomSceneForConnection(sender, serverRoom);

                        LobbyRooms.RemovePlayerFromRoom(serverRoom.roomId, player.loginName);

                        if (player.playerRoot != null && player.playerRoot.networkObject != null)
                        {
                            Despawn(player.playerRoot.networkObject);
                        }

                        GameplayRuntimeDiagnostics.RecordServer(
                            "lobby_disconnect_request_completed",
                            "client_id", sender != null ? sender.ClientId : -1,
                            "room_id", serverRoom.roomId,
                            "room_players", serverRoom.PlayersCount());
                    }
                }

                SendBattleSessionSnapshot(sender);
                GameplayRuntimeDiagnostics.RecordServer(
                    "battle_disconnect_request_snapshot_sent",
                    "client_id", sender != null ? sender.ClientId : -1,
                    "room_id", serverRoom != null ? serverRoom.roomId : string.Empty,
                    "room_in_game", serverRoom != null && serverRoom.isInGame);
            }
        }

        [ServerRpc(RequireOwnership = false)]
        public void RequestBattleSessionServerRpc(NetworkConnection sender = null)
        {
            if (sender == null || !ServerPlayerSessions.TryGetAuthenticated(sender, out ServerPlayerSession session))
            {
                GameplayRuntimeDiagnostics.RecordServer(
                    "battle_session_snapshot_request_rejected",
                    "reason", sender == null ? "sender_missing" : "session_not_authenticated",
                    "client_id", sender != null ? sender.ClientId : -1);
                return;
            }

            GameplayRuntimeDiagnostics.RecordServer(
                "battle_session_snapshot_requested",
                "client_id", sender.ClientId,
                "user_id", session.UserId);
            SendBattleSessionSnapshot(sender, session.UserId);
        }

        [Server]
        public void RefreshBattleSessionSnapshot(int userId)
        {
            if (userId <= 0)
            {
                return;
            }

            NetworkConnection connection = ServerPlayerSessions.GetConnectionByUserId(userId);
            if (connection != null)
            {
                SendBattleSessionSnapshot(connection, userId);
            }
        }

        [TargetRpc]
        private void TargetBattleSessionSnapshotRpc(NetworkConnection target, int[] vehicleIds)
        {
            GameplayRuntimeDiagnostics.RecordClient(
                "battle_session_snapshot_received_client",
                "vehicle_count", vehicleIds != null ? vehicleIds.Length : 0,
                "menu", MenuManager.CurrentType,
                "active_scene", UESceneManager.GetActiveScene().name);
            BattleSessionClientState.SetLockedVehicleIds(vehicleIds);
            GameplayRuntimeDiagnostics.RecordClient(
                "battle_session_snapshot_applied_client",
                "vehicle_count", BattleSessionClientState.LockedVehicleCount,
                "menu", MenuManager.CurrentType);
        }

        [Server]
        private void SendBattleSessionSnapshot(NetworkConnection target)
        {
            if (target == null || !ServerPlayerSessions.TryGetAuthenticated(target, out ServerPlayerSession session))
            {
                return;
            }

            SendBattleSessionSnapshot(target, session.UserId);
        }

        [Server]
        private void SendBattleSessionSnapshot(NetworkConnection target, int userId)
        {
            if (target == null || userId <= 0)
            {
                return;
            }

            List<int> vehicleIds = BattleSessionRegistry.GetLockedVehicleIds(userId);
            GameplayRuntimeDiagnostics.RecordServer(
                "battle_session_snapshot_sent_server",
                "client_id", target.ClientId,
                "user_id", userId,
                "vehicle_count", vehicleIds.Count,
                "vehicle_ids", string.Join(",", vehicleIds));
            TargetBattleSessionSnapshotRpc(target, vehicleIds.ToArray());
        }

        private void UnloadRoomSceneForConnection(NetworkConnection connection, ServerRoom serverRoom)
        {
            if (connection == null || serverRoom == null)
            {
                return;
            }

            SceneUnloadData sceneUnloadData = CreateRoomSceneUnloadData(serverRoom);
            if (sceneUnloadData == null)
            {
                return;
            }

            sceneUnloadData.Options.Mode = UnloadOptions.ServerUnloadMode.KeepUnused;
            SceneManager.UnloadConnectionScenes(connection, sceneUnloadData);
        }

        private SceneUnloadData CreateRoomSceneUnloadData(ServerRoom serverRoom)
        {
            if (serverRoom == null)
            {
                return null;
            }

            UEScene scene = serverRoom.GetLoadedScene();
            if (scene.IsValid())
            {
                return new SceneUnloadData(scene);
            }

            if (!string.IsNullOrEmpty(serverRoom.loadedSceneName))
            {
                return new SceneUnloadData(serverRoom.loadedSceneName);
            }

            return null;
        }

        [Server]
        private bool HandlePlayerLeave(ServerRoom serverRoom, Player player)
        {
            if (serverRoom == null)
            {
                GameplayRuntimeDiagnostics.RecordServer("battle_player_leave_ignored", "reason", "room_missing");
                return false;
            }

            if (player == null)
            {
                GameplayRuntimeDiagnostics.RecordServer(
                    "battle_player_leave_ignored",
                    "reason", "player_missing",
                    "room_id", serverRoom.roomId);
                return false;
            }

            if (player.leftBattle)
            {
                GameplayRuntimeDiagnostics.RecordServer(
                    "battle_player_leave_ignored",
                    "reason", "already_marked_left",
                    "room_id", serverRoom.roomId,
                    "user_id", player.userId,
                    "vehicle_id", player.activeVehicleId,
                    "room_finished", serverRoom.isGameFinished);
                return ShouldCleanupAbandonedMatch(serverRoom);
            }

            int connectionId = player.Connection != null ? player.Connection.ClientId : -1;
            bool vehicleAlive = player.playerRoot != null
                && player.playerRoot.health != null
                && !player.playerRoot.health.IsDead;
            GameplayRuntimeDiagnostics.RecordServer(
                "battle_player_leave_started",
                "room_id", serverRoom.roomId,
                "match_id", serverRoom.matchId,
                "user_id", player.userId,
                "vehicle_id", player.activeVehicleId,
                "connection_id", connectionId,
                "vehicle_alive", vehicleAlive,
                "room_finished", serverRoom.isGameFinished,
                "match_end_submitted", serverRoom.matchEndSubmitted,
                "match_rewards_sent", serverRoom.matchRewardsSent,
                "room_players", serverRoom.PlayersCount(),
                "room_real_players", serverRoom.RealPlayersCount(),
                "battle_session_started", serverRoom.BattleSession.IsStarted);

            player.leftBattle = true;
            bool sessionMarkedLeft = serverRoom.BattleSession.MarkPlayerLeft(player.userId);

            if (player.playerRoot != null && player.playerRoot.inputManager != null)
            {
                player.playerRoot.inputManager.SetControlsBlocked(true);
            }

            // FishNet despawns objects still owned by the connection after its disconnect callback.
            // Voluntary leave also has to revoke the old pilot's authority before a second battle.
            NetworkObject vehicle = player.playerRoot != null ? player.playerRoot.networkObject : null;
            if (vehicle != null && vehicle.IsSpawned && vehicle.Owner == player.Connection && player.Connection != null)
            {
                vehicle.RemoveOwnership(includeNested: true);
            }

            player.Connection = null;
            if (serverRoom.matchRewardsSent)
            {
                serverRoom.RemovePlayer(player);
                if (serverRoom.RealPlayersCount() == 0)
                {
                    RemoveFinishedRoom(serverRoom);
                }
                return false;
            }
            if (!serverRoom.isGameFinished && !serverRoom.spawnStarted && serverRoom.HasLoadedScene && serverRoom.AreAllRealPlayersLoaded())
            {
                SpawnBattleVehiclesAsync(serverRoom).Forget();
            }
            bool abandonedMatch = ShouldCleanupAbandonedMatch(serverRoom);
            bool botStarted = false;
            if (!abandonedMatch && !serverRoom.isGameFinished && vehicleAlive && player.playerRoot.botBrain != null)
            {
                player.playerRoot.botBrain.StartBrain(player.playerRoot, serverRoom);
                botStarted = true;
            }

            GameplayRuntimeDiagnostics.RecordServer(
                "battle_player_left_without_finishing",
                "room_id", serverRoom.roomId,
                "match_id", serverRoom.matchId,
                "user_id", player.userId,
                "vehicle_id", player.activeVehicleId,
                "connection_id", connectionId,
                "vehicle_alive", vehicleAlive,
                "session_marked_left", sessionMarkedLeft,
                "bot_started", botStarted,
                "abandoned_match", abandonedMatch,
                "room_finished", serverRoom.isGameFinished,
                "match_end_submitted", serverRoom.matchEndSubmitted,
                "match_rewards_sent", serverRoom.matchRewardsSent,
                "room_players", serverRoom.PlayersCount(),
                "room_real_players", serverRoom.RealPlayersCount(),
                "battle_session_vehicle_still_tracked", serverRoom.BattleSession.TryGetVehicleId(player.userId, out int trackedVehicleId),
                "tracked_vehicle_id", trackedVehicleId);
            return abandonedMatch;
        }

        private static bool ShouldCleanupAbandonedMatch(ServerRoom serverRoom)
        {
            return serverRoom != null && serverRoom.ShouldCancelEmptyStartup;
        }

        [Server]
        private void CleanupAbandonedMatch(ServerRoom serverRoom)
        {
            if (serverRoom == null || serverRoom.isGameFinished)
            {
                return;
            }

            string roomId = serverRoom.roomId;
            int matchId = serverRoom.matchId;
            int vehicleCount = 0;
            HashSet<NetworkObject> despawnedObjects = new HashSet<NetworkObject>();
            List<Player> roomPlayers = serverRoom.GetPlayers();

            GameplayRuntimeDiagnostics.RecordServer(
                "abandoned_match_cleanup_started",
                "room_id", roomId,
                "match_id", matchId,
                "room_players", roomPlayers.Count,
                "connected_real_players", serverRoom.ConnectedRealPlayersCount(),
                "active_vehicle_count_before", VehicleRoot.ActiveVehicleCount);

            if (serverRoom.spawnComplete)
            {
                MatchSettlement.Finish(serverRoom, MatchResultService.BuildParticipantInputs(serverRoom), true).Forget();
            }
            serverRoom.isGameFinished = true;
            serverRoom.Visibility.Stop();
            BattleCountdownGate.EndServer(roomId);

            serverRoom.BattleSession.Clear();
            for (int i = 0; i < roomPlayers.Count; i++)
            {
                Player player = roomPlayers[i];
                if (player != null && !player.isBot)
                {
                    RefreshBattleSessionSnapshot(player.userId);
                    if (player.Connection != null && player.Connection.IsActive)
                    {
                        TargetBattleCancelledRpc(player.Connection);
                    }
                }
                if (player != null && player.playerRoot && (!player.playerRoot.networkObject || !player.playerRoot.networkObject.IsSpawned))
                {
                    Destroy(player.playerRoot.gameObject);
                    player.playerRoot = null;
                }
                NetworkObject networkObject = player != null && player.playerRoot != null
                    ? player.playerRoot.networkObject
                    : null;
                if (networkObject == null || !networkObject.IsSpawned || !despawnedObjects.Add(networkObject))
                {
                    continue;
                }

                ServerManager.Despawn(networkObject);
                vehicleCount++;
                if (player != null)
                {
                    player.playerRoot = null;
                }
            }

            if (serverRoom.gameplayTimer != null)
            {
                NetworkObject timerObject = serverRoom.gameplayTimer.networkObject;
                if (timerObject != null && timerObject.IsSpawned && despawnedObjects.Add(timerObject))
                {
                    ServerManager.Despawn(timerObject);
                }

                serverRoom.gameplayTimer = null;
            }

            SceneUnloadData sceneUnloadData = serverRoom.HasLoadedScene ? CreateRoomSceneUnloadData(serverRoom) : null;
            if (sceneUnloadData != null)
            {
                SceneManager.UnloadConnectionScenes(sceneUnloadData);
            }

            LobbyRooms.RemoveRoom(serverRoom);
            GameplayRuntimeDiagnostics.RecordServer(
                "abandoned_match_cleanup_completed",
                "room_id", roomId,
                "match_id", matchId,
                "vehicle_count", vehicleCount,
                "active_vehicle_count_after", VehicleRoot.ActiveVehicleCount);
        }

        private bool IsValidScene(UEScene scene)
        {
            if (!scene.IsValid())
            {
                return false;
            }

            for (int i = 0; i < scenes.Length; i++)
            {
                if (scene.name.Contains(scenes[i].ToString()))
                {
                    return true;
                }
            }

            return false;
        }

        [ServerRpc(RequireOwnership = false)]
        private void NotifyServerSceneLoaded(NetworkConnection sender = null)
        {
            using (ProfileScope.Measure("RPC.NotifyServerSceneLoaded", DiagnosticsCategories.Rpc))
            {
                if (!ServerPlayerSessions.TryGetAuthenticated(sender, out _))
                {
                    GameplayRuntimeDiagnostics.Record(
                        "scene_loaded_ack_rejected",
                        "reason", "session_not_authenticated",
                        "client_id", sender != null ? sender.ClientId : -1);
                    return;
                }

                ServerRoom serverRoom = LobbyRooms.GetRoomByConnection(sender);
                if (serverRoom == null)
                {
                    GameplayRuntimeDiagnostics.Record(
                        "scene_loaded_ack_rejected",
                        "reason", "room_missing",
                        "client_id", sender.ClientId);
                    return;
                }

                Player playerByConnection = serverRoom.GetPlayerByConnection(sender);
                if (playerByConnection == null)
                {
                    GameplayRuntimeDiagnostics.Record(
                        "scene_loaded_ack_rejected",
                        "reason", "room_player_missing",
                        "client_id", sender.ClientId,
                        "room_id", serverRoom.roomId);
                    return;
                }

                playerByConnection.randomPlayerConnected = true;
                bool allLoaded = serverRoom.AreAllRealPlayersLoaded();
                GameplayRuntimeDiagnostics.Record(
                    "scene_loaded_ack_accepted",
                    "client_id", sender.ClientId,
                    "room_id", serverRoom.roomId,
                    "all_real_players_loaded", allLoaded);
                if (allLoaded && serverRoom.HasLoadedScene)
                {
                    SpawnBattleVehiclesAsync(serverRoom).Forget();
                }
            }
        }

        [TargetRpc]
        private void TargetBattleCancelledRpc(NetworkConnection target)
        {
            GameplayMapVisibilityState.Clear();
            BattleCountdownGate.EndClient();
            MatchmakingStatusView.CancelSearch();
            MenuManager.OpenMenu(MenuType.MainMenu);
            MainMenu.In?.SetActive(true);
            RobotView.GenerateIcons();
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        public void WatchBattleLoad(ServerRoom room)
        {
            WatchBattleLoadAsync(room).Forget();
        }

        private async UniTask WatchBattleLoadAsync(ServerRoom room)
        {
            await UniTask.Delay(90000, ignoreTimeScale: true);
            if (this && IsServerInitialized && room && !room.spawnComplete && !room.isGameFinished
                && LobbyRooms.GetRoomById(room.roomId) == room)
            {
                CleanupAbandonedMatch(room);
            }
        }

        private async UniTask SpawnBattleVehiclesAsync(ServerRoom serverRoom)
        {
            if (serverRoom == null || serverRoom.spawnStarted || serverRoom.isGameFinished)
            {
                return;
            }

            GameplayRuntimeDiagnostics.Record(
                "battle_spawn_started",
                "room_id", serverRoom.roomId,
                "scene", serverRoom.GetLoadedScene().IsValid() ? serverRoom.GetLoadedScene().name : serverRoom.loadedSceneName,
                "player_count", serverRoom.GetPlayers().Count);
            serverRoom.spawnStarted = true;
            BattleCountdownGate.BeginServer(serverRoom.roomId);
            try
            {
                await VehicleStatsProvider.PreloadAsync();
                if (!serverRoom || serverRoom.isGameFinished)
                {
                    return;
                }
                foreach (Player player in serverRoom.GetPlayers())
                {
                    if (player == null)
                    {
                        throw new InvalidOperationException("Missing roster member.");
                    }
                    if (player.isBot || player.leftBattle)
                    {
                        await SpawnBotAsync(serverRoom, player);
                        await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
                    }
                    else
                    {
                        await SpawnPlayerAsync(serverRoom, player.Connection);
                    }
                    if (!serverRoom || serverRoom.isGameFinished)
                    {
                        return;
                    }
                    if (!player.playerRoot || !player.playerRoot.networkObject || !player.playerRoot.networkObject.IsSpawned
                        || ((player.isBot || player.leftBattle) && !player.playerRoot.botBrain))
                    {
                        throw new InvalidOperationException("Vehicle spawn incomplete.");
                    }
                }
                serverRoom.Visibility.Start(serverRoom);
                LobbyRooms.UpdateRoomStatusInGame(serverRoom.roomId);
                SpawnTimer(serverRoom);
                if (!serverRoom.gameplayTimer || !serverRoom.gameplayTimer.networkObject.IsSpawned)
                {
                    throw new InvalidOperationException("Battle timer missing.");
                }
                serverRoom.spawnComplete = true;
                MatchSettlement.Begin(serverRoom);
            }
            catch (Exception error)
            {
                Debug.LogWarning("Battle startup cancelled: " + error.Message);
                CleanupAbandonedMatch(serverRoom);
                return;
            }
            GameplayRuntimeDiagnostics.Record(
                "battle_spawn_completed",
                "room_id", serverRoom.roomId,
                "active_vehicle_count", VehicleRoot.ActiveVehicleCount);
        }

        private void SpawnTimer(ServerRoom serverRoom, bool startBattleCountdown = true)
        {
            UEScene roomScene = serverRoom.GetLoadedScene();
            if (!roomScene.IsValid())
            {
                return;
            }

            if (startBattleCountdown)
            {
                BattleCountdownGate.BeginServer(serverRoom.roomId);
            }
            else
            {
                BattleCountdownGate.EndServer(serverRoom.roomId);
            }

            NetworkGameplayTimer timer = Instantiate(gameplayTimerPrefab, Vector3.zero, Quaternion.identity);
            timer.serverRoom = serverRoom;
            ServerManager.Spawn(timer.networkObject, LocalConnection, roomScene);
            serverRoom.gameplayTimer =  timer;
            GameplayRuntimeDiagnostics.Record(
                "battle_timer_spawned",
                "room_id", serverRoom.roomId,
                "scene", roomScene.name,
                "object_id", timer.networkObject != null ? timer.networkObject.ObjectId : -1);
        }

#if UNITY_EDITOR
        [Server]
        public void StartEditorTestMatch(ServerRoom serverRoom)
        {
            if (serverRoom == null || serverRoom.spawnStarted || !serverRoom.IsActiveMatch)
            {
                return;
            }

            serverRoom.spawnStarted = true;
            serverRoom.Visibility.Start(serverRoom);
            LobbyRooms.UpdateRoomStatusInGame(serverRoom.roomId);
            SpawnTimer(serverRoom, startBattleCountdown: false);
        }
#endif
        
        private async UniTask SpawnBotAsync(ServerRoom serverRoom, Player player)
        {
            UEScene roomScene = serverRoom.GetLoadedScene();
            if (!roomScene.IsValid())
            {
                return;
            }

            await _vehicleSpawner.SpawnBotAsync(
                serverRoom,
                player,
                roomScene,
                GetSceneValidationTimeout(),
                ServerManager,
                vehicleRoot =>
                {
                    vehicleRoot.health.OnServerDeath += _ => HandleRobotDeath(serverRoom);
                });
        }
        
        private async UniTask SpawnPlayerAsync(ServerRoom serverRoom, NetworkConnection connection)
        {
            UEScene roomScene = serverRoom.GetLoadedScene();
            if (!roomScene.IsValid())
            {
                return;
            }

            await _vehicleSpawner.SpawnPlayerAsync(
                serverRoom,
                connection,
                roomScene,
                GetSceneValidationTimeout(),
                ServerManager,
                vehicleRoot =>
                {
                    vehicleRoot.health.OnServerDeath += _ => HandleRobotDeath(serverRoom);
                });
        }

        [Server]
        private void HandleRobotDeath(ServerRoom serverRoom)
        {
            GameplayRuntimeDiagnostics.RecordServer(
                "battle_robot_death_callback",
                "room_id", serverRoom != null ? serverRoom.roomId : string.Empty,
                "match_id", serverRoom != null ? serverRoom.matchId : 0,
                "room_finished", serverRoom != null && serverRoom.isGameFinished);
            EvaluateBattleEnd(serverRoom);
        }

        [Server]
        private void EvaluateBattleEnd(ServerRoom serverRoom)
        {
            if (serverRoom == null)
            {
                GameplayRuntimeDiagnostics.RecordServer("battle_end_evaluation_skipped", "reason", "room_missing");
                return;
            }

            BattleEndState endState = BattleRules.EvaluateEnd(serverRoom);
            GameplayRuntimeDiagnostics.RecordServer(
                "battle_end_evaluated",
                "room_id", serverRoom.roomId,
                "match_id", serverRoom.matchId,
                "should_finish", endState.ShouldFinish,
                "winner_team", endState.WinnerTeam,
                "draw", endState.IsDraw,
                "room_finished_before", serverRoom.isGameFinished,
                "match_end_submitted_before", serverRoom.matchEndSubmitted,
                "match_rewards_sent_before", serverRoom.matchRewardsSent,
                "room_players", serverRoom.PlayersCount(),
                "room_real_players", serverRoom.RealPlayersCount());
            if (!endState.ShouldFinish)
            {
                return;
            }

            FinishBattle(serverRoom, endState.WinnerTeam, endState.IsDraw);
        }

        [Server]
        public void HandleTimeExpired(ServerRoom serverRoom)
        {
            if (serverRoom == null || serverRoom.isGameFinished)
            {
                GameplayRuntimeDiagnostics.RecordServer(
                    "battle_time_expired_ignored",
                    "reason", serverRoom == null ? "room_missing" : "already_finished",
                    "room_id", serverRoom != null ? serverRoom.roomId : string.Empty,
                    "match_id", serverRoom != null ? serverRoom.matchId : 0);
                return;
            }

            GameplayRuntimeDiagnostics.RecordServer(
                "battle_time_expired",
                "room_id", serverRoom.roomId,
                "match_id", serverRoom.matchId,
                "room_players", serverRoom.PlayersCount(),
                "room_real_players", serverRoom.RealPlayersCount(),
                "match_end_submitted", serverRoom.matchEndSubmitted,
                "match_rewards_sent", serverRoom.matchRewardsSent);
            FinishBattle(serverRoom, MatchTeam.None, true);
        }

        [Server]
        public void RecordHitStats(VehicleRoot attackerRoot, VehicleRoot targetRoot, float damage, bool killed)
        {
            BattleStatisticsService.RecordHit(attackerRoot, targetRoot, damage, killed);
        }

        [Server]
        private void FinishBattle(ServerRoom serverRoom, MatchTeam winnerTeam, bool isDraw)
        {
            if (serverRoom == null)
            {
                GameplayRuntimeDiagnostics.RecordServer(
                    "battle_finish_ignored",
                    "reason", "room_missing",
                    "winner_team", winnerTeam,
                    "draw", isDraw);
                return;
            }

            if (serverRoom.isGameFinished)
            {
                GameplayRuntimeDiagnostics.RecordServer(
                    "battle_finish_ignored",
                    "reason", "already_finished",
                    "room_id", serverRoom.roomId,
                    "match_id", serverRoom.matchId,
                    "winner_team", winnerTeam,
                    "draw", isDraw,
                    "match_end_submitted", serverRoom.matchEndSubmitted,
                    "match_rewards_sent", serverRoom.matchRewardsSent);
                return;
            }

            GameplayRuntimeDiagnostics.RecordServer(
                "battle_finish_started",
                "room_id", serverRoom.roomId,
                "match_id", serverRoom.matchId,
                "winner_team", winnerTeam,
                "draw", isDraw,
                "room_players", serverRoom.PlayersCount(),
                "room_real_players", serverRoom.RealPlayersCount(),
                "spawn_started", serverRoom.spawnStarted,
                "battle_session_started", serverRoom.BattleSession.IsStarted);
            serverRoom.isGameFinished = true;
            foreach (var pilot in serverRoom.GetRealPlayers())
            {
                RefreshBattleSessionSnapshot(pilot.userId);
            }
            GameplayRuntimeDiagnostics.RecordServer(
                "battle_finished",
                "room_id", serverRoom.roomId,
                "match_id", serverRoom.matchId,
                "winner_team", winnerTeam,
                "draw", isDraw,
                "player_count", serverRoom.GetPlayers().Count,
                "real_player_count", serverRoom.RealPlayersCount(),
                "match_end_submitted_before", serverRoom.matchEndSubmitted,
                "match_rewards_sent_before", serverRoom.matchRewardsSent);
            serverRoom.Visibility.Stop();
            string mapName = GetEndGameMapName(serverRoom);
            int durationSeconds = GetEndGameDurationSeconds(serverRoom);
            int teamAScore = GetTeamKillScore(serverRoom, MatchTeam.TeamA);
            int teamBScore = GetTeamKillScore(serverRoom, MatchTeam.TeamB);

            foreach (Player player in serverRoom.GetPlayers())
            {
                if (player == null || player.isBot)
                {
                    continue;
                }

                EndGameResult result = BattleRules.GetEndGameResult(player, winnerTeam, isDraw);
                player.battleResult = BattleRules.ToApiResult(result);
                bool shouldReceiveEndGame = BattleRules.ShouldReceiveEndGame(player);
                GameplayRuntimeDiagnostics.RecordServer(
                    "battle_end_result_calculated_server",
                    "room_id", serverRoom.roomId,
                    "match_id", serverRoom.matchId,
                    "user_id", player.userId,
                    "vehicle_id", player.activeVehicleId,
                    "connection_id", player.Connection != null ? player.Connection.ClientId : -1,
                    "left_battle", player.leftBattle,
                    "result", result,
                    "api_result", player.battleResult,
                    "should_receive_end_game", shouldReceiveEndGame);

                if (shouldReceiveEndGame)
                {
                    TargetShowEndGameRpc(
                        player.Connection,
                        result,
                        mapName,
                        durationSeconds,
                        teamAScore,
                        teamBScore);
                }
            }

            SubmitBattleResults(serverRoom).Forget();
        }

        private async UniTask SubmitBattleResults(ServerRoom serverRoom)
        {
            if (serverRoom == null)
            {
                GameplayRuntimeDiagnostics.RecordServer("battle_result_pipeline_skipped", "reason", "room_missing");
                return;
            }

            GameplayRuntimeDiagnostics.RecordServer(
                "battle_result_pipeline_started",
                "room_id", serverRoom.roomId,
                "match_id", serverRoom.matchId,
                "room_finished", serverRoom.isGameFinished,
                "match_end_submitted_before", serverRoom.matchEndSubmitted,
                "match_rewards_sent_before", serverRoom.matchRewardsSent,
                "room_players", serverRoom.PlayersCount(),
                "room_real_players", serverRoom.RealPlayersCount());
            List<PlayerBattleResultDelivery> deliveries = await MatchResultService.EndMatchAndBuildDeliveries(serverRoom);
            GameplayRuntimeDiagnostics.RecordServer(
                "battle_result_deliveries_built",
                "room_id", serverRoom.roomId,
                "match_id", serverRoom.matchId,
                "delivery_count", deliveries.Count,
                "match_end_submitted_after", serverRoom.matchEndSubmitted);
            int queuedCount = 0;
            int sentCount = 0;
            int rewardsAvailableCount = 0;
            for (int i = 0; i < deliveries.Count; i++)
            {
                PlayerBattleResultDelivery delivery = deliveries[i];
                if (delivery.Result.RewardsAvailable)
                {
                    rewardsAvailableCount++;
                }

                GameplayRuntimeDiagnostics.RecordServer(
                    "battle_result_delivery_attempted_server",
                    "room_id", delivery.Result.RoomId,
                    "match_id", serverRoom.matchId,
                    "user_id", delivery.UserId,
                    "vehicle_id", delivery.Result.VehicleId,
                    "result", delivery.Result.Result,
                    "connection_id", delivery.Connection != null ? delivery.Connection.ClientId : -1,
                    "rewards_available", delivery.Result.RewardsAvailable);

                if (delivery.Connection == null)
                {
                    if (delivery.UserId > 0)
                    {
                        BattleResultInbox.Enqueue(delivery.UserId, delivery.Result);
                        serverRoom.BattleSession.ReleaseVehicle(delivery.UserId);
                        queuedCount++;
                        GameplayRuntimeDiagnostics.RecordServer(
                            "battle_result_queued_for_later_client_server",
                            "room_id", delivery.Result.RoomId,
                            "match_id", serverRoom.matchId,
                            "user_id", delivery.UserId,
                            "vehicle_id", delivery.Result.VehicleId,
                            "pending_user_count", BattleResultInbox.GetPendingUserCount(),
                            "pending_result_count", BattleResultInbox.GetPendingResultCount());
                    }
                    continue;
                }

                SendGameResult(delivery.Connection, delivery.Result);
                serverRoom.BattleSession.ReleaseVehicle(delivery.UserId);
                sentCount++;
                GameplayRuntimeDiagnostics.RecordServer(
                    "battle_result_sent_to_client_server",
                    "room_id", delivery.Result.RoomId,
                    "match_id", serverRoom.matchId,
                    "user_id", delivery.UserId,
                    "vehicle_id", delivery.Result.VehicleId,
                    "connection_id", delivery.Connection.ClientId,
                    "result", delivery.Result.Result);
            }

            serverRoom.matchRewardsSent = true;
            GameplayRuntimeDiagnostics.RecordServer(
                "battle_result_delivery_completed_server",
                "room_id", serverRoom.roomId,
                "match_id", serverRoom.matchId,
                "delivery_count", deliveries.Count,
                "sent_count", sentCount,
                "queued_count", queuedCount,
                "rewards_available_count", rewardsAvailableCount,
                "room_real_players_before_cleanup", serverRoom.RealPlayersCount(),
                "pending_user_count", BattleResultInbox.GetPendingUserCount(),
                "pending_result_count", BattleResultInbox.GetPendingResultCount());

            RemoveAbandonedPlayersAfterResult(serverRoom);

            if (serverRoom.RealPlayersCount() == 0)
            {
                RemoveFinishedRoom(serverRoom);
            }
            else
            {
                ExpireResultRoom(serverRoom).Forget();
            }

            GameplayRuntimeDiagnostics.RecordServer(
                "battle_result_pipeline_completed",
                "room_id", serverRoom.roomId,
                "match_id", serverRoom.matchId,
                "sent_count", sentCount,
                "queued_count", queuedCount,
                "room_finished", serverRoom.isGameFinished,
                "match_end_submitted", serverRoom.matchEndSubmitted,
                "match_rewards_sent", serverRoom.matchRewardsSent,
                "room_real_players_after_cleanup", serverRoom.RealPlayersCount());
        }

        private async UniTask ExpireResultRoom(ServerRoom room)
        {
            await UniTask.Delay(120000, ignoreTimeScale: true);
            if (!this || !IsServerInitialized || !room || !room.matchRewardsSent
                || LobbyRooms.GetRoomById(room.roomId) != room)
            {
                return;
            }
            foreach (Player player in room.GetRealPlayers())
            {
                room.RemovePlayer(player);
            }
            RemoveFinishedRoom(room);
        }

        private void RemoveFinishedRoom(ServerRoom serverRoom)
        {
            if (serverRoom == null || serverRoom.RealPlayersCount() > 0)
            {
                GameplayRuntimeDiagnostics.RecordServer(
                    "finished_room_removal_skipped",
                    "reason", serverRoom == null ? "room_missing" : "real_players_remain",
                    "room_id", serverRoom != null ? serverRoom.roomId : string.Empty,
                    "match_id", serverRoom != null ? serverRoom.matchId : 0,
                    "room_real_players", serverRoom != null ? serverRoom.RealPlayersCount() : 0);
                return;
            }

            string roomId = serverRoom.roomId;
            int matchId = serverRoom.matchId;
            GameplayRuntimeDiagnostics.RecordServer(
                "finished_room_removal_started",
                "room_id", roomId,
                "match_id", matchId,
                "room_players", serverRoom.PlayersCount(),
                "room_finished", serverRoom.isGameFinished,
                "match_rewards_sent", serverRoom.matchRewardsSent);
            SceneUnloadData sceneUnloadData = CreateRoomSceneUnloadData(serverRoom);
            if (sceneUnloadData != null)
            {
                SceneManager.UnloadConnectionScenes(sceneUnloadData);
            }

            LobbyRooms.RemoveRoom(serverRoom);
            GameplayRuntimeDiagnostics.RecordServer(
                "finished_room_removed_from_registry",
                "room_id", roomId,
                "match_id", matchId);
        }

        private static void RemoveAbandonedPlayersAfterResult(ServerRoom serverRoom)
        {
            if (serverRoom == null)
            {
                return;
            }
            List<Player> abandonedPlayers = new List<Player>();
            foreach (Player player in serverRoom.GetPlayers())
            {
                if (player != null && player.leftBattle)
                {
                    abandonedPlayers.Add(player);
                }
            }

            for (int i = 0; i < abandonedPlayers.Count; i++)
            {
                serverRoom.RemovePlayer(abandonedPlayers[i]);
            }
        }

        [ServerRpc(RequireOwnership = false)]
        public void ConfirmGameResultReceivedServerRpc(string roomId, NetworkConnection sender = null)
        {
            using (ProfileScope.Measure("RPC.ConfirmGameResultReceived", DiagnosticsCategories.Rpc))
            {
                if (sender == null)
                {
                    return;
                }

                ServerRoom serverRoom = LobbyRooms.GetRoomById(roomId);
                if (serverRoom == null || !serverRoom.matchRewardsSent)
                {
                    return;
                }

                if (!ServerPlayerSessions.TryGetAuthenticated(sender, out ServerPlayerSession session))
                {
                    return;
                }

                int userId = session.UserId;
                if (userId <= 0)
                {
                    return;
                }
                Player player = serverRoom.GetPlayerByUserId(userId);
                if (player == null)
                {
                    return;
                }

                serverRoom.RemovePlayer(player);
                if (serverRoom.RealPlayersCount() == 0)
                {
                    RemoveFinishedRoom(serverRoom);
                }
            }
        }

        [ServerRpc(RequireOwnership = false)]
        public void RequestPendingGameResultsServerRpc(NetworkConnection sender = null)
        {
            using (ProfileScope.Measure("RPC.RequestPendingGameResults", DiagnosticsCategories.Rpc))
            {
                if (sender == null)
                {
                    GameplayRuntimeDiagnostics.RecordServer(
                        "pending_battle_results_request_ignored",
                        "reason", "sender_missing");
                    return;
                }

                if (!ServerPlayerSessions.TryGetAuthenticated(sender, out ServerPlayerSession session))
                {
                    GameplayRuntimeDiagnostics.RecordServer(
                        "pending_battle_results_request_rejected",
                        "reason", "session_not_authenticated",
                        "client_id", sender.ClientId);
                    return;
                }

                int userId = session.UserId;
                if (userId <= 0)
                {
                    GameplayRuntimeDiagnostics.RecordServer(
                        "pending_battle_results_request_rejected",
                        "reason", "invalid_user_id",
                        "client_id", sender.ClientId,
                        "user_id", userId);
                    return;
                }
                List<PlayerBattleResult> pendingResults = new List<PlayerBattleResult>();
                GameplayRuntimeDiagnostics.RecordServer(
                    "pending_battle_results_request_received",
                    "client_id", sender.ClientId,
                    "user_id", userId,
                    "pending_user_count_before", BattleResultInbox.GetPendingUserCount(),
                    "pending_result_count_before", BattleResultInbox.GetPendingResultCount());
                if (!BattleResultInbox.TryTakeAll(userId, pendingResults))
                {
                    GameplayRuntimeDiagnostics.RecordServer(
                        "pending_battle_results_request_empty",
                        "client_id", sender.ClientId,
                        "user_id", userId,
                        "pending_user_count_after", BattleResultInbox.GetPendingUserCount(),
                        "pending_result_count_after", BattleResultInbox.GetPendingResultCount());
                    return;
                }

                GameplayRuntimeDiagnostics.RecordServer(
                    "pending_battle_results_taken",
                    "client_id", sender.ClientId,
                    "user_id", userId,
                    "result_count", pendingResults.Count,
                    "pending_user_count_after", BattleResultInbox.GetPendingUserCount(),
                    "pending_result_count_after", BattleResultInbox.GetPendingResultCount());
                for (int i = 0; i < pendingResults.Count; i++)
                {
                    GameplayRuntimeDiagnostics.RecordServer(
                        "pending_battle_result_sent_to_client_server",
                        "client_id", sender.ClientId,
                        "user_id", userId,
                        "room_id", pendingResults[i].RoomId,
                        "vehicle_id", pendingResults[i].VehicleId,
                        "result", pendingResults[i].Result);
                    SendGameResult(sender, pendingResults[i]);
                }
            }
        }

        [TargetRpc]
        private void TargetShowEndGameRpc(
            NetworkConnection target,
            EndGameResult result,
            string mapName,
            int durationSeconds,
            int teamAScore,
            int teamBScore)
        {
            GameplayRuntimeDiagnostics.RecordClient(
                "battle_end_screen_received_client",
                "result", result,
                "map", mapName,
                "duration_seconds", durationSeconds,
                "team_a_score", teamAScore,
                "team_b_score", teamBScore,
                "menu_before", MenuManager.CurrentType,
                "active_scene", UESceneManager.GetActiveScene().name);
            ShowEndGameDelayed(result, mapName, durationSeconds, teamAScore, teamBScore).Forget();
        }

        private void SendGameResult(NetworkConnection target, PlayerBattleResult result)
        {
            TargetShowGameResultRpc(
                target,
                result.RoomId,
                result.VehicleId,
                result.Result,
                result.Kills,
                result.Damage,
                result.XpEarned,
                result.Bolts,
                result.FreeXp,
                result.MmrDelta,
                result.RewardsAvailable
            );
        }

        [TargetRpc]
        private void TargetShowGameResultRpc(
            NetworkConnection target,
            string roomId,
            int vehicleId,
            string result,
            int kills,
            int damage,
            int xpEarned,
            int bolts,
            int freeXp,
            int mmrDelta,
            bool rewardsAvailable)
        {
            GameplayRuntimeDiagnostics.RecordClient(
                "battle_result_received_client",
                "room_id", roomId,
                "vehicle_id", vehicleId,
                "result", result,
                "rewards_available", rewardsAvailable,
                "kills", kills,
                "damage", damage,
                "menu_before", MenuManager.CurrentType,
                "active_scene", UESceneManager.GetActiveScene().name,
                "client_initialized", IsClientInitialized);
            RequestBattleSessionServerRpc();
            GameResultUI.Enqueue(roomId, result, kills, damage, xpEarned, bolts, freeXp, mmrDelta, rewardsAvailable);
            GameplayRuntimeDiagnostics.RecordClient(
                "battle_result_enqueued_client",
                "room_id", roomId,
                "vehicle_id", vehicleId,
                "result", result,
                "menu_after", MenuManager.CurrentType,
                "locked_vehicle_count", BattleSessionClientState.LockedVehicleCount);
        }

        private async UniTask ShowEndGameDelayed(
            EndGameResult result,
            string mapName,
            int durationSeconds,
            int teamAScore,
            int teamBScore)
        {
            await UniTask.Delay(GetEndGameDelayMilliseconds(), cancellationToken: this.GetCancellationTokenOnDestroy());

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            MenuManager.OpenMenu(MenuType.EndGame);
            EndGameUI.Show(result, mapName, durationSeconds, teamAScore, teamBScore);
            GameplayRuntimeDiagnostics.RecordClient(
                "battle_end_screen_opened_client",
                "result", result,
                "map", mapName,
                "menu_after", MenuManager.CurrentType);
        }

        private static string GetEndGameMapName(ServerRoom serverRoom)
        {
            if (!string.IsNullOrWhiteSpace(serverRoom.selectedLocation))
            {
                return serverRoom.selectedLocation;
            }

            return serverRoom.loadedSceneName;
        }

        private static int GetEndGameDurationSeconds(ServerRoom serverRoom)
        {
            MatchSceneGlobalSettings matchScene = ServerSettings.GetMatchScene();
            int matchDurationSeconds = Mathf.Max(0, Mathf.RoundToInt(matchScene.matchDurationSeconds));
            if (serverRoom.gameplayTimer == null)
            {
                return matchDurationSeconds;
            }

            float remainingSeconds = serverRoom.gameplayTimer.Timer.Value;
            if (float.IsNaN(remainingSeconds) || float.IsInfinity(remainingSeconds))
            {
                return matchDurationSeconds;
            }

            int elapsedSeconds = Mathf.RoundToInt(matchDurationSeconds - Mathf.Max(0f, remainingSeconds));
            return Mathf.Clamp(elapsedSeconds, 0, matchDurationSeconds);
        }

        private static int GetTeamKillScore(ServerRoom serverRoom, MatchTeam team)
        {
            int score = 0;
            List<Player> players = serverRoom.GetPlayers();
            for (int i = 0; i < players.Count; i++)
            {
                Player player = players[i];
                if (player != null && player.team == team)
                {
                    score += Mathf.Max(0, player.kills);
                }
            }

            return score;
        }

        private void ReleaseSceneSlotForHandle(int sceneHandle)
        {
            if (!_sceneSlotsByHandle.TryGetValue(sceneHandle, out int slot))
            {
                return;
            }

            _sceneSlotsByHandle.Remove(sceneHandle);

            if (_roomsBySceneHandle.TryGetValue(sceneHandle, out ServerRoom serverRoom))
            {
                _roomsBySceneHandle.Remove(sceneHandle);
                if (serverRoom != null)
                {
                    serverRoom.ClearLoadedScene();
                    serverRoom.ClearSceneSlot();
                }
            }

            ReleaseSceneSlot(slot);
        }

        private void ReleaseSceneSlot(int slot)
        {
            if (_sceneSlotAllocator == null)
            {
                return;
            }

            _sceneSlotAllocator.ReleaseSlot(slot);
        }

        private int GetSceneSlotSpacing()
        {
            return ServerSettings.GetMatchScene().sceneSlotSpacingX;
        }

        private float GetSceneValidationTimeout()
        {
            return ServerSettings.GetMatchScene().sceneValidationTimeout;
        }

        private int GetEndGameDelayMilliseconds()
        {
            if (IsServerInitialized)
            {
                return ServerSettings.GetMatchScene().endGameDelayMilliseconds;
            }

            return RemoteServerSettings.MatchScene.endGameDelayMilliseconds;
        }

    }
}
