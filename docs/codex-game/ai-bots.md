# AI Bots

Read this file before changing bot movement, bot combat, bot perception, target selection, or bot input behavior.

Current owner scripts:
- `Assets/Game/Scripts/Gameplay/Robots/VehicleBotBrain.cs`
  - Server-side MonoBehaviour entry point for a bot vehicle.
  - Owns one `BotCombatController` instance.
  - Exposes the current combat target to other server-side bots so target selection can distribute allied pressure instead of making every bot focus the same enemy.
  - Requires `VehicleRoot` and an inspector-wired `BotNavigator` reference on the vehicle prefab.
  - Starts navigator and combat controller from `StartBrain(root, room)`.
- `Assets/Game/Scripts/AI/WaypointGraph/BotNavigator.cs`
  - Server-side movement/path following controller.
  - BotTrafficPlanner is a navigator-owned local steering helper. It reads only the room roster, nearby controller footprints and velocities, tests side routes against terrain and obstacles, and returns a direction and a forward limit. It never writes controls, goals or transforms. BotNavigator retains steering, pivot, recovery, and firing suppression. The existing proximity probes still handle wrecks and the graphless fallback.
  - Uses `WaypointGraphRuntime` and `WaypointAStarPathfinder` when a graph exists.
  - Tracks waypoint visits per bot and prefers unvisited graph nodes when no explicit combat target is active, then falls back to least-visited nodes.
  - Falls back to random movement if no graph is available, with the same nearby-robot avoidance steering.
  - Every `BotWanderSettings.proximityScanInterval` seconds, probes front/back/left/right and all four 45-degree diagonals. Each direction uses lower/middle/upper rays so different robot heights are detected; active live-robot colliders and detached dynamic colliders on the forced `Chassis` layer are converted into a tangent/repulsion steering vector. Dead roots disable their movement/armor colliders, so only detached wreck mesh colliders enter this obstacle path. The configured proximity mask is augmented with `Chassis` so dead parts cannot be excluded accidentally.
  - Sends movement through `IBotInputReceiver.ApplyBotInput`, currently implemented by `VehicleInputController`.
  - Does not create/find required runtime components.
- `Assets/Game/Scripts/AI/WaypointGraph/BotCombatController.cs`
  - Plain C# server-side combat coordinator owned by `VehicleBotBrain`.
  - Runs the high-level combat tick only: settings gate, map-visible target refresh/scan, navigation command, aim/fire command.
  - Delegates target scanning, validation, aim points, line-of-fire raycasts, lead prediction, fire gates, navigation control, input writing, and idle aim to focused helper classes in the same folder.
- `Assets/Game/Scripts/AI/WaypointGraph/BotCombatTacticSelector.cs`
  - Plain C# server-side tactical layer used by `BotCombatController`.
  - For reported contacts the selector owns the approach and a brief commitment to a free side lane. BotCombatController passes only the last reported location to this navigation decision. A report never authorizes aiming or shooting. The Map host test checks a blocked lane beside the south hangar.
  - Chooses the current combat tactic, keeps it stable, and outputs a navigation position, hold/move decision, fire permission, and minimum aim-readiness requirement.
  - Re-evaluates tactic choice every 3 seconds, keeps a tactic for at least 6 seconds unless a much better emergency option appears, and caches tactical navigation points briefly so bots do not repath every combat tick.
  - Uses the current `ServerRoom.GetPlayers()` list to score tactical positions against other active robots. It avoids occupied positions and refuses to hold/fire through same-team robots that are between the bot and its target.
- `Assets/Game/Scripts/AI/WaypointGraph/BotTargetScanner.cs`
  - Acquires candidates from `ServerRoom.Visibility` through `MatchVisibilityService.FillVisibleEnemiesFor(..., List<MatchVisibleEnemy>)`.
  - Starts/refreshes match visibility for server-side bot queries when needed; it does not send map RPCs to bots.
  - Scores only map-visible enemies. With `requireLineOfSightToAcquire` enabled, enemies with line of fire and an aim solution are preferred first, then lower aim error, then distance. If no clean firing candidate exists, the bot still selects a visible map target and moves toward its map/last-known position.
  - Counts active allied bots already targeting each directly visible enemy and prefers an equally valid target with fewer allied attackers, spreading the team across available enemies without bypassing logical visibility.
- `Assets/Game/Scripts/AI/WaypointGraph/BotTargetValidator.cs`
  - Filters invalid targets: null, self, dead, or same assigned team.
