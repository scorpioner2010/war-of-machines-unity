# Menus Settings And Progression UI

Read this file before changing main menu, settings screens, development tree, vehicle selection UI, profile display, or menu state transitions.

## Client caption layout

Client.unity owns the sliced authentication buttons and their text insets. The shared Canvas/RightInfoPanel gives each heading a fixed text area separated from its decorative line. Keep the right edge of labels clear of numeric values and leave room for translated text. HangarUiEditModeTests checks the frame and divider boundaries.

## Map graphics

VideoTabView reads Low, Medium, High and Very High from QualitySettings.names. Keep indices 0 through 3 in order for saved preferences. SettingsController saves the selection and ClientVideoSettings applies it. High remains the desktop default.

MapGraphicsQuality on PostProcess applies the Map volume, gameplay camera antialiasing, sun, fog and Terrain detail settings when loading or changing quality. Low disables details and post-processing. TerrainGrassMapComputeFieldInteraction stays registered to suppress legacy emitters, releases its buffers and starts a fresh field when details return. Medium uses FXAA, a partial volume, half-resolution SSAO and 105 m of Terrain details at density 0.17.

High uses temporal antialiasing, native render scale, a 4096 shadow atlas and four cascades over 178 m. Instanced details extend to 165 m at density 0.21. MapGraphicsQuality publishes the range to TerrainGrassInteraction.hlsl for stable per-clump fading. Alpha-tested distant cards cover approximately 110 to 263 m. The shared Grass_Dry material limits shadow transmission to 0.85 and raises the AO floor to 0.64. The border line and collision geometry stay active with the four border and ten factory obstacle cube renderers hidden.

High and Very High use a directional cookie for cloud shadows, a terrain shade mask, and camera depth and opaque color for the riverbed and bank reflections. A calibrated sky fills missing samples. MapGraphicsQuality restores the original water material and light cookie on lower presets.

Very High uses URP-VeryHigh at 1.5x per axis, full-resolution SSAO, HDR grading, Very High temporal AA, and four cascades in an 8192 atlas over 238 m. MapVeryHighDaylight controls the grade. MapSunShafts integrates sun visibility along the view ray before transparents. The _RAV_MapVeryHigh global gates this pass and richer river, terrain and grass shading on Map. Terrain details extend to 205 m at density 0.34 with distant grass up to 340 m.

MapGraphicsQualityTests exercises 0/1/2/3/2/0 with six static models and a 1920x1080 camera. See MapBench in the Unity log and Logs/MapQuality for captures. Use MeasureVeryHighInLiveTwentyRobotHostBattle for the local FishNet simulation and MapBattleBench frame times.

RAV/Map/Rebuild High Landscape in MapHighFidelityBuilder regenerates the serialized High Landscape child of MapGrassComputeField. The editor samples Terrain and the playable bounds for distant woods, shrubs, bank stones and a single interactive reed mesh. The placement adds no colliders. MapGroundShade stores ground cover and projected tree shade relative to the terrain grid, so the mask follows a shifted match. The bank variant in MapFarGrass reads the same GPU pressure field as Terrain grass.

MapGraphicsStressPlayModeTests records uncapped and 60 FPS-limited sweeps at 1920x1080 with twenty static model contacts. It uses two Team B angles, the factory and Team A bridge. Team spawns are local to MapFull. Map compute stamps skip pages outside the conservative swept footprint, retaining the same contact math for intersecting pages.

High uses the serialized MapHigh asset set, with a separate ACES volume, terrain PBR material with tonal variation, calibrated sky, warm directional light, ambient fill, contact SSAO, and three baked reflection probes. MapGraphicsQuality applies the environment to an active Map or additive Client scene and restores the environment when disabled. The editor builder is MapHighFidelityBuilder. MapLightProbeOffset translates baked probe positions alongside map roots during a match offset. CPU lightmapping hit a Unity native assertion. Progressive GPU saved reflection data but failed to initialize irradiance probes. High uses a custom spherical-harmonic ambient probe for indirect fill; no irradiance lightmaps are available. The local FishNet host benchmark MeasureHighInLiveTwentyRobotHostBattle creates a temporary Client scene, spawns a player and 19 moving bots with local registry stats, and records 90 seconds of uncapped 1920x1080 frame times and shots.

## Menu ownership

Current owner scripts:
- `Assets/Game/Scripts/MenuController/MenuManager.cs`
  - Global menu state and menu open/close events. It registers only serialized scene-menu references and does not instantiate menus at runtime.
  - `MenuType.LoadScreen` may layer above `MenuType.Matchmaking` during the match-found handoff so the matchmaking presentation can finish and acknowledge readiness; the matchmaking menu then closes itself before the scene-load request continues.
- `Assets/Game/Scripts/MenuController/Menu.cs`
  - Shared menu presentation. Every routed menu fades its assigned `CanvasGroup` alpha from `0` to `1` when opening and from `1` to `0` when closing, never changing the menu `RectTransform` position and bringing its own root to the front. When `MenuManager` provides a reserved top sibling, the menu is inserted immediately before that sibling instead of below it.
  - Its serialized `fadeDuration` is the duration in seconds for both directions; it defaults to `0.5` and is clamped to zero or above in the Inspector.
