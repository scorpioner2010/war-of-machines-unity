# Terrain tree impact

## Ownership

- `Assets/Game/Scripts/Gameplay/Environment/TerrainTreeImpactController.cs` receives `OnControllerColliderHit` on the same GameObject as the robot `CharacterController`. It is attached at runtime by `VehicleMovementController` and never writes movement state directly.
- `Assets/Game/Scripts/Gameplay/Environment/TerrainTreeImpactManager.cs` owns TerrainData tree lookup, stable tree keys, one-shot impact state, terrain-instance hiding, falling-tree visual creation, and observer-side replay.
- `TerrainTreeImpactManager` also owns cache invalidation when an additive map scene unloads; no terrain lookup may outlive its `Terrain` component.
- `Assets/Game/Scripts/Gameplay/Environment/FallingTerrainTreeVisual.cs` owns only deterministic visual fall presentation around the tree base.
- `VehicleMovementController` remains the owner of `_forwardSpeed`; it exposes one explicit impact method that retains exactly 50% of the current forward or reverse speed.
- `VehicleRoot` only transports the terrain data name, tree instance index, fall direction and server tick through an observer RPC. The server remains authoritative for the impact.

## Runtime behavior

1. NetworkWeaponShooter forwards confirmed server projectile impacts to TerrainTreeImpactManager after resolving the ordinary hit. The predicted client projectile cannot fell a tree. Only a hit above the terrain surface inside an upright trunk box qualifies. Map also stores stones and bushes in the tree array.
2. A robot collision still uses TerrainTreeImpactController and the existing nearest-instance lookup. Only this path applies the 50% robot speed loss.
3. The manager accepts the first hit per terrain instance index. It copies shared terrain data on the first fall in a live match, zeroes the original instance scales in that copy and refreshes terrain collision. The pivot and its prototype are placed in the terrain scene.
4. VehicleRoot broadcasts one event. Observers use the server tick to catch up to the same fall, including when the terrain loads after the message. The host skips local replay.
5. The prototype rotates around its base towards the horizontal shot direction or away from the colliding robot. Its colliders switch off at 90 degrees after 0.9 seconds, before the short settling motion. No transform stream or Rigidbody simulation is needed.
6. ServerShotDropsOnlyTheHitTree exercises the server hit handler, rotation, landing and clear line of fire in a Map host battle.

## Battle re-entry lifecycle

- The manager is a client/server singleton and can outlive an additive `Map` scene.
- Terrain lookups are removed on `SceneManager.sceneUnloaded` and are revalidated before observer RPC replay.
- Pending tree impacts are discarded when a map scene unloads so late RPCs from the previous match cannot be applied to a new terrain that reuses the same `TerrainData.name`.

## Limitations

- The observer event is match-live synchronization. A client joining after earlier falls does not receive historical fall events yet; a persistent fallen-tree snapshot would be a separate lifecycle feature.
- Terrain trees use a nearest-instance lookup around the controller hit because Unity exposes the terrain collision as a `TerrainCollider`, not a per-tree GameObject callback.
