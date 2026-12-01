using System.Collections.Generic;

namespace RAV.Scripts.Networking.Lobby
{
    public static class BattleResultInbox
    {
        private static readonly Dictionary<int, Queue<PlayerBattleResult>> ResultsByUserId = new Dictionary<int, Queue<PlayerBattleResult>>();

        public static void Enqueue(int userId, PlayerBattleResult result)
        {
            if (userId <= 0)
            {
                return;
            }

            if (!ResultsByUserId.TryGetValue(userId, out Queue<PlayerBattleResult> results))
            {
                results = new Queue<PlayerBattleResult>();
                ResultsByUserId[userId] = results;
            }

            results.Enqueue(result);
        }

        public static bool TryTakeAll(int userId, List<PlayerBattleResult> results)
        {
            if (userId <= 0 || results == null || !ResultsByUserId.TryGetValue(userId, out Queue<PlayerBattleResult> pending))
            {
                return false;
            }

            while (pending.Count > 0)
            {
                results.Add(pending.Dequeue());
            }

            ResultsByUserId.Remove(userId);
            return results.Count > 0;
        }

        public static bool IsVehicleLocked(int userId, int vehicleId)
        {
            if (userId <= 0 || vehicleId <= 0 || !ResultsByUserId.TryGetValue(userId, out Queue<PlayerBattleResult> pending))
            {
                return false;
            }

            foreach (PlayerBattleResult result in pending)
            {
                if (result.VehicleId == vehicleId)
                {
                    return true;
                }
            }

            return false;
        }

        public static void GetLockedVehicleIds(int userId, List<int> vehicleIds)
        {
            if (userId <= 0 || vehicleIds == null || !ResultsByUserId.TryGetValue(userId, out Queue<PlayerBattleResult> pending))
            {
                return;
            }

            foreach (PlayerBattleResult result in pending)
            {
                if (result.VehicleId > 0 && !vehicleIds.Contains(result.VehicleId))
                {
                    vehicleIds.Add(result.VehicleId);
                }
            }
        }

        public static void Clear()
        {
            ResultsByUserId.Clear();
        }

        public static int GetPendingUserCount()
        {
            return ResultsByUserId.Count;
        }

        public static int GetPendingResultCount()
        {
            int count = 0;
            foreach (Queue<PlayerBattleResult> pending in ResultsByUserId.Values)
            {
                if (pending != null)
                {
                    count += pending.Count;
                }
            }

            return count;
        }
    }
}