- `Assets/Game/Scripts/AI/WaypointGraph/BotAimPointResolver.cs`
  - Starts at hull bounds by default. Falls back to other armor, health bounds or configured height.
- `Assets/Game/Scripts/AI/WaypointGraph/BotLineOfFireChecker.cs`
  - Performs combat line-of-fire raycasts and accepts hits on the expected target while ignoring the shooter's own colliders.
  - Samples the visible hull and turret against the first shell-blocking surface. Uses the existing armor solver, penetration, normalization, a preference for comparable hull armor and a short lock on the selected point. Checks the led path separately.
- `Assets/Game/Scripts/AI/WaypointGraph/BotTargetMotionTracker.cs`
  - Samples target movement at the combat settings interval, smooths the velocity estimate, and iteratively solves projectile travel time before applying lead prediction.
  - `BotLeadPrediction` is a pure intercept helper used by runtime code and regression tests.
- `Assets/Game/Scripts/AI/WaypointGraph/BotAimController.cs`
  - Solves aim through `VehicleAimInputSolver` and estimates/validates yaw, pitch, and muzzle alignment.
- Remote and autonomous bot turret/gun presentation consumes the replicated server aim target through `VehicleInputController`; `VehicleTurretRotationController` and `WeaponAimController` apply the same yaw/pitch target that the server uses for fire validation. Frame-rate-independent smoothing (`smoothSpeed` `10` on registered IA/NV prefabs) remains presentation-only. Bot fire readiness and projectile direction use the physical smoothed turret/gun transforms, so the server cannot damage a target using a desired pitch that the visible gun has not reached yet.
- `Assets/Game/Scripts/AI/WaypointGraph/BotFireDecision.cs`
  - Gates firing by target hold time, reaction delay, reload state, shooter availability, aim alignment, and the current dispersion threshold configured by `maxFireDispersionMultiplier`/`maxFireDispersionAddDeg`.
- `Assets/Game/Scripts/AI/WaypointGraph/BotCombatNavigationController.cs`
  - Sends combat navigation intent to `BotNavigator`: move toward the visible map/last-known target position or suppress movement while holding a clean line of fire.
  - When the same moving target updates its tactical position, it uses `BotNavigator.UpdateTargetPosition` so the path is refreshed without resetting the current steering input or pivot state; a real target switch still uses `SetTargetPosition` and resets those states.
- `Assets/Game/Scripts/AI/WaypointGraph/BotCombatInputWriter.cs`
  - Sends combat and movement-only server input through `VehicleInputController.ServerSetExternalInput`.
  - The server remains authoritative for bot decisions and movement; the owning client consumes the replicated command only for local presentation, so client-side AI cannot diverge from server collision, visibility, or fire validation.
- `Assets/Game/Scripts/AI/WaypointGraph/BotIdleAimController.cs`
  - Aims along the planned route with a small heading dead band while exploring or following a map-only contact. Brief reversing and avoidance inputs do not flip the turret.
- `Assets/Game/Scripts/AI/WaypointGraph/BotCombatState.cs`
  - Holds current target, map target position, randomized aim offset, scan/think timers, and fire delay state.
- `Assets/Game/Scripts/AI/WaypointGraph/BotCombatUtility.cs`
  - Shared lightweight helpers for move transform/position, aim origin, shell speed, finite checks, hierarchy checks, and random aim offset.
- `Assets/Game/Scripts/AI/WaypointGraph/IBotInputReceiver.cs`
  - Small interface used by navigator to avoid coupling to a specific input controller class.
- `Assets/Game/Scripts/Networking/Lobby/MatchVisibilityService.cs`
  - Owns logical map visibility and spotted-memory state used by both player map HUD snapshots and bot target acquisition.
  - Provides `MatchVisibleEnemy` results with the position/yaw visible to the bot's team and whether the target is directly spotted this frame.
  - Bot navigation uses map/last-known positions instead of omniscient live transforms.
  - The server checks each opposing pair in both directions. Map reports from allies do not enable shooting. The mutual contact hold survives a brief break in sight while physical cover still blocks fire.
- `Assets/Game/Scripts/Testing/VehicleTestSceneController.cs`
  - Test-only UI can add a random enemy bot or random ally bot into the spawned test player's current scene.
  - It creates bot `Player` entries in the test `ServerRoom` and spawns them through `MatchVehicleSpawner.SpawnBotAsync`; it does not implement movement, combat, or waypoint behavior itself.
  - Production and test bot spawns use the room's per-match side assignment, so allied bots share their logical team's randomized map side while enemy bots use the opposite side.
  - During a Client Play Mode run, `F1` reopens the expanded test panel after the player vehicle has captured gameplay input.
