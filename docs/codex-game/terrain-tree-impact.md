# Terrain tree impact

## Ownership

- `Assets/Game/Scripts/Gameplay/Environment/TerrainTreeImpactController.cs` receives `OnControllerColliderHit` on the same GameObject as the robot `CharacterController`. It is attached at runtime by `VehicleMovementController` and never writes movement state directly.
- `Assets/Game/Scripts/Gameplay/Environment/TerrainTreeImpactManager.cs` owns TerrainData tree lookup, stable tree keys, one-shot impact state, terrain-instance hiding, falling-tree visual creation, and observer-side replay.
- `TerrainTreeImpactManager` also owns cache invalidation when an additive map scene unloads; no terrain lookup may outlive its `Terrain` component.
- `Assets/Game/Scripts/Gameplay/Environment/FallingTerrainTreeVisual.cs` owns only deterministic visual fall presentation around the tree base.
- `VehicleMovementController` remains the owner of `_forwardSpeed`; it exposes one explicit impact method that retains exactly 50% of the current forward or reverse speed.
- `VehicleRoot` only transports the terrain data name, tree instance index, and fall direction through an observer RPC. The server remains authoritative for the impact.

## Runtime behavior

1. The server `CharacterController` hits an active `TerrainCollider` tree.
2. The manager selects the nearest unfelled `TreeInstance` around the controller hit point and derives a stable key from `TerrainData.name` plus the tree index.
3. The manager reduces the robot speed to 50%, hides the terrain instance, and creates the original tree prototype as a local falling visual.
4. The visual accelerates from rest into a 90-degree fall around its terrain base away from the impacting robot, then makes a short damped overshoot/rock on ground contact before settling; its own colliders are disabled so it cannot retrigger the impact.
5. The terrain instance is replaced with zero width/height scales, the affected `TerrainCollider` tree-collider cache is rebuilt, and terrain/physics transforms are flushed so the former tree contributes no remaining collision while ground collision stays active.
6. The server broadcasts the same tree key and fall direction to observers; clients replay the terrain replacement and visual fall idempotently.

## Battle re-entry lifecycle

- The manager is a client/server singleton and can outlive an additive `Map` scene.
- Terrain lookups are removed on `SceneManager.sceneUnloaded` and are revalidated before observer RPC replay.
- Pending tree impacts are discarded when a map scene unloads so late RPCs from the previous match cannot be applied to a new terrain that reuses the same `TerrainData.name`.

## Limitations

- The observer event is match-live synchronization. A client joining after earlier falls does not receive historical fall events yet; a persistent fallen-tree snapshot would be a separate lifecycle feature.
- Terrain trees use a nearest-instance lookup around the controller hit because Unity exposes the terrain collision as a `TerrainCollider`, not a per-tree GameObject callback.
