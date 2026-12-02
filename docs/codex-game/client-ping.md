# Client menu ping ownership

`PingController` owns the client-facing FishNet round-trip-time label. It reads `TimeManager.RoundTripTime` only after `InstanceFinder.IsClientStarted` is true, applies the existing tick deduction, and refreshes the `PING` label at the configured interval.

## Boundary

The value is measured locally from the client network connection. It does not use API data and does not send or translate any API response. Before the FishNet client is started, the UI displays `Ping: --` at the minimum font size. Once connected, it displays the live value in milliseconds with white text through `100 ms`, yellow text from `101` through `150 ms`, and red text above `150 ms`. The label scales linearly from `15` to `40` points and caps at `40` points for `200 ms` and above. High ping never activates a blocking overlay.

## Scene wiring

`Assets/Game/Scenes/Client.unity` contains the active `PING` Canvas group and its `Textping` label. The `Networking/Ping` object is enabled and its `PingController.pingText` reference points to that label, so the same component works while the client is in the menu and after it enters gameplay. `PingController` owns the label's runtime color and font-size presentation; it does not own any screen-blocking UI.

`PerformanceStatsHud` remains a separate gameplay-only FPS/latency presentation. It does not own the menu ping value.