- `Assets/Game/Scripts/Server/ServerSettings.cs`
  - Contains `BotWanderSettings` and `BotCombatSettings`.
  - Match bots are not a fixed count: `maxPlayersForFindRoom` is the total match target, and the server creates only the missing bots after the real-player matchmaking window expires.
- `Assets/Game/Content/Server/Prefabs/ServerSettings.prefab`
  - Serialized runtime settings. If a field is added to settings, check this prefab and add serialized values if Unity has not done it yet.

Bot movement behavior:
- `BotNavigator.Initialize` receives `VehicleRoot`, `ServerRoom`, and `WaypointGraphRuntime`.
- The opening plan spreads explorers across reachable lanes near the scene center. The opening uses the local starting position and the authored scene center. Up to three lateral retries after reversing keep a blocked start from immediately reverting to wandering. It uses no hidden enemy information. Explicit targets override that plan. Subsequent exploration prefers unvisited graph nodes.
- If no graph exists, navigator uses fallback random wander input.
- Movement input is always sent as player-like input: forward and turn through `VehicleInputController.ApplyBotInput`.
- When a bot reverses its travel direction, the shared `VehicleMovementController` combines the faction stopping multiplier with `directionReversalBrakingMultiplier`, so the current value `2.0` makes the stopping distance approximately half of neutral coasting before accelerating in the opposite direction.
- `nvStoppingAccelerationMultiplier` and `iaStoppingAccelerationMultiplier` are braking-strength multipliers, not inertia values: higher values create shorter coasting and less inertia. The current server profile uses NV `10.0` and IA `2.0`, which is five times softer than the previous `50.0`/`10.0` profile and ten times stronger than the original `1.0`/`0.2` profile while keeping IA at five times the NV stopping time before vehicle-specific speed/acceleration stats are considered.
- Reverse bot input is still sent as normal negative movement input, but `VehicleMovementController` caps all reverse movement to 50% of the vehicle's forward max speed.
- Navigator publishes a desired travel direction through `TryGetDesiredTravelDirection` so combat/idle aim can point the turret where the bot is driving.
- A firing hold suppresses movement including local avoidance. The navigator resumes route following when combat releases the hold.
- Exploration is per-bot state: `BotNavigator` increments a visit count when the nearest graph node changes. With `exploreUnvisitedNodes` enabled, destination selection first searches unvisited nodes at least `minDestinationDistance` away, then least-visited nodes.
- Steering uses a 4-degree `turnDeadZoneAngle` by default, so tiny waypoint or avoidance errors do not flip the body between left and right. `turnInputSmoothing` defaults to 7 and exponentially smooths steering at the decision cadence, while large-angle pivot turns still stop forward movement normally.
- Proximity avoidance is server-side and does not use scene-wide searches or runtime component creation. The room planner uses the configured dynamic avoidance radius and weight for anticipation. Eight rays at three heights handle remaining chassis obstacles and provide fallback when the planner is inactive. Pivots count as progress for at most 205 cumulative degrees without translation, then recovery checks its reverse lane. Death debris is client-only, so server bots do not scan or simulate detached visual parts.
- Combat navigation uses `BotNavigator.SetTargetPosition` for tactical/map positions. The navigator treats those position targets separately from transform targets, keeps them active after reaching the last waypoint node, and drives the final segment directly to the requested tactical position until combat clears or changes it.
- `SetTarget` and `SetTargetPosition` clear the current path and allow an immediate repath so bots do not wait on `repathCooldown` before reacting to a new combat navigation command.
- `UpdateTargetPosition` refreshes a moving target's path without resetting steering smoothing or pivot state, preventing target-motion updates from producing artificial left/right body oscillation.
- Progress tracking resets whenever a target or movement suppression state changes. Stuck recovery compares both traveled distance and real chassis yaw progress; a pivot that is not actually rotating can now trigger the reverse/turn escape maneuver instead of spinning indefinitely.
- Arrival, pass, approach, repath and stuck thresholds use map metres. Avoidance still accounts for vehicle size. Oversteer braking, delayed sign reversal and rear-angle hysteresis reduce repeated pivots.
- Dead `VehicleRoot` entries are removed from combat and visibility participants when the server despawns the network root. Client-only detached Chassis parts remain pushable for local physics but are intentionally outside server bot navigation.

