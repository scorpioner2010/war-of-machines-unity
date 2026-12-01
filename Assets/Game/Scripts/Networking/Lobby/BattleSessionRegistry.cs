using System.Collections.Generic;

namespace RAV.Scripts.Networking.Lobby
{
    public static class BattleSessionRegistry
    {
        public static bool IsVehicleLockedForUser(int userId, int vehicleId)
        {
            if (userId <= 0 || vehicleId <= 0)
            {
                return false;
            }

            foreach (ServerRoom room in LobbyRooms.Rooms.Values)
            {
                if (room == null || !room.IsActiveMatch || room.isGameFinished || !room.BattleSession.TryGetVehicleId(userId, out int activeVehicleId))
                {
                    continue;
                }

                if (activeVehicleId == vehicleId)
                {
                    return true;
                }
            }

            return BattleResultInbox.IsVehicleLocked(userId, vehicleId);
        }

        public static List<int> GetLockedVehicleIds(int userId)
        {
            List<int> vehicleIds = new List<int>();
            if (userId <= 0)
            {
                return vehicleIds;
            }

            foreach (ServerRoom room in LobbyRooms.Rooms.Values)
            {
                if (room == null || !room.IsActiveMatch || room.isGameFinished || !room.BattleSession.TryGetVehicleId(userId, out int vehicleId))
                {
                    continue;
                }

                if (!vehicleIds.Contains(vehicleId))
                {
                    vehicleIds.Add(vehicleId);
                }
            }

            BattleResultInbox.GetLockedVehicleIds(userId, vehicleIds);
            return vehicleIds;
        }
    }
}
