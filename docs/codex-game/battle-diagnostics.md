# Battle Diagnostics

## Ownership

- `GameplayRuntimeDiagnostics` owns file transport, timestamp/session metadata, redaction, and failure isolation.
- `GameplaySpawner` owns server battle lifecycle checkpoints and client RPC checkpoints. It records state but does not change battle rules for diagnostics.
- `GameResultUI` and `EndGameUI` own the final client presentation checkpoints, so a received result can be distinguished from a visible result.

## Files

When the Unity client or server starts its `GameplaySpawner` role, it creates a new file in `Desktop/RAV_BattleLogs`:

- `client_<timestamp>_<session>.log`
- `server_<timestamp>_<session>.log`

Every line is a bounded `key=value` record with UTC `timestamp`, Unity `frame`, active `scene`, `role`, and process `session_id`. Writes open, flush, and close the file for each event, so the files remain useful if the Editor or server stops unexpectedly. Existing project-local diagnostics continue to be written for compatibility.

## Investigation order

1. In the server file, find `battle_disconnect_request_received` and verify `battle_player_left_without_finishing` has `room_finished=false`, `match_end_submitted=false`, and `match_rewards_sent=false`.
2. Confirm no `battle_finished` appears until `battle_end_evaluated` reports `should_finish=true` or `battle_time_expired` occurs.
3. Follow `battle_result_pipeline_started`, `battle_result_delivery_attempted_server`, and either `battle_result_sent_to_client_server` or `battle_result_queued_for_later_client_server`.
4. In the client file, compare `battle_result_received_client` and `battle_end_screen_received_client` with `client_return_to_main_menu_requested` and the `game_result_*`/`end_game_ui_*` events.

Use `room_id`, `match_id`, `user_id`, and `vehicle_id` to correlate separate client and server processes. Do not add credentials, access tokens, or passwords to diagnostic fields; the existing sink redacts known secret keys and bounded error text.
