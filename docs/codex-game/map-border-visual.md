# Map border visual

## Ownership

- `MapBorderVisual` owns only the client-side presentation of the `MapBorder` boundary.
- The existing `BoxCollider` children remain the movement-blocking authority; this component never changes their size, layer, trigger state, or enabled state.
- The editor reads the long horizontal axis of each child `BoxCollider`, splits it into red dash segments, and stores one generated mesh asset on the scene child `Map Border Visual`.

## Terrain and robots

- Each segment samples the active `TerrainData` height and normal, so the mesh follows the terrain instead of hovering at a fixed Y coordinate.
- The line is ordinary opaque mesh geometry with depth testing, not a `Projector` or `Decal`; robot renderers occlude it naturally and no robot material receives the border.
- The saved child and mesh/material assets are presentation-only and have no colliders or robot references, so the dedicated server does not need to create them. Runtime generation remains only as a fallback for a scene that is missing its saved visual.

## Tuning

The component is serialized on `MapBorder` in `Assets/Game/Scenes/Map.unity`. The generated assets are `Assets/Game/Content/Rendering/MapBorderDashes.asset` and `Assets/Game/Content/Rendering/Materials/MapBorderRed.mat`. The defaults are a `2.4 m` dash, `1.2 m` gap, `0.2 m` width, and `0.05 m` terrain offset. Adjust these values on the component and press `Generate and Save Map Border Visual` when the colliders or terrain change.