- `Assets/Game/Scripts/MenuController/MenuType.cs`
  - Menu enum used by menu routing and input blocking.
- `Assets/Game/Scripts/UI/MainMenu/MainMenu.cs`
  - Main menu root, settings/development tree buttons, profile display values, and the persistent right-side statistics panel for the selected vehicle.
  - Calls `ProfileServer.UpdateProfile()` when main menu opens.
  - Opens `FreeXpConversionPopup` when the `freeXp` control is clicked.
  - Opens the scene-owned `ProfileStatisticsPopup` when `ButtonProfile` is clicked. The scene keeps a persistent Button `onClick` call to `ShowProfileStatisticsPopup`; the serialized `profileButton` runtime listener remains as a fallback and the method brings the popup to the top of the Canvas.
  - `HideProfileStatisticsPopup` delegates to `ProfileStatisticsPopup.Close` when the view is wired, so closing clears dynamic rows and deactivates the popup root.
- `Assets/Game/Scripts/UI/MainMenu/ProfileStatisticsPopup.cs`
  - Requests authenticated live statistics through `ProfileServer`, fills the general statistics, played-vehicle rows, selected-vehicle panel, selected-vehicle record bar, and catalog icon, and exposes explicit loading, empty, offline, error, and close states.
  - The selected-vehicle cards display `battles`, that robot's `kills`, `winRate`, and `averageDamage`; the separate `RecordPanel` shows wins, draws and losses.
  - ProfileStatisticsPopup derives all three percentages from total battles, including draws. WinsBar fills from the left, DefeatBar from the right. The neutral background shows draws. Both fills use Texture_WhitePixel so Unity can render partial widths. Empty/loading states reset the two fills.
- `Assets/Game/Scripts/UI/MainMenu/ProfileVehicleRow.cs`
  - Owns the separate name, localized tier, battle count and selected-row color for the profile vehicle list. `ProfileStatisticsPopup` resets every row and then marks only the clicked/default row selected, so the first row returns to its normal color when another robot is chosen.
  - Uses the serialized `vehicleIcon` `Image` to assign `GameResourceManager.GetIcon(vehicle.code)` for each row. The icon is disabled when the vehicle code is empty or not present in `RobotRegistry`.
- `Assets/Game/Scenes/Client.unity` → `Canvas/ProfileStatisticsPopup`
  - Scene-owned profile/statistics popup placeholder placed beside `FreeXpConversionPopup` as a separate direct Canvas child.
  - The inactive root contains `ProfileStatisticsWindow`, a general-statistics strip with five cards, `RobotsPlayedPanel` with a vertical `ScrollRect`/`Viewport`/`Content`, a serialized inactive `ProfileVehicleRowTemplate`, `VehicleStatisticsPanel` with a replaceable vehicle-preview slot and four stat cards, `RecordPanel`, and `CloseButton`.
  - The profile shares the RavPanel and RavSymbols UI resources with the hangar and development tree. Robot previews and faction logos keep their own mappings.
  - The root is intentionally inactive by default. `MainMenu.profileButton` and `MainMenu.profileStatisticsPopup` are assigned, and `ButtonProfile` also has a persistent scene `onClick` call to `MainMenu.ShowProfileStatisticsPopup`; clicking the button activates the popup and brings it to the top of the Canvas.
  - `ProfileStatisticsPopup` is wired to the existing TMP/Image/Button fields plus the row template/content through serialized Inspector references. It instantiates one selectable row per returned played vehicle, selects the first row initially, and updates the right-hand vehicle panel, record percentages/bar, and icon when another row is clicked. Production profile values are never fabricated on the client; offline menu test mode intentionally supplies local demo statistics, dynamic rows are cleared for loading/empty/error states, and the Close button is raycastable and hides the root through the presenter.
  - `ProfileVehicleRowTemplate` uses `ProfileVehicleRow` as the only selection-color owner: its native Button transition is `None` and `ButtonComponent.childGraphics` is empty, preventing generic button state colors from restoring the first row's authored green background after another row is selected.
  - `ProfileVehicleRowTemplate/VehicleIcon` is a serialized, non-raycastable `Image`; generated rows fill it from each vehicle's registry code and hide it when no catalog icon is available.
- `Assets/Game/Scripts/UI/MainMenu/FreeXpConversionPopup.cs`
  - Show the current Free XP balance, populate a native `TMP_Dropdown` with the player's owned vehicles, and convert the selected whole-number slider amount into XP for the selected owned vehicle.
  - Keep Convert disabled until a vehicle and a positive amount are selected; Close hides the popup without sending a request.
  - `Client.unity/FreeXpConversionPopup` owns the serialized `vehicleDropdown` `TMP_Dropdown`. `FreeXpConversionPopup` adds the `Choose vehicle` entry plus owned vehicles, maps `onValueChanged` back to the selected vehicle, and relies on the native template/list lifecycle to close the list after selection.
- `Assets/Game/Scripts/UI/MainMenu/VehicleItemView.cs`
  - Vehicle list item view. Applies the resolved `VehicleSlotVehicleData.Name` to the serialized `nameText` TMP label, using `Vehicle` when the data name is empty; the serialized `vehicleBlink` runs only when `data.IsSelected` is true.
  - Owns only the serialized `ButtonSell` presentation and forwards its bound vehicle data to `RobotView`; the button is active and interactable only for a non-selected vehicle.
