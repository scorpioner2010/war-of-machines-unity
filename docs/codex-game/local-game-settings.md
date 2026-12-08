# Local Game Settings

`LocalGameSettings` owns the serialized profile for local match experiments. It is intentionally separate from `ServerSettings`, which remains the server-wide runtime authority, and from `BattleCountdownController`, which owns the active client countdown lifecycle.

The checked-in profile is `Assets/Game/Content/Configuration/LocalGame/LocalGameSettings.asset` and currently contains:

- matchmaking search: `1` second;
- target match population: `20` participants;
- bot fill: enabled;
- pre-battle countdown: `1` second;
- countdown start delay: `0.5` seconds;
- countdown tick interval: `1` second;
- local battle duration: `600` seconds.

The profile is referenced by `Assets/Game/Content/Server/Prefabs/ServerSettings.prefab` and `Assets/Game/Scenes/Client.unity`. When `HttpLink.IsLocal` is true, `ServerSettings` applies matchmaking, bot-fill, and battle-duration values, while `BattleCountdownController` applies the client countdown values. Remote runtimes keep their serialized fallback settings, so this profile does not silently alter Netcup behavior.
