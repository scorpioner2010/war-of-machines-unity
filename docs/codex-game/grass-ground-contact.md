# Grass and Ground Contact

## Ownership

- `GroundContactGrassInteraction` owns robot-side sensing.
- `TerrainGrassInteractionEmitter` owns the local GPU interaction field and is the only writer of the global shader arrays.
- `GrassPatchReaction` remains a legacy owner for explicitly placed mesh patches; it is not used by Unity Terrain detail grass.
- `VehicleMovementController` and `TerrainTreeImpactController` remain unchanged.

## Robot sensors

Every registered robot prefab is repaired through `VehiclePrefabIntegrityEditor`. Its `GroundContact`, `GroundContact_Left`, and `GroundContact_Right` objects are treated as sensor-only objects. They keep their `BoxCollider` trigger on `RobotGroundSensor` and are excluded from vehicle presentation, hover-outline, and death-debris contracts. `Rigidbody` and `MeshCollider` are removed if present.

`GroundContactGrassInteraction` samples the serialized sensor boxes at a throttled interval. Each active contact sends a world-space position, movement direction, pressure, and radius to `TerrainGrassInteractionEmitter`; it does not need a collider or Transform for each terrain grass instance. The emitter keeps a fixed budget of 32 samples, publishes them through `Shader.SetGlobalVectorArray`, and only exists for local presentation, so this field is not network state.

The emitter applies frame-rate-independent exponential Lerp smoothing with separate response controls: `TerrainGrassInteractionEmitter.PressDuration` (`0.4` seconds) for entering or moving an active contact, `TerrainGrassInteractionEmitter.RecoveryDuration` (`60.0` seconds) for releasing pressed grass, and `TerrainGrassInteractionEmitter.ContactDirectionDuration` (`0.12` seconds) for filtering direction changes. Active contacts keep separate target and current point/data state; the shader never receives a raw sensor jump. When a contact moves far enough, the emitter keeps a bounded trail of the last smoothed positions as recovery samples, so old grass recovers instead of clearing immediately. It calculates smoothing from elapsed unscaled time between publishes, so throttled sensor scans and paused gameplay do not reduce the response; disabling the whole interaction source still performs immediate lifecycle cleanup.

The sensor also retains the optional `GrassInteraction` overlap path for legacy hand-authored mesh patches. That path is not required for the terrain details and can be disabled on a source when a scene uses only GPU terrain grass.

## Terrain detail setup

The active map uses Unity Terrain instanced detail meshes with `TerrainGrass.shadergraph`. The graph keeps its existing wind deformation and adds a vertex custom-function node that reads `_RAV_GrassInteractionPoints`, `_RAV_GrassInteractionData`, and `_RAV_GrassInteractionCount`. The HLSL function keeps the roots fixed, applies full contact strength everywhere inside each interaction radius and no strength outside it, multiplies contact pressure by the shared bend strength `4.0`, and limits horizontal displacement to the configured grass height multiplied by the active flatten amount, so the blade cannot stretch farther sideways than its standing height. With the default standing pressure of `0.7`, the shared `1.3` flatten coefficient produces about `91%` height reduction at full contact, leaving roughly `9%` of the original blade height.

While a contact remains over the terrain, `GroundContactGrassInteraction` continues publishing standing pressure after movement stops and preserves the filtered last non-zero pressure direction. Velocity is calculated using the actual elapsed interval between throttled scans, rather than the render-frame delta, so movement pressure and direction do not oscillate with FPS. The active area therefore remains pressed in the same direction, while previous locations left by movement recover through the emitter's `60.0`-second recovery response.

Terrain detail prototypes must keep GPU instancing enabled and use the existing `TerrainGrass` material path. No `GrassInteraction` collider or `GrassPatchReaction` component should be added to `Grass_A`, `Grass_B`, `Grass_C`, `Grass_D`, or other detail prototypes.

## Map integration

`Map.unity` uses the active `TerrainHigh` prefab for its terrain details and keeps the proxy terrain disabled. The prefab's instanced detail prototypes already use the `TerrainGrass` material path, while the registered robot prefabs already contain `GroundContactGrassInteraction`. Therefore Map needs no second scene-level emitter or sensor writer: runtime robot contacts flow through the same `TerrainGrassInteractionEmitter` global field used by the debug scene.