- `Assets/Game/Scripts/UI/MainMenu/VehicleBlink.cs`
  - Runs on the root of the main-menu `Vehicle` prefab and applies a configurable smooth ping-pong alpha pulse to the serialized `BlackScreen` `CanvasGroup` only while the item is selected; deselection restores the authored alpha and deactivates the `BlackScreen` GameObject, while scale is never changed.
- `Assets/Game/Scripts/UI/MainMenu/VehicleSlotView.cs`
  - Vehicle slot display and vehicle-selection click handling. It does not create a hover specifications popup.
  - Binds the vehicle item sell callback while keeping sale confirmation and transport outside the presentation view.
- `Assets/Game/Scripts/UI/MainMenu/RobotView.cs`
  - Main menu robot preview display and vehicle slot generation.
  - Owns the garage sale presentation and transport: it validates that the requested vehicle is not selected, opens the shared `Popup` confirmation with the catalog sale amount, sends the authenticated sale RPC/API request, starts the scoped loading timeout, and refreshes the profile after success. The displayed amount is the backend contract's `PurchaseCost / 2` and the server remains authoritative.
  - Owns the garage refresh loading scope: `GenerateIconsAsync()` keeps `StandardLoadingOverlay` visible through profile/catalog slot generation, preview activation, and the final vehicle-container layout rebuild, then releases it in `finally` for both live and direct refresh paths.
  - The successful login path leaves the auth overlay visible while MainMenu requests the profile; `ProfileServer` owns a request scope for that full profile/robot refresh, so connection-screen `Hide` calls cannot remove it before the garage is ready. It ends the scope only after this robot/garage refresh completes. Failed authentication keeps its immediate error-state hide behavior.
  - Sends the selected vehicle's resolved API stats to `MainMenu.UpdateVehicleInfo` after rebuilding the slots.
  - Resolves local/API vehicle stats by unique `vehicleId` before falling back to the visual `code`, so test variants that reuse one registry model still retain their own configured stats.
  - Initializes preview vehicles through `VehicleRoot.Init(true)`. Menu context keeps the robot model visible but suppresses its gameplay-only world nickname and HP bar.
- `Assets/Game/Scripts/UI/MainMenu/CameraOrbit.cs`
  - Menu camera orbit driven by `UIOrbitDragArea`.
  - In `Assets/Game/Scenes/Client.unity`, it is bound to `MainMenuNew/DragImage`; this transparent image must keep `Raycast Target` enabled.
- `Assets/Game/Scripts/UI/Tree/DevelopmentTree.cs`
  - Loads `VehicleGraph` data per faction, builds the selected faction tree at runtime, and keeps purchase/research RPC validation authoritative on the server.
  - Owns the first-open vehicle/graph loading lifecycle through a disposable `StandardLoadingOverlay.LoadingRequest`, so the empty tree is never presented while API data is pending. The overlay owns visibility presentation, keeps concurrent request visibility until the last scoped request completes, and uses a dedicated high-sorting Canvas plus GraphicRaycaster in `Client.unity` so menus opened afterward cannot render or receive input above it.
  - Uses graph depth, not the server catalog `level`, for visual rows: the root is at the bottom, every successor is above its predecessor, and same-level server nodes can still occupy different vertical rows when the topology requires it.
  - A `TreeItem` click only selects a vehicle; it never starts purchase or research directly. `DevelopmentTree` keeps one `_selectedTreeItem`, disables its previous `IsSelect` child before enabling the newly clicked item's child, and clears the selection when changing faction or rebuilding the runtime tree.
  - When the tree opens or the active faction changes, it selects the first valid robot from the lowest level using stable `code` ordering and shows its details through the same selection path as a manual click.
- `Assets/Game/Scripts/UI/Tree/TreeItem.cs`
  - TreeItem and RightInfoPanel present the same localized progress state. Selection is a gold outline, independent of ownership. Visible nodes retain catalog XP and bolt prices even after research or purchase. Missing data is not a free vehicle. For completed research with several paths the minimum current catalog XP is shown as a lower bound, not an individual payment history.
  - DevelopmentTree refreshes from the profile, language and BattleSessionClientState. VehicleResearchProgressResolver owns the catalog and route calculation. Only the right panel offers the applicable action. It explains the prerequisite, missing XP or bolts, or hangar/battle status. No changes to RPC authority or balances.
- `Assets/Game/Scripts/UI/Tree/TreeItemBlink.cs`
  - Runs on the root of `TreeItem.prefab` and animates the serialized `Image (0)` through `Image (3)` references together.
  - Uses unscaled time and a smooth repeating ping-pong cycle to interpolate alpha between `alphaA`/`alphaB` and local Y scale between `scaleYA`/`scaleYB`; `blinkSpeed` controls complete A-B-A cycles per second.
  - The prefab keeps neutral defaults so existing tree visuals do not change until the Inspector values are configured.
