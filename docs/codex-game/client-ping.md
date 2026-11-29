# Client menu ping ownership

`PingController` owns the client-facing FishNet round-trip-time label. It reads `TimeManager.RoundTripTime` only after `InstanceFinder.IsClientStarted` is true, applies the existing tick deduction, and refreshes the `PING` label at the configured interval.

## Boundary

The value is measured locally from the client network connection. It does not use API data and does not send or translate any API response. Before the FishNet client is started, the UI displays `Ping: --`; once connected, it displays the live value in milliseconds and keeps the existing warning/critical colors.

## Scene wiring

`Assets/Game/Scenes/Client.unity` contains the active `PING` Canvas group and its `Textping` label. The `Networking/Ping` object is enabled and its `PingController.pingText` reference points to that label, so the same component works while the client is in the menu and after it enters gameplay.

`PerformanceStatsHud` remains a separate gameplay-only FPS/latency presentation. It does not own the menu ping value.
