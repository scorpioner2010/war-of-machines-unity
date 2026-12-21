using RAV.Scripts.Gameplay.Robots;
using UnityEngine;

namespace RAV.Scripts.Networking.Lobby
{
    public static class BattleStatisticsService
    {
        public static void RecordHit(VehicleRoot attackerRoot, VehicleRoot targetRoot, float damage, bool killed)
        {
            if (attackerRoot == null || damage <= 0f)
            {
                return;
            }

            ServerRoom serverRoom = LobbyRooms.GetRoomByVehicle(attackerRoot);
            if (serverRoom == null || serverRoom.isGameFinished)
            {
                return;
            }

            Player attacker = serverRoom.GetPlayerByVehicle(attackerRoot);
            Player target = targetRoot != null ? serverRoom.GetPlayerByVehicle(targetRoot) : null;
            if (attacker == null || target == null || !MatchTeamUtility.AreOpposingAssignedTeams(attacker.team, target.team))
            {
                return;
            }

            attacker.damage = Mathf.Clamp(attacker.damage + Mathf.RoundToInt(damage), 0, 20000);

            if (killed)
            {
                attacker.kills = Mathf.Clamp(attacker.kills + 1, 0, 20);

                if (attackerRoot.characterInit != null)
                {
                    attackerRoot.characterInit.ServerSetKills(attacker.kills);
                }
            }
        }
    }
}