Current waypoint arrival behavior:
- `waypointReachDistance` accepts a waypoint if the bot enters the reach radius.
- `turnInPlaceEnterAngle` and `turnInPlaceExitAngle` add hysteresis for pivot turning. The bot stops forward movement, rotates in place toward the waypoint, then resumes driving once aligned.
- `turnDeadZoneAngle` suppresses micro-corrections around a straight heading, and `turnInputSmoothing` prevents the movement controller's angular acceleration from turning a short-lived sign change into visible body oscillation.
- `VehicleTurretRotationController` applies every nonzero target-yaw error, including sub-degree corrections; exact target equality is the only stop condition, so micro-aim adjustments reach the turret and convergence reticle.
- `waypointApproachSlowDistance` reduces forward input near the waypoint for tighter arrival.
- `waypointPassDistance` and `waypointPassedAngle` let the navigator accept a waypoint if the bot passed it nearby instead of circling forever.
- `HasMovedPastPathSegment` also advances a waypoint if the bot has crossed beyond the segment from the previous waypoint to the current one.
- When an explicit position target is active and the waypoint path is exhausted, the navigator no longer falls back to random wander. It continues steering toward the explicit target position, with dynamic avoidance still applied, and stops only when it reaches the waypoint reach radius around that position.

Bot combat behavior:
- Target scan reads map-visible enemies from `ServerRoom.Visibility`, not raw `ServerRoom.GetPlayers()` and not the waypoint graph.
- A bot can target only enemies currently visible in its team's logical map visibility state, including spotted-memory entries while the map still exposes their last-known position. Direct visibility remains stable when the server's raycast budget defers a pair check, and the team union remains visible while any allied spotting source is still valid.
- Memory-only targets guide navigation. The turret follows the route until personal contact resumes.
- Candidate filters: not null, not self, not dead, enemy team when team data is available.
- If several map-visible enemies exist, candidates with clean line of fire and an aim solution are preferred, then candidates requiring less turret/gun correction, then closer candidates. The current target receives a small sticky bonus to avoid excessive target flipping.
- BotFiringPositionSearch searches at most 128 connected nodes and tests up to 24 candidates per search. It checks room for the chassis, occupied positions, allies in the lane and first armor impact from estimated muzzle height. Estimated penetrable angles take priority. Against thick armor the bot looks for an improved angle during reload. Cached goals are rechecked every 0.85 seconds. If no local lane exists the current tactic provides a fallback maneuver.
- `requireLineOfSightToAcquire` now controls line-of-fire priority during target scoring; it no longer prevents the bot from moving toward an obstructed map-visible enemy when no better firing target exists.
- Prefer a hittable thin surface. Comparable armor favors the hull. A clear turret can win if the hull is covered or has materially greater effective thickness.
- Bot aim is solved with `VehicleAimInputSolver.SolveForAimPoint` so turret/gun constraints are respected.
- The resolved yaw, pitch, aim point, and aim forward are written through `VehicleInputController.ServerSetExternalInput`. The server stores those targets in synchronized aim state so the owning autonomous client and remote observers render the same turret/gun direction instead of retaining the last manual owner aim.
- Line-of-fire is evaluated against the motion-led aim point before firing. If the center is behind a corner, `BotLineOfFireChecker` selects a clear exposed candidate around the target and the same point is used for aim readiness and the shot request.
- Moving-target aim uses an iterative travel-time estimate (`leadPredictionIterations`, `maxLeadSeconds`) and the smoothed target velocity. Defaults now use full lead, a shorter velocity sample interval, and a smaller reaction window for more aggressive tracking.
- Bot firing goes through reload and shooter systems, not direct damage calls.
- Bot combat is now tactic-driven after target selection:
  - `CloseMobileAssault`: at close range, drives toward side/rear orbit points during approach or reload, then stops before every precision shot.
  - `FiringPosition` holds a clean firing position at medium and long range before the full dispersion gate.
  - `PeekFromCover`: at medium range, holds to fire when loaded, but backs/side-steps while reloading before peeking again; this is geometric fallback behavior, not full cover-object discovery.
  - `KiteStrongTarget`: when a stronger or healthier target is close, drives away diagonally during repositioning/reload, then stops before firing.
    - If the target is not currently reachable by line of fire, the bot switches to a rear-side approach instead of retreating farther away from the fight.
  - `FlankDistractedTarget`: when the target is looking away, routes to side/rear positions and delays firing until it has a side/rear or close shot.
  - `FinishWeakTarget`: prioritizes finishing low-HP targets, but still uses the stopped-shot workflow unless it is only repositioning.
  - `DefensiveAnchor` prefers holding distance at low HP. All tactics use the same final shot gate.