- `Assets/Game/Scripts/UI/Tree/FactionTreeView.cs`, `FactionButtonView.cs`, `ArrowDrawer.cs`, `TreeGraphLayoutPlanner.cs`, `TreeGraphNodeOrderer.cs`, `TreeArrowRoutePlanner.cs`, `TreeArrowRouteValidator.cs`, `TreeArrowRouteRenderer.cs`, `TreeArrowRouteBuilder.cs`, `TreeGraphTestScene.cs`, `Assets/Game/Scripts/UI/RightInfoPanel.cs`, `Assets/Game/Scripts/UI/RightInfoPanelHost.cs`
  - `FactionTreeView` owns the serialized rows and arrows layers of a generated faction tree.
  - `FactionButtonView` provides serialized faction button visuals, selects the correct background and emblem from the faction code, and toggles its serialized `IsSelect` marker for the active faction without runtime component lookups.
  - `RightInfoPanel` is the single scene-owned right-side details view shared by MainMenu and DevelopmentTree. It is disabled by default in `Client.unity`; `RightInfoPanelHost` lives on the active Canvas, initializes the disabled panel, and moves it between the two serialized `AnimationPanel` placements without changing their authored position or size. The panel renders selected-vehicle data for each context, shows `ButtonBattle` only in MainMenu, and enables only the progression action permitted by the selected development node.
  - `TreeGraphLayoutPlanner` owns deterministic layered graph layout. It computes visual depth from predecessor links, keeps nodes sharing a parent in one contiguous block while ordering each layer from parent positions, and places rows bottom-to-top without mutating server data.
  - `TreeGraphNodeOrderer` remains a compatibility adapter that exposes the same topology-aware order as graph-depth layers.
  - `TreeArrowRoutePlanner` owns independently testable orthogonal routing around node cards, using dedicated ports, configurable spacing between multiple outgoing routes, and separate channels between vertical graph layers.
  - `TreeArrowRouteValidator` rejects invalid direction, node collisions, and route intersections before arrows are rendered. `TreeArrowRouteRenderer` owns only the visual instantiation of validated routes.
  - `TreeGraphTestScene` and `Assets/Game/Scenes/ProgressionTreeTest.unity` provide an isolated local Nova Syndicate fixture copied from the server graph; the scene initializes on start and logs validation status before drawing arrows.
  - `TreeArrowRouteBuilder` remains the focused legacy geometry helper covered by edit-mode tests; new runtime drawing uses `TreeArrowRoutePlanner` because a single shared row channel cannot represent same-level and level-skipping edges without crossings.
  - `ArrowDrawer` owns only runtime cleanup, prefab instantiation, sizing, rotation, and presentation of the non-interactive shaft and generated head for each server-provided `VehicleEdge` after the row layout is resolved. It reads the local `ClientSettings.gameplayRuntime` shaft thickness, shaft color, head Image color, head height, head scale, head route offset, and item gap and redraws all registered tree layers when those values change in Play Mode.
- `Assets/Game/Content/UI/Prefabs/Tree/FactionTree.prefab`, `DevelopmentTreeLevelRow.prefab`, `TreeItem.prefab`, `TreeArrowSegment.prefab`, `TreeArrowHead.prefab`
  - The first prefab provides a faction root with empty arrow and vertical-row containers; the second provides a centered, one-row horizontal grid for every level.
  - `FactionButton.prefab` includes an inactive `IsSelect` marker with eight non-raycastable frame `Image` segments and a `TreeItemBlink` component with the same configurable alpha, vertical-scale, and speed controls as the selected tree-item frame.
  - TreeItem.prefab owns the serialized node layout and selection graphics. Client and Vehicle.prefab share the RavSymbols sprite sheet with it. Vehicle portraits stay keyed by code in GameResourceManager.
  - `TreeArrowSegment.prefab` is the bronze-gold non-interactive shaft, while `TreeArrowHead.prefab` uses the generated military-industrial arrowhead texture and is rotated so its tip touches the target card border.
- `Assets/Game/Content/UI/Prefabs/MainMenu/Vehicle.prefab`
  - The root `Vehicle` owns `VehicleBlink`, and `VehicleItemView.vehicleBlink` is wired to it. Its serialized `blackScreen` reference targets the existing inactive-by-default `BlackScreen` child `CanvasGroup`; only selected generated vehicle items activate and pulse it.
