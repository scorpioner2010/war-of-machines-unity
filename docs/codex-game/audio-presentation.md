# Audio presentation ownership

## Responsibilities

- `Assets/Game/Scripts/Audio/SoundCaller.cs` owns the process-wide audio gateway, menu lifecycle, channel routing, and battle ambience/music lifecycle.
- `Assets/Game/Scripts/Audio/AudioManager.cs` and `AudioPreset.cs` own source pooling, spatial mode, runtime SFX distance/rolloff application, volume application, looping, and playback lifetime. `AudioManager` applies the configured SFX `minDistance`, `maxDistance`, and `AudioRolloffMode` to active and future generic positional effects. A specialized mix persists until a pooled source is reused.
- `Assets/Game/Scripts/Audio/AudioResources.cs` maps stable event names to the clips serialized on the `AudioManager` prefab. Robot SFX are stored in the editable `soundCategories` list; each category selects a faction and contains `robotGroups`, while each robot group selects `All Robots` or one stable registry robot and owns its nested `clips` list. Engine SFX use the dedicated `engineProfiles` list, while one global engine master-volume slider controls every robot's idle/run/high loop and optional start/acceleration/stop resource. Per-profile data only selects the robot's clips and pitch; each resource still preserves its own volume. New factions and robot groups can be added as list elements without adding fields or enums to code. UI and music remain separate resource arrays. Each resource exposes its own volume, delay, and previewable clip entries. Source filenames do not participate in gameplay lookup. Robot-aware lookups prefer an exact robot group, then the faction group, then Common.
- `Assets/Editor/AudioResourcesEditor.cs` owns the editor-only organization of `AudioResources`: each faction category expands into its own robot-group list, engine profiles remain directly editable by robot target, group targets are populated from the active `RobotRegistry`, and every regular resource keeps the inline volume-aware preview button.
- `Assets/Game/Scripts/Audio/AudioEventSelector.cs` owns deterministic robot-family variant selection. It does not own gameplay state.
- `Assets/Game/Scripts/Audio/AudioListenerRoot.cs` owns the single process-wide `AudioListener` anchor and follows the explicitly registered menu, gameplay, or editor test camera. Camera objects do not own listeners; menu, gameplay scene loading, and vehicle test setup only register their active camera target.
- Active audio assets are organized under `Assets/Game/Content/Audio/Clips/Music`, `UI`, `Robots/General`, `Robots/Walker`, `Robots/Tracked`, and `Robots/Battlefield`. Asset `.meta` files preserve stable Unity GUID references during renames and moves.

## Presentation owners

- Menu and progression owners emit UI events: `SettingsView`, `DevelopmentTree`, `RoomController`, `LobbyManager`, `PopupScreen`, `GameResultUI`, and `EndGameUI`.
- `ProfileStatisticsPopup` owns the profile-window music presentation lifecycle by starting `Profile_Music` on open and stopping the music channel on close; audio routing remains in `SoundCaller` and `AudioManager`.
- `NetworkWeaponShooter` routes the predicted owner shot and remote firing RPC, resolved armor hits and solid world impacts. `DeathLogic` plays remote hull destruction. `WeaponReloadController` emits reload and empty-ammo cues. `VehicleTurretRotationController` emits turret motion.
- Locomotion owners emit positional movement effects: `TrackedVehicleAnimator` and `WalkerAnimationController` own their movement loops and step triggers.
- `Assets/Game/Scripts/Gameplay/Robots/RobotEngineAudio.cs` owns only engine-state presentation for its containing `VehicleRoot`: it reads synchronized `VehicleInputController.AnimMove`, resolves the prefab/runtime robot code, smooths the idle/run/high layers, and emits optional engine events through `SoundCaller`. It never owns movement, network state, or direct `AudioSource` instances.
- Local combat presentation owners emit HUD cues: `VehicleAutoAimController`, `CameraController`, `GunCrosshair`, and the local death callback.

## Boundary rules

- UI and music use non-positional routes. Battle sounds use the SFX fader, including owner and ambience cues. `CameraController` binds the listener to the local gameplay camera on initialization and camera replacement. The listener continues following the camera during spectating.
- Engine playback must use `AudioResources.engineProfiles` and the typed `SoundCaller`/`AudioManager` route. Do not wire engine `AudioSource` components directly onto robot prefabs: the shared route is what applies `SFXVol`, spatial settings, pooling, and server-only playback guards.
- `RobotEngineAudio` anchors pooled engine presets to `VehicleRoot.objectMover` when available, because the movement controller owns the transform that actually moves the robot; it falls back to the component root only when no mover is configured.
- Generic spatial SFX use 8–180 m logarithmic rolloff. `SoundCaller.SetRuntimeSfxSpatialSettings` adjusts this profile. `AudioPreset` resets priority and spatial blend when the pool checks a source out again.
- `AudioRobotTargetIds.Common` is the default for shared effects. `AudioRobotTargetIds.IronAllianceAll` and `AudioRobotTargetIds.NovaSyndicateAll` target every active robot in that faction. Specific robot options use the stable `RobotRegistry.Item.code` value, so adding a registry entry does not shift existing assignments; development-only black-tree robots are excluded until they have an active prefab.
- `Cannon_Medium_Shot` and `Cannon_Heavy_Shot` are the active shot events. Their entries are split between the six active non-colossus robot groups and the two active colossus groups, so each active robot gets its assigned shot variant without changing the event names used by gameplay. Common keeps one fallback of each event for a newly added robot that has not received a specific group yet.
- `Walker_Step` and `Walker_Turn` remain faction-wide defaults for Nova Syndicate, while `Heavy_Walker_Step` and `Heavy_Walker_Turn` override them in the `nv_l2_colossus` group. Walker movement, hydraulics, and reload-ready sounds remain in the Nova faction-wide group; tracked movement and reload-ready sounds remain in the Iron Alliance faction-wide group.
- Server-only execution must not create audible playback. Host clients remain eligible because they have an initialized client.
- The disabled enemy-destruction voice is intentionally not selected or called. No code path may use `UI_Enemy_Destroyed`.
- Battle start plays a random music track and one quiet looping `Battle_Air` layer. Battle exit stops both. Old standalone ambience tracks remain unused.