- A directly spotted target with a clean line of fire and a fire-permitted tactic enters `Settle`, suppresses chassis movement, waits for the authoritative movement speed to reach zero plus a short settle window, and only then enters `ReadyToFire`. This applies across mobile and firing-position tactics so hull steering cannot compete with aim. During reload a clear lane is held from 20 to 48 m (up to 58 m for a holding tactic). Inside 20 m the bot tries to open space, and farther out it can maneuver. Blocked lanes and improved armor angles allow repositioning. Direct approaches to stale reports aim beside the last known position. Shots always send zero movement in the same server command.
- Tactical navigation positions remain committed for 1.8 seconds or until the desired position moves by 10 meters, which prevents alternating side candidates from producing left/right combat oscillation.
- All tactics pass through BotFireDecision. Stationary targets normally require full settling to within 0.001 degrees. Within 28 m, a settled and aligned shot after 0.6 s is also permitted if the dispersion radius is at most 35 cm and bloom is below 22% of the span. For targets moving at least 0.5 m/s, BotCombatEngagementController times a continuous firing opportunity. BotFireDecision widens the allowed dispersion after 0.45 s, up to the turret-only bloom envelope after 1.1 to 2.1 s depending on range. Movement, cover, reload and server authority still gate firing. BotTargetMotionTracker predicts one command interval ahead for steering only. The current intercept remains the firing reference. Micro-corrections under 0.18 degrees and 12 cm are held during settling.
- Tactical navigation candidates are now adjusted for nearby robots before being sent to `BotNavigator`. The selector checks fixed side/back/forward candidates around the desired tactical point, penalizes positions too close to any active robot, and strongly rejects candidates where a same-team robot sits in the firing segment to the target.
- If a same-team robot blocks the bot's current firing lane, the bot will not keep `holdPosition`; it disables firing through that ally and drives to a side-step candidate so it can get a cleaner angle instead of sitting behind the ally. The tactical prediction uses a 2.5 m blocker radius; the authoritative line-of-fire raycast remains the final shot check.
- If the current target disappears from logical map visibility, the target is cleared. Target forgetting is now driven by match visibility/spotted-memory settings instead of direct line-of-fire loss alone.
- VehicleTest-created bots use the same combat scan. Enemy test bots are assigned to the opposing team from the test player; ally test bots use the same team and are ignored by same-team target filtering.
- Team target spreading uses only `VehicleBotBrain.CurrentTargetRoot` from allied bots already in the room. It does not reveal hidden enemies or replace `MatchVisibilityService`.

No-target turret behavior:
- BotIdleAimController.ApplyNoTargetTravelAim follows the navigator heading while there is no direct contact.
- If there is no fresh navigator direction, it derives direction from current movement input.
- If idle and `aimForwardWhenNoTargetIdle` is true, it aims forward.
- This uses the same server input path as combat aim and never fires.