- `Assets/Game/Scripts/UI/Tree/VehicleResearchProgressResolver.cs`
  - Vehicle research/progression data support.
  - `Assets/Game/Scripts/UI/Settings/*.cs`
  - Settings tabs and settings model/view/controller. Their controls are authored and wired as serialized primitive UI objects in `Assets/Game/Scenes/Client.unity`; the views only bind values and events at runtime.
  - `GeneralTabView` owns the Server crosshair and Camera shake toggles, `ControlsTabView` owns gameplay, sniper, and dropdown-scroll-sensitivity sliders, and `VideoTabView` owns FPS-limit and vertical-sync controls.
  - `SettingsModel` is the single persistence owner for local Settings values. It stores the model fields in `PlayerPrefs`; `ClientGameplaySettings` applies the loaded gameplay preferences at runtime and supports the non-persistent VehicleTest override.
  - `SettingsController` coordinates video Apply and startup restoration, while `ClientVideoSettings` owns the runtime application of screen mode, supported resolution, quality level, and URP `ColorAdjustments.postExposure`. Gamma uses the scene-owned Volume when available and otherwise the active URP `VolumeManager` stack; no runtime UI object discovery is required.
  - `ClientDropdownScrollSettings` owns the `Settings.DropdownScrollSensitivity` PlayerPrefs value and applies the clamped value to every loaded TMP dropdown's inactive template `ScrollRect`. `ControlsTabView` only binds the authored slider, while `SettingsController` coordinates changes and persistence. The default is `20`, with a user-adjustable range of `1` to `50`.
  - `VideoTabView` owns four serialized native `TMP_Dropdown` controls for screen mode, resolution, quality, and frame rate. It fills each with `ClearOptions`, `AddOptions`, `SetValueWithoutNotify`, and `onValueChanged`; VSync directly changes the frame-rate dropdown's `interactable` state.
  - `SettingsView` disables the Video-tab `ApplyButton` while the saved video baseline matches the current dropdown, toggle, and gamma-slider values. `VideoTabView` raises `PendingChangesChanged` after each video-control edit and refreshes that baseline after Apply; other settings tabs retain their existing Apply behavior.
  - Every project-owned dropdown in `Client.unity` uses an inactive `Template → Content → Toggle` hierarchy, but its `Content` and template-item `Toggle` children stay active. This is required for `TMP_Dropdown.SetupTemplate()` to discover and clone the item when it temporarily activates the template. Every option template item uses horizontal stretch anchors (`x: 0` to `1`), top vertical anchors, `anchoredPosition.y: -18`, and a `36`-pixel height. The negative half-height positions the sample pivot inside the top edge so `TMP_Dropdown` calculates the correct top and bottom offsets before positioning generated rows. A zero `anchoredPosition.y` clips the first row and leaves unused backing below it; centered horizontal anchors would make cloned rows zero-width and invisible. Selectors remain `322 x 40`; templates keep the current sprites, colors, text font/size/margins, and a maximum `180`-pixel list height. The content starts at `44` pixels, so `TMP_Dropdown` shrinks short lists to their rows and lets larger lists use the existing `ScrollRect`. All five dropdown template `ScrollRect` components start with `m_ScrollSensitivity: 20`; the Controls slider changes this value for every loaded dropdown. Its built-in blocker prevents a second dropdown from opening while one list is active.
  - `Client.unity/Settings` uses Video as the visual reference for all tab controls. General toggles are centered at X `77.64`, are `322 x 32`, and retain the same checkbox/label setup as Vertical sync. Controls and Sounds sliders are centered at X `77.64`, are `322 x 40`, and have rows at Y `297`, `237`, and `177`; their labels are at X `-195` and use `160 x 60` bounds.
  - Every settings slider uses the same serialized frame, fill, and handle sprites as Video Gamma: `Unused/Backgrounds/Bar/loading_cell_ai_attempt_rejected.png`, `loading_cell_ai_attempt_rejected 1.png`, and `Unused/Backgrounds/icons/profile_icon_losses_skull.png`. These are presentation-only scene values; the existing tab views and serialized Slider/Toggle references remain the owners of interaction and settings values.
- `Assets/Game/Scripts/API/Authentication/SavedLoginInfoStore.cs`
  - Owns the local `SaveLoginInfo` preference and stores the password as Windows user-protected data. `RegisterServer` only restores the fields and saves them after a successful login; it never submits the form automatically.
- `Assets/Game/Scripts/Client/ClientSettings.cs`
  - Local client runtime settings for frame pacing, projectile visuals, HUD, map, camera, reticle, auto-aim, hover outline, and development-tree arrow behavior.
- `Assets/Game/Scripts/Testing/ClientMenuTestMode.cs`
  - Scene-local offline menu test switch. In `Assets/Game/Scenes/Client.unity`, select `ClientMenuTestMode` and enable `enableOfflineMenuTest`; the 15-entry demo roster is regenerated deterministically on `Awake`, so stale serialized scene data cannot leak into the test. The roster spans Iron Alliance and Nova Syndicate, uses valid registry codes, keeps unique `vehicleId` values, and supplies distinct role/variant combat stats, ownership XP, battle history, rewards, and ISO-8601 last-played timestamps. `TryCreateProfileStatistics` aggregates the per-robot history into consistent overall battles, wins, losses, draws, averages, and rewards. This is for UI testing only; Free XP conversion remains disabled and the Battle/Cancel controls only open and close the matchmaking menu.
- `Assets/Game/Scripts/UI/Helpers/StartServerButtons.cs`
  - Receives the serialized `ClientMenuTestMode` reference from `Client.unity`. When its checkbox is enabled, it does not subscribe to or start FishNet networking.
- `Assets/Editor/ClientSettingsEditor.cs`
  - Custom Unity inspector for `ClientSettings`.
  - Keeps technical serialized field names visible and shows a Ukrainian explanation with a practical example as a tooltip when hovering every root and nested setting.
- `Assets/Editor/DocumentedSettingsInspector.cs`
  - Shared editor-only renderer used by settings inspectors.
  - Draws nested serialized settings recursively and provides tooltip documentation without adding description rows below fields.
