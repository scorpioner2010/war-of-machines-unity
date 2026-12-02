using RAV.Scripts.Networking.Lobby;
using UnityEngine;

namespace RAV.Scripts.World.Spawns
{
    public sealed class MatchSpawnSideAssignment
    {
        private MatchTeam _teamASpawnPointGroup = MatchTeam.None;

        public bool IsAssigned => MatchTeamUtility.IsAssigned(_teamASpawnPointGroup);

        public MatchTeam TeamASpawnPointGroup => _teamASpawnPointGroup;

        public MatchTeam TeamBSpawnPointGroup
        {
            get
            {
                return GetOpposingGroup(_teamASpawnPointGroup);
            }
        }

        public void EnsureAssigned()
        {
            if (IsAssigned)
            {
                return;
            }

            AssignRandom();
        }

        public void AssignRandom()
        {
            Assign(UnityEngine.Random.Range(0, 2) == 0 ? MatchTeam.TeamA : MatchTeam.TeamB);
        }

        public void Assign(MatchTeam teamASpawnPointGroup)
        {
            if (IsAssigned || !MatchTeamUtility.IsAssigned(teamASpawnPointGroup))
            {
                return;
            }

            _teamASpawnPointGroup = teamASpawnPointGroup;
        }

        public MatchTeam ResolveSpawnPointGroup(MatchTeam logicalTeam)
        {
            if (!IsAssigned)
            {
                return MatchTeam.None;
            }

            if (logicalTeam == MatchTeam.TeamA)
            {
                return TeamASpawnPointGroup;
            }

            if (logicalTeam == MatchTeam.TeamB)
            {
                return TeamBSpawnPointGroup;
            }

            return MatchTeam.None;
        }

        private static MatchTeam GetOpposingGroup(MatchTeam group)
        {
            if (group == MatchTeam.TeamA)
            {
                return MatchTeam.TeamB;
            }

            if (group == MatchTeam.TeamB)
            {
                return MatchTeam.TeamA;
            }

            return MatchTeam.None;
        }
    }
}
