# Match Lobby Spawn

Read this file before changing matchmaking, rooms, additive scene loading, player/bot population, vehicle spawn, teams, battle end, or match visibility.

Current owner scripts:
- `Assets/Game/Scripts/Networking/Lobby/LobbyManager.cs`
  - High-level lobby/network flow.
  - Sends the server-settings snapshot both during client startup and immediately before every additive battle scene load, so a persistent client/lobby scene cannot carry stale `RemoteServerSettings` into a later battle.
- `Assets/Game/Scripts/Networking/Lobby/RoomController.cs`
  - Client/server bridge for matchmaking actions and authoritative real-player count/timer delivery.
- `Assets/Game/Scripts/UI/Lobby/MatchmakingStatusView.cs`
  - Owns matchmaking count/progress presentation and the one-second completion transition before the matchmaking menu closes.
- `Assets/Game/Scripts/Networking/Lobby/LobbyRooms.cs`
  - Static room registry and room lookup helpers.
- `Assets/Game/Scripts/Networking/Lobby/ServerRoom.cs`
  - Runtime room state: players, selected map, additive scene handle, scene slot offset, match flags, timer, visibility service.
  - Provides room state for bot target acquisition through `Visibility`; raw `GetPlayers()` is no longer the bot combat target source.
- `Assets/Game/Scripts/Networking/Lobby/Player.cs`
  - Per-room player state including connection, name, bot flag, team, active vehicle, and spawned `VehicleRoot`.
- `Assets/Game/Scripts/Networking/Lobby/GameplaySpawner.cs`
  - Server/client additive scene load flow, scene slot reservation, spawn lifecycle, visibility ticking, disconnect handling.
  - Ticks `ServerRoom.Visibility` for active matches so player map HUDs and bots share the same logical map spotting state.
  - In the editor-only Client vehicle test path, `StartEditorTestMatch` registers the prepared test room as an active match, starts its visibility service, and spawns the normal network gameplay timer without opening the production pre-battle countdown gate.
  - Sends reliable ordered visibility snapshots with a monotonic state version, FishNet server tick, and per-entry remaining lifetime. The client uses the tick to subtract packet age before applying a deadline; this prevents a direct `Enemy` transition from being lost while an authoritative bot is already firing.
- `Assets/Game/Scripts/Networking/Lobby/MatchVisibilitySnapshotRecipients.cs`
  - Owns visibility snapshot recipient selection separately from spotting participant construction. It sends each team snapshot to active real-player connections using the persistent `Player.team`, including a dead player whose network `playerRoot` has already despawned; the dead root is never reintroduced as a server spotting participant.
  - Receives `VehicleHealth.OnServerDeath` to evaluate battle end. `VehicleHealth` then despawns the dead vehicle `NetworkObject` immediately; only observer clients keep the detached Chassis debris as local map-scoped physics objects, while the server keeps no dead root or debris simulation alive.
  - `DamageService` passes the authoritative attacker root into `VehicleHealth`, which forwards the killer network object id in the observer death event for attribution only, never as a spectator target. Battle-end delivery remains connection/`leftBattle` driven and does not require the dead root to remain spawned.
- When the last real player disconnects from a spawned/loading match, finishes the match as a draw, unloads that match scene on the server without affecting other room instances, and removes the room after result delivery. This prevents abandoned bot vehicles and their AI from accumulating across reconnects.
- A disconnect from an active match is an abandoned-match case when no connected real player remains. `GameplaySpawner` owns that cleanup: it must despawn every room vehicle and gameplay timer, end the room countdown lock, unload the additive scene, and remove the room immediately. Do not start the leaving vehicle as a bot in that case; only preserve it as a bot when another real player is still connected.
  - At battle end, receives the per-user result built by `MatchResultService` and delivers it directly or queues it in `BattleResultInbox` until that same `userId` requests pending results.