- `Assets/Game/Scripts/UI/Loading/MenuLoadingScreenManager.cs`, `SharedLoadingSpinner.cs`
  - Loading screen routing, shared spinner, and FishNet scene-load progress subscription.
  - A match-found transition opens `MenuType.LoadScreen` and hides `RobotView` before the additive map load begins; closing the Matchmaking menu cannot restore the garage once gameplay hiding is active. A map load keeps `MenuType.LoadScreen` above every menu/HUD for at least 2 unscaled seconds. Its presentation is deliberately independent of FishNet percentage events: the first second always fills the ten-segment bar from `0` to `0.5`; after FishNet completion, the remaining time until the two-second deadline fills `0.5` to `1.0`. The gameplay HUD is opened and initialized beneath the overlay at completion. A load that finishes after the deadline holds at `0.5`, then uses a 0.25-second final fill before closing.
- `Assets/Game/Scripts/UI/Loading/MenuLoadingProgressBar.cs`
  - Drives the ten-segment map-loading bar at `MenuLoadingScreen/AnimationPanel/Bar`. Its inspector `progress` value is clamped from 0 to 1; complete segments use `fullSprite`, the next segment uses `afterFullSprite`, and remaining segments are inactive.
- `Assets/Game/Scripts/UI/Lobby/MatchmakingStatusView.cs`
  - Drives the serialized `FindGame/AnimationPanel/line` `Image.fillAmount` from the authoritative real-player count, resets it for every new search, and fills any remaining portion over one unscaled second before the matchmaking menu closes and signals the server to continue. It does not reference the separate map-loading bar.
- `Assets/Game/Scripts/UI/Helpers/ClockwiseUiRotator.cs`
  - Lightweight UI rotation component. A positive `rotationSpeed` rotates its RectTransform clockwise in unscaled time.
- `Assets/Game/Scripts/Audio/ButtonComponent.cs`
  - Shared UI-button behavior: plays `SFX_UI_Button_Mouse_Thick_Generic_1` on a click and keeps serialized child `Graphic` references synchronized with the Button `ColorBlock`.
  - The Button pointer/selection state drives matching child `Image` and TextMesh Pro colors for Highlighted, Pressed, Selected, and Disabled; Normal restores each child graphic's saved normal color. Color transitions use the Button `fadeDuration` and `colorMultiplier`.
  - Pointer, selection, and interactable-state flags are reset when the component is enabled or disabled, preventing stale highlighted/disabled child colors when the main-menu route is reopened.
  - Every Button in `Assets/Game/Scenes/Client.unity` and the game UI prefabs `GameplayHUD.prefab`, `MainMenu/VehicleSlot.prefab`, `Tree/FactionButton.prefab`, and `Tree/TreeItem.prefab` has this component with its Button and child graphics assigned in the inspector.
- `Assets/Game/Scripts/Client/ClientSettings.cs`
  - `buttonColors` owns the project-wide Button `ColorBlock` palette: normal, highlighted, pressed, selected, disabled, color multiplier, and fade duration. It is editor configuration only until applied.
- `Assets/Editor/ClientSettingsEditor.cs`, `ClientButtonColorApplier.cs`
  - The `Apply Button Colors To All UI Buttons` action in the `ClientSettings` inspector applies `buttonColors` to every Button in `Assets/Game/Scenes/Client.unity` and every prefab under `Assets/Game`, then adds or refreshes each `ButtonComponent` child-graphic reference.
  - The action asks to save modified open scenes first, saves changed assets, and restores the previously open scene setup afterwards.
- `Assets/Game/Scripts/UI/Screens/*.cs`
  - Popup/screen base infrastructure.

