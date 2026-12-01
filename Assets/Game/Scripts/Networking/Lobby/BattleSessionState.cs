using System.Collections.Generic;

namespace RAV.Scripts.Networking.Lobby
{
    public sealed class BattleSessionState
    {
        private readonly Dictionary<int, int> _vehicleIdsByUserId = new Dictionary<int, int>();
        private readonly HashSet<int> _leftUserIds = new HashSet<int>();

        public bool IsStarted { get; private set; }

        public void Begin(IEnumerable<Player> players)
        {
            _vehicleIdsByUserId.Clear();
            _leftUserIds.Clear();

            if (players != null)
            {
                foreach (Player player in players)
                {
                    if (player == null || player.isBot || player.userId <= 0 || player.activeVehicleId <= 0)
                    {
                        continue;
                    }

                    _vehicleIdsByUserId[player.userId] = player.activeVehicleId;
                }
            }

            IsStarted = true;
        }

        public bool TryGetVehicleId(int userId, out int vehicleId)
        {
            vehicleId = 0;
            return IsStarted && userId > 0 && _vehicleIdsByUserId.TryGetValue(userId, out vehicleId);
        }

        public bool MarkPlayerLeft(int userId)
        {
            if (!TryGetVehicleId(userId, out _))
            {
                return false;
            }

            return _leftUserIds.Add(userId);
        }

        public bool HasPlayerLeft(int userId)
        {
            return userId > 0 && _leftUserIds.Contains(userId);
        }

        public bool ReleaseVehicle(int userId)
        {
            bool removed = _vehicleIdsByUserId.Remove(userId);
            _leftUserIds.Remove(userId);
            return removed;
        }

        public void Clear()
        {
            _vehicleIdsByUserId.Clear();
            _leftUserIds.Clear();
            IsStarted = false;
        }
    }
}