- `Assets/Game/Scripts/Networking/Lobby/MatchResultService.cs`
  - Builds final API participant input from each real room player's stable `userId`, vehicle, team, server-authoritative kills, damage, and result.
  - Accepts a reward payload only when every submitted `userId` has a matching `rewardsCalculated` participant item. It first uses the end response, then retries the participant-history endpoint even when the end request did not return success (for example, after a response/network race). Otherwise it delivers a result flagged as reward-pending instead of filling missing rewards with confirmed zeroes.
- `Assets/Game/Scripts/Networking/Lobby/PlayerBattleResult.cs`, `BattleResultInbox.cs`, `BattleSessionState.cs`
  - Carry the post-battle payload and its `RewardsAvailable` state across the FishNet TargetRpc and reconnect queue.
- `Assets/Game/Scripts/Networking/Lobby/MatchVisibilityService.cs`
  - Owns reciprocal contacts for living opponents. CheckContact considers each unordered pair once per pass. Either eligible direction can establish mutual visibility using the original center and side rays. Outside the proximity radius, a wall blocking both directions prevents a new contact. A partial ray check resumes without changing either side.
  - Sends snapshots to real players only, but also exposes server-side `MatchVisibleEnemy` results for bot target acquisition and last-known-position navigation.
  - Marks whether a visible enemy is directly spotted or memory-only so bots do not shoot using hidden live transforms.
  - MatchVisibilitySnapshotRecipients sends the same team snapshot to live players and spectators. Any active allied source makes the opponent an Enemy in 3D for that team. Only expired contacts become EnemyLastKnown map markers.
  - Sharing a contact never adds a new spotter. Bots use reciprocal pair membership for direct targeting. Losing one contact does not remove another pair's contact.
  - MatchVisibilityService keeps a single deadline per opposing pair. The first confirmed loss of sight or range starts contactRetentionSeconds (5 s in ServerSettings). Repeated misses cannot extend it. Reacquisition cancels it. Both live models and their current map positions remain available until the first visibility tick at or after expiry. Physical cover still blocks fire. Death, departure and match teardown cancel retention.
  - Starts `spottedMemorySeconds` only after every tracked direct spotting source is lost. A raycast-budget-limited pair keeps its last result until that pair is actually evaluated, preventing an unprocessed pair from becoming a false hidden transition.
  - Bot queries and the network tick share the same refresh interval. When the bot query runs first, the network tick publishes its snapshot. Discovery can immediately reacquire a target that lost its last source at the maintenance ray budget boundary.
  - The MapClientRendersSpottedVehicles PlayMode test disables the editor harness override after spawning 20 vehicles on Map. It checks server spotting, client relations, enabled renderers and ground-effect permissions for live bots.
  - Maintenance and discovery rotate independently through the shared ray budget. Every pair still receives a distance check each tick, even after all rays are spent. The host regression compares every live opposing pair in both directions.
  - `guaranteedDetectionRange` grants both live opponents contact at or below 50 m in 3D regardless of cover or optics. Leaving proximity requires normal sight or the existing retention timer. This never authorizes a shot through cover.
- `Assets/Game/Scripts/Networking/Lobby/MatchVehicleSpawner.cs`
  - Spawns player and bot vehicles in loaded match scenes.
  - Applies runtime stats, assigns `player.playerRoot`, initializes teams/identity, and starts bot brain.
  - Refuses player matchmaking/spawn when the authenticated server session has no loaded profile; this prevents a broken empty-profile match from reaching gameplay.
- `Assets/Game/Scripts/World/Spawns/MatchSpawnOrientationResolver.cs`
  - Owns the initial horizontal orientation of spawned players and bots.
  - Resolves the `RespawnTrigger` in the target additive scene, including inactive scene roots, and rotates each vehicle toward its world position on the X/Z map plane.
  - If a test or client object belongs to the persistent Client scene, falls back to the loaded gameplay scene containing the active `RespawnTrigger` instead of using the Client scene's authored yaw.
  - Is applied once for the initial instantiate rotation, again after `VehicleNetworkInitializer.ServerInit`, and on the local owner before gameplay components initialize so later network lifecycle state cannot leave the authored spawn yaw.
  - Returns the authored spawn-point rotation when the scene has no center trigger or the spawn already sits at the center.