Important behavior:
- `MenuManager.alwaysOnTopSibling` is the reserved Canvas-layer boundary for client overlays that must remain above routed menus. `Assets/Game/Scenes/Client.unity` assigns it to `Canvas/PING`; `MenuManager` keeps that object as the last sibling, while `Menu` and direct Canvas popup owners place opened or fronted roots immediately before it through `MenuManager.BringUiElementToFront`.
- `Assets/Game/Scripts/UI/Lobby/EndGameUI.cs` displays the short tactical snapshot before `GameResultUI`: the existing TMP `status` field renders the outcome, authoritative map name, fixed current mode `TEAM BATTLE`, elapsed match duration, and team kill score in a structured rich-text layout. The snapshot arrives through `GameplaySpawner` from `ServerRoom.selectedLocation`, the server gameplay timer, and each `Player.kills`; missing map data falls back to `UNKNOWN MAP`. The existing EndGame delay and `OK` return-to-main-menu flow remain unchanged, and no new scene objects or image assets are required.
- `Assets/Game/Scripts/UI/Lobby/GameResultUI.cs` displays post-battle results only after the main menu is available. It renders the existing single TMP text element as a structured rich-text report: a bronze-gold `MISSION DEBRIEF` header, outcome-specific `VICTORY`/`DEFEAT`/`DRAW` color, separated `REWARDS` and `COMBAT PERFORMANCE` sections, and color-emphasized values. XP, Bolts, Free XP, and MMR are shown as confirmed values only when `PlayerBattleResult.RewardsAvailable` is true; a missing or incomplete API reward record uses the same structured layout with an amber `REWARDS / SYNCHRONIZING` state and pending values, while server-authoritative kills and damage remain visible. The server must deliver the EndGame menu to every still-connected non-bot player before this queue waits for MainMenu; a despawned dead vehicle does not remove that player from the result flow. Closing the popup confirms the result delivery and refreshes the player profile. The presentation uses TMP tags only and does not require new scene objects or image assets.
- `MainMenu.SetActive(true)` opens `MenuType.MainMenu`; false opens `MenuType.GameplayHUD`.
- Menu transitions use only the inspector-wired `CanvasGroup` alpha and keep their authored layout positions unchanged. Each `Menu` component configures its own open/close duration with `fadeDuration`, defaulting to `0.5` seconds.
- The existing `Assets/Game/Scenes/Client.unity/Canvas/GameplayHUD` is the direct `MenuType.GameplayHUD` reference on `MenuManager`. It stays hidden while the main menu is open and is opened for gameplay; it is not spawned by `MenuManager`, and no second HUD prefab instance is allowed under the Canvas.
- In `Assets/Game/Scenes/Client.unity`, `MainMenuNew` is the routed `MenuType.MainMenu` root. Its `AnimationPanel`, `CanvasGroup`, profile fields, settings button, technology-tree button, vehicle container, and battle button are wired to the existing menu, profile, preview, and matchmaking controllers.
  - `AnimationPanel/VehicleContainer` is a native horizontal `ScrollRect` built from a transparent input `Image`, `RectMask2D`, and the `Content` child. `Content` exclusively owns `HorizontalLayoutGroup` and `ContentSizeFitter`; generated vehicle slots are its direct children. The `RectMask2D` clips off-screen cards without the stencil-mask dependency that can hide every card. Drag the list or use the mouse wheel to reveal additional robots. While selecting or loading another owned robot, `RobotView` preserves the current scroll position and refreshes matching slot/card views in place; it only creates or removes a slot/card when that vehicle has been added to or removed from the available list.
  - `RobotView` keeps `RobotViewGenerator/RobotPlatform` active while profile data or a newly selected preview robot loads, so its camera environment never flashes black. It temporarily disables only `RobotPlatform` while `MenuType.Matchmaking` is open and restores the platform's prior active state when matchmaking is cancelled. `RobotView.HideForGameplay()` invalidates pending preview builds, hides the platform before loading starts, and takes precedence over matchmaking restoration; `ShowForMainMenu()` re-enables preview generation when returning to the hangar. `RobotPlatform` is active in the saved Client scene for the initial menu load as well.
  - `StandardLoadingOverlay` exposes only idempotent `LoadingRequest` tokens. Robot switching, profile refresh, Free XP conversion, and development-tree mutations dispose only their own token; no owner may call a global hide operation. A successful robot or vehicle mutation starts the nested `ProfileServer.UpdateProfile()` scope before disposing its own token, so the overlay remains active until profile data, slots, preview generation, and final presentation readiness are complete.
- The settings listener is bound to `MainMenuNew/AnimationPanel/TopPanel/SettingsBack/Settings`, the button that receives the UI click.
- The selected vehicle's name, faction, tier icon, XP, armor, mobility including engine power, firepower, and calculated average DPS are shown continuously in `MainMenuNew/AnimationPanel/RightPanel`. The panel is updated from the profile's selected vehicle after the vehicle list and API stats load; it is not shown only while hovering a slot.
- Settings and development tree buttons use `MenuManager.OpenMenu`.
- In `Assets/Game/Scenes/Client.unity`, the existing `MenuType.DevelopmentTree` route now opens `DevelopmentTreeNew`.
  - `DevelopmentTreeNew/AnimationPanel/FactionRoot` and `ButtonsContainer` must stay empty in the saved scene: `DevelopmentTree` fills them from server data.
  - Generated faction buttons use the `DevelopmentTreeNewView` visual reference: Iron Alliance uses `nav_button_a_bg_v2` with `emblem_a`; Nova Syndicate uses `nav_button_gear_bg` with `tree_sidebar_gear`.
  - The shared Canvas-level `RightInfoPanel` owns the serialized robot `Image` target and the `Tier/lvl` image. Its DevelopmentTree placement keeps the previous `{x: -249.69, y: -165.46}` position and `{x: 499.38, y: -330.93}` size; its MainMenu placement keeps `{x: -267.72974, y: -12.404846}` and `{x: 535.4595, y: -24.810421}`. The robot Image GameObject is active only for a selected development node with an icon.
  - `DevelopmentTree` registers `CloseBattle` at runtime through its serialized `buttonBack` reference. `DevelopmentTreeCloseButton` also closes on left-pointer-down and verifies the left mouse press is inside its own `RectTransform`, so the control still closes when Unity does not emit the legacy `Button.onClick`. The panel root is hidden before the main-menu route opens.
  - The tree header counts visible vehicles in the active faction, including purchased vehicles in battle. Only the relevant action is displayed. Unavailable nodes show no prices. Profile and battle lock updates preserve selection and faction.
