using NUnit.Framework;
using RAV.Scripts.Networking.Lobby;
using RAV.Scripts.World.Spawns;

public sealed class MatchSpawnSideAssignmentEditModeTests
{
    [Test]
    public void AssignedTeamsUseOppositeSpawnPointGroups()
    {
        MatchSpawnSideAssignment assignment = new MatchSpawnSideAssignment();
        assignment.Assign(MatchTeam.TeamB);

        Assert.That(assignment.ResolveSpawnPointGroup(MatchTeam.TeamA), Is.EqualTo(MatchTeam.TeamB));
        Assert.That(assignment.ResolveSpawnPointGroup(MatchTeam.TeamB), Is.EqualTo(MatchTeam.TeamA));
    }

    [Test]
    public void AssignmentRemainsStableAfterItIsInitialized()
    {
        MatchSpawnSideAssignment assignment = new MatchSpawnSideAssignment();
        assignment.Assign(MatchTeam.TeamA);
        assignment.Assign(MatchTeam.TeamB);

        Assert.That(assignment.TeamASpawnPointGroup, Is.EqualTo(MatchTeam.TeamA));
        Assert.That(assignment.TeamBSpawnPointGroup, Is.EqualTo(MatchTeam.TeamB));
    }

    [Test]
    public void EnsureAssignedCreatesAValidOppositeSideMapping()
    {
        MatchSpawnSideAssignment assignment = new MatchSpawnSideAssignment();
        assignment.EnsureAssigned();

        Assert.That(assignment.IsAssigned, Is.True);
        Assert.That(assignment.TeamASpawnPointGroup, Is.Not.EqualTo(MatchTeam.None));
        Assert.That(assignment.TeamASpawnPointGroup, Is.Not.EqualTo(assignment.TeamBSpawnPointGroup));
        Assert.That(assignment.ResolveSpawnPointGroup(MatchTeam.None), Is.EqualTo(MatchTeam.None));
    }
}