## Battle mix

- The owner hears a centered shot, reload cue and destruction sound even at the 36 m camera setting. The owner engine uses 12% spatial blend. Other engines use a 200 m attenuation curve. Idle, drive and high-load layers crossfade by normalized RPM. Engine master is 0.24.
- Remote shots use positional playback and a 1,300 m attenuation curve. At 155 m from the listener, `SoundCaller.PlayCannon` selects the distant report by gun class. The last key retains 6.5% gain. The project allows 64 real voices and prioritizes the local weapon, interface, own engine and nearby battle reports over remote engine layers.
- Per-event and per-clip gains live on the AudioManager prefab. Calibrate short transients by the loudest 100 ms and sustained audio by the 75th percentile of 400 ms weighted RMS windows. Typical levels before user faders and distance are −20 dB for medium shots, −19 for heavy shots, −29 for UI, −34 for battle music and −42 for the air layer. Leave transient headroom for concurrent events.
- Run `BattleAudioEditModeTests` for the six tier II shot pairs, general battlefield events and engine profiles. In a Map host test, check the listener against the active camera at zoom −2 and watch the SFX channel during actual bot fire.

- Resolved world hits need a distance curve covering chase camera setback. Local destruction stays foreground. Reset pooled spatial and priority settings between uses.

## Map combat cues
- VehicleNetworkInitializer listens to the existing Kills SyncVar only for the owner. A client-side increase plays UI_Enemy_Destroyed. Initialization snapshots the current score and stop removes the handler. BattleStatisticsService remains responsible for credit.
- NetworkWeaponShooter randomizes only the local recipient's three non-penetration events in equal quarters (rear twice, hull once, turret once). Other listeners retain the actual armor zone. Penetration, ricochet and damage data are unchanged.
- AudioEventSelector selects Cannon_Tier_IV for tier 4, with faction entries from bd210274 (Iron Alliance Cannon_Heavy_01 and Nova Syndicate Cannon_Heavy_03). Other tier pairs remain unchanged. SoundCaller still selects distant recordings for far observers. DeathLogic uses Combat_Hull_Break for visible non-owned destruction.

CommanderRadio plays local battle feedback from the common SFX bank. Russian uses RAV_RU, Ukrainian RAV_UA, English RAV_EN. Destruction and kill cues interrupt ordinary speech. StopBattleAudio clears the radio state. Remote hull destruction within 60 m of the listener remains audible even if spotting ends.
CommanderRadio selects the localized cue. AudioManager owns independent Commander gain, SettingsModel persists it, SoundTabView binds the serialized Client slider. Common SFX bank stores clips only.
Map reference capture uses static production prefabs with behaviours disabled. Visual mesh detailing stays below weapon pivots, outside networking and physics.
RobotFleet/Refit holds replacement render meshes and shared SteelWear and SteelNormal detail tiles. VehiclePrefabIntegrityEditor synchronizes disabled convex wreck colliders on tracked vehicles. Active colliders are unchanged.
Foundry upgrades 17 visible meshes with a second Instruments material slot for optics and machined parts. Disabled wreck colliders and outline counts follow VehiclePrefabIntegrityEditor. Client floor and interior use ServiceConcrete and Galvanized. MapGraphicsQuality owns gameplay TAA. Original Refit sources retained.

### Ground feedback and commander radio
Local armor blocks only use LocalBlockSound (two rear outcomes, one hull, one turret). Deflect is unbound for all three languages. The attacker still receives Block. Bastion shares the N-17 engine and medium shot samples. Track and walker marks emit RAVGroundPuff in world space from the contact sample, limited to nearby visible vehicles.

CommanderRadio plays one randomly selected report from the current language bank for penetration, blocked shots, kills, lock, loss, cancellation or countdown completion. Damage, offline and reload voice lines were retired. RobotView consumes a confirmed manual selection once the matching preview is active. Hangar_EN events use commander gain independently of locale. Whitecap supports both N-4 and N-16 display names.
