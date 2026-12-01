# Battle Session Lifecycle

## Ownership

- `ServerRoom.BattleSession` owns the authoritative per-match vehicle state. It records the exact vehicle at match start and keeps it locked after a player leaves.
- `BattleSessionRegistry` combines active-room locks with `BattleResultInbox`, which owns results that must wait for a later profile/session request.
- `GameplaySpawner` coordinates lifecycle and result delivery. `MatchResultService` only builds final results after an authoritative battle finish.
- `BattleSessionClientState` is only a client presentation cache. `RobotView` consumes it to disable locked vehicle actions; it never decides whether a vehicle is actually available.

## State flow

1. Match start creates a `BattleSessionState` from real players and their `activeVehicleId` values.
2. Voluntary leave or transport disconnect marks the player as `leftBattle`, blocks local input, starts `VehicleBotBrain` for a living robot, and removes only that connection from the gameplay scene. The server keeps the match scene loaded even when no clients remain. It never kills the robot or evaluates battle end.
3. The remaining players and bots continue until normal death rules or the battle timer finish the match. A room with no connected humans is still a live battle while combatants remain.
4. At result processing, each final result is sent through the current authenticated session or stored in `BattleResultInbox`. The session lock is released only after direct delivery or after the result enters the inbox, where the inbox keeps the vehicle locked.
5. The client resolves only the vehicle ID included in the final result. After all connected players confirm their results, or immediately when no real players remain, the finished room is removed.

## Safety rules

- A player cannot start another match with a vehicle that `BattleSessionRegistry` reports as locked. Other available vehicles are not blocked by a different active battle.
- A player cannot select or sell a vehicle reported as locked by the server.
- The disconnect RPC sends the authoritative session snapshot after marking the player left and before the connection scene is unloaded.
- A result is never created by leaving; it is created only after robot elimination or timer expiry.
- Active battle and pending-result state remain in server memory. Server restart recovery is not included in this change and requires durable match-state storage later.
