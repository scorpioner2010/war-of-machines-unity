using System;
using System.Collections.Generic;
using System.Diagnostics;
using Cysharp.Threading.Tasks;
using FishNet.Connection;
using RAV.Scripts.API.Endpoints;
using RAV.Scripts.Diagnostics;
using RAV.Scripts.Networking.Sessions;
using UnityEngine;

namespace RAV.Scripts.Networking.Lobby
{
    public static class MatchResultService
    {
        public static async UniTask<List<PlayerBattleResultDelivery>> EndMatchAndBuildDeliveries(ServerRoom serverRoom)
        {
            List<PlayerBattleResultDelivery> deliveries = new List<PlayerBattleResultDelivery>();
            if (serverRoom == null || serverRoom.matchEndSubmitted)
            {
                GameplayRuntimeDiagnostics.RecordServer(
                    "match_end_pipeline_skipped",
                    "reason", serverRoom == null ? "room_missing" : "already_submitted",
                    "room_id", serverRoom != null ? serverRoom.roomId : string.Empty,
                    "match_id", serverRoom != null ? serverRoom.matchId : 0);
                return deliveries;
            }

            Stopwatch stopwatch = Stopwatch.StartNew();
            serverRoom.matchEndSubmitted = true;

            ParticipantInput[] participants = BuildParticipantInputs(serverRoom);
            MatchParticipantView[] rewardItems = Array.Empty<MatchParticipantView>();
            GameplayRuntimeDiagnostics.RecordServer(
                "match_end_pipeline_started",
                "room_id", serverRoom.roomId,
                "match_id", serverRoom.matchId,
                "participant_count", participants.Length);

            if (participants.Length > 0)
            {
                rewardItems = await MatchSettlement.Finish(serverRoom, participants, false);
            }
            if (serverRoom == null)
            {
                return deliveries;
            }

            foreach (Player player in serverRoom.GetPlayers())
            {
                if (player == null || player.isBot)
                {
                    continue;
                }

                PlayerBattleResult result = BuildPlayerResult(serverRoom.roomId, player, rewardItems);
                deliveries.Add(new PlayerBattleResultDelivery
                {
                    UserId = player.userId,
                    Connection = ResolveResultConnection(player),
                    Result = result
                });
            }

            stopwatch.Stop();
            GameplayRuntimeDiagnostics.RecordServer(
                "match_end_pipeline_completed",
                "room_id", serverRoom.roomId,
                "match_id", serverRoom.matchId,
                "participant_count", participants.Length,
                "reward_count", rewardItems.Length,
                "delivery_count", deliveries.Count,
                "duration_ms", stopwatch.ElapsedMilliseconds);
            return deliveries;
        }

        internal static MatchRosterInput[] BuildMatchRoster(ServerRoom serverRoom)
        {
            List<MatchRosterInput> roster = new List<MatchRosterInput>();
            foreach (Player player in serverRoom.GetPlayers())
            {
                if (player == null || player.isBot || player.userId <= 0 || player.activeVehicleId <= 0 || player.team == MatchTeam.None)
                {
                    continue;
                }

                roster.Add(new MatchRosterInput
                {
                    userId = player.userId,
                    vehicleId = player.activeVehicleId,
                    team = (int)player.team
                });
            }

            return roster.ToArray();
        }

        private static PlayerBattleResult BuildPlayerResult(string roomId, Player player, MatchParticipantView[] rewardItems)
        {
            MatchParticipantView reward = FindReward(player.userId, rewardItems);

            return new PlayerBattleResult
            {
                RoomId = roomId,
                VehicleId = player.activeVehicleId,
                Result = player.battleResult,
                Kills = player.kills,
                Damage = player.damage,
                XpEarned = reward != null ? reward.xpEarned : 0,
                Bolts = reward != null ? reward.bolts : 0,
                FreeXp = reward != null ? reward.freeXp : 0,
                MmrDelta = reward != null ? reward.mmrDelta : 0,
                RewardsAvailable = reward != null && reward.rewardsCalculated
            };
        }

        internal static bool HasAuthoritativeRewards(MatchParticipantView[] rewards, ParticipantInput[] participants)
        {
            if (rewards == null || participants == null || participants.Length == 0)
            {
                return false;
            }

            for (int i = 0; i < participants.Length; i++)
            {
                MatchParticipantView reward = FindReward(participants[i].userId, rewards);
                if (reward == null || !reward.rewardsCalculated)
                {
                    return false;
                }
            }

            return true;
        }

        private static NetworkConnection ResolveResultConnection(Player player)
        {
            if (player == null)
            {
                return null;
            }

            if (player.Connection != null)
            {
                return player.Connection;
            }

            return ServerPlayerSessions.GetConnectionByUserId(player.userId);
        }

        internal static ParticipantInput[] BuildParticipantInputs(ServerRoom serverRoom)
        {
            List<ParticipantInput> participants = new List<ParticipantInput>();

            foreach (Player player in serverRoom.GetPlayers())
            {
                if (player == null || player.isBot || player.userId <= 0)
                {
                    continue;
                }

                participants.Add(new ParticipantInput
                {
                    userId = player.userId,
                    vehicleId = player.activeVehicleId,
                    team = (int)player.team,
                    result = string.IsNullOrEmpty(player.battleResult) ? BattleRules.ApiResultLose : player.battleResult,
                    kills = Mathf.Clamp(player.kills, 0, 20),
                    damage = Mathf.Clamp(player.damage, 0, 20000)
                });
            }

            return participants.ToArray();
        }

        private static MatchParticipantView FindReward(int userId, MatchParticipantView[] rewards)
        {
            if (rewards == null)
            {
                return null;
            }

            for (int i = 0; i < rewards.Length; i++)
            {
                MatchParticipantView reward = rewards[i];
                if (reward != null && reward.userId == userId)
                {
                    return reward;
                }
            }

            return null;
        }
    }
}