- In `Assets/Game/Scenes/Client.unity`, `MenuLoadingScreen/AnimationPanel/Bar` has `MenuLoadingProgressBar` with its ten `element (0-9)` images and the `full` / `after full` sprites assigned. At progress `0.5`, elements 0-4 are full, element 5 is the after-full sprite, and elements 6-9 are hidden; at `1.0`, all ten elements are full.
- `MenuLoadingScreenManager` receives FishNet `OnLoadStart` and `OnLoadEnd` for the active `LoadQueueData`. It also listens for `MatchmakingStatusView.OnGameTransitionStarted` so the loading menu and gameplay garage hiding begin as soon as the match is found, before the server's scene-load request. It resets the bar to `0`, animates `0→0.5` over the first unscaled second, waits at `0.5` until the load ends, then animates `0.5→1.0` over the remainder of the two-second minimum. If the map is still loading after two seconds, the final fill takes 0.25 seconds after `OnLoadEnd`. `OnLoadStart` starts this presentation immediately and does not defer it until the final matchmaking fill. It opens `GameplayHUD` beneath the overlay at completion and closes the overlay immediately after its final fill. Events from a different queued load are ignored, so a later operation cannot overwrite the current bar.
- In `Assets/Game/Scenes/Client.unity`, `FreeXpConversionPopup` and `ProfileStatisticsPopup` are initially inactive UI popups under the main Canvas. `MainMenu` is wired to the existing `freeXp` control Button and the `ButtonProfile` profile popup trigger; opening the profile popup requests the current player's server-backed statistics or the explicit offline demo DTO when `ClientMenuTestMode` is enabled.
- Gameplay input blocking is tied to menu state in `VehicleInputController.IsGameplayInputBlockedByUi`.
- Offline menu test flow: `ClientMenuTestMode` is enabled in the Client scene -> `StartServerButtons` does not start a connection -> `ClientMenuTestMode.Start` opens `MainMenu` -> `ProfileServer.UpdateProfile` creates an owned local profile from `testVehicles` -> `RobotView` builds each selector slot and changes the local selected vehicle -> `DevelopmentTree` groups the same data by `factionCode` and builds one tree per faction without HTTP or RPC calls. Opening `ButtonProfile` routes `ProfileServer.RequestProfileStatistics` to `ClientMenuTestMode.TryCreateProfileStatistics`, so the profile popup renders the 15 local history rows without HTTP or RPC calls.
- `Assets/Game/Scenes/Client.unity` keeps the `FindGame` root inactive until its routed menu opens. Its `AnimationPanel/panel/arrow` uses `ClockwiseUiRotator` with `rotationSpeed: 120`.

Rules when editing menus:
- Author every new static menu, popup, and settings control manually from Unity UI objects in `Assets/Game/Scenes/Client.unity` (or in its owning UI prefab), then assign its dependencies through serialized inspector references.
- Runtime UI views may bind data, visibility, and events only. Do not create static controls with `new GameObject` or `AddComponent`, and do not locate required UI controls through `Find` or `GetComponent` calls.
- Keep menu state changes consistent with gameplay input blocking.
- Do not let menu-only code affect server-authoritative gameplay.
- If profile fields or vehicle selection changes, update `api-resources.md` too.
- If gameplay HUD behavior changes, update `ui-hud.md`.
- Add a Ukrainian explanation with a practical example to `Assets/Editor/ClientSettingsEditor.cs` whenever `ClientSettings` gains a serialized field, including nested settings.

## In-battle presentation and language ownership

BattleSessionClientState remains the source for local lock snapshots. RobotView supplies IsBattleLocked on the same vehicle data used by VehicleSlotView and RightInfoPanel. VehicleItemView owns a serialized in-battle label. The panel owns the battle button and its caption. The server still validates matchmaking. ClientLocalizationCatalog owns display strings, VideoTabView owns translated option labels and indices. Editable values and player names are data, not localization keys.

## RAV interface presentation

Client Canvas owns static layouts, 9-sliced RavPanel and RavAction art, and the shared RavCondensed font. Repeated cards live in the Vehicle, TreeItem and FactionButton prefabs. SettingsView owns the active tab and apply states. ClientLocalizationRuntime positions its existing language clone. Existing data, lock and input owners stay in control.

FactionTreeView.FitGraph fits the planner bounds in the scene viewport on creation and resize. FreeXpConversionPopup translates its changing amounts and initial choice through the client catalog.

In local menu test mode only, RobotView activates its own scene object before building the offline roster because no network spawn enables it. Online activation remains owned by FishNet.

- ServiceBay is a visual-only child of RobotPlatform in Client. Keep preview lights local, equipment outside the spawn and no physics or network objects.

- HangarGraphicsQuality on RobotPlatform owns preview light tiers and the menu camera only. High / Very High use URP slot 1 for indoor SSAO and one / two shadowed beams. On disable reset the camera to the gameplay default. Low uses a single key. Medium uses two lights and the balanced SSAO renderer.

RobotView places the preview before activation. Walker movement and terrain alignment skip menu instances. TreeItem uses the original 284 by 100 landscape footprint with the existing localized level, prices and ownership status. DevelopmentTree derives spacing from that prefab.
Client scene stores the four full-screen illustrations. MenuLoadingProgressBar selects one of three convoy sprites when enabled, independently of gameplay RNG.

N-17 Bastion model 4 (nv_l2_bastion) is an admin-granted premium. It has an owned hangar card and no research node or sell button. Rebuild the client and dedicated server with the same network prefab collection.