Important settings:
- `BotWanderSettings.thinkInterval`
- `BotWanderSettings.waypointReachDistance`
- `BotWanderSettings.turnInPlaceEnterAngle`
- `BotWanderSettings.turnInPlaceExitAngle`
- `BotWanderSettings.turnDeadZoneAngle`
- `BotWanderSettings.turnInputSmoothing`
- `BotWanderSettings.waypointApproachSlowDistance`
- `BotWanderSettings.waypointPassDistance`
- `BotWanderSettings.waypointPassedAngle`
- `BotWanderSettings.dynamicAvoidanceRadius`
- `BotWanderSettings.dynamicAvoidanceWeight`
- `BotWanderSettings.exploreUnvisitedNodes`
- `BotWanderSettings.explorationVisitedPenalty`
- `BotWanderSettings.proximityScanInterval`
- `BotWanderSettings.proximityRayDistance`
- `BotWanderSettings.proximityRayHeight`
- `BotWanderSettings.proximityRayVerticalSpacing`
- `BotWanderSettings.proximityAvoidanceWeight`
- `BotWanderSettings.proximityMask`
- `BotCombatSettings.enabled`
- `BotCombatSettings.targetScanInterval`
- `BotCombatSettings.maxAcquireDistance` (legacy combat cap; target visibility range is now owned by `MatchVisibilityGlobalSettings`)
- `BotCombatSettings.requireLineOfSightToAcquire`
- `BotCombatSettings.holdPositionWithLineOfFire`
- `BotCombatSettings.aimAlongTravelDirectionWhenNoTarget`
- `BotCombatSettings.leadPredictionMultiplier`
- `BotCombatSettings.maxLeadSeconds`
- `BotCombatSettings.targetVelocitySampleInterval`
- `BotCombatSettings.targetVelocitySmoothing`
- `BotCombatSettings.leadPredictionIterations`
- `BotCombatSettings.maxFireDispersionMultiplier`
- `BotCombatSettings.maxFireDispersionAddDeg`
- `BotCombatSettings.minTargetHoldBeforeFire`
- `BotCombatSettings.reactionDelayMin`
- `BotCombatSettings.reactionDelayMax`
- `MatchVisibilityGlobalSettings.enabled`
- `MatchVisibilityGlobalSettings.tickInterval`
- `MatchVisibilityGlobalSettings.guaranteedDetectionRange`
- `MatchVisibilityGlobalSettings.requireLineOfSight`
- `MatchVisibilityGlobalSettings.spottedMemorySeconds`
- `MatchVisibilityGlobalSettings.maxLineOfSightChecksPerTick` (the server profile uses `192`; the budget is shared between maintenance and new-pair acquisition)
- `MatchVisibilityGlobalSettings.targetProbeRadius` (fallback radius 0.75 m without a capsule. Close contacts bypass detection rays but still need a clear firing lane)

Rules when editing bots:
- Do not add runtime `AddComponent`, `GetComponent*`, `FindObject*`, tag searches, or scene-wide searches.
- Prefer server-side logic and player-like input over directly moving transforms or forcing weapon state.
- Keep movement and combat ownership separate: navigator owns driving, combat owns target/aim/fire decisions.
- If bot behavior changes, update this file and `server-settings.md` if settings changed.

Player autonomous control:
- `VehicleInputController.RequestAutonomousControl` is the owner-only request path. The server validates the owning connection, active room, live vehicle, and configured `VehicleBotBrain` before enabling the mode.
- `VehicleInputController` reuses the same `VehicleBotBrain`/`BotNavigator`/`BotCombatController` used by match bots. It does not add components or move the player transform directly.
- While `_autonomousControl` is synchronized as active, owner control RPCs are ignored and local input is blocked. Disabling stops the brain and clears server input, restoring manual input after the synchronized state changes.
- `VehicleBotBrain.StopBrain` is the explicit lifecycle counterpart to `StartBrain`; normal bot spawn still starts it from `MatchVehicleSpawner`.

BotTargetScanner ranks clear close threats before distant ones and checks the tactical friendly lane before locking on. MatchVisibilityService includes living AI takeovers after disconnect. MatchVisibilitySnapshotRecipients still excludes departed clients. PlayMode tests in BotBattle10v9PlayModeTests measure authoritative shots on Map with and without a pilot.

BotCombatTacticSelector owns engagement spacing and close manoeuvres. BotCombatEngagementController owns settling and firing phases. BotCombatController combines them with the tactical reload hold. BotFiringPositionSearch filters unsafe firing distances. The tactic selector measures friendly lane obstruction using chassis width and the whole segment, including close allies. When blocked, firing position search favors a clear lateral lane with a free approach. The fire checker still verifies the actual shot. BotFireDecision owns shot tolerance while tracking and at short range. BotNavigator still owns steering.

- BotNavigator owns current travel intent. BotCombatTacticSelector and BotFiringPositionSearch evaluate already claimed approaches and verified fire lanes per team and room. BotTrafficPlanner handles local vehicle clearance.
- BotNavigator invalidates routes through new WreckObstacle footprints. WaypointAStarPathfinder excludes those edges for the moving chassis radius in its Map scene. Ordinary local Obstacle sweeps handle corners and shortcuts.

## Match nicknames

MatchBotPopulationService assigns aliases once on the server before room insertion. Assets/Resources/RavBotNames.txt contains 2,000 generated handles using selected words from https://github.com/andreasonny83/unique-names-generator v4.7.1 (names, colors and animals) plus original combinations. The numbered prefix remains a fallback and a test scene option. The isBot flag and user IDs stay unchanged.

MIT License

Copyright (c) 2018-2022 AndreaSonny <andreasonny83@gmail.com> (https://github.com/andreasonny83)

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
Player autopilot shots use the server-initiated ID range. The owning client must render these shots too. See weapons-damage.md.