- `Assets/Game/Scripts/Diagnostics/GameplayRuntimeDiagnostics.cs`
  - Records the profile-to-match-to-spawn lifecycle and every player/bot spawn failure reason in the local persistent gameplay log.
- `Assets/Game/Scenes/Map.unity`
  - Owns the loaded battle-world geometry and the source-prefab colliders used by that geometry.
  - Direct scene-added solid colliders must not be hidden collision proxies; environment prefabs must keep their renderer and collider transforms together. The map collision regression test rejects a direct enabled non-trigger collider when its visible geometry is missing or disabled.
- `Assets/Game/Content/Configuration/Networking/PrefabObjects.asset`
  - FishNet spawnable-prefab collection assigned to `Assets/Game/Content/Networking/Prefabs/NetworkManager.prefab`.
  - Every vehicle prefab referenced by `RobotRegistry` and spawned in a match must also be present here.
  - Add new prefabs at the end so existing network prefab IDs remain stable.
- `Assets/Game/Scripts/Networking/Lobby/MatchBotPopulationService.cs`
  - Fills a match to `ServerSettings.maxPlayersForFindRoom` after matchmaking by adding only the missing bot count; it does not use a fixed bot-per-match value.
- `Assets/Game/Scripts/Networking/Lobby/MatchTeam.cs`
  - Team identity and same-team checks.
- `Assets/Game/Scripts/Networking/Lobby/BattleStatisticsService.cs`
  - Authoritatively records damage and kills in the room `Player` state.
  - After a confirmed enemy kill, updates the attacker's `VehicleNetworkInitializer.Kills` SyncVar so all clients receive the current frag count for the gameplay player list.
- `Assets/Game/Scripts/World/Spawns/SpawnPoint.cs`
  - Spawn point selection by scene/team.
- `Assets/Game/Scripts/World/Spawns/MatchSpawnSideAssignment.cs`
  - Owns the per-match random mapping between logical teams and the map's authored `TeamA`/`TeamB` spawn-point groups.
- `Assets/Game/Scripts/World/Spawns/AutomaticPositionSpawnpoints.cs`
  - Spawnpoint setup support.
- `Assets/Game/Scripts/Testing/VehicleTestSceneController.cs`
  - Test-only local host spawn harness for `VehicleTest`.
  - Also serves the editor-only Client vehicle test mode when enabled by `ClientVehicleTestMode`; it uses the scene-owned HUD and the existing Client `GameplaySpawner` for timer/visibility services.
  - Filters the API vehicle catalog before presenting it in the test panel, so only registry/resource entries with a valid `VehicleRoot` prefab can be selected or spawned.
  - Loads the configured gameplay scene through FishNet with automatic unload disabled and waits for the local owner connection to be present in that scene through FishNet's client-loaded acknowledgement before calling `MatchVehicleSpawner`.
  - Maintains a test `ServerRoom` with the local test player plus any VehicleTest-created bots, preserving bot entries when the player vehicle is respawned.
  - The VehicleTest `Bots` tab adds random ally/enemy bot `Player` records and uses `MatchVehicleSpawner.SpawnBotAsync` instead of custom bot instantiation.

