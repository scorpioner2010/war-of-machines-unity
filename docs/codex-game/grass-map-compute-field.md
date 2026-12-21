# Map grass interaction

MapGrassComputeField in Map.unity owns the terrain deformation. The component reads the existing GroundContactGrassInteraction sensors after robot movement. OnEnable and OnDisable maintain the live sensor set. Map sensors skip the legacy emitter and patch scans. Other scenes keep their existing emitter. No blade objects, physics queries, network messages or robot prefab changes are needed.

## Coordinates and contact

MatchSceneOffsetService moves the Map root and TerrainHigh together. The CPU subtracts the serialized TerrainHigh origin from the box centre. TerrainGrassInteraction.hlsl subtracts the same origin from the instance root position so all vertices on a grass card share the same pressure. A scene translation therefore preserves the field. Each Map owns its own buffers. Cameras and sensors resolve their scene first. When a single Map is loaded, bootstrap-scene cameras and client replicas can use it too.

The compute pass evaluates the horizontal slice through the transformed centre of each GroundContact. It tests all three normalized box axes because the local Y axis can point sideways. Each occupied cell is updated once per frame, even if several contacts overlap. Direction follows robot forward with the same 0.18 second smoothing parameter and RotateTowards function as GrassVariantContactSensor in the reference scene. The existing Shader Graph wind position is still the input to the final bend.

## Timing and resources

One sampled contact starts a complete bend in both scenes. Pressure reaches 1 over 0.4 seconds, stays there during contact and recovers over 180 seconds after the later of release or peak. Both durations are editable on MapGrassComputeField. Simulation uses unscaled delta time. The test texture retains the pending peak in alpha. In Map, expiry beyond the peak encodes the remaining bend time.

Map sweeps each box at its current orientation between consecutive terrain-relative centres up to 8 m apart. Larger jumps and newly active contacts stamp only the destination.

The 4000 m square TerrainHigh uses 500 by 500 addressable pages of 8 m. Each 8 m page matches the reference fieldResolution of 128 by 128 cells (6.25 cm per cell). The cache starts at 64 pages (8 MiB) and doubles on demand up to 2048 pages (256 MiB) plus about 1 MiB for the page index. Expansion copies existing pages on the GPU before stamping. The field resolution applies on enable. The least recently touched page is recycled if full, which can shorten old trails under extreme load. The compute pass initializes a recycled page before rendering it. The owner publishes the same page resolution to the compute kernel and HLSL reader.

The first float stores the recovery clock at which pressure reaches zero. Advancing the clock by deltaTime / recoveryDuration implements the reference linear decay without processing untouched pages. The second float stores bend direction in radians. Only pages under contacts require dispatch. Disabling the owner releases the GPU buffers and clears the lookup.

## Grass color

MapGrassComputeField and the ComputeField test cube publish independent Darkening Strength and Darkening Power settings. Both use 0.2 and 1 by default. The shader multiplies grass RGB by 1 minus strength times pressure raised to the selected power. At default settings the color multipliers are 1 at rest, 0.9 at half pressure and 0.8 at full pressure. Zero strength disables the effect.

GrassColorMultiplier carries the vertex result to Base Color and the leaf transmission color. The graph keeps its original material occlusion, normals and alpha. No contact shading is applied to the ground. The shader reuses the existing pressure sample, including its recovery clock.

Map PlayMode captures the original and darkened colors within each frame before contact, under pressure, after departure and during the 180 second recovery. The ComputeField test captures the grass after the cube moves away. Files ending in -original.png show the same geometry with color darkening disabled.

## Validation

Run TerrainGrassMapRuntimePlayModeTests in Unity PlayMode with graphics enabled. The test loads Map additively, uses a real robot prefab and the production scene offset service, reads back GPU cells and compares camera renders with and without the field. It also checks 40 simultaneous rotated contacts and their removal. Test images are written under Logs/MapGrass. TerrainGrassInteractionContractEditModeTests checks the graph, materials, instancing and serialized wiring.
