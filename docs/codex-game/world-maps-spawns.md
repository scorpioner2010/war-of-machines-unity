# World Maps And Spawns

Read this file before changing map metadata, spawn points, map-scoped registries, additive map offsets, or world placement behavior.

Current owner scripts:
- `Assets/Game/Scripts/World/Maps/MapInfo.cs`
  - Map metadata.
- `Assets/Game/Scripts/World/Maps/MapScopedObjectRegistry.cs`
  - Registers map-scoped scene objects when additive scenes are loaded.
- `Assets/Game/Scripts/World/Spawns/SpawnPoint.cs`
  - Static active spawn point registry.
  - Selects a free spawn point in a specific scene and optional team.
  - Temporarily reserves selected spawn points with a networked `IsNotFree` flag.
  - Team ownership is inferred from hierarchy names containing `TeamA` or `TeamB`.
- `Assets/Game/Scripts/World/Spawns/MatchSpawnSideAssignment.cs`
  - Per-match owner for randomizing which logical team uses each authored spawn-point group.
- `Assets/Game/Scripts/World/Spawns/AutomaticPositionSpawnpoints.cs`
  - Spawn point setup/automation support.
- `Assets/Game/Scripts/Networking/Lobby/MatchSceneOffsetService.cs`
  - Applies map scene offsets for concurrent matches.
- `Assets/Game/Scripts/Networking/Lobby/MatchSceneSlotAllocator.cs`
  - Allocates scene slots/offsets.

Map content:
- `Assets/Game/Scenes/Map.unity` no longer contains instances of the legacy `GameResources/Map/Houses/Home_1.fbx` through `Home_4.fbx` models. These assets are obsolete and must not be restored for this scene.

Spawn point flow:
1. Spawn points register into a static active list on enable.
2. `ServerRoom` initializes one `MatchSpawnSideAssignment` for the match; the assignment maps TeamA and TeamB to opposite authored spawn-point groups.
3. `MatchVehicleSpawner` requests `SpawnPoint.GetFreePoint(additiveServerScene, player.team, sideAssignment)`.
4. Spawn point checks same scene, free flag, and the assigned physical group. Assigned matches do not fall back to the opposite group when their side has no free point.
5. The selected point is reserved temporarily to avoid immediate reuse.
6. Vehicle is instantiated at the chosen position/rotation.

Rules when editing maps/spawns:
- Keep spawn selection scene-scoped; do not choose points from another additive match scene.
- Preserve team preference and fallback behavior unless intentionally changing match rules.
- Keep the logical-team-to-physical-side assignment scoped to the owning `ServerRoom`; never use one global mapping across concurrent additive matches.
- If spawn behavior changes, update `match-lobby-spawn.md`.
- If map object registration changes, update this file and any affected visibility docs.

- Map shoreline east of the bridge uses per-instance static mesh collision for the large sloping rocks. Keep exposed shore free of bounding-box ramps.

- MapFull/Water/WaterPlane is visual only. The TerrainCollider supports vehicles at all depths. Keep bridge deck collision and the bot navigation height restrictions independent.

- MapGraphicsQuality owns sunlight and diffuse sky/ground bounce per tier. Map water is visual only. Check a complete vehicle and the rendered track against the bed, including server scene offsets.

## Map vegetation and sky
After removing terrain tiles or editing elevations, run RAV/Map/Rebuild High Landscape. It regenerates MapWoodland billboards, reeds, decorative banks, and ground shade. The shade origin must follow the grass field terrainRoot even if the southwest tile no longer exists. MapWoodlandEditModeTests checks each billboard root against active tile heights. TerrainHigh and TerrainProxy are shared source prefabs. A removed instance in Map does not mean that its source TerrainData is unused.

MapHighSky uses the Scenario01 Epic Blue Sunset cubemap, 244 degree rotation and exposure 1. MapGraphicsQuality selects the same sky for both quality branches. MapRiver uses the same cube and the inverse of the sky geometry rotation for sampling.
MapGraphicsQuality owns sun, fog and probe on preset changes. MapHighSky uses the Map daylight shader and shared horizon response with the river. MapHighDaylight and MapVeryHighDaylight own the final grade.