Spawn flow:
1. Room is created for real players. The server publishes the remaining search time and real-player count immediately after each add/remove and on each timer tick. It starts immediately when `maxPlayersForFindRoom` real players arrive or after the configured search window, currently 30 seconds (`ServerSettings.findRoomSeconds`); if bots are enabled, the server then adds `maxPlayersForFindRoom - realPlayerCount` bots. When a match is found, `MatchmakingStatusView` signals the transition immediately; `MenuLoadingScreenManager` opens `MenuLoadingScreen` and hides the garage before the server is allowed to request the map. Clients complete the visible matchmaking progress over one unscaled second and acknowledge presentation readiness before the additive scene-load request is sent. `OnLoadStart` starts the loading presentation immediately and never waits for the final matchmaking fill, so a large map cannot expose the garage before the loading screen.
2. `GameplaySpawner` loads the selected map scene additively for the room.
3. The room receives a scene slot and scene offset so multiple matches can exist at once. GameplaySpawner acknowledges a remote client only after FishNet load completion has applied the offset and synchronized physics. A local host acknowledges its own room after RegisterRoomScene, since it shares the server scene. Unity sceneLoaded is diagnostic only. FishNet supplies the server root rotation on spawn. VehicleRoot must preserve that rotation through client and owner initialization because ChassisT2 movement is serialized in local coordinates.
4. At match start, `ServerRoom` creates one random logical-team-to-map-side assignment. `MatchVehicleSpawner` then chooses a random free `SpawnPoint` from that assigned side for each player/bot and uses `MatchSpawnOrientationResolver` to face the vehicle toward the scene's `RespawnTrigger` center.
5. Vehicle prefab is resolved by vehicle code through `GameResourceManager`.
6. FishNet resolves that prefab on clients through `Assets/Game/Content/Configuration/Networking/PrefabObjects.asset`.
7. Runtime stats are loaded through `VehicleStatsProvider` and applied before/after FishNet spawn.
8. Player vehicles are spawned with owner connection; bots are spawned with null owner connection. Bots are spawned one per server frame after real players so a full room does not instantiate all robot prefabs and their network state in a single frame.
9. `VehicleNetworkInitializer.ServerInit` configures player/bot type, name, team, and scene.
10. Bot vehicles start `VehicleBotBrain.StartBrain` after spawn.
11. In VehicleTest, bot buttons require a spawned local player and a `SpawnPoint` in that player's current scene. Ally bots receive the test player's team; enemy bots receive the opposing team. VehicleTest forces its spawned vehicles' client presentation visible because its test room does not receive the normal match visibility snapshots.
12. In Client editor test mode, the prepared `VehicleTest` room is added to `LobbyRooms`, marked active, and passed to `GameplaySpawner.StartEditorTestMatch`; this keeps the normal timer and visibility tick path active while bypassing the production pre-battle countdown so controls work immediately.
13. On a server-only process, `VehicleRoot.OnStartServer` removes the inspector-configured model visual GameObjects from each spawned vehicle. Functional transforms, armor colliders, movement, aiming, and damage logic remain.

The synchronized battle timer uses `MatchSceneGlobalSettings.matchDurationSeconds`, currently 600 seconds (ten minutes). It displays the full duration during pre-battle countdown, then starts decrementing after the countdown completes for every connected real player; the pre-battle countdown does not reduce match time. Reaching zero still finishes the match as a draw.

Team population:
- `ServerRoom.AssignTeams` balances real players first, then assigns generated bots to the remaining TeamA/TeamB slots so the final teams differ by at most one participant. For a target of 20 with six real players, each team receives three real players and seven bots.
- Logical team identity remains unchanged for visibility, damage, results, and HUD behavior. Only the physical spawn-point group is randomized per match; all members of one logical team use the same assigned side.

