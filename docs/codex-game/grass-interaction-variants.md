# Grass interaction variant ownership

The five experimental scenes are intentionally isolated from the legacy `GroundContactGrassInteraction`/`TerrainGrassInteractionEmitter` path.

| Scene | Owner | Output writer | Grass render path |
| --- | --- | --- | --- |
| `TerrainGrassRenderTextureTestScene` | `TerrainGrassRenderTextureInteraction` | `_RAV_RT_Field` | Existing `Grass_A` material and `TerrainGrass.shadergraph` |
| `TerrainGrassComputeFieldTestScene` | `TerrainGrassComputeFieldInteraction` | `_RAV_CS_Field` | Existing `Grass_A` material and `TerrainGrass.shadergraph` |
| `TerrainGrassStructuredBufferTestScene` | `TerrainGrassStructuredBufferInteraction` | `_RAV_SB_Zones` | Existing `Grass_A` material and `TerrainGrass.shadergraph` |
| `TerrainGrassCpuGridTestScene` | `TerrainGrassCpuGridInteraction` | `_RAV_CPU_Field` | Existing `Grass_A` material and `TerrainGrass.shadergraph` |
| `TerrainGrassPerBladePhysicsTestScene` | `TerrainGrassPerBladePhysicsInteraction` | blade `Transform` | Existing `Grass_A` mesh, direct per-blade transform |

The shared `GrassVariantContactSensor` only reads the serialized debug contact collider. It does not publish shader state. Exactly one variant owner writes its scene-specific output, and each owner clears its namespace on disable. The first four paths therefore exercise the same mesh/material pipeline used by Map's Terrain Details without modifying `Map.unity`; the fifth is deliberately the non-Terrain-detail comparison requested by the per-GameObject/physics option.

The scenes are grouped under `Assets/Game/Tests/Scenes/GrassInteraction`:

- `01_Legacy_Debug`: the original terrain-detail debug scene and the isolated single-blade baseline.
- `02_Independent_Variants/01_RenderTexture_GPU`: RenderTexture interaction field.
- `02_Independent_Variants/02_ComputeField_GPU`: Compute Shader interaction field.
- `02_Independent_Variants/03_StructuredBuffer_GPU`: StructuredBuffer contact zones.
- `02_Independent_Variants/04_CpuGrid_Burst`: CPU spatial grid with Jobs/Burst.
- `02_Independent_Variants/05_PerBladePhysics_Comparison`: per-blade spring comparison.

The RenderTexture, StructuredBuffer, CPU grid, and per-blade scenes serialize `recoveryDuration` as `2.0` seconds. The Compute Field scene is configured to `200.0` seconds for long recovery testing. Field-based owners convert the configured duration to a linear decay speed, while the per-blade owner uses it for pressure telemetry and retains its smooth spring return. Compute Field stores its pressure field in high-precision `ARGBFloat` memory so long durations such as `2000.0` seconds still advance every frame. Compute Field also ramps contact pressure over its serialized `bendDuration` of `0.4` seconds instead of applying the full pressure in one frame.

`GrassVariantContactSensor` emits fixed contact pressure only when the configured grass target position is inside the exact local-space bounds of the active `GroundContact_Debug` `BoxCollider`. The check uses the collider's `center`, `size`, transform rotation, and scale; cube speed and center-distance radius are not inputs. The four field owners carry the same box matrix and extents into their RenderTexture, Compute, CPU grid, or StructuredBuffer output. Each field cell is binary at the collider boundary: full stamp pressure inside the box and zero outside; there is no distance falloff inside the footprint. Once the target leaves the box or the contact collider is disabled, owners stop receiving samples and recover over each owner's serialized duration; Compute Field specifically uses its configured `recoveryDuration`, including values much longer than two seconds.
