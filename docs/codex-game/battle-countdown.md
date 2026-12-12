# Battle countdown

## Ownership

- `BattleCountdownController` owns the client countdown lifecycle. The scene-loading-hidden event only begins its readiness wait; the countdown starts after the network-spawned `BattleCountdownAuthority` exists.
- `BattleCountdownView` owns only the animated number presentation.
- `BattleCountdownGate` owns movement/firing lock state. It keeps a local client state and per-room server states.
- `BattleCountdownGate` treats the editor-only `ClientVehicleTestMode` as an explicit bypass for both client and server lock queries, so a stale countdown state cannot block test movement or firing; normal match locks remain unchanged.
- `GameplaySpawner` opens the server room lock before robot spawn; `BattleCountdownAuthority` owns the network-side completion acknowledgement and releases it after every connected real player reports the completed countdown. The authority does not create a server lock for the editor-only `ClientVehicleTestMode` session.
- The editor-only `GameplaySpawner.StartEditorTestMatch` starts the synchronized match timer without opening the pre-battle lock; `BattleCountdownController` also skips its client countdown while `ClientVehicleTestMode` is enabled, so test vehicles are controllable immediately while production matches retain the normal countdown.
- Robot input, movement, and weapon classes only consume the gate; turret aim remains in `VehicleInputController` and is not gated by the countdown. While the server gate is active, `VehicleMovementController` keeps a gravity-only `CharacterController.Move` pass so a robot can land; horizontal movement and hull rotation remain suppressed.
- `GunCrosshair` and `SniperScopeOverlay` own their own reticle presentation response to the client countdown state: they hide immediately and reveal over two unscaled seconds after the gate ends. `GunCrosshair` includes the standalone `Back` and `Back2` opacity groups in this transition while preserving the configured reticle opacity. Countdown logic does not manipulate reticle geometry or aiming state.
- The serialized `BattleCountdownView` number in `Assets/Game/Scenes/Client.unity` uses white text for every countdown tick.

## Timing

For local API sessions, the loading screen is hidden first, then the client waits for the network authority created after every real player reports that the gameplay scene is loaded. Bots are excluded from this readiness barrier. Only after that authority exists does the client gate wait `0.5` seconds before displaying `1`. The `1` number is displayed for one second and plays `UI_Battle_Countdown` once. The gate releases after that tick finishes; these values come from `LocalGameSettings`. Remote sessions keep the `Client` scene fallback of `countdownSeconds` `10`.

The server waits for every real player to report the gameplay scene as loaded before spawning battle vehicles and the synchronized timer; bots do not block this step. It initializes the timer to its full configured duration, then holds it there while the room countdown gate is active. The timer begins decrementing only after `BattleCountdownAuthority` receives completion from every connected real player and releases the room gate; time spent in the pre-battle countdown does not consume match time.