Post-battle result flow:
1. `GameplaySpawner` finishes the room and `MatchResultService` posts the real-player inputs to `/matches/{matchId}/end`.
2. The API returns stored per-match XP, Bolts, Free XP, and MMR for the same `userId`; participant history is the fallback if the immediate response is incomplete.
3. A complete authoritative payload is delivered with `RewardsAvailable = true`. An unavailable or historical incomplete payload is delivered as pending while preserving room-authoritative kills and damage.
4. The EndGame menu is delivered before `GameResultUI`; `GameplaySpawner` sends the EndGame snapshot with the authoritative room map identifier, elapsed match duration, and TeamA/TeamB kill totals. `EndGameUI` presents those values with the current `TEAM BATTLE` mode in its existing TMP status field. Closing EndGame returns to MainMenu, allowing the queued result popup to appear. A dead player's despawned vehicle must not suppress this transition, otherwise the result queue would wait indefinitely for MainMenu behind the gameplay HUD.
5. `GameResultUI` confirms receipt when closed and refreshes the profile, so persistent totals are reloaded after the popup. Its existing single TMP text field presents a structured rich-text debrief with bronze-gold section headers, outcome-specific status color, separate reward/combat sections, and an amber pending-reward state; this is presentation-only and does not change the authoritative result payload.

Rules when editing match/spawn:
- Keep room state authoritative on server.
- A client must queue profile refresh until the FishNet client/object is initialized and authenticated. Do not issue profile RPCs during the HTTP-login-to-FishNet startup gap.
- Do not use global scene searches for runtime player/bot lookup; use room/player references.
- Preserve additive scene slot/offset behavior for multiple concurrent matches.
- Keep direct spotting and spotted memory as separate relations for map-position semantics. The client vehicle presenter renders only direct `Enemy`; `EnemyLastKnown` remains a map marker. Preserve direct spotter links across visibility refreshes when a pair was not evaluated because of the raycast budget, and cache the assigned local team before owner despawn so allied models remain visible while the death spectator camera is active.
- Keep visibility snapshot versions monotonic within a match. Client state rejects older network packets and expires finite enemy entries locally from the server-provided lifetime.
- In VehicleTest, do not spawn into an additive map scene until the local owner connection is authenticated, start scenes are loaded, the map has a `SpawnPoint`, and `ownerConnection.Scenes` contains the map scene because FishNet acknowledged that the client loaded it. Do not manually add the connection to the additive map to bypass that acknowledgement.
- Local direct test spawns and the network auto-spawn harness must resolve orientation from the loaded gameplay map after `ServerInit`; their persistent Client/test scene is not a valid center-marker source.
- If bots are affected, update `ai-bots.md`.
- If vehicle prefab contracts change, update `robot-control.md`.

Player auto-control:
- A real player's robot keeps its normal owner connection and `PlayerType.Player`; only the server-side input source changes when the owner requests autonomous control.
- The request resolves the active `ServerRoom` from the existing player-to-vehicle mapping, then starts the prefab's configured `VehicleBotBrain`. Disabling stops that brain and clears its external input without despawning or respawning the robot.
- Visibility snapshots use reliable ordered TargetRpc delivery. The client still rejects stale versions and expires spotted-memory entries locally, but a direct `Enemy` transition cannot be lost as an unreliable packet while bots are already firing from the authoritative state.

## Battle interruption and settlement
ServerRoom owns readiness. GameplaySpawner orchestrates rollback and teardown. A disconnected pilot returns to the hangar only. The original roster retains the pilot and vehicle while a bot drives. An empty room is cancelled during loading or incomplete spawn. Once the roster and timer are spawned, ServerRoom keeps the match running even after the last pilot leaves. GameplaySpawner returns the vehicle to server ownership before connection teardown and starts its bot. BattleSessionRegistry derives each user’s vehicle locks from unfinished rooms, including after reconnect. RobotView validates both selection and sale on the server. Leaving a match never grants re-entry. Victory or timer expiry releases that match’s lock and publishes the remaining locks before result delivery. MatchSettlement owns durable server-to-API delivery independent of the room lifetime. MatchesController owns idempotent writes keyed by server and room GUID. BattleStatisticsService credits actual enemy HP only.

MatchSceneGlobalSettings protects the shared physics world from overlapping 4000 m Map terrains, including old server profiles. MatchVisibilityService owns range, controller-relative probes and reciprocal proximity detection. The existing snapshot recipient and client visibility components consume its results. BotLineOfFireChecker and projectile collisions independently enforce cover.
