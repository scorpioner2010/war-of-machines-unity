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
        public void DepartedPilotDoesNotBlockLoadingOrLoseMachineLock()
        {
            var root = new UnityEngine.GameObject("LoadingRoomTest");
            var room = root.AddComponent<ServerRoom>();
            room.roomId = System.Guid.NewGuid().ToString();
            LobbyRooms.AddRoom(room);
            try
            {
                room.isInGame = true;
                var first = new Player { userId = 1, activeVehicleId = 3, randomPlayerConnected = true };
                var second = new Player { userId = 2, activeVehicleId = 4 };
                room.players.Add(first);
                room.players.Add(second);
                room.BeginBattleSession();
                Assert.IsFalse(room.AreAllRealPlayersLoaded());
                second.leftBattle = true;
                room.BattleSession.MarkPlayerLeft(2);
                Assert.IsTrue(room.AreAllRealPlayersLoaded());
                Assert.IsTrue(BattleSessionRegistry.IsVehicleLockedForUser(2, 4));
                Assert.IsFalse(BattleSessionRegistry.IsVehicleLockedForUser(2, 5));
                first.leftBattle = true;
                Assert.IsFalse(room.AreAllRealPlayersLoaded());
                room.isGameFinished = true;
                Assert.IsFalse(BattleSessionRegistry.IsVehicleLockedForUser(2, 4));
            }
            finally
            {
                LobbyRooms.Rooms.Remove(room.roomId);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void LastPilotLeavingCancelsOnlyIncompleteStartup()
        {
            var root = new UnityEngine.GameObject("LastPilot");
            var room = root.AddComponent<ServerRoom>();
            room.roomId = System.Guid.NewGuid().ToString();
            LobbyRooms.AddRoom(room);
            try
            {
                var pilot = new Player { userId = 42, activeVehicleId = 7, leftBattle = true };
                room.players.Add(pilot);
                room.players.Add(new Player { isBot = true });
                room.isInGame = true;
                room.BeginBattleSession();
                room.BattleSession.MarkPlayerLeft(pilot.userId);
                Assert.IsTrue(room.ShouldCancelEmptyStartup);
                room.spawnStarted = true;
                Assert.IsTrue(room.ShouldCancelEmptyStartup);
                room.spawnComplete = true;
                Assert.IsFalse(room.ShouldCancelEmptyStartup);
                Assert.IsTrue(BattleSessionRegistry.IsVehicleLockedForUser(42, 7));
                Assert.IsFalse(BattleSessionRegistry.IsVehicleLockedForUser(43, 7));
                Assert.IsFalse(BattleSessionRegistry.IsVehicleLockedForUser(42, 8));

                BattleSessionClientState.Clear();
                BattleSessionClientState.SetLockedVehicleIds(BattleSessionRegistry.GetLockedVehicleIds(42));
                Assert.IsTrue(BattleSessionClientState.IsLocked(7));
                room.isGameFinished = true;
                BattleSessionClientState.SetLockedVehicleIds(BattleSessionRegistry.GetLockedVehicleIds(42));
                Assert.IsFalse(BattleSessionClientState.IsLocked(7));
                Assert.IsFalse(room.ShouldCancelEmptyStartup);
            }
            finally
            {
                LobbyRooms.Rooms.Remove(room.roomId);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void EnemyDamageUsesRemainingHpAndFriendlyKillsPayNothing()
        {
            var root = new UnityEngine.GameObject("StatisticsRoomTest");
            root.SetActive(false);
            var room = root.AddComponent<ServerRoom>();
            room.roomId = System.Guid.NewGuid().ToString();
            LobbyRooms.AddRoom(room);
            try
            {
                var other = new UnityEngine.GameObject("target");
                other.transform.SetParent(root.transform);
                var a = new Player { team = MatchTeam.TeamA, playerRoot = root.AddComponent<RAV.Scripts.Gameplay.Robots.VehicleRoot>() };
                var b = new Player { team = MatchTeam.TeamA, playerRoot = other.AddComponent<RAV.Scripts.Gameplay.Robots.VehicleRoot>() };
                room.players.Add(a);
                room.players.Add(b);
                float damage = RAV.Scripts.Gameplay.Robots.DamageService.AppliedDamage(10, 100);
                BattleStatisticsService.RecordHit(a.playerRoot, b.playerRoot, damage, true);
                Assert.AreEqual(0, a.damage);
                Assert.AreEqual(0, a.kills);
                b.team = MatchTeam.TeamB;
                BattleStatisticsService.RecordHit(a.playerRoot, b.playerRoot, damage, true);
                Assert.AreEqual(10, a.damage);
                Assert.AreEqual(1, a.kills);
            }
            finally
            {
                LobbyRooms.Rooms.Remove(room.roomId);
                UnityEngine.Object.DestroyImmediate(root);
            }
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
