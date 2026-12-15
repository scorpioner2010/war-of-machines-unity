# Map grass interaction

MapGrassComputeField in Map.unity owns the terrain deformation. The component reads the existing GroundContactGrassInteraction sensors after robot movement. OnEnable and OnDisable maintain the live sensor set. Map sensors skip the legacy emitter and patch scans. Other scenes keep their existing emitter. No blade objects, physics queries, network messages or robot prefab changes are needed.

## Coordinates and contact

MatchSceneOffsetService moves the Map root and TerrainHigh together. The CPU subtracts the serialized TerrainHigh origin from the box centre. TerrainGrassInteraction.hlsl subtracts the same origin from the instance root position so all vertices on a grass card share the same pressure. A scene translation therefore preserves the field. Each Map owns its own buffers. Cameras and sensors resolve their scene first. When a single Map is loaded, bootstrap-scene cameras and client replicas can use it too.

The compute pass evaluates the horizontal slice through the transformed centre of each GroundContact. It tests all three normalized box axes because the local Y axis can point sideways. Each occupied cell is updated once per frame, even if several contacts overlap. Direction follows robot forward. The existing Shader Graph wind position is still the input to the final bend.

## Timing and resources

The defaults match TerrainGrassComputeFieldTestScene on disk. Full pressure is 1, bendDuration is 0.4 seconds and recoveryDuration is 30 seconds. Both durations are editable on MapGrassComputeField. Like the reference, a partial press takes proportionally less time to recover. Simulation uses unscaled delta time.

The 4000 m square TerrainHigh uses 500 by 500 addressable pages of 8 m. Each page has 64 by 64 cells. A 2048-page cache uses 64 MiB for two 32-bit floats per cell plus about 1 MiB for the page index. The least recently touched page is recycled if full, which can shorten old trails under extreme load. The compute pass initializes a recycled page before rendering it. Page geometry must agree across the owner, compute kernel and HLSL reader.

The first float stores the recovery clock at which pressure reaches zero. Advancing the clock by deltaTime / recoveryDuration implements the reference linear decay without processing untouched pages. The second float stores bend direction in radians. Only pages under contacts require dispatch. Disabling the owner releases the GPU buffers and clears the lookup.

## Validation

Run TerrainGrassMapRuntimePlayModeTests in Unity PlayMode with graphics enabled. The test loads Map additively, uses a real robot prefab and the production scene offset service, reads back GPU cells and compares camera renders with and without the field. It also checks 40 simultaneous rotated contacts and their removal. Test images are written under Logs/MapGrass. TerrainGrassInteractionContractEditModeTests checks the graph, materials, instancing and serialized wiring.
