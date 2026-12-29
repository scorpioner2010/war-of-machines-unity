# Client menu ping ownership

`PingController` owns the client-facing FishNet round-trip-time label. It reads `TimeManager.RoundTripTime` only after `InstanceFinder.IsClientStarted` is true, applies the existing tick deduction, and refreshes the `PING` label at the configured interval.

## Boundary

The value is measured locally from the client network connection. It does not use API data and does not send or translate any API response. Before the FishNet client is started, the UI displays `Ping: --` at the minimum font size. Once connected, it displays the live value in milliseconds with white text through `100 ms`, yellow text from `101` through `150 ms`, and red text above `150 ms`. The label scales linearly from `15` to `40` points and caps at `40` points for `200 ms` and above. High ping never activates a blocking overlay.

## Scene wiring

`Assets/Game/Scenes/Client.unity` contains the active `PING` Canvas group and its `Textping` label. The `Networking/Ping` object is enabled and its `PingController.pingText` reference points to that label, so the same component works while the client is in the menu and after it enters gameplay. `PingController` owns the label's runtime color and font-size presentation; it does not own any screen-blocking UI.

`PerformanceStatsHud` remains a separate gameplay-only FPS/latency presentation. It does not own the menu ping value.

## Pre-login server browser

Client.unity/Auth owns the serialized server list, row template and login gate. StartServerButtons owns discovery via GET /unity-server/status, retries, selected server ticket issue and transport startup. BattleServerBrowser presents each server and keeps the selection by serverId. ServerLatencyProbe measures UDP echo time before joining, separately from FishNet RTT. DedicatedServerIdentity resolves the same ID for registration, authentication and match settlement.

On login, the client refreshes the server registry about every five seconds. The first API recommendation is selected initially. The choice follows serverId through reordering. A removed selection requires another click. A fresh lookup at join time resolves the current address and port for that ID and requests a matching ticket from the same API. Empty lists disable login while registration remains available. Only authenticated FishNet peers contribute to playersOnline.

Each Dedicated needs its own provisioned ID and credential, a distinct public game endpoint and the configured client DTLS trust. The -serverId argument takes precedence over RAV_SERVER_ID. Reserve a second IPv4 UDP port per instance for browser RTT. Add 10000 to the game port through 55535 or subtract 10000 above that. For example, game ports 7770 and 7771 need 17770 and 17771. Check both port pairs for collisions on a shared host. No API or database schema change is required. The probe echoes a fixed-size nonce with a different reply type. Only latency is measured. No user data or credentials are sent. A missing response shows -- and does not block selection. The in-game HUD continues to use FishNet.
