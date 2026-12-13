using FishNet.Connection;
using NUnit.Framework;
using RAV.Scripts.Networking.Lobby;
using UnityEngine;

namespace RAV.Editor.Tests
{
    public sealed class ServerRoomConnectionLifecycleEditModeTests
    {
        private GameObject _roomObject;

        [TearDown]
        public void TearDown()
        {
            if (_roomObject != null)
            {
                Object.DestroyImmediate(_roomObject);
            }
        }

        [Test]
        public void LeftRealPlayerDoesNotKeepAnAbandonedRoomConnected()
        {
            ServerRoom room = CreateRoom();
            room.players.Add(new Player
            {
                isBot = false,
                leftBattle = true
            });
            room.players.Add(new Player
            {
                isBot = true
            });

            Assert.That(room.RealPlayersCount(), Is.EqualTo(1));
            Assert.That(room.ConnectedRealPlayersCount(), Is.Zero);
            Assert.That(room.HasConnectedRealPlayers(), Is.False);
        }

        [Test]
        public void ConnectedRealPlayerKeepsTheMatchAliveWhenAnotherPlayerLeaves()
        {
            ServerRoom room = CreateRoom();
            room.players.Add(new Player
            {
                isBot = false,
                leftBattle = true
            });
            room.players.Add(new Player
            {
                isBot = false,
                Connection = new NetworkConnection()
            });

            Assert.That(room.RealPlayersCount(), Is.EqualTo(2));
            Assert.That(room.ConnectedRealPlayersCount(), Is.EqualTo(1));
            Assert.That(room.HasConnectedRealPlayers(), Is.True);
        }

        private ServerRoom CreateRoom()
        {
            _roomObject = new GameObject("ServerRoomConnectionLifecycleTest");
            return _roomObject.AddComponent<ServerRoom>();
        }
    }
}
