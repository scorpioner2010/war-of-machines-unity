using System;
using System.Collections.Generic;

namespace RAV.Scripts.Networking.Lobby
{
    public static class BattleSessionClientState
    {
        private static readonly HashSet<int> LockedVehicleIds = new HashSet<int>();

        public static event Action Changed;
        public static int LockedVehicleCount => LockedVehicleIds.Count;

        public static bool IsLocked(int vehicleId)
        {
            return vehicleId > 0 && LockedVehicleIds.Contains(vehicleId);
        }

        public static void SetLockedVehicleIds(IEnumerable<int> vehicleIds)
        {
            HashSet<int> next = new HashSet<int>();
            if (vehicleIds != null)
            {
                foreach (int vehicleId in vehicleIds)
                {
                    if (vehicleId > 0)
                    {
                        next.Add(vehicleId);
                    }
                }
            }

            if (AreEqual(next))
            {
                return;
            }

            LockedVehicleIds.Clear();
            foreach (int vehicleId in next)
            {
                LockedVehicleIds.Add(vehicleId);
            }

            Changed?.Invoke();
        }

        public static void Resolve(int vehicleId)
        {
            if (vehicleId <= 0 || !LockedVehicleIds.Remove(vehicleId))
            {
                return;
            }

            Changed?.Invoke();
        }

        public static void Clear()
        {
            if (LockedVehicleIds.Count == 0)
            {
                return;
            }

            LockedVehicleIds.Clear();
            Changed?.Invoke();
        }

        private static bool AreEqual(HashSet<int> other)
        {
            if (other == null || other.Count != LockedVehicleIds.Count)
            {
                return false;
            }

            foreach (int vehicleId in LockedVehicleIds)
            {
                if (!other.Contains(vehicleId))
                {
                    return false;
                }
            }

            return true;
        }
    }
}
