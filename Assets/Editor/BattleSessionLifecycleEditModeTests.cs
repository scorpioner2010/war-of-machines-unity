using NUnit.Framework;
using RAV.Scripts.Networking.Lobby;

namespace RAV.Editor.Tests
{
    public sealed class BattleSessionLifecycleEditModeTests
    {
        [SetUp]
        public void SetUp()
        {
            BattleResultInbox.Clear();
            BattleSessionClientState.Clear();
        }

        [TearDown]
        public void TearDown()
        {
            BattleResultInbox.Clear();
            BattleSessionClientState.Clear();
        }

        [Test]
        public void LeavingBattleKeepsVehicleLockedUntilRelease()
        {
            BattleSessionState session = new BattleSessionState();
            session.Begin(new[]
            {
                new Player { userId = 42, activeVehicleId = 7, isBot = false }
            });

            Assert.That(session.MarkPlayerLeft(42), Is.True);
            Assert.That(session.TryGetVehicleId(42, out int vehicleId), Is.True);
            Assert.That(vehicleId, Is.EqualTo(7));

            session.ReleaseVehicle(42);

            Assert.That(session.TryGetVehicleId(42, out _), Is.False);
        }

        [Test]
        public void PendingResultKeepsVehicleLockedUntilItIsTaken()
        {
            BattleResultInbox.Enqueue(42, new PlayerBattleResult
            {
                VehicleId = 7,
                Result = BattleRules.ApiResultLose
            });

            Assert.That(BattleResultInbox.IsVehicleLocked(42, 7), Is.True);

            var results = new System.Collections.Generic.List<PlayerBattleResult>();
            Assert.That(BattleResultInbox.TryTakeAll(42, results), Is.True);
            Assert.That(BattleResultInbox.IsVehicleLocked(42, 7), Is.False);
        }

        [Test]
        public void ClientSnapshotAndResultAffectOnlyTheExactVehicle()
        {
            BattleSessionClientState.SetLockedVehicleIds(new[] { 7, 11 });

            Assert.That(BattleSessionClientState.IsLocked(7), Is.True);
            Assert.That(BattleSessionClientState.IsLocked(11), Is.True);
            Assert.That(BattleSessionClientState.IsLocked(13), Is.False);

            BattleSessionClientState.Resolve(7);

            Assert.That(BattleSessionClientState.IsLocked(7), Is.False);
            Assert.That(BattleSessionClientState.IsLocked(11), Is.True);
        }
    }
}