The `CliffRockTTFEL_* Grass` objects in Map remain outside this path because they are rock/cliff mesh prefabs, not Unity Terrain detail grass.

## Legacy mesh patch setup

An actual deformable grass patch needs:

1. `GrassPatchReaction` on the patch owner.
2. A separate `BoxCollider` or other interaction collider on `GrassInteraction` with `Is Trigger` enabled.
3. A `visualRoot` reference when the interaction collider must stay fixed while only a child grass mesh bends.

The patch collider must not replace a solid terrain or rock collider. `GrassPatchReaction` receives pressure from each overlapping ground sensor, leans against the robot movement direction, and returns to its saved local rotation after the robot leaves.

The current `Map.unity` objects named `CliffRockTTFEL_* Grass` are rock/cliff prefabs with solid MeshColliders, not terrain detail grass. They are intentionally not wired to `GrassPatchReaction`; replacing or separating their visual grass asset is required before they can show the legacy mesh-patch effect safely.

## Verification matrix

Three independent checks cover the feature:

1. **Serialized contract (EditMode):** `TerrainGrassInteractionContractEditModeTests` verifies the custom-function node, HLSL include, all active grass materials, terrain detail prototypes, GPU instancing, and Map's active `TerrainHigh`/disabled `TerrainProxy` setup.
2. **Runtime behavior (PlayMode):** `TerrainGrassInteractionIntegrationPlayModeTests.MovingGroundContactPublishesWorldPositionAndVelocityDirection` verifies world-space contact position, filtered movement direction, pressure, and clearing after disable; `GrassInteractionSmoothingContinuesWhenGameTimeIsPaused` verifies that sensor updates and Lerp do not stop when `Time.timeScale` is zero; `GrassPressesSmoothlyAndKeepsMovingTrailRecovering` verifies monotonic press, retained moving-contact position, and a measurable recovery drop after contact removal.
3. **Stress and lifecycle (PlayMode):** `TerrainGrassInteractionIntegrationPlayModeTests.InteractionFieldKeepsStrongestSamplesAndCleansUpAfterRepeatedLifecycle` verifies the 32-sample budget, strongest-pressure selection, disable cleanup, re-enable republishing, and final teardown.

Final batch validation on Unity `6000.3.13f1` passed variants A/B/C (`2/2`, `1/1`, `1/1`), the legacy grass EditMode/PlayMode regressions (`2/2`, `1/1`), and the runtime/test C# builds with zero errors. The local authentication smoke used the current test account without storing its password or token: login returned HTTP 200 and authenticated profile returned HTTP 200.

## Rendered debug scene

For a direct visual check, use `Assets/Game/Tests/Scenes/TerrainGrassInteractionDebugScene.unity`. It contains a flat 24x24 Terrain with the real `Grass_A` detail mesh, a dense repeated grass patch, a red cube at the center, and a `GroundContact_Debug` trigger sensor. The scene is generated or refreshed with `RAV > Tests > Create Terrain Grass Interaction Debug Scene`.

Press Play in the scene. `GrassInteractionDebugProbe` captures a baseline without contact, an early press frame at `0.08` seconds, a settled press frame after the `0.4`-second response, a moved frame, and a recovery frame `0.5` seconds after disabling only `GroundContact_Debug`. It writes `scene_probe_baseline.png`, `scene_probe_press_early.png`, `scene_probe_contact.png`, `scene_probe_moved.png`, and `scene_probe_recovery.png` to `Temp/TerrainGrassInteractionDebug/`. The Unity Console logs the active interaction count and maximum pressure for each stage, verifies that early pressure is below settled pressure, and reports pixel differences for the press and recovery captures.

The rendered comparison is the proof that the grass geometry path is active: the baseline contains upright blades around the cube, while the contact frame contains visibly displaced/bent blades in the contact radius. The debug fixture intentionally leaves grass around the cube rather than skipping the whole 3x3 center, and uses `interactionRadiusPadding=0.75` so the visible ring is inside the sample radius. To repeat it manually, move `GrassTestCube` along X/Z during Play Mode and compare the four generated images. The separate rendered PlayMode test is available in `TerrainGrassInteractionRenderedPlayModeTests`; Unity's local test runner may stall during its `IPrebuildSetup`, so the scene probe is the reliable interactive fallback.
